using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 程式產生的大劍網格（取代原本三個 Cube 拼的替身）。
    /// 劍身：六角斷面、劍尖收尖；護手：八角柱；握柄：纏繩凹凸 + 柄頭。全部平面著色（金屬面感）。
    /// 座標為 WeaponPivot 的區域空間：劍沿 +Z 延伸，X = 劍寬，Y = 劍厚（與舊替身完全對齊，判定點不用動）。
    /// 網格與材質存在 Assets/Art/Weapons/Greatsword/；材質已存在就不覆蓋（保留你在 Inspector 的調整）。
    /// </summary>
    internal static class GreatswordMeshFactory
    {
        const string Folder = "Assets/Art/Weapons/Greatsword";

        public static void ApplyTo(Transform pivot)
        {
            EditorAssetUtil.EnsureFolder(Folder);

            var steel = LoadOrCreateMaterial("GS_Steel", new Color(0.70f, 0.72f, 0.76f), 0.85f, 0.72f);
            var guard = LoadOrCreateMaterial("GS_Guard", new Color(0.40f, 0.31f, 0.19f), 0.75f, 0.55f);
            var grip = LoadOrCreateMaterial("GS_Grip", new Color(0.20f, 0.13f, 0.08f), 0f, 0.30f);

            Assign(pivot, "Blade", SaveMesh(BuildBlade(), "GS_Blade_Mesh"), steel);
            Assign(pivot, "Guard", SaveMesh(BuildGuard(), "GS_Guard_Mesh"), guard);
            Assign(pivot, "Grip", SaveMesh(BuildGrip(), "GS_Grip_Mesh"), grip);
            AssetDatabase.SaveAssets();
        }

        // ───────── 場景物件 ─────────

        static void Assign(Transform pivot, string name, Mesh mesh, Material mat)
        {
            var t = pivot.Find(name);
            GameObject go;
            if (t == null)
            {
                go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, "Greatsword Mesh");
                go.transform.SetParent(pivot, false);
            }
            else go = t.gameObject;

            Undo.RecordObject(go.transform, "Greatsword Mesh");
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var col = go.GetComponent<Collider>();
            if (col != null) Undo.DestroyObjectImmediate(col);

            var mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = Undo.AddComponent<MeshFilter>(go);
            Undo.RecordObject(mf, "Greatsword Mesh");
            mf.sharedMesh = mesh;

            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = Undo.AddComponent<MeshRenderer>(go);
            Undo.RecordObject(mr, "Greatsword Mesh");
            mr.sharedMaterial = mat;
            mr.enabled = true;
            EditorUtility.SetDirty(go);
        }

        // ───────── 資產 ─────────

        static Material LoadOrCreateMaterial(string name, Color color, float metallic, float smoothness)
        {
            string path = $"{Folder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader) { name = name };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{Folder}/{name}.asset";
            mesh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        // ───────── 形狀 ─────────

        /// <summary>六角斷面：兩側刃口 + 上下平面。</summary>
        static Vector3[] BladeRing(float z, float width, float thickness)
        {
            float hw = width * 0.5f, fw = width * 0.30f, ht = thickness * 0.5f;
            return new[]
            {
                new Vector3(hw, 0f, z), new Vector3(fw, ht, z), new Vector3(-fw, ht, z),
                new Vector3(-hw, 0f, z), new Vector3(-fw, -ht, z), new Vector3(fw, -ht, z),
            };
        }

        static Mesh BuildBlade()
        {
            var rings = new List<Vector3[]>
            {
                BladeRing(0.20f, 0.175f, 0.042f),
                BladeRing(0.26f, 0.185f, 0.044f), // 劍根稍寬
                BladeRing(1.00f, 0.170f, 0.040f),
                BladeRing(1.50f, 0.158f, 0.036f),
                BladeRing(1.60f, 0.130f, 0.030f),
            };
            var tip = new Vector3(0.02f, 0f, 1.74f); // 劍尖略偏向一側，像斜切的大劍
            var b = new FlatMeshBuilder();
            b.Loft(rings, capStart: true, capEnd: false);
            b.Apex(rings[rings.Count - 1], tip);
            return b.ToMesh();
        }

        static Vector3[] OctRingX(float x, float cy, float cz, float halfY, float halfZ)
        {
            var r = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 8f;
                r[i] = new Vector3(x, cy + Mathf.Sin(a) * halfY, cz + Mathf.Cos(a) * halfZ);
            }
            return r;
        }

        static Mesh BuildGuard()
        {
            const float cz = 0.175f;
            var rings = new List<Vector3[]>
            {
                OctRingX(-0.25f, 0.012f, cz + 0.010f, 0.030f, 0.028f), // 兩端微微上翹、收細
                OctRingX(-0.19f, 0f, cz, 0.048f, 0.040f),
                OctRingX(-0.06f, 0f, cz, 0.056f, 0.044f),
                OctRingX(0.06f, 0f, cz, 0.056f, 0.044f),
                OctRingX(0.19f, 0f, cz, 0.048f, 0.040f),
                OctRingX(0.25f, 0.012f, cz + 0.010f, 0.030f, 0.028f),
            };
            var b = new FlatMeshBuilder();
            b.Loft(rings, capStart: true, capEnd: true);
            return b.ToMesh();
        }

        static Vector3[] OctRingZ(float z, float radius)
        {
            var r = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / 8f;
                r[i] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, z);
            }
            return r;
        }

        static Mesh BuildGrip()
        {
            var rings = new List<Vector3[]>();
            // 柄頭（尾端）
            rings.Add(OctRingZ(-0.300f, 0.022f));
            rings.Add(OctRingZ(-0.285f, 0.048f));
            rings.Add(OctRingZ(-0.250f, 0.052f));
            rings.Add(OctRingZ(-0.225f, 0.034f));
            // 纏繩握柄：粗細交錯
            const int wraps = 9;
            for (int i = 0; i <= wraps; i++)
            {
                float z = Mathf.Lerp(-0.210f, 0.150f, i / (float)wraps);
                rings.Add(OctRingZ(z, i % 2 == 0 ? 0.029f : 0.033f));
            }
            var b = new FlatMeshBuilder();
            b.Loft(rings, capStart: true, capEnd: true);
            return b.ToMesh();
        }

        /// <summary>平面著色網格：每個三角形獨立頂點；以「段中心」判斷外側，自動修正繞序。</summary>
        sealed class FlatMeshBuilder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector3> _n = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<int> _t = new List<int>();

            static Vector3 Center(Vector3[] ring)
            {
                var c = Vector3.zero;
                foreach (var p in ring) c += p;
                return c / ring.Length;
            }

            public void Loft(List<Vector3[]> rings, bool capStart, bool capEnd)
            {
                for (int r = 0; r < rings.Count - 1; r++)
                {
                    var a = rings[r];
                    var b = rings[r + 1];
                    var inside = (Center(a) + Center(b)) * 0.5f;
                    for (int i = 0; i < a.Length; i++)
                    {
                        int j = (i + 1) % a.Length;
                        Tri(a[i], a[j], b[j], inside);
                        Tri(a[i], b[j], b[i], inside);
                    }
                }
                if (capStart) Cap(rings[0], Center(rings[1]));
                if (capEnd) Cap(rings[rings.Count - 1], Center(rings[rings.Count - 2]));
            }

            public void Apex(Vector3[] ring, Vector3 tip)
            {
                var inside = (Center(ring) * 2f + tip) / 3f;
                for (int i = 0; i < ring.Length; i++)
                    Tri(ring[i], ring[(i + 1) % ring.Length], tip, inside);
            }

            void Cap(Vector3[] ring, Vector3 inside)
            {
                var c = Center(ring);
                inside = Vector3.Lerp(c, inside, 0.5f);
                for (int i = 0; i < ring.Length; i++)
                    Tri(c, ring[i], ring[(i + 1) % ring.Length], inside);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return; // 退化三角形
                if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) { (b, c) = (c, b); n = -n; }
                n.Normalize();
                int i0 = _v.Count;
                foreach (var p in new[] { a, b, c })
                {
                    _v.Add(p);
                    _n.Add(n);
                    _uv.Add(new Vector2(p.x + p.y, p.z));
                }
                _t.Add(i0); _t.Add(i0 + 1); _t.Add(i0 + 2);
            }

            public Mesh ToMesh()
            {
                var m = new Mesh();
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetUVs(0, _uv);
                m.SetTriangles(_t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                return m;
            }
        }
    }
}
