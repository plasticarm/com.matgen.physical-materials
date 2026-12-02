using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor.PackageManager;
using UnityEngine;

namespace MatGen.Editor.Core
{
    public static class PresetDiscovery
    {
        public static (List<MaterialPreset> presets, Dictionary<string, DiffusionProfileSpec> profiles) LoadAll()
        {
            var presetMap = new Dictionary<string, MaterialPreset>(StringComparer.Ordinal);
            var profileMap = new Dictionary<string, DiffusionProfileSpec>(StringComparer.Ordinal);

            var searchRoots = new List<string>();

            foreach (var pkg in PackageInfo.GetAllRegisteredPackages())
            {
                if (!string.IsNullOrEmpty(pkg.resolvedPath) && Directory.Exists(pkg.resolvedPath))
                    searchRoots.Add(pkg.resolvedPath);
            }

            if (Directory.Exists(Application.dataPath))
                searchRoots.Add(Application.dataPath);

            foreach (var root in searchRoots)
            {
                foreach (var file in SafeEnumerateFiles(root, "*.diffusion.json"))
                {
                    try
                    {
                        var pack = JsonUtility.FromJson<DiffusionProfilePack>(File.ReadAllText(file));
                        if (pack?.profiles == null) continue;
                        foreach (var prof in pack.profiles)
                        {
                            if (!string.IsNullOrEmpty(prof.id))
                                profileMap[prof.id] = prof;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[MatGen] Failed to parse diffusion profile JSON '{file}': {ex.Message}");
                    }
                }

                foreach (var file in SafeEnumerateFiles(root, "*.matgen.json"))
                {
                    try
                    {
                        var pack = JsonUtility.FromJson<PresetPack>(File.ReadAllText(file));
                        if (pack?.materials == null) continue;
                        foreach (var mat in pack.materials)
                        {
                            if (string.IsNullOrEmpty(mat.id)) continue;
                            mat.sourceFile = file;
                            presetMap[mat.id] = mat;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[MatGen] Failed to parse preset JSON '{file}': {ex.Message}");
                    }
                }
            }

            return (new List<MaterialPreset>(presetMap.Values), profileMap);
        }

        private static IEnumerable<string> SafeEnumerateFiles(string root, string pattern)
        {
            try
            {
                return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories);
            }
            catch
            {
                return Array.Empty<string>();
            }
        }
    }
}
