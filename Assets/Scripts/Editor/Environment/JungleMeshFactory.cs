using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MH.EditorTools.Environment
{
    /// <summary>確定性亂數（同一個 seed 每次產生相同結果）。</summary>
    internal sealed class Rng
    {
        readonly System.Random _r;
        public Rng(int seed) => _r = new System.Random(seed);
        public float Value => (float)_r.NextDouble();
        public float Range(float min, float max) => min + (max - min) * Value;
        public int Range(int minInclusive, int maxExclusive) => _r.Next(minInclusive, maxExclusive);
        public bool Chance(float p) => Value < p;
        public Vector2 InsideUnitCircle()
        {
            float a = Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(Value);
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }
        public Vector3 OnUnitSphere()
        {
            float z = Range(-1f, 1f), a = Range(0f, Mathf.PI * 2f), s = Mathf.Sqrt(1f - z * z);
            return new Vector3(Mathf.Cos(a) * s, z, Mathf.Sin(a) * s);
        }
    }

    /// <summary>雜湊式 Value Noise（2D / 3D / 可平鋪 2D）。</summary>
    internal static class JNoise
    {
        public static float Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)z * 0xcb1ab31fu ^ (uint)seed * 0x9e3779b9u;
                h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
                return (h & 0xffffff) / 16777215f;
            }
        }

        static float S(float t) => t * t * (3f - 2f * t);

        public static float Value2(float x, float y, int seed = 0)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float tx = S(x - xi), ty = S(y - yi);
            float a = Hash(xi, yi, 0, seed), b = Hash(xi + 1, yi, 0, seed);
            float c = Hash(xi, yi + 1, 0, seed), d = Hash(xi + 1, yi + 1, 0, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>可平鋪：格點座標對 period 取餘數。</summary>
        public static float Value2P(float x, float y, int period, int seed = 0)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float tx = S(x - xi), ty = S(y - yi);
            int x0 = Mod(xi, period), x1 = Mod(xi + 1, period), y0 = Mod(yi, period), y1 = Mod(yi + 1, period);
            float a = Hash(x0, y0, 0, seed), b = Hash(x1, y0, 0, seed);
            float c = Hash(x0, y1, 0, seed), d = Hash(x1, y1, 0, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        public static float Value3(Vector3 p, int seed = 0)
        {
            int xi = Mathf.FloorToInt(p.x), yi = Mathf.FloorToInt(p.y), zi = Mathf.FloorToInt(p.z);
            float tx = S(p.x - xi), ty = S(p.y - yi), tz = S(p.z - zi);
            float c000 = Hash(xi, yi, zi, seed), c100 = Hash(xi + 1, yi, zi, seed);
            float c010 = Hash(xi, yi + 1, zi, seed), c110 = Hash(xi + 1, yi + 1, zi, seed);
            float c001 = Hash(xi, yi, zi + 1, seed), c101 = Hash(xi + 1, yi, zi + 1, seed);
            float c011 = Hash(xi, yi + 1, zi + 1, seed), c111 = Hash(xi + 1, yi + 1, zi + 1, seed);
            float x00 = Mathf.Lerp(c000, c100, tx), x10 = Mathf.Lerp(c010, c110, tx);
            float x01 = Mathf.Lerp(c001, c101, tx), x11 = Mathf.Lerp(c011, c111, tx);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, ty), Mathf.Lerp(x01, x11, ty), tz);
        }

        /// <summary>0..1 的分形雜訊。</summary>
        public static float Fbm2(float x, float y, int octaves = 4, int seed = 0)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Value2(x, y, seed + i * 31) * amp;
                norm += amp;
                x *= 2.03f; y *= 2.03f; amp *= 0.5f;
            }
            return sum / norm;
        }

        public static float Fbm2P(float x, float y, int period, int octaves = 4, int seed = 0)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Value2P(x, y, period, seed + i * 31) * amp;
                norm += amp;
                x *= 2f; y *= 2f; period *= 2; amp *= 0.5f;
            }
            return sum / norm;
        }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }
    }

    /// <summary>
    /// 簡易網格建構器：頂點 / 法線 / 頂點色，2 個 Submesh。
    /// Submesh 0 = 實心（樹幹、岩石，背面剔除）；Submesh 1 = 葉片（雙面）。
    /// 頂點色 Alpha = 風吹權重。
    /// </summary>
    internal sealed class MeshBuilder
    {
        public const int Solid = 0;
        public const int Foliage = 1;

        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Color> C = new List<Color>();
        public readonly List<int>[] T = { new List<int>(), new List<int>() };

        public int VertexCount => V.Count;

        public int Vert(Vector3 p, Vector3 n, Color c)
        {
            V.Add(p); N.Add(n); C.Add(c);
            return V.Count - 1;
        }

        /// <summary>依頂點法線自動決定三角形繞序（避免面朝內）。</summary>
        public void Tri(int sub, int a, int b, int c)
        {
            Vector3 face = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
            Vector3 avg = N[a] + N[b] + N[c];
            var list = T[sub];
            if (Vector3.Dot(face, avg) >= 0f) { list.Add(a); list.Add(b); list.Add(c); }
            else { list.Add(a); list.Add(c); list.Add(b); }
        }

        public void Quad(int sub, int a, int b, int c, int d)
        {
            Tri(sub, a, b, c);
            Tri(sub, a, c, d);
        }

        public void Append(MeshBuilder o, Matrix4x4 m)
        {
            int baseIndex = V.Count;
            for (int i = 0; i < o.V.Count; i++)
            {
                V.Add(m.MultiplyPoint3x4(o.V[i]));
                N.Add(m.MultiplyVector(o.N[i]).normalized);
                C.Add(o.C[i]);
            }
            for (int s = 0; s < T.Length; s++)
            {
                var src = o.T[s];
                var dst = T[s];
                for (int i = 0; i < src.Count; i++) dst.Add(src[i] + baseIndex);
            }
        }

        public bool HasSubmesh(int sub) => T[sub].Count > 0;

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(V);
            mesh.SetNormals(N);
            mesh.SetColors(C);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(T[0], 0, false);
            mesh.SetTriangles(T[1], 1, false);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>程式化叢林模型：巨木、中型樹、棕櫚、灌木、蕨類、草、大葉植物、岩石、倒木、睡蓮葉。</summary>
    internal static class JungleMeshFactory
    {
        // ───────── 顏色 ─────────
        static bool _linear;
        public static void Init() => _linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

        /// <summary>sRGB 顏色 → 專案色彩空間；a = 風吹權重。</summary>
        public static Color Col(float r, float g, float b, float wind)
        {
            var c = new Color(r, g, b, 1f);
            if (_linear) c = c.linear;
            c.a = Mathf.Clamp01(wind);
            return c;
        }

        static Color Col(Color srgb, float wind) => Col(srgb.r, srgb.g, srgb.b, wind);

        static Color Vary(Rng rng, Color c, float amount)
        {
            float k = 1f + rng.Range(-amount, amount);
            return new Color(Mathf.Clamp01(c.r * k * rng.Range(0.95f, 1.05f)), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k * rng.Range(0.92f, 1.08f)), 1f);
        }

        static readonly Color BarkDark = new Color(0.22f, 0.18f, 0.14f);
        static readonly Color BarkLight = new Color(0.42f, 0.37f, 0.30f);
        static readonly Color PalmBark = new Color(0.45f, 0.38f, 0.28f);
        static readonly Color LeafDeep = new Color(0.10f, 0.26f, 0.08f);
        static readonly Color LeafMid = new Color(0.20f, 0.42f, 0.10f);
        static readonly Color LeafBright = new Color(0.40f, 0.60f, 0.14f);
        static readonly Color LeafYellow = new Color(0.55f, 0.62f, 0.18f);
        static readonly Color Moss = new Color(0.24f, 0.38f, 0.10f);
        static readonly Color RockA = new Color(0.36f, 0.36f, 0.33f);
        static readonly Color RockB = new Color(0.50f, 0.49f, 0.45f);

        static Color LeafColor(Rng rng)
        {
            float t = rng.Value;
            Color c = t < 0.4f ? Color.Lerp(LeafDeep, LeafMid, rng.Value)
                    : t < 0.85f ? Color.Lerp(LeafMid, LeafBright, rng.Value)
                    : Color.Lerp(LeafBright, LeafYellow, rng.Value);
            return Vary(rng, c, 0.12f);
        }

        // ───────── 基本形狀 ─────────

        /// <summary>沿路徑的管狀物（平行傳輸框架）。</summary>
        static void Tube(MeshBuilder b, int sub, IList<Vector3> path, IList<float> radii, int sides,
                         Func<int, int, Color> colorAt, IList<float> wind, bool capEnd)
        {
            int rings = path.Count;
            Vector3 t0 = (path[1] - path[0]).normalized;
            Vector3 normal = Vector3.Cross(t0, Mathf.Abs(t0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            int[] start = new int[rings];

            for (int i = 0; i < rings; i++)
            {
                Vector3 t = i == 0 ? path[1] - path[0]
                          : i == rings - 1 ? path[i] - path[i - 1]
                          : path[i + 1] - path[i - 1];
                t.Normalize();
                normal = (normal - t * Vector3.Dot(normal, t)).normalized;
                Vector3 binormal = Vector3.Cross(t, normal);
                start[i] = b.VertexCount;
                for (int j = 0; j < sides; j++)
                {
                    float a = j * Mathf.PI * 2f / sides;
                    Vector3 dir = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                    Color c = colorAt(i, j);
                    c.a = wind[i];
                    b.Vert(path[i] + dir * radii[i], dir, c);
                }
            }

            for (int i = 0; i < rings - 1; i++)
            for (int j = 0; j < sides; j++)
            {
                int j1 = (j + 1) % sides;
                b.Quad(sub, start[i] + j, start[i] + j1, start[i + 1] + j1, start[i + 1] + j);
            }

            if (capEnd)
            {
                int last = rings - 1;
                Vector3 tEnd = (path[last] - path[last - 1]).normalized;
                Color c = colorAt(last, 0);
                c.a = wind[last];
                int center = b.Vert(path[last] + tEnd * radii[last] * 0.3f, tEnd, c);
                int ringStart = b.VertexCount;
                for (int j = 0; j < sides; j++)
                    b.Vert(b.V[start[last] + j], tEnd, c);
                for (int j = 0; j < sides; j++)
                    b.Tri(sub, center, ringStart + j, ringStart + (j + 1) % sides);
            }
        }

        // 細分二十面體（單位球）快取
        static readonly Dictionary<int, (Vector3[] v, int[] t)> IcoCache = new Dictionary<int, (Vector3[], int[])>();

        static (Vector3[] v, int[] t) Icosphere(int subdiv)
        {
            if (IcoCache.TryGetValue(subdiv, out var cached)) return cached;
            float p = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var verts = new List<Vector3>
            {
                new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0),
                new Vector3(0, -1, p), new Vector3(0, 1, p), new Vector3(0, -1, -p), new Vector3(0, 1, -p),
                new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1),
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            var tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int s = 0; s < subdiv; s++)
            {
                var mid = new Dictionary<long, int>();
                var next = new List<int>(tris.Count * 4);
                int Mid(int a, int b2)
                {
                    long key = a < b2 ? ((long)a << 32) | (uint)b2 : ((long)b2 << 32) | (uint)a;
                    if (mid.TryGetValue(key, out int idx)) return idx;
                    verts.Add(((verts[a] + verts[b2]) * 0.5f).normalized);
                    mid[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b2 = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b2), bc = Mid(b2, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b2, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = next;
            }
            var result = (verts.ToArray(), tris.ToArray());
            IcoCache[subdiv] = result;
            return result;
        }

        /// <summary>雜訊扭曲的球體團塊（樹冠、灌木、岩石）。</summary>
        static void Blob(MeshBuilder b, int sub, Vector3 center, Vector3 scale, Quaternion rot, int subdiv,
                         float noiseAmp, float noiseFreq, int seed, Func<Vector3, Vector3, Color> colorAt)
        {
            var (uv, ut) = Icosphere(subdiv);
            int start = b.VertexCount;
            Vector3 offset = new Vector3(seed * 1.7f, seed * 3.1f, seed * 0.7f);
            for (int i = 0; i < uv.Length; i++)
            {
                Vector3 u = uv[i];
                float n = JNoise.Value3(u * noiseFreq + offset, seed) - 0.5f;
                n += (JNoise.Value3(u * noiseFreq * 2.3f + offset, seed + 7) - 0.5f) * 0.5f;
                Vector3 local = Vector3.Scale(u * (1f + n * 2f * noiseAmp), scale);
                Vector3 normal = rot * new Vector3(u.x / scale.x, u.y / scale.y, u.z / scale.z).normalized;
                b.Vert(center + rot * local, normal.normalized, colorAt(u, local));
            }
            for (int i = 0; i < ut.Length; i += 3)
                b.Tri(sub, start + ut[i], start + ut[i + 1], start + ut[i + 2]);
        }

        static Vector3 Perp(Vector3 dir)
        {
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            if (side.sqrMagnitude < 0.0001f) side = Vector3.right;
            return side.normalized;
        }

        /// <summary>羽狀葉（蕨類、棕櫚葉）：主脈 + 兩側小葉三角形。</summary>
        static void Frond(MeshBuilder b, Rng rng, Vector3 origin, Vector3 dir, float length, float width,
                          float lift, float droop, int segments, Color baseColor, float windBase, float windTip)
        {
            dir.y = 0f;
            dir.Normalize();
            Vector3 side = Perp(dir);
            var spine = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                spine[i] = origin + dir * (length * t) + Vector3.up * (lift * t - droop * t * t);
            }

            for (int i = 0; i < segments; i++)
            {
                float t = (float)i / segments;
                float w = width * Mathf.Sin(Mathf.Lerp(0.25f, 1f, 1f - t) * Mathf.PI * 0.5f + 0.2f) * (1f - t * 0.75f);
                Vector3 p0 = spine[i], p1 = spine[i + 1];
                Vector3 seg = (p1 - p0).normalized;
                Vector3 up = Vector3.Cross(seg, side).normalized;
                if (up.y < 0f) up = -up;
                Color c = Vary(rng, Color.Lerp(baseColor, baseColor * 1.25f, t), 0.06f);
                float wind = Mathf.Lerp(windBase, windTip, t);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 tip = Vector3.Lerp(p0, p1, 0.6f) + side * (s * w) - up * (w * 0.35f) + seg * (w * 0.4f);
                    Vector3 n = (up + side * (s * 0.15f)).normalized;
                    Color cc = Col(c, wind);
                    int a = b.Vert(p0, n, cc), bb = b.Vert(p1, n, Col(c, Mathf.Lerp(windBase, windTip, t + 1f / segments))), ct = b.Vert(tip, n, Col(c * 1.08f, wind + 0.05f));
                    b.Tri(MeshBuilder.Foliage, a, bb, ct);
                }
            }
        }

        /// <summary>寬大葉片（芋葉 / 龜背芋風格）：橢圓扇形，中間略凹。</summary>
        static void BroadLeaf(MeshBuilder b, Rng rng, Vector3 stem, Vector3 dir, float length, float width, float tilt, Color color, float wind)
        {
            dir.Normalize();
            Vector3 side = Perp(dir);
            Vector3 fwd = (Quaternion.AngleAxis(tilt, side) * dir).normalized;
            Vector3 up = Vector3.Cross(fwd, side).normalized;
            if (up.y < 0f) up = -up;
            const int seg = 8;
            int center = b.Vert(stem + fwd * (length * 0.45f) - up * (width * 0.12f), up, Col(color, wind));
            int first = b.VertexCount;
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                float x = Mathf.Sin(a) * width * 0.5f;
                float y = (Mathf.Cos(a) * -0.5f + 0.5f) * length;
                float notch = (i == 0 || i == seg) ? 0.15f : 0f;   // 葉基缺口
                Vector3 p = stem + fwd * (y + notch * length) + side * x + up * (Mathf.Abs(x) / width * 0.25f * width);
                float w = wind * Mathf.Lerp(0.6f, 1f, y / length);
                b.Vert(p, (up + side * (x / width) * 0.3f).normalized, Col(Vary(rng, color, 0.05f), w));
            }
            for (int i = 0; i < seg; i++) b.Tri(MeshBuilder.Foliage, center, first + i, first + i + 1);
        }

        /// <summary>扁平垂掛帶（藤蔓、草葉）。</summary>
        static void Strip(MeshBuilder b, IList<Vector3> pts, float widthBase, float widthTip, Vector3 side, Color color, float windBase, float windTip)
        {
            int start = b.VertexCount;
            for (int i = 0; i < pts.Count; i++)
            {
                float t = (float)i / (pts.Count - 1);
                float w = Mathf.Lerp(widthBase, widthTip, t) * 0.5f;
                Vector3 along = (i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                Vector3 n = Vector3.Cross(side, along).normalized;
                if (n.y < -0.2f) n = -n;
                Color c = Col(color * Mathf.Lerp(0.85f, 1.15f, t), Mathf.Lerp(windBase, windTip, t));
                b.Vert(pts[i] - side * w, n, c);
                b.Vert(pts[i] + side * w, n, c);
            }
            for (int i = 0; i < pts.Count - 1; i++)
            {
                int a = start + i * 2;
                b.Quad(MeshBuilder.Foliage, a, a + 1, a + 3, a + 2);
            }
        }

        static Color BarkColor(Rng rng, float t, int side, int seed)
        {
            float n = JNoise.Value2(side * 0.9f + seed, t * 6f, seed);
            Color c = Color.Lerp(BarkDark, BarkLight, n * 0.8f + 0.1f);
            return c;
        }

        static void Canopy(MeshBuilder b, Rng rng, Vector3 center, float radius, int seed)
        {
            Color baseCol = LeafColor(rng);
            Color under = baseCol * 0.55f;
            var rot = Quaternion.Euler(rng.Range(-10f, 10f), rng.Range(0f, 360f), rng.Range(-10f, 10f));
            var scale = new Vector3(radius, radius * rng.Range(0.45f, 0.62f), radius * rng.Range(0.85f, 1.1f));
            Blob(b, MeshBuilder.Foliage, center, scale, rot, 2, 0.22f, 2.2f, seed, (u, local) =>
            {
                float t = u.y * 0.5f + 0.5f;
                Color c = Color.Lerp(under, baseCol, t);
                float n = JNoise.Value3(u * 5f, seed + 3);
                c = Color.Lerp(c, c * 1.3f, n * 0.5f);
                return Col(c, Mathf.Lerp(0.5f, 1f, t));
            });
        }

        // ───────── 模型 ─────────

        public static MeshBuilder GiantTree(int seed, out float trunkRadius, out float height)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            height = rng.Range(18f, 26f);
            trunkRadius = rng.Range(1.0f, 1.5f);
            float topRadius = trunkRadius * 0.35f;

            // 樹幹
            const int rings = 12;
            var path = new List<Vector3>();
            var radii = new List<float>();
            var wind = new List<float>();
            Vector2 lean = rng.InsideUnitCircle() * 1.6f;
            for (int i = 0; i < rings; i++)
            {
                float t = (float)i / (rings - 1);
                float wob = (JNoise.Value2(t * 3f, seed) - 0.5f) * 0.8f;
                path.Add(new Vector3(lean.x * t * t + wob, height * t, lean.y * t * t - wob * 0.5f));
                float flare = Mathf.Lerp(1.35f, 1f, Mathf.Clamp01(t * 6f));
                radii.Add(Mathf.Lerp(trunkRadius, topRadius, Mathf.Pow(t, 0.8f)) * flare);
                wind.Add(t * t * 0.06f);
            }
            Tube(b, MeshBuilder.Solid, path, radii, 12, (i, j) => Col(BarkColor(rng, (float)i / rings, j, seed), 0f), wind, true);
            Vector3 top = path[rings - 1];

            // 板根
            int roots = rng.Range(5, 8);
            for (int r = 0; r < roots; r++)
            {
                float a = (r + rng.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / roots;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float h = rng.Range(2.2f, 3.8f), reach = trunkRadius + rng.Range(1.4f, 2.6f);
                var rp = new List<Vector3>(); var rr = new List<float>(); var rw = new List<float>();
                for (int i = 0; i < 6; i++)
                {
                    float t = i / 5f;
                    rp.Add(dir * Mathf.Lerp(trunkRadius * 0.6f, reach, t) + Vector3.up * Mathf.Lerp(h, -0.35f, Mathf.Sqrt(t)));
                    rr.Add(Mathf.Lerp(trunkRadius * 0.45f, 0.12f, t));
                    rw.Add(0f);
                }
                Tube(b, MeshBuilder.Solid, rp, rr, 7, (i, j) => Col(BarkColor(rng, 0f, j + r * 7, seed) * 0.9f, 0f), rw, false);
            }

            // 枝幹 + 樹冠
            var canopyPoints = new List<Vector3> { top + Vector3.up * 1.5f };
            int branches = rng.Range(3, 6);
            for (int k = 0; k < branches; k++)
            {
                float t0 = rng.Range(0.62f, 0.9f);
                int idx = Mathf.Clamp(Mathf.RoundToInt(t0 * (rings - 1)), 1, rings - 1);
                Vector3 basePos = path[idx];
                float a = (k + rng.Range(-0.25f, 0.25f)) * Mathf.PI * 2f / branches;
                Vector3 dir = new Vector3(Mathf.Cos(a), rng.Range(0.45f, 0.9f), Mathf.Sin(a)).normalized;
                float len = rng.Range(4f, 7.5f);
                var bp = new List<Vector3>(); var br = new List<float>(); var bw = new List<float>();
                for (int i = 0; i < 5; i++)
                {
                    float t = i / 4f;
                    bp.Add(basePos + dir * (len * t) + Vector3.up * (t * t * 1.2f));
                    br.Add(Mathf.Lerp(radii[idx] * 0.55f, 0.12f, t));
                    bw.Add(Mathf.Lerp(0.05f, 0.25f, t));
                }
                Tube(b, MeshBuilder.Solid, bp, br, 6, (i, j) => Col(BarkColor(rng, 0.5f, j, seed), 0f), bw, true);
                canopyPoints.Add(bp[4] + Vector3.up * 0.8f);
            }
            foreach (var cp in canopyPoints)
            {
                int blobs = rng.Range(2, 4);
                for (int i = 0; i < blobs; i++)
                {
                    Vector2 off = rng.InsideUnitCircle() * 2.2f;
                    Canopy(b, rng, cp + new Vector3(off.x, rng.Range(-0.6f, 1.2f), off.y), rng.Range(2.6f, 4.4f), seed * 17 + i + (int)(cp.x * 10));
                }
            }

            // 藤蔓
            int vines = rng.Range(4, 9);
            for (int v = 0; v < vines; v++)
            {
                Vector3 anchor = canopyPoints[rng.Range(0, canopyPoints.Count)] + new Vector3(rng.Range(-2.5f, 2.5f), -1.2f, rng.Range(-2.5f, 2.5f));
                float len = rng.Range(5f, Mathf.Min(13f, anchor.y - 1.5f));
                if (len < 2f) continue;
                var pts = new List<Vector3>();
                float curl = rng.Range(0f, 6.28f);
                for (int i = 0; i <= 10; i++)
                {
                    float t = i / 10f;
                    pts.Add(anchor + new Vector3(Mathf.Sin(curl + t * 4f) * 0.25f * t, -len * t, Mathf.Cos(curl + t * 3f) * 0.25f * t));
                }
                Vector3 side = new Vector3(Mathf.Cos(curl), 0f, Mathf.Sin(curl));
                Strip(b, pts, 0.12f, 0.07f, side, Vary(rng, new Color(0.22f, 0.35f, 0.10f), 0.15f), 0.3f, 1f);
            }
            return b;
        }

        public static MeshBuilder MediumTree(int seed, out float trunkRadius, out float height)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            height = rng.Range(7f, 12f);
            trunkRadius = rng.Range(0.3f, 0.45f);
            const int rings = 8;
            var path = new List<Vector3>(); var radii = new List<float>(); var wind = new List<float>();
            Vector2 lean = rng.InsideUnitCircle() * 1.2f;
            for (int i = 0; i < rings; i++)
            {
                float t = (float)i / (rings - 1);
                path.Add(new Vector3(lean.x * t * t, height * t, lean.y * t * t));
                radii.Add(Mathf.Lerp(trunkRadius * 1.25f, trunkRadius * 0.4f, t));
                wind.Add(t * t * 0.12f);
            }
            Tube(b, MeshBuilder.Solid, path, radii, 8, (i, j) => Col(BarkColor(rng, (float)i / rings, j, seed) * 1.1f, 0f), wind, true);
            Vector3 top = path[rings - 1];
            int blobs = rng.Range(3, 6);
            for (int i = 0; i < blobs; i++)
            {
                Vector2 off = rng.InsideUnitCircle() * 1.8f;
                Canopy(b, rng, top + new Vector3(off.x, rng.Range(-1.5f, 0.8f), off.y), rng.Range(1.6f, 2.7f), seed * 13 + i);
            }
            return b;
        }

        public static MeshBuilder Palm(int seed, out float height)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            height = rng.Range(6f, 10f);
            const int rings = 14;
            var path = new List<Vector3>(); var radii = new List<float>(); var wind = new List<float>();
            float bendAngle = rng.Range(0f, Mathf.PI * 2f);
            Vector3 bendDir = new Vector3(Mathf.Cos(bendAngle), 0f, Mathf.Sin(bendAngle));
            float bend = rng.Range(0.8f, 2.6f);
            for (int i = 0; i < rings; i++)
            {
                float t = (float)i / (rings - 1);
                path.Add(bendDir * (bend * t * t) + Vector3.up * (height * t));
                radii.Add(Mathf.Lerp(0.3f, 0.17f, t) * (i % 2 == 0 ? 1f : 0.93f));
                wind.Add(t * t * 0.25f);
            }
            Tube(b, MeshBuilder.Solid, path, radii, 8, (i, j) => Col(Vary(rng, i % 2 == 0 ? PalmBark : PalmBark * 0.8f, 0.05f), 0f), wind, true);
            Vector3 top = path[rings - 1];
            int fronds = rng.Range(9, 13);
            for (int f = 0; f < fronds; f++)
            {
                float a = (f + rng.Range(-0.2f, 0.2f)) * Mathf.PI * 2f / fronds;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Frond(b, rng, top, dir, rng.Range(3f, 4.5f), rng.Range(0.55f, 0.8f), rng.Range(0.6f, 1.6f), rng.Range(2.2f, 3.4f), 10,
                      LeafColor(rng), 0.25f, 1f);
            }
            // 椰子
            for (int i = 0; i < rng.Range(2, 5); i++)
            {
                Vector3 p = top + new Vector3(rng.Range(-0.3f, 0.3f), -0.35f, rng.Range(-0.3f, 0.3f));
                Blob(b, MeshBuilder.Solid, p, Vector3.one * 0.18f, Quaternion.identity, 1, 0.05f, 2f, seed + i,
                     (u, l) => Col(0.35f, 0.30f, 0.12f, 0.25f));
            }
            return b;
        }

        public static MeshBuilder Bush(int seed)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            int blobs = rng.Range(3, 7);
            for (int i = 0; i < blobs; i++)
            {
                Vector2 off = rng.InsideUnitCircle() * 0.9f;
                float r = rng.Range(0.55f, 1.15f);
                Color baseCol = LeafColor(rng);
                int s = seed * 7 + i;
                Blob(b, MeshBuilder.Foliage, new Vector3(off.x, r * 0.55f, off.y), new Vector3(r, r * 0.75f, r), Quaternion.Euler(0f, rng.Range(0f, 360f), 0f), 1,
                     0.28f, 2.6f, s, (u, l) => Col(Color.Lerp(baseCol * 0.5f, baseCol, u.y * 0.5f + 0.5f), Mathf.Lerp(0.15f, 0.5f, u.y * 0.5f + 0.5f)));
            }
            int leaves = rng.Range(3, 7);
            for (int i = 0; i < leaves; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                BroadLeaf(b, rng, dir * 0.6f + Vector3.up * rng.Range(0.3f, 0.8f), dir, rng.Range(0.6f, 1f), rng.Range(0.35f, 0.55f), rng.Range(-10f, 30f), LeafColor(rng), 0.6f);
            }
            return b;
        }

        public static MeshBuilder Fern(int seed)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            int fronds = rng.Range(7, 12);
            Color c = LeafColor(rng);
            for (int f = 0; f < fronds; f++)
            {
                float a = (f + rng.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / fronds;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float len = rng.Range(0.8f, 1.5f);
                Frond(b, rng, Vector3.up * 0.05f, dir, len, len * 0.16f, len * rng.Range(0.7f, 1.1f), len * rng.Range(0.6f, 1.0f), 7,
                      Vary(rng, c, 0.08f), 0.05f, 0.7f);
            }
            return b;
        }

        public static MeshBuilder GrassTuft(int seed)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            int blades = rng.Range(7, 13);
            Color c = Vary(rng, Color.Lerp(LeafMid, LeafBright, rng.Value), 0.1f);
            for (int i = 0; i < blades; i++)
            {
                Vector2 o = rng.InsideUnitCircle() * 0.18f;
                float h = rng.Range(0.35f, 0.85f);
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 bendDir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float bend = rng.Range(0.1f, 0.35f);
                var pts = new List<Vector3>();
                for (int k = 0; k <= 3; k++)
                {
                    float t = k / 3f;
                    pts.Add(new Vector3(o.x, 0f, o.y) + Vector3.up * (h * t) + bendDir * (bend * t * t));
                }
                Strip(b, pts, 0.07f, 0.005f, Perp(bendDir), Vary(rng, c, 0.12f) * 0.8f, 0f, 0.6f);
            }
            return b;
        }

        public static MeshBuilder BroadLeafPlant(int seed)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            int leaves = rng.Range(4, 8);
            Color c = Vary(rng, Color.Lerp(LeafDeep, LeafMid, rng.Value), 0.1f);
            for (int i = 0; i < leaves; i++)
            {
                float a = (i + rng.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / leaves;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float stemH = rng.Range(0.5f, 1.3f);
                Vector3 stemEnd = dir * rng.Range(0.3f, 0.6f) + Vector3.up * stemH;
                Strip(b, new[] { Vector3.zero, stemEnd * 0.5f + Vector3.up * 0.1f, stemEnd }, 0.06f, 0.04f, Perp(dir), c * 0.9f, 0f, 0.3f);
                BroadLeaf(b, rng, stemEnd, dir, rng.Range(0.9f, 1.6f), rng.Range(0.6f, 1.0f), rng.Range(10f, 40f), Vary(rng, c, 0.08f), 0.55f);
            }
            return b;
        }

        public static MeshBuilder Rock(int seed, out float radius)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            radius = 1f;
            var scale = new Vector3(1f, rng.Range(0.5f, 0.8f), rng.Range(0.7f, 1f));
            Color a = Vary(rng, RockA, 0.1f), c = Vary(rng, RockB, 0.1f);
            Blob(b, MeshBuilder.Solid, Vector3.up * (scale.y * 0.3f), scale, Quaternion.Euler(0f, rng.Range(0f, 360f), 0f), 2, 0.3f, 1.6f, seed, (u, l) =>
            {
                float n = JNoise.Value3(u * 4f, seed + 1);
                Color col = Color.Lerp(a, c, n);
                float moss = Mathf.SmoothStep(0.35f, 0.75f, u.y + (n - 0.5f) * 0.4f);
                return Col(Color.Lerp(col, Moss, moss * 0.85f), 0f);
            });
            return b;
        }

        public static MeshBuilder FallenLog(int seed, out float length, out float radius)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            length = rng.Range(6f, 9f);
            radius = rng.Range(0.45f, 0.65f);
            var path = new List<Vector3>(); var radii = new List<float>(); var wind = new List<float>();
            for (int i = 0; i < 8; i++)
            {
                float t = i / 7f;
                path.Add(new Vector3(0f, radius * 0.8f + Mathf.Sin(t * 3f) * 0.08f, (t - 0.5f) * length));
                radii.Add(radius * Mathf.Lerp(1.1f, 0.8f, t));
                wind.Add(0f);
            }
            float r0 = radius;
            Tube(b, MeshBuilder.Solid, path, radii, 10, (i, j) =>
            {
                // 上方長青苔
                float angle = j * Mathf.PI * 2f / 10f;
                Color bark = BarkColor(rng, i / 8f, j, seed) * 0.85f;
                float moss = JNoise.Value2(i * 0.8f, j * 0.7f, seed) > 0.45f ? 0.8f : 0.2f;
                return Col(Color.Lerp(bark, Moss, moss * Mathf.Clamp01(Mathf.Cos(angle) + 0.2f)), 0f);
            }, wind, true);
            // 斷面另一端
            var rev = new List<Vector3>(path); rev.Reverse();
            var revR = new List<float>(radii); revR.Reverse();
            Tube(b, MeshBuilder.Solid, new[] { rev[0], rev[0] + (rev[0] - rev[1]).normalized * 0.01f }, new[] { revR[0], revR[0] }, 10,
                 (i, j) => Col(0.55f, 0.42f, 0.28f, 0f), new[] { 0f, 0f }, true);
            // 幾叢蕨
            for (int i = 0; i < 3; i++)
            {
                var fern = Fern(seed * 3 + i);
                var m = Matrix4x4.TRS(new Vector3(rng.Range(-0.3f, 0.3f), r0 * 1.5f, rng.Range(-length * 0.4f, length * 0.4f)), Quaternion.Euler(0f, rng.Range(0f, 360f), 0f), Vector3.one * 0.5f);
                b.Append(fern, m);
            }
            return b;
        }

        public static MeshBuilder LilyPad(int seed)
        {
            var rng = new Rng(seed);
            var b = new MeshBuilder();
            float r = rng.Range(0.25f, 0.55f);
            Color c = Vary(rng, new Color(0.22f, 0.45f, 0.14f), 0.1f);
            int center = b.Vert(Vector3.up * 0.01f, Vector3.up, Col(c, 0.05f));
            const int seg = 12;
            int first = b.VertexCount;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(0.35f, Mathf.PI * 2f, (float)i / seg);
                b.Vert(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), Vector3.up, Col(c * 1.1f, 0.08f));
            }
            for (int i = 0; i < seg; i++) b.Tri(MeshBuilder.Foliage, center, first + i, first + i + 1);
            if (rng.Chance(0.35f))
            {
                // 小花
                Blob(b, MeshBuilder.Foliage, new Vector3(r * 0.2f, 0.08f, 0f), new Vector3(0.09f, 0.06f, 0.09f), Quaternion.identity, 1, 0.1f, 2f, seed,
                     (u, l) => Col(0.95f, 0.75f, 0.85f, 0.1f));
            }
            return b;
        }
    }
}
