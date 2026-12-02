using System.Collections.Generic;
using MatGen.Editor.Core;
using UnityEngine;

namespace MatGen.Editor.Pipelines
{
    public class GenerationContext
    {
        public string PipelineOutputRoot;
        public bool OverwriteExisting;
        public bool AutoRegisterHdrpDiffusionProfiles;
        public Dictionary<string, DiffusionProfileSpec> DiffusionProfileSpecs;
        public Dictionary<string, Object> CreatedDiffusionProfileAssets = new Dictionary<string, Object>();
    }

    public interface IPipelineAdapter
    {
        string PipelineId { get; }
        string DisplayName { get; }
        bool IsActiveRenderPipeline { get; }

        void PrepareContext(GenerationContext context, List<string> warnings);
        Shader ResolveShader(MaterialPreset preset, out string warning);
        void ApplyPreset(Material material, MaterialPreset preset, Material parentMaterial, GenerationContext context, List<string> warnings);
    }
}
