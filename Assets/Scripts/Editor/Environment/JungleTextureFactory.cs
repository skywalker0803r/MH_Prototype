using System.IO;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools.Environment
{
    /// <summary>程式化產生可平鋪的地形貼圖（顏色 + 法線）與粒子貼圖，存成 PNG 資產。</summary>
    internal static class JungleTextureFactory
    {
        const int Size = 512;

        public struct LayerTextures
        {
            public Texture2D albedo;
            public Texture2D normal;
        }

        delegate void Painter(float[] height, Color[] color);

        public static LayerTextures JungleFloor(string folder, bool force) => Make(folder, "Jungle_Floor", force, 3.0f, (h, c) =>
        {
            var soil = new Color(0.17f, 0.13f, 0.08f);
            var moss = new Color(0.20f, 0.29f, 0.10f);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float n = JNoise.Fbm2P(u * 6f, v * 6f, 6, 5, 11);
                float m = JNoise.Fbm2P(u * 3f, v * 3f, 3, 3, 12);
                int i = y * Size + x;
                h[i] = n * 0.6f;
                c[i] = Color.Lerp(soil, moss, Mathf.SmoothStep(0.35f, 0.7f, m + (n - 0.5f) * 0.5f)) * Mathf.Lerp(0.8f, 1.15f, n);
                c[i].a = 0.12f;
            }
            // 落葉
            var rng = new Rng(77);
            var leafCols = new[] { new Color(0.40f, 0.26f, 0.10f), new Color(0.52f, 0.36f, 0.14f), new Color(0.32f, 0.30f, 0.10f), new Color(0.25f, 0.18f, 0.08f), new Color(0.45f, 0.42f, 0.16f) };
            for (int k = 0; k < 1100; k++)
            {
                var col = leafCols[rng.Range(0, leafCols.Length)] * rng.Range(0.8f, 1.1f);
                Ellipse(h, c, rng.Range(0f, Size), rng.Range(0f, Size), rng.Range(3f, 9f), rng.Range(1.5f, 3.5f), rng.Range(0f, Mathf.PI), col, 0.15f, 0.85f);
            }
        });

        public static LayerTextures Mud(string folder, bool force) => Make(folder, "Jungle_Mud", force, 2.0f, (h, c) =>
        {
            var dry = new Color(0.30f, 0.22f, 0.14f);
            var wet = new Color(0.14f, 0.10f, 0.07f);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float n = JNoise.Fbm2P(u * 5f, v * 5f, 5, 5, 21);
                float w = JNoise.Fbm2P(u * 2f, v * 2f, 2, 3, 22);
                int i = y * Size + x;
                h[i] = n * 0.5f;
                float wetness = Mathf.SmoothStep(0.45f, 0.62f, w);
                c[i] = Color.Lerp(dry, wet, wetness) * Mathf.Lerp(0.85f, 1.12f, n);
                c[i].a = Mathf.Lerp(0.15f, 0.6f, wetness);   // 濕的地方較亮滑
            }
            var rng = new Rng(78);
            for (int k = 0; k < 500; k++)
                Ellipse(h, c, rng.Range(0f, Size), rng.Range(0f, Size), rng.Range(1.5f, 4f), rng.Range(1.2f, 3f), rng.Range(0f, Mathf.PI),
                        new Color(0.38f, 0.33f, 0.27f) * rng.Range(0.7f, 1.1f), 0.3f, 0.9f);
        });

        public static LayerTextures Moss(string folder, bool force) => Make(folder, "Jungle_Moss", force, 2.5f, (h, c) =>
        {
            var deep = new Color(0.10f, 0.22f, 0.06f);
            var bright = new Color(0.30f, 0.46f, 0.12f);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float n = JNoise.Fbm2P(u * 16f, v * 16f, 16, 4, 31);
                float clump = JNoise.Fbm2P(u * 4f, v * 4f, 4, 3, 32);
                int i = y * Size + x;
                h[i] = n * 0.4f + clump * 0.6f;
                c[i] = Color.Lerp(deep, bright, Mathf.Clamp01(n * 0.7f + clump * 0.6f - 0.15f));
                c[i].a = 0.1f;
            }
        });

        public static LayerTextures Rock(string folder, bool force) => Make(folder, "Jungle_Rock", force, 5.0f, (h, c) =>
        {
            var dark = new Color(0.30f, 0.30f, 0.27f);
            var light = new Color(0.52f, 0.51f, 0.46f);
            var moss = new Color(0.22f, 0.32f, 0.10f);
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float n = JNoise.Fbm2P(u * 4f, v * 4f, 4, 5, 41);
                float ridge = 1f - Mathf.Abs(JNoise.Fbm2P(u * 3f, v * 6f, 3, 4, 42) * 2f - 1f);
                float crack = Mathf.SmoothStep(0.88f, 0.97f, ridge);
                int i = y * Size + x;
                h[i] = n - crack * 0.5f;
                Color col = Color.Lerp(dark, light, n) * (1f - crack * 0.55f);
                float mossAmount = Mathf.SmoothStep(0.55f, 0.75f, JNoise.Fbm2P(u * 5f, v * 5f, 5, 3, 43));
                c[i] = Color.Lerp(col, moss, mossAmount * 0.7f);
                c[i].a = 0.2f;
            }
        });

        static void Ellipse(float[] h, Color[] c, float cx, float cy, float rx, float ry, float rot, Color col, float raise, float opacity)
        {
            int r = Mathf.CeilToInt(Mathf.Max(rx, ry)) + 1;
            float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                float lx = (dx * cs + dy * sn) / rx, ly = (-dx * sn + dy * cs) / ry;
                float d = lx * lx + ly * ly;
                if (d > 1f) continue;
                int x = Wrap(Mathf.RoundToInt(cx) + dx), y = Wrap(Mathf.RoundToInt(cy) + dy);
                int i = y * Size + x;
                float a = opacity * (1f - d * d);
                float alpha = c[i].a;
                c[i] = Color.Lerp(c[i], col, a);
                c[i].a = alpha;
                h[i] = Mathf.Max(h[i], h[i] + raise * (1f - d));
            }
        }

        static int Wrap(int v) { v %= Size; return v < 0 ? v + Size : v; }

        static LayerTextures Make(string folder, string name, bool force, float normalStrength, Painter paint)
        {
            string albedoPath = $"{folder}/{name}_Albedo.png";
            string normalPath = $"{folder}/{name}_Normal.png";
            if (!force && File.Exists(albedoPath) && File.Exists(normalPath))
                return Load(albedoPath, normalPath);

            var height = new float[Size * Size];
            var color = new Color[Size * Size];
            for (int i = 0; i < color.Length; i++) color[i] = new Color(0, 0, 0, 0.2f);
            paint(height, color);

            var albedo = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            for (int i = 0; i < color.Length; i++) color[i].a = Mathf.Clamp01(color[i].a);
            albedo.SetPixels(color);
            File.WriteAllBytes(albedoPath, albedo.EncodeToPNG());
            Object.DestroyImmediate(albedo);

            var normals = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float dx = height[y * Size + Wrap(x + 1)] - height[y * Size + Wrap(x - 1)];
                float dy = height[Wrap(y + 1) * Size + x] - height[Wrap(y - 1) * Size + x];
                var n = new Vector3(-dx * normalStrength, -dy * normalStrength, 1f).normalized;
                normals[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            var normalTex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            normalTex.SetPixels(normals);
            File.WriteAllBytes(normalPath, normalTex.EncodeToPNG());
            Object.DestroyImmediate(normalTex);

            AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);
            ConfigureImporter(albedoPath, false);
            ConfigureImporter(normalPath, true);
            return Load(albedoPath, normalPath);
        }

        static LayerTextures Load(string albedoPath, string normalPath) => new LayerTextures
        {
            albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),
            normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath),
        };

        static void ConfigureImporter(string path, bool isNormal)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) return;
            imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !isNormal;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.alphaIsTransparency = false;
            imp.SaveAndReimport();
        }

        // ───────── 粒子 / 光束 ─────────

        public static Texture2D SoftDot(string folder, bool force)
        {
            string path = $"{folder}/FX_SoftDot.png";
            if (!force && File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = new Vector2(x - s * 0.5f + 0.5f, y - s * 0.5f + 0.5f).magnitude / (s * 0.5f);
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            return SaveFx(tex, path);
        }

        public static Texture2D LightShaft(string folder, bool force)
        {
            string path = $"{folder}/FX_LightShaft.png";
            if (!force && File.Exists(path)) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            const int w = 64, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1), v = y / (float)(h - 1);
                float across = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 1.5f);
                float along = Mathf.SmoothStep(0f, 0.25f, v) * Mathf.SmoothStep(1f, 0.55f, v);
                float streak = 0.75f + 0.25f * JNoise.Value2(u * 9f, 0.5f, 5);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, across * along * streak));
            }
            return SaveFx(tex, path);
        }

        static Texture2D SaveFx(Texture2D tex, string path)
        {
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                imp.textureType = TextureImporterType.Default;
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
