using System;
using System.Collections.Generic;

namespace MatGen.Editor.Core
{
    [Serializable]
    public class PresetPack
    {
        public string packName;
        public int schemaVersion = 1;
        public List<MaterialPreset> materials = new List<MaterialPreset>();
    }

    [Serializable]
    public class MaterialPreset
    {
        public string id;
        public string displayName;
        public string category;
        public string subcategory;
        public string parentId;
        public bool isBaseTemplate;
        public string description;
        public List<string> tags = new List<string>();

        public string shaderRole = "Lit";
        public string urpShaderOverride;
        public string hdrpShaderOverride;

        public string surfaceType = "Opaque";
        public string blendMode = "Alpha";
        public bool doubleSided = false;
        public bool alphaClipping = false;
        public float alphaCutoff = 0.5f;
        public bool castShadows = true;
        public bool receiveShadows = true;
        public int renderQueueOverride = -1;

        public string baseColorHex = "#808080";
        public bool colorIsLinear = false;
        public float alpha = 1.0f;
        public float metallic = 0.0f;
        public float roughness = 0.5f;
        public float ior = 1.5f;
        public bool useSpecularWorkflowForHighIor = false;

        public float anisotropy = 0.0f;
        public float clearCoatMask = 0.0f;
        public float clearCoatRoughness = 0.05f;
        public float iridescenceMask = 0.0f;
        public float iridescenceThickness = 0.5f;

        public string sssMode = "None";
        public string diffusionProfileId;
        public float subsurfaceRadius = 1.0f;
        public float thickness = 0.5f;
        public bool useRefraction = false;
        public string refractionModel = "Box";
        public string transmittanceColorHex = "#FFFFFF";
        public float absorptionDistance = 1.0f;

        public bool emissionEnabled = false;
        public string emissionColorHex = "#FFFFFF";
        public float emissionIntensity = 1.0f;
        public float emissionKelvin = 0.0f;

        public bool softParticles = false;
        public float softParticlesNear = 0.0f;
        public float softParticlesFar = 1.0f;

        public List<ExtraShaderProperty> extraProperties = new List<ExtraShaderProperty>();

        [NonSerialized] public string sourceFile;
    }

    [Serializable]
    public class ExtraShaderProperty
    {
        public string pipeline = "All";
        public string name;
        public string type = "Float";
        public float floatValue;
        public string colorHex;
    }

    [Serializable]
    public class DiffusionProfilePack
    {
        public List<DiffusionProfileSpec> profiles = new List<DiffusionProfileSpec>();
    }

    [Serializable]
    public class DiffusionProfileSpec
    {
        public string id;
        public string displayName;
        public string scatteringDistanceHex = "#FF6E4A";
        public float scatteringDistanceMultiplier = 1.0f;
        public string transmissionTintHex = "#FF4020";
        public float ior = 1.4f;
        public float worldScale = 1.0f;
    }
}
