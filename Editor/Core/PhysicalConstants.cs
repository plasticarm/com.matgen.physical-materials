using UnityEngine;

namespace MatGen.Editor.Core
{
    public static class PhysicalConstants
    {
        public const float MinDielectricLinearLuminance = 0.02f;
        public const float MaxDielectricLinearLuminance = 0.85f;

        public static float IorToF0(float ior)
        {
            float clamped = Mathf.Max(1.0f, ior);
            float ratio = (clamped - 1.0f) / (clamped + 1.0f);
            return ratio * ratio;
        }

        public static float RoughnessToSmoothness(float roughness)
        {
            return Mathf.Clamp01(1.0f - Mathf.Clamp01(roughness));
        }

        public static Color ParseHexToLinear(string hex, bool inputIsLinear, float alpha = 1.0f)
        {
            if (string.IsNullOrEmpty(hex) || !ColorUtility.TryParseHtmlString(hex, out Color col))
                col = Color.gray;

            Color result = inputIsLinear ? col : col.linear;
            result.a = Mathf.Clamp01(alpha);
            return result;
        }

        public static Color ParseHexToSrgb(string hex, bool inputIsLinear, float alpha = 1.0f)
        {
            if (string.IsNullOrEmpty(hex) || !ColorUtility.TryParseHtmlString(hex, out Color col))
                col = Color.gray;

            Color result = inputIsLinear ? col.gamma : col;
            result.a = Mathf.Clamp01(alpha);
            return result;
        }

        public static Color ClampDielectricLinearAlbedo(Color linearColor)
        {
            float lum = 0.2126f * linearColor.r + 0.7152f * linearColor.g + 0.0722f * linearColor.b;
            if (lum < 1e-5f)
                return new Color(MinDielectricLinearLuminance, MinDielectricLinearLuminance, MinDielectricLinearLuminance, linearColor.a);

            if (lum < MinDielectricLinearLuminance)
            {
                float scale = MinDielectricLinearLuminance / lum;
                return new Color(
                    Mathf.Min(1f, linearColor.r * scale),
                    Mathf.Min(1f, linearColor.g * scale),
                    Mathf.Min(1f, linearColor.b * scale),
                    linearColor.a);
            }

            if (lum > MaxDielectricLinearLuminance)
            {
                float scale = MaxDielectricLinearLuminance / lum;
                return new Color(linearColor.r * scale, linearColor.g * scale, linearColor.b * scale, linearColor.a);
            }

            return linearColor;
        }

        public static Color KelvinToLinearColor(float kelvin)
        {
            float temp = Mathf.Clamp(kelvin, 1000f, 40000f) / 100f;
            float r, g, b;

            if (temp <= 66f)
            {
                r = 255f;
                g = Mathf.Clamp(99.4708025861f * Mathf.Log(temp) - 161.1195681661f, 0f, 255f);
                b = temp <= 19f ? 0f : Mathf.Clamp(138.5177312231f * Mathf.Log(temp - 10f) - 305.0447927307f, 0f, 255f);
            }
            else
            {
                r = Mathf.Clamp(329.698727446f * Mathf.Pow(temp - 60f, -0.1332047592f), 0f, 255f);
                g = Mathf.Clamp(288.1221695283f * Mathf.Pow(temp - 60f, -0.0755148492f), 0f, 255f);
                b = 255f;
            }

            return new Color(r / 255f, g / 255f, b / 255f, 1f).linear;
        }
    }
}
