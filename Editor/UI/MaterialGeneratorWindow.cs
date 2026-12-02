using System;
using System.Collections.Generic;
using System.Linq;
using MatGen.Editor.Core;
using MatGen.Editor.Pipelines;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MatGen.Editor.UI
{
    public class MaterialGeneratorWindow : EditorWindow
    {
        private List<MaterialPreset> _allPresets = new List<MaterialPreset>();
        private Dictionary<string, DiffusionProfileSpec> _profiles = new Dictionary<string, DiffusionProfileSpec>();
        private List<IPipelineAdapter> _adapters = new List<IPipelineAdapter>();

        private readonly HashSet<string> _selectedIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<IPipelineAdapter, bool> _selectedAdapters = new Dictionary<IPipelineAdapter, bool>();
        private readonly GenerationOptions _options = new GenerationOptions();

        private string _searchQuery = string.Empty;
        private MaterialPreset _inspectedPreset;

        private ScrollView _treeScroll;
        private VisualElement _inspectorPane;
        private Label _statusLabel;

        [MenuItem("Tools/Rendering/Physical Material Generator")]
        public static void Open()
        {
            var win = GetWindow<MaterialGeneratorWindow>("Physical Material Generator");
            win.minSize = new Vector2(820, 540);
        }

        private void OnEnable()
        {
            ReloadData();
        }

        private void ReloadData()
        {
            (_allPresets, _profiles) = PresetDiscovery.LoadAll();
            _adapters = MaterialGeneratorEngine.DiscoverAdapters();

            _selectedAdapters.Clear();
            foreach (var adapter in _adapters)
                _selectedAdapters[adapter] = adapter.IsActiveRenderPipeline;

            _selectedIds.Clear();
            foreach (var p in _allPresets.Where(p => !p.isBaseTemplate))
                _selectedIds.Add(p.id);
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.paddingLeft = 10;
            root.style.paddingRight = 10;
            root.style.paddingTop = 10;
            root.style.paddingBottom = 10;

            var headerBox = new VisualElement();
            headerBox.style.marginBottom = 8;
            headerBox.style.paddingBottom = 8;
            headerBox.style.borderBottomWidth = 1;
            headerBox.style.borderBottomColor = new Color(0.25f, 0.25f, 0.25f);

            var pathRow = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 4 } };
            var pathField = new TextField("Output Directory") { value = _options.OutputRoot, style = { flexGrow = 1 } };
            pathField.RegisterValueChangedCallback(evt => _options.OutputRoot = evt.newValue);
            var browseBtn = new Button(() =>
            {
                string chosen = EditorUtility.OpenFolderPanel("Select Material Output Directory", Application.dataPath, "");
                if (!string.IsNullOrEmpty(chosen) && chosen.StartsWith(Application.dataPath))
                {
                    _options.OutputRoot = "Assets" + chosen.Substring(Application.dataPath.Length);
                    pathField.SetValueWithoutNotify(_options.OutputRoot);
                }
            }) { text = "Browse..." };
            pathRow.Add(pathField);
            pathRow.Add(browseBtn);
            headerBox.Add(pathRow);

            var pipelineRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginBottom = 4 } };
            pipelineRow.Add(new Label("Target Pipelines: ") { style = { unityFontStyleAndWeight = FontStyle.Bold, alignSelf = Align.Center } });
            if (_adapters.Count == 0)
            {
                pipelineRow.Add(new Label("No URP or HDRP package detected in project."));
            }
            else
            {
                foreach (var adapter in _adapters)
                {
                    var t = new Toggle(adapter.PipelineId + (adapter.IsActiveRenderPipeline ? " (Active)" : ""))
                    {
                        value = _selectedAdapters[adapter],
                        style = { marginRight = 14 }
                    };
                    t.RegisterValueChangedCallback(evt => _selectedAdapters[adapter] = evt.newValue);
                    pipelineRow.Add(t);
                }
            }
            headerBox.Add(pipelineRow);

            var optsRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            var tVariants = new Toggle("Use Material Variants") { value = _options.UseMaterialVariants, style = { marginRight = 14 } };
            tVariants.RegisterValueChangedCallback(e => _options.UseMaterialVariants = e.newValue);

            var tSubfolder = new Toggle("Pipeline Subfolder") { value = _options.IncludePipelineSubfolder, style = { marginRight = 14 } };
            tSubfolder.RegisterValueChangedCallback(e => _options.IncludePipelineSubfolder = e.newValue);

            var tOverwrite = new Toggle("Overwrite Existing") { value = _options.OverwriteExisting, style = { marginRight = 14 } };
            tOverwrite.RegisterValueChangedCallback(e => _options.OverwriteExisting = e.newValue);

            optsRow.Add(tVariants);
            optsRow.Add(tSubfolder);
            optsRow.Add(tOverwrite);
            headerBox.Add(optsRow);
            root.Add(headerBox);

            var toolbar = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 6 } };
            var searchField = new TextField { value = _searchQuery, style = { flexGrow = 1, marginRight = 6 } };
            searchField.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue ?? string.Empty;
                RebuildTree();
            });
            toolbar.Add(searchField);
            toolbar.Add(new Button(() => SelectAll(true)) { text = "Select All" });
            toolbar.Add(new Button(() => SelectAll(false)) { text = "Select None" });
            toolbar.Add(new Button(() => { ReloadData(); RebuildTree(); }) { text = "Reload JSON" });
            root.Add(toolbar);

            var split = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1 } };
            _treeScroll = new ScrollView { style = { flexGrow = 1, flexBasis = 480, marginRight = 8, borderRightWidth = 1, borderRightColor = new Color(0.25f, 0.25f, 0.25f), paddingRight = 6 } };
            _inspectorPane = new VisualElement { style = { width = 300, paddingLeft = 6 } };
            split.Add(_treeScroll);
            split.Add(_inspectorPane);
            root.Add(split);

            var footer = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 8, paddingTop = 8, borderTopWidth = 1, borderTopColor = new Color(0.25f, 0.25f, 0.25f) } };
            _statusLabel = new Label("") { style = { flexGrow = 1, alignSelf = Align.Center } };
            var generateBtn = new Button(RunGeneration) { text = "Generate Selected Materials", style = { height = 28, unityFontStyleAndWeight = FontStyle.Bold } };
            footer.Add(_statusLabel);
            footer.Add(generateBtn);
            root.Add(footer);

            RebuildTree();
            RefreshInspector();
        }

        private void SelectAll(bool selected)
        {
            _selectedIds.Clear();
            if (selected)
            {
                foreach (var p in _allPresets.Where(p => !p.isBaseTemplate))
                    _selectedIds.Add(p.id);
            }
            RebuildTree();
        }

        private void RebuildTree()
        {
            _treeScroll.Clear();

            var visible = _allPresets
                .Where(p => !p.isBaseTemplate)
                .Where(p => string.IsNullOrEmpty(_searchQuery) ||
                            p.displayName.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.id.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            (p.tags != null && p.tags.Any(t => t.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0)))
                .OrderBy(p => p.category)
                .ThenBy(p => p.subcategory)
                .ThenBy(p => p.displayName)
                .ToList();

            foreach (var catGroup in visible.GroupBy(p => string.IsNullOrEmpty(p.category) ? "Misc" : p.category))
            {
                var catFoldout = new Foldout { text = $"{catGroup.Key} ({catGroup.Count()})", value = true };
                var catToggle = new Toggle("Include Category")
                {
                    value = catGroup.All(p => _selectedIds.Contains(p.id)),
                    style = { marginLeft = 14 }
                };
                catToggle.RegisterValueChangedCallback(evt =>
                {
                    foreach (var p in catGroup)
                    {
                        if (evt.newValue) _selectedIds.Add(p.id);
                        else _selectedIds.Remove(p.id);
                    }
                    RebuildTree();
                });
                catFoldout.Add(catToggle);

                foreach (var subGroup in catGroup.GroupBy(p => string.IsNullOrEmpty(p.subcategory) ? "General" : p.subcategory))
                {
                    var subFoldout = new Foldout { text = $"{subGroup.Key} ({subGroup.Count()})", value = true, style = { marginLeft = 12 } };
                    foreach (var preset in subGroup)
                    {
                        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                        var toggle = new Toggle { value = _selectedIds.Contains(preset.id) };
                        toggle.RegisterValueChangedCallback(evt =>
                        {
                            if (evt.newValue) _selectedIds.Add(preset.id);
                            else _selectedIds.Remove(preset.id);
                            UpdateStatusLabel();
                        });

                        var selectBtn = new Button(() => { _inspectedPreset = preset; RefreshInspector(); })
                        {
                            text = preset.displayName,
                            style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleLeft, backgroundColor = Color.clear, borderLeftWidth = 0, borderRightWidth = 0, borderTopWidth = 0, borderBottomWidth = 0 }
                        };

                        row.Add(toggle);
                        row.Add(selectBtn);
                        subFoldout.Add(row);
                    }
                    catFoldout.Add(subFoldout);
                }

                _treeScroll.Add(catFoldout);
            }

            UpdateStatusLabel();
        }

        private void RefreshInspector()
        {
            _inspectorPane.Clear();
            _inspectorPane.Add(new Label("Material Specification") { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 13, marginBottom = 6 } });

            if (_inspectedPreset == null)
            {
                _inspectorPane.Add(new Label("Click any material in the list to inspect its physical parameters."));
                return;
            }

            var p = _inspectedPreset;
            float f0 = PhysicalConstants.IorToF0(p.ior);
            Color swatch = PhysicalConstants.ParseHexToSrgb(p.baseColorHex, p.colorIsLinear, 1f);

            _inspectorPane.Add(new VisualElement { style = { height = 32, backgroundColor = swatch, marginBottom = 6, borderBottomLeftRadius = 4, borderBottomRightRadius = 4, borderTopLeftRadius = 4, borderTopRightRadius = 4 } });
            _inspectorPane.Add(new Label($"ID: {p.id}"));
            _inspectorPane.Add(new Label($"Role: {p.shaderRole} ({p.surfaceType})"));
            _inspectorPane.Add(new Label($"Parent Variant: {(string.IsNullOrEmpty(p.parentId) ? "None" : p.parentId)}"));
            _inspectorPane.Add(new Label($"Metallic: {p.metallic:F2}"));
            _inspectorPane.Add(new Label($"Roughness: {p.roughness:F2} (Smoothness: {PhysicalConstants.RoughnessToSmoothness(p.roughness):F2})"));
            _inspectorPane.Add(new Label($"IOR: {p.ior:F3}  |  F0: {f0:F4}"));
            if (Mathf.Abs(p.anisotropy) > 0.001f) _inspectorPane.Add(new Label($"Anisotropy: {p.anisotropy:F2}"));
            if (p.clearCoatMask > 0.001f) _inspectorPane.Add(new Label($"Clear Coat: {p.clearCoatMask:F2}"));
            if (p.sssMode != "None") _inspectorPane.Add(new Label($"SSS: {p.sssMode} ({p.diffusionProfileId})"));
            if (!string.IsNullOrEmpty(p.description)) _inspectorPane.Add(new Label($"\n{p.description}") { style = { whiteSpace = WhiteSpace.Normal } });
        }

        private void UpdateStatusLabel()
        {
            _statusLabel.text = $"Selected: {_selectedIds.Count} / {_allPresets.Count(p => !p.isBaseTemplate)} materials";
        }

        private void RunGeneration()
        {
            var chosenAdapters = _adapters.Where(a => _selectedAdapters.TryGetValue(a, out bool on) && on).ToList();
            if (chosenAdapters.Count == 0)
            {
                EditorUtility.DisplayDialog("No Pipeline Selected", "Enable at least one target pipeline (URP or HDRP).", "OK");
                return;
            }

            var selectedPresets = _allPresets.Where(p => _selectedIds.Contains(p.id)).ToList();
            if (selectedPresets.Count == 0)
            {
                EditorUtility.DisplayDialog("No Materials Selected", "Select at least one material to generate.", "OK");
                return;
            }

            var report = MaterialGeneratorEngine.Generate(selectedPresets, _allPresets, _profiles, chosenAdapters, _options);

            foreach (string w in report.Warnings)
                Debug.LogWarning($"[MatGen] {w}");

            EditorUtility.DisplayDialog(
                "Generation Complete",
                $"Created: {report.Created}\nUpdated: {report.Updated}\nSkipped: {report.Skipped}\nMaterial Variants Linked: {report.VariantsLinked}\nWarnings: {report.Warnings.Count}",
                "OK");
        }
    }
}
