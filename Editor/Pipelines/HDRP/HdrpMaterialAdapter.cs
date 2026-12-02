using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MatGen.Editor.Core;
using MatGen.Editor.Pipelines;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace MatGen.Editor.HDRP
{
    public class HdrpMaterialAdapter : IPipelineAdapter
    {
        public string PipelineId => "HDRP";
        public string DisplayName => "High Definition Render Pipeline (HDRP)";
        public bool IsActiveRenderPipeline => GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset;

        public void PrepareContext(GenerationContext context, List<string> warnings)
        {
            if (context.DiffusionProfileSpecs == null || context.DiffusionProfileSpecs.Count == 0)
                return;

            string profileDir = Path.Combine(context.PipelineOutputRoot, "_DiffusionProfiles").Replace('\\', '/');
            EnsureFolderExists(profileDir);

            var updateCacheMethod = typeof(DiffusionProfileSettings).GetMethod(
                "UpdateCache",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            foreach (var kvp in context.DiffusionProfileSpecs)
            {
                var spec = kvp.Value;
                string assetPath = $"{profileDir}/{spec.displayName}.asset";

                var existing = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(assetPath);
                if (existing != null && !context.OverwriteExisting)
                {
                    context.CreatedDiffusionProfileAssets[spec.id] = existing;
                    continue;
                }

                var profileAsset = existing != null ? existing : ScriptableObject.CreateInstance<DiffusionProfileSettings>();
                if (existing == null)
                    profileAsset.SetDefaultParams();

                var so = new SerializedObject(profileAsset);
                var scatterProp = so.FindProperty("profile.scatteringDistance");
                var transProp = so.FindProperty("profile.transmissionTint");
                var iorProp = so.FindProperty("profile.ior");
                var worldScaleProp = so.FindProperty("profile.worldScale");

                if (scatterProp != null)
                {
                    Color sc = PhysicalConstants.ParseHexToLinear(spec.scatteringDistanceHex, false, 1f) * spec.scatteringDistanceMultiplier;
                    scatterProp.colorValue = sc;
                }
                if (transProp != null)
                    transProp.colorValue = PhysicalConstants.ParseHexToLinear(spec.transmissionTintHex, false, 1f);
                if (iorProp != null)
                    iorProp.floatValue = Mathf.Clamp(spec.ior, 1.0f, 2.5f);
                if (worldScaleProp != null)
                    worldScaleProp.floatValue = Mathf.Max(0.01f, spec.worldScale);

                so.ApplyModifiedPropertiesWithoutUndo();

                if (existing == null)
                    AssetDatabase.CreateAsset(profileAsset, assetPath);
                else
                    EditorUtility.SetDirty(profileAsset);

                updateCacheMethod?.Invoke(profileAsset, null);
                context.CreatedDiffusionProfileAssets[spec.id] = profileAsset;
            }
        }

        public Shader ResolveShader(MaterialPreset preset, out string warning)
        {
            warning = null;

            if (!string.IsNullOrEmpty(preset.hdrpShaderOverride))
            {
                var overrideShader = Shader.Find(preset.hdrpShaderOverride);
                if (overrideShader != null) return overrideShader;
                warning = $"HDRP override shader '{preset.hdrpShaderOverride}' not found for {preset.id}; falling back to role '{preset.shaderRole}'.";
            }

            string shaderName = preset.shaderRole switch
            {
                "Lit" => "HDRP/Lit",
                "ComplexLit" => "HDRP/Lit",
                "SimpleLit" => "HDRP/Lit",
                "Unlit" => "HDRP/Unlit",
                "FabricCotton" => "HDRP/Fabric",
                "FabricSilk" => "HDRP/Fabric",
                "Hair" => "HDRP/Hair",
                "Eye" => "HDRP/Eye",
                "TerrainLit" => "HDRP/TerrainLit",
                "Decal" => "HDRP/Decal",
                "ParticlesLit" => "HDRP/Lit",
                "ParticlesSimpleLit" => "HDRP/Lit",
                "ParticlesUnlit" => "HDRP/Unlit",
                "UIDefault" => "UI/Default",
                "SpriteLit" => "HDRP/Unlit",
                "SpriteUnlit" => "HDRP/Unlit",
                _ => "HDRP/Lit"
            };

            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                warning = $"Shader '{shaderName}' not found for '{preset.id}'. Falling back to HDRP/Lit.";
                shader = Shader.Find("HDRP/Lit");
            }

            return shader;
        }

        public void ApplyPreset(Material mat, MaterialPreset preset, Material parentMaterial, GenerationContext context, List<string> warnings)
        {
            bool isTransparent = preset.surfaceType == "Transparent";
            bool isHdrpShader = mat.shader != null && mat.shader.name.StartsWith("HDRP/");

            if (isHdrpShader)
                HDMaterial.SetSurfaceType(mat, isTransparent);

            Color albedo = PhysicalConstants.ParseHexToSrgb(preset.baseColorHex, preset.colorIsLinear, preset.alpha);
            if (preset.metallic < 0.1f && !isTransparent && preset.shaderRole != "Unlit")
            {
                albedo = PhysicalConstants.ClampDielectricLinearAlbedo(albedo.linear).gamma;
            }
            SetColorIfPresent(mat, "_BaseColor", albedo);
            SetColorIfPresent(mat, "_Color", albedo);
            SetColorIfPresent(mat, "_UnlitColor", albedo);

            SetFloatIfPresent(mat, "_DoubleSidedEnable", preset.doubleSided ? 1f : 0f);
            if (isHdrpShader)
            {
                HDMaterial.SetAlphaClipping(mat, preset.alphaClipping);
                if (preset.alphaClipping)
                    HDMaterial.SetAlphaCutoff(mat, preset.alphaCutoff);
            }

            SetFloatIfPresent(mat, "_Metallic", Mathf.Clamp01(preset.metallic));
            SetFloatIfPresent(mat, "_Smoothness", PhysicalConstants.RoughnessToSmoothness(preset.roughness));

            if (mat.shader != null && mat.shader.name == "HDRP/Lit")
            {
                int materialId = 1;

                if (preset.sssMode == "SubsurfaceScattering")
                    materialId = 0;
                else if (preset.sssMode == "Translucent")
                    materialId = 5;
                else if (preset.iridescenceMask > 0.001f)
                    materialId = 3;
                else if (Mathf.Abs(preset.anisotropy) > 0.001f)
                    materialId = 2;
                else if (preset.useSpecularWorkflowForHighIor && preset.metallic < 0.1f && !isTransparent)
                    materialId = 4;

                mat.SetInt("_MaterialID", materialId);

                if (materialId == 2)
                    SetFloatIfPresent(mat, "_Anisotropy", Mathf.Clamp(preset.anisotropy, -1f, 1f));

                if (materialId == 3)
                {
                    SetFloatIfPresent(mat, "_IridescenceMask", Mathf.Clamp01(preset.iridescenceMask));
                    SetFloatIfPresent(mat, "_IridescenceThickness", Mathf.Clamp01(preset.iridescenceThickness));
                }

                if (materialId == 4)
                {
                    float f0 = PhysicalConstants.IorToF0(preset.ior);
                    SetColorIfPresent(mat, "_SpecularColor", new Color(f0, f0, f0, 1f).gamma);
                }

                if ((materialId == 0 || materialId == 5) && !string.IsNullOrEmpty(preset.diffusionProfileId))
                {
                    if (context.CreatedDiffusionProfileAssets.TryGetValue(preset.diffusionProfileId, out Object profObj) &&
                        profObj is DiffusionProfileSettings profileSettings)
                    {
                        HDMaterial.SetDiffusionProfile(mat, profileSettings);
                    }
                    else
                    {
                        warnings.Add($"DiffusionProfile '{preset.diffusionProfileId}' not found for '{preset.id}'.");
                    }

                    SetFloatIfPresent(mat, "_SubsurfaceMask", Mathf.Clamp01(preset.subsurfaceRadius));
                    SetFloatIfPresent(mat, "_Thickness", Mathf.Clamp01(preset.thickness));
                }

                SetFloatIfPresent(mat, "_CoatMask", Mathf.Clamp01(preset.clearCoatMask));

                if (isTransparent && preset.useRefraction)
                {
                    int refModel = preset.refractionModel switch
                    {
                        "Sphere" => 2,
                        "Thin" => 3,
                        _ => 1
                    };
                    mat.SetInt("_RefractionModel", refModel);
                    SetFloatIfPresent(mat, "_Ior", Mathf.Clamp(preset.ior, 1.0f, 2.5f));
                    SetColorIfPresent(mat, "_TransmittanceColor", PhysicalConstants.ParseHexToSrgb(preset.transmittanceColorHex, false));
                    SetFloatIfPresent(mat, "_ATDistance", Mathf.Max(0.001f, preset.absorptionDistance));
                }
            }

            if (mat.shader != null && mat.shader.name == "HDRP/Fabric")
                mat.SetInt("_MaterialID", preset.shaderRole == "FabricSilk" ? 1 : 0);

            if (isHdrpShader)
            {
                if (preset.emissionEnabled)
                {
                    Color emColor = preset.emissionKelvin > 0f
                        ? PhysicalConstants.KelvinToLinearColor(preset.emissionKelvin).gamma
                        : PhysicalConstants.ParseHexToSrgb(preset.emissionColorHex, preset.colorIsLinear);
                    HDMaterial.SetUseEmissiveIntensity(mat, true);
                    HDMaterial.SetEmissiveColor(mat, emColor);
                    HDMaterial.SetEmissiveIntensity(mat, Mathf.Max(0f, preset.emissionIntensity), EmissiveIntensityUnit.Nits);
                }
                else
                {
                    HDMaterial.SetEmissiveColor(mat, Color.black);
                }
            }

            ApplyExtraProperties(mat, preset);

            if (isHdrpShader)
                HDMaterial.ValidateMaterial(mat);

            if (preset.renderQueueOverride >= 0)
                mat.renderQueue = preset.renderQueueOverride;
        }

        private static void ApplyExtraProperties(Material mat, MaterialPreset preset)
        {
            if (preset.extraProperties == null) return;
            foreach (var prop in preset.extraProperties)
            {
                if (prop.pipeline != "All" && prop.pipeline != "HDRP") continue;
                if (!mat.HasProperty(prop.name)) continue;

                switch (prop.type)
                {
                    case "Int": mat.SetInt(prop.name, Mathf.RoundToInt(prop.floatValue)); break;
                    case "Color": mat.SetColor(prop.name, PhysicalConstants.ParseHexToSrgb(prop.colorHex, false)); break;
                    default: mat.SetFloat(prop.name, prop.floatValue); break;
                }
            }
        }

        private static void SetFloatIfPresent(Material mat, string prop, float val)
        {
            if (mat.HasProperty(prop)) mat.SetFloat(prop, val);
        }

        private static void SetColorIfPresent(Material mat, string prop, Color val)
        {
            if (mat.HasProperty(prop)) mat.SetColor(prop, val);
        }

        private static void EnsureFolderExists(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
