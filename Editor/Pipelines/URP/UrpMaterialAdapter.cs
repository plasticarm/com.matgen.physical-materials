using System.Collections.Generic;
using MatGen.Editor.Core;
using MatGen.Editor.Pipelines;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MatGen.Editor.URP
{
    public class UrpMaterialAdapter : IPipelineAdapter
    {
        public string PipelineId => "URP";
        public string DisplayName => "Universal Render Pipeline (URP)";
        public bool IsActiveRenderPipeline => GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset;

        public void PrepareContext(GenerationContext context, List<string> warnings) { }

        public Shader ResolveShader(MaterialPreset preset, out string warning)
        {
            warning = null;

            if (!string.IsNullOrEmpty(preset.urpShaderOverride))
            {
                var overrideShader = Shader.Find(preset.urpShaderOverride);
                if (overrideShader != null) return overrideShader;
                warning = $"URP override shader '{preset.urpShaderOverride}' not found for {preset.id}; falling back to role '{preset.shaderRole}'.";
            }

            string shaderName = preset.shaderRole switch
            {
                "Lit" => "Universal Render Pipeline/Lit",
                "ComplexLit" => "Universal Render Pipeline/Complex Lit",
                "SimpleLit" => "Universal Render Pipeline/Simple Lit",
                "Unlit" => "Universal Render Pipeline/Unlit",
                "TerrainLit" => "Universal Render Pipeline/Terrain/Lit",
                "Decal" => "Shader Graphs/Decal",
                "ParticlesLit" => "Universal Render Pipeline/Particles/Lit",
                "ParticlesSimpleLit" => "Universal Render Pipeline/Particles/Simple Lit",
                "ParticlesUnlit" => "Universal Render Pipeline/Particles/Unlit",
                "UIDefault" => "UI/Default",
                "SpriteLit" => "Universal Render Pipeline/2D/Sprite-Lit-Default",
                "SpriteUnlit" => "Universal Render Pipeline/2D/Sprite-Unlit-Default",
                "Hair" => "Universal Render Pipeline/Complex Lit",
                "Eye" => "Universal Render Pipeline/Complex Lit",
                "FabricCotton" => "Universal Render Pipeline/Lit",
                "FabricSilk" => "Universal Render Pipeline/Complex Lit",
                _ => "Universal Render Pipeline/Lit"
            };

            if (preset.shaderRole == "Lit" && preset.clearCoatMask > 0.001f)
                shaderName = "Universal Render Pipeline/Complex Lit";

            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                warning = $"Shader '{shaderName}' not found for '{preset.id}'. Falling back to Universal Render Pipeline/Lit.";
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            return shader;
        }

        public void ApplyPreset(Material mat, MaterialPreset preset, Material parentMaterial, GenerationContext context, List<string> warnings)
        {
            bool isTransparent = preset.surfaceType == "Transparent";
            SetFloatIfPresent(mat, "_Surface", isTransparent ? 1f : 0f);

            float blend = preset.blendMode switch
            {
                "Premultiply" => 1f,
                "Additive" => 2f,
                "Multiply" => 3f,
                _ => 0f
            };
            SetFloatIfPresent(mat, "_Blend", blend);
            SetFloatIfPresent(mat, "_Cull", preset.doubleSided ? 0f : 2f);
            SetFloatIfPresent(mat, "_AlphaClip", preset.alphaClipping ? 1f : 0f);
            SetFloatIfPresent(mat, "_Cutoff", preset.alphaCutoff);
            SetFloatIfPresent(mat, "_ReceiveShadows", preset.receiveShadows ? 1f : 0f);

            Color albedo = PhysicalConstants.ParseHexToSrgb(preset.baseColorHex, preset.colorIsLinear, preset.alpha);
            if (preset.metallic < 0.1f && !isTransparent && preset.shaderRole != "Unlit" && preset.shaderRole != "ParticlesUnlit")
            {
                Color linearClamped = PhysicalConstants.ClampDielectricLinearAlbedo(albedo.linear);
                albedo = linearClamped.gamma;
            }
            SetColorIfPresent(mat, "_BaseColor", albedo);
            SetColorIfPresent(mat, "_Color", albedo);

            bool useSpecular = preset.useSpecularWorkflowForHighIor && preset.metallic < 0.1f && !isTransparent;
            SetFloatIfPresent(mat, "_WorkflowMode", useSpecular ? 0f : 1f);

            if (useSpecular)
            {
                float f0 = PhysicalConstants.IorToF0(preset.ior);
                Color specColor = new Color(f0, f0, f0, 1f).gamma;
                SetColorIfPresent(mat, "_SpecColor", specColor);
            }
            else
            {
                SetFloatIfPresent(mat, "_Metallic", Mathf.Clamp01(preset.metallic));
            }

            SetFloatIfPresent(mat, "_Smoothness", PhysicalConstants.RoughnessToSmoothness(preset.roughness));

            if (preset.clearCoatMask > 0.001f)
            {
                SetFloatIfPresent(mat, "_ClearCoat", 1f);
                SetFloatIfPresent(mat, "_ClearCoatMask", Mathf.Clamp01(preset.clearCoatMask));
                SetFloatIfPresent(mat, "_ClearCoatSmoothness", PhysicalConstants.RoughnessToSmoothness(preset.clearCoatRoughness));
            }
            else
            {
                SetFloatIfPresent(mat, "_ClearCoat", 0f);
            }

            if (preset.emissionEnabled)
            {
                Color emLinear = preset.emissionKelvin > 0f
                    ? PhysicalConstants.KelvinToLinearColor(preset.emissionKelvin)
                    : PhysicalConstants.ParseHexToLinear(preset.emissionColorHex, preset.colorIsLinear, 1f);
                emLinear *= Mathf.Max(0f, preset.emissionIntensity);
                SetColorIfPresent(mat, "_EmissionColor", emLinear);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                SetColorIfPresent(mat, "_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }

            if (preset.softParticles)
            {
                SetFloatIfPresent(mat, "_SoftParticlesEnabled", 1f);
                SetFloatIfPresent(mat, "_SoftParticlesNearFadeDistance", preset.softParticlesNear);
                SetFloatIfPresent(mat, "_SoftParticlesFarFadeDistance", preset.softParticlesFar);
            }

            ApplyExtraProperties(mat, preset);

            string sName = mat.shader != null ? mat.shader.name : string.Empty;
            if (sName.Contains("Particles/Lit"))
                BaseShaderGUI.SetMaterialKeywords(mat, LitGUI.SetMaterialKeywords, ParticleGUI.SetMaterialKeywords);
            else if (sName.Contains("Particles/Simple Lit"))
                BaseShaderGUI.SetMaterialKeywords(mat, SimpleLitGUI.SetMaterialKeywords, ParticleGUI.SetMaterialKeywords);
            else if (sName.Contains("Particles/Unlit"))
                BaseShaderGUI.SetMaterialKeywords(mat, null, ParticleGUI.SetMaterialKeywords);
            else if (sName.Contains("Simple Lit"))
                BaseShaderGUI.SetMaterialKeywords(mat, SimpleLitGUI.SetMaterialKeywords);
            else if (sName.Contains("Lit"))
                BaseShaderGUI.SetMaterialKeywords(mat, LitGUI.SetMaterialKeywords);
            else if (sName.Contains("Unlit"))
                BaseShaderGUI.SetMaterialKeywords(mat);

            if (preset.renderQueueOverride >= 0)
                mat.renderQueue = preset.renderQueueOverride;
        }

        private static void ApplyExtraProperties(Material mat, MaterialPreset preset)
        {
            if (preset.extraProperties == null) return;
            foreach (var prop in preset.extraProperties)
            {
                if (prop.pipeline != "All" && prop.pipeline != "URP") continue;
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
    }
}
