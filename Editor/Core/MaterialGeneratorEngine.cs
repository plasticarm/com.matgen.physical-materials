using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MatGen.Editor.Pipelines;
using UnityEditor;
using UnityEngine;

namespace MatGen.Editor.Core
{
    public class GenerationOptions
    {
        public string OutputRoot = "Assets/Materials";
        public bool UseMaterialVariants = true;
        public bool IncludePipelineSubfolder = true;
        public bool OverwriteExisting = false;
        public bool AutoRegisterHdrpDiffusionProfiles = true;
    }

    public class GenerationReport
    {
        public int Created;
        public int Updated;
        public int Skipped;
        public int VariantsLinked;
        public List<string> Warnings = new List<string>();
    }

    public static class MaterialGeneratorEngine
    {
        public static List<IPipelineAdapter> DiscoverAdapters()
        {
            var adapters = new List<IPipelineAdapter>();
            foreach (var type in TypeCache.GetTypesDerivedFrom<IPipelineAdapter>())
            {
                if (type.IsAbstract || type.IsInterface) continue;
                if (Activator.CreateInstance(type) is IPipelineAdapter adapter)
                    adapters.Add(adapter);
            }
            return adapters.OrderBy(a => a.PipelineId).ToList();
        }

        public static GenerationReport Generate(
            IReadOnlyList<MaterialPreset> selectedPresets,
            IReadOnlyList<MaterialPreset> allPresets,
            Dictionary<string, DiffusionProfileSpec> diffusionSpecs,
            IReadOnlyList<IPipelineAdapter> targetAdapters,
            GenerationOptions options)
        {
            var report = new GenerationReport();
            var byId = allPresets.ToDictionary(p => p.id, StringComparer.Ordinal);

            var requiredSet = new HashSet<MaterialPreset>(selectedPresets);
            if (options.UseMaterialVariants)
            {
                foreach (var p in selectedPresets)
                {
                    var cur = p;
                    int safety = 0;
                    while (!string.IsNullOrEmpty(cur.parentId) && byId.TryGetValue(cur.parentId, out var parent) && safety++ < 16)
                    {
                        requiredSet.Add(parent);
                        cur = parent;
                    }
                }
            }

            List<MaterialPreset> ordered = TopologicalSort(requiredSet);

            try
            {
                AssetDatabase.StartAssetEditing();

                foreach (var adapter in targetAdapters)
                {
                    string pipelineRoot = options.IncludePipelineSubfolder
                        ? $"{options.OutputRoot.TrimEnd('/')}/{adapter.PipelineId}"
                        : options.OutputRoot.TrimEnd('/');

                    var ctx = new GenerationContext
                    {
                        PipelineOutputRoot = pipelineRoot,
                        OverwriteExisting = options.OverwriteExisting,
                        AutoRegisterHdrpDiffusionProfiles = options.AutoRegisterHdrpDiffusionProfiles,
                        DiffusionProfileSpecs = diffusionSpecs
                    };

                    adapter.PrepareContext(ctx, report.Warnings);

                    var createdMaterialsById = new Dictionary<string, Material>(StringComparer.Ordinal);

                    for (int i = 0; i < ordered.Count; i++)
                    {
                        MaterialPreset preset = ordered[i];
                        if (preset.isBaseTemplate && !options.UseMaterialVariants && !selectedPresets.Contains(preset))
                            continue;

                        EditorUtility.DisplayProgressBar(
                            $"Generating {adapter.PipelineId} Materials",
                            preset.displayName,
                            (float)i / Mathf.Max(1, ordered.Count));

                        string assetPath = BuildAssetPath(pipelineRoot, preset);
                        EnsureFolderExists(Path.GetDirectoryName(assetPath).Replace('\\', '/'));

                        Shader shader = adapter.ResolveShader(preset, out string shaderWarn);
                        if (!string.IsNullOrEmpty(shaderWarn)) report.Warnings.Add(shaderWarn);
                        if (shader == null) continue;

                        Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                        if (existing != null && !options.OverwriteExisting)
                        {
                            createdMaterialsById[preset.id] = existing;
                            report.Skipped++;
                            continue;
                        }

                        Material parentMat = null;
                        if (options.UseMaterialVariants && !string.IsNullOrEmpty(preset.parentId))
                        {
                            createdMaterialsById.TryGetValue(preset.parentId, out parentMat);
                            if (parentMat != null && parentMat.shader != shader)
                                parentMat = null;
                        }

                        Material mat = existing != null ? existing : new Material(shader);
                        mat.shader = shader;

                        if (parentMat != null)
                        {
                            mat.parent = parentMat;
                            report.VariantsLinked++;
                        }

                        adapter.ApplyPreset(mat, preset, parentMat, ctx, report.Warnings);

                        if (existing == null)
                        {
                            AssetDatabase.CreateAsset(mat, assetPath);
                            report.Created++;
                        }
                        else
                        {
                            EditorUtility.SetDirty(mat);
                            report.Updated++;
                        }

                        createdMaterialsById[preset.id] = mat;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                EditorUtility.ClearProgressBar();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            return report;
        }

        private static string BuildAssetPath(string pipelineRoot, MaterialPreset preset)
        {
            if (preset.isBaseTemplate)
                return $"{pipelineRoot}/_BaseParents/{preset.id}.mat";

            string cat = string.IsNullOrEmpty(preset.category) ? "Misc" : preset.category;
            string sub = string.IsNullOrEmpty(preset.subcategory) ? "" : $"/{preset.subcategory}";
            return $"{pipelineRoot}/{cat}{sub}/{preset.id}.mat";
        }

        private static List<MaterialPreset> TopologicalSort(IEnumerable<MaterialPreset> presets)
        {
            var result = new List<MaterialPreset>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var map = presets.ToDictionary(p => p.id, StringComparer.Ordinal);

            void Visit(MaterialPreset p)
            {
                if (!visited.Add(p.id)) return;
                if (!string.IsNullOrEmpty(p.parentId) && map.TryGetValue(p.parentId, out var parent))
                    Visit(parent);
                result.Add(p);
            }

            foreach (var p in presets) Visit(p);
            return result;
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
