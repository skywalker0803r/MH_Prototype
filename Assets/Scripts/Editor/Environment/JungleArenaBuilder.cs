using System.Collections.Generic;
using System.Linq;
using MH.CameraSystem;
using MH.Monster;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace MH.EditorTools.Environment
{
    /// <summary>
    /// 叢林狩獵場：程式化地形 + 植被 + 光照 + 後製，全部由程式產生（不需下載任何素材）。
    ///
    /// 選單：
    ///   MH ▸ Environment ▸ Create Jungle Scene        複製目前場景為 Assets/Scenes/Jungle_Arena.unity 並建立叢林
    ///   MH ▸ Environment ▸ Build Jungle In Current Scene   在目前開啟的場景建立 / 重建叢林
    ///   MH ▸ Environment ▸ Rebuild Jungle + Regenerate Assets  連貼圖一起重新產生
    ///
    /// 會保留場景中的獵人、怪物、木樁與鏡頭，只把 Day1 的地板 / 柱子 / 牆停用，並把角色貼齊新地形。
    /// 可重複執行：每次都會先刪掉上一次的 [Jungle Arena]。
    /// </summary>
    public static class JungleArenaBuilder
    {
        const string RootName = "[Jungle Arena]";
        const string ArtRoot = "Assets/Art/Environment/Jungle";
        const string TexFolder = ArtRoot + "/Textures";
        const string MeshFolder = ArtRoot + "/Meshes";
        const string MatFolder = ArtRoot + "/Materials";
        const string TerrainFolder = ArtRoot + "/Terrain";
        const string GenFolder = ArtRoot + "/Generated";
        const string ShaderPath = ArtRoot + "/Shaders/JungleFoliage.shader";
        const string ScenePath = "Assets/Scenes/Jungle_Arena.unity";

        // ── 版面配置（世界座標）──
        // 獵人在 (0,0)、木樁 (0,10)、怪物約在 (±10, 22)，所以狩獵場中心放在 (0,10)。
        static readonly Vector2 Center = new Vector2(0f, 10f);
        const float ArenaRadius = 40f;          // 平均半徑，實際邊緣 32–48m 不規則
        const float TerrainSize = 240f;
        const float TerrainHeight = 48f;
        const float TerrainBaseY = -6f;
        static readonly Vector2 PondCenter = new Vector2(-24f, 26f);
        const float PondRadius = 7.5f;
        const float WaterLevel = -0.55f;
        const int Seed = 20261202;
        const float ChunkSize = 30f;

        static readonly Vector3 SunEuler = new Vector3(52f, -38f, 0f);

        sealed class Mats
        {
            public Material foliage, bark, rock, water, shaft, dust, firefly, terrain, sky;
            public Material[] Tree => new[] { bark, foliage };
            public Material[] Stone => new[] { rock, foliage };
        }

        sealed class Variant
        {
            public MeshBuilder data;
            public Mesh mesh;
            public float radius;
            public float height;
            public float length;
        }

        // ───────── 選單 ─────────

        [MenuItem("MH/Environment/Create Jungle Scene（叢林地圖：複製目前場景）", priority = 300)]
        public static void CreateJungleScene()
        {
            var active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path))
            {
                EditorUtility.DisplayDialog("叢林地圖", "請先把目前的測試場景存檔（例如 SampleScene），再執行一次。", "好");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (active.path != ScenePath)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                    !EditorUtility.DisplayDialog("叢林地圖", $"{ScenePath} 已存在，要用「{active.name}」的內容覆蓋並重建嗎？", "覆蓋", "取消"))
                    return;
                AssetDatabase.DeleteAsset(ScenePath);
                if (!AssetDatabase.CopyAsset(active.path, ScenePath))
                {
                    Debug.LogError($"[Jungle] 無法複製 {active.path} → {ScenePath}");
                    return;
                }
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            if (!Build(false)) return;
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AddToBuildSettings(ScenePath);
            Debug.Log($"<color=#8fd18f>[Jungle]</color> 叢林地圖完成並存成 {ScenePath}（已加入 Build 場景清單第一個）。按 Play 試玩！");
        }

        [MenuItem("MH/Environment/Build Jungle In Current Scene（在目前場景建立叢林）", priority = 301)]
        public static void BuildInCurrentScene()
        {
            if (Build(false)) Debug.Log("<color=#8fd18f>[Jungle]</color> 叢林已建立在目前場景（記得存檔）。");
        }

        [MenuItem("MH/Environment/Rebuild Jungle + Regenerate Assets（重新產生模型與貼圖）", priority = 302)]
        public static void RebuildWithAssets()
        {
            if (Build(true)) Debug.Log("<color=#8fd18f>[Jungle]</color> 叢林與所有貼圖已重新產生（記得存檔）。");
        }

        // ───────── 主流程 ─────────

        static bool Build(bool regenerateAssets)
        {
            try
            {
                Progress("準備資料夾與材質", 0.02f);
                JungleMeshFactory.Init();
                foreach (var f in new[] { TexFolder, MeshFolder, MatFolder, TerrainFolder })
                    EditorAssetUtil.EnsureFolder(f);
                if (AssetDatabase.IsValidFolder(GenFolder)) AssetDatabase.DeleteAsset(GenFolder);
                EditorAssetUtil.EnsureFolder(GenFolder);

                var mats = CreateMaterials(regenerateAssets);
                if (mats == null) return false;

                var old = GameObject.Find(RootName);
                if (old != null) Object.DestroyImmediate(old);
                var root = new GameObject(RootName);

                Progress("產生地形", 0.1f);
                var terrain = BuildTerrain(root.transform, mats, regenerateAssets);

                Progress("產生樹木與植物模型", 0.35f);
                var variants = BuildVariants();

                Progress("種樹", 0.5f);
                Scatter(root.transform, terrain, mats, variants);

                Progress("水池、光束、粒子", 0.85f);
                BuildPond(root.transform, terrain, mats, variants);
                BuildLightShafts(root.transform, terrain, mats);
                BuildParticles(root.transform, terrain, mats);
                BuildBoundary(root.transform, terrain);

                Progress("光照與後製", 0.92f);
                SetupLighting(mats);
                SetupVolume(root.transform);
                SetupCamera();

                Progress("貼齊角色", 0.97f);
                DisableOldTestGeometry();
                SnapActors(terrain);

                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(root.scene);
                Selection.activeGameObject = root;
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void Progress(string info, float t) => EditorUtility.DisplayProgressBar("MH 叢林地圖", info, t);

        // ───────── 地形高度 ─────────

        static float EdgeRadius(float angle)
        {
            float n = JNoise.Fbm2(Mathf.Cos(angle) * 1.6f + 50f, Mathf.Sin(angle) * 1.6f + 50f, 3, Seed);
            return ArenaRadius + (n - 0.5f) * 18f;
        }

        static float EdgeAt(Vector2 p)
        {
            Vector2 d = p - Center;
            return EdgeRadius(Mathf.Atan2(d.y, d.x));
        }

        static float PondFactor(Vector2 p)
        {
            float d = Vector2.Distance(p, PondCenter) / (PondRadius * 1.3f);
            float k = Mathf.Clamp01(1f - d * d);
            return k * k;
        }

        /// <summary>世界座標高度。狩獵場內 ≤ 0（獵人 / 怪物在 y=0 生成時不會卡進地面）。</summary>
        static float HeightAt(float x, float z)
        {
            var p = new Vector2(x, z);
            Vector2 d = p - Center;
            float r = d.magnitude;
            float edge = EdgeRadius(Mathf.Atan2(d.y, d.x));

            float floor = -0.45f * JNoise.Fbm2(x * 0.07f, z * 0.07f, 3, Seed + 1);
            floor -= 1.6f * PondFactor(p);

            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge - 3f, edge + 10f, r));
            float wall = (11f + 10f * JNoise.Fbm2(x * 0.04f, z * 0.04f, 3, Seed + 2)) * Mathf.Pow(t, 1.5f);
            wall += t * 3f * JNoise.Fbm2(x * 0.18f, z * 0.18f, 3, Seed + 3);
            float hills = Mathf.Clamp01(Mathf.InverseLerp(edge + 10f, edge + 60f, r)) * 14f * JNoise.Fbm2(x * 0.025f, z * 0.025f, 4, Seed + 4);

            return floor * (1f - t) + wall + hills;
        }

        static float Ground(Terrain t, Vector2 p) => t.SampleHeight(new Vector3(p.x, 0f, p.y)) + t.transform.position.y;

        static float Steepness(Terrain t, Vector2 p)
        {
            var td = t.terrainData;
            Vector3 o = t.transform.position;
            return td.GetSteepness((p.x - o.x) / td.size.x, (p.y - o.z) / td.size.z);
        }

        // ───────── 材質 ─────────

        static Mats CreateMaterials(bool regenerate)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null) shader = Shader.Find("MH/JungleFoliage");
            if (shader == null || ShaderUtil.ShaderHasError(shader))
            {
                Debug.LogError($"[Jungle] 找不到或無法編譯 {ShaderPath}。請確認檔案存在並查看 Console 的 Shader 錯誤。");
                return null;
            }

            var m = new Mats();
            m.foliage = Mat("Jungle_Foliage", shader);
            m.foliage.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            m.foliage.SetFloat("_Translucency", 0.45f);
            m.foliage.SetFloat("_Smoothness", 0.2f);
            m.bark = Mat("Jungle_Bark", shader);
            m.bark.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
            m.bark.SetFloat("_Translucency", 0f);
            m.bark.SetFloat("_Smoothness", 0.08f);
            m.rock = Mat("Jungle_Rock", shader);
            m.rock.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
            m.rock.SetFloat("_Translucency", 0f);
            m.rock.SetFloat("_Smoothness", 0.12f);
            foreach (var mat in new[] { m.foliage, m.bark, m.rock })
            {
                // 同一棵樹的樹幹與樹冠用不同材質，風力必須一致，否則枝葉會脫離
                mat.SetFloat("_WindStrength", 0.35f);
                mat.SetFloat("_WindSpeed", 1.1f);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            m.water = Mat("Jungle_Water", lit);
            MakeTransparent(m.water, false);
            m.water.SetColor("_BaseColor", new Color(0.10f, 0.20f, 0.15f, 0.78f));
            m.water.SetFloat("_Smoothness", 0.95f);
            m.water.SetFloat("_Metallic", 0f);

            var particle = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            m.shaft = Mat("Jungle_LightShaft", particle);
            MakeTransparent(m.shaft, true);
            m.shaft.SetTexture("_BaseMap", JungleTextureFactory.LightShaft(TexFolder, regenerate));
            m.shaft.SetColor("_BaseColor", new Color(1f, 0.88f, 0.62f, 0.10f));

            m.dust = Mat("Jungle_Dust", particle);
            MakeTransparent(m.dust, true);
            m.dust.SetTexture("_BaseMap", JungleTextureFactory.SoftDot(TexFolder, regenerate));
            m.dust.SetColor("_BaseColor", Color.white);

            m.firefly = Mat("Jungle_Firefly", particle);
            MakeTransparent(m.firefly, true);
            m.firefly.SetTexture("_BaseMap", JungleTextureFactory.SoftDot(TexFolder, false));
            m.firefly.SetColor("_BaseColor", new Color(1.6f, 2.0f, 0.6f, 1f));

            var terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (terrainShader != null) m.terrain = Mat("Jungle_Terrain", terrainShader);

            var skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                m.sky = Mat("Jungle_Sky", skyShader);
                m.sky.SetFloat("_SunSize", 0.035f);
                m.sky.SetFloat("_AtmosphereThickness", 1.25f);
                m.sky.SetColor("_SkyTint", new Color(0.50f, 0.62f, 0.55f));
                m.sky.SetColor("_GroundColor", new Color(0.22f, 0.26f, 0.20f));
                m.sky.SetFloat("_Exposure", 1.15f);
            }

            foreach (var mat in new[] { m.water, m.shaft, m.dust, m.firefly, m.terrain, m.sky })
                if (mat != null) EditorUtility.SetDirty(mat);
            return m;
        }

        static Material Mat(string name, Shader shader)
        {
            string path = $"{MatFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader) mat.shader = shader;
            return mat;
        }

        static void MakeTransparent(Material m, bool additive)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", additive ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        // ───────── 地形 ─────────

        static Terrain BuildTerrain(Transform root, Mats mats, bool regenerate)
        {
            var floorTex = JungleTextureFactory.JungleFloor(TexFolder, regenerate);
            var mudTex = JungleTextureFactory.Mud(TexFolder, regenerate);
            var mossTex = JungleTextureFactory.Moss(TexFolder, regenerate);
            var rockTex = JungleTextureFactory.Rock(TexFolder, regenerate);
            var layers = new[]
            {
                Layer("Jungle_Floor", floorTex, 6f, 0.2f),
                Layer("Jungle_Mud", mudTex, 7f, 0.4f),
                Layer("Jungle_Moss", mossTex, 5f, 0.15f),
                Layer("Jungle_Rock", rockTex, 9f, 0.2f),
            };

            const int res = 513;
            const int alphaRes = 512;
            var td = new TerrainData
            {
                heightmapResolution = res,
                alphamapResolution = alphaRes,
                baseMapResolution = 1024,
            };
            td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);

            float half = TerrainSize * 0.5f;
            var heights = new float[res, res];
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float wx = -half + x / (float)(res - 1) * TerrainSize;
                float wz = -half + z / (float)(res - 1) * TerrainSize;
                heights[z, x] = Mathf.Clamp01((HeightAt(wx, wz) - TerrainBaseY) / TerrainHeight);
            }
            td.SetHeights(0, 0, heights);
            td.terrainLayers = layers;

            var maps = new float[alphaRes, alphaRes, 4];
            for (int z = 0; z < alphaRes; z++)
            for (int x = 0; x < alphaRes; x++)
            {
                float nx = (x + 0.5f) / alphaRes, nz = (z + 0.5f) / alphaRes;
                float wx = -half + nx * TerrainSize, wz = -half + nz * TerrainSize;
                var p = new Vector2(wx, wz);
                float r = (p - Center).magnitude;
                float edge = EdgeAt(p);
                float steep = td.GetSteepness(nx, nz);

                float rock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 44f, steep));
                float inside = 1f - Mathf.Clamp01(Mathf.InverseLerp(edge - 2f, edge + 6f, r));
                float mudNoise = JNoise.Fbm2(wx * 0.05f, wz * 0.05f, 3, Seed + 5);
                float mud = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.56f, 0.68f, mudNoise)) * inside;
                float shore = Vector2.Distance(p, PondCenter) / PondRadius;
                mud = Mathf.Max(mud, 1f - Mathf.Clamp01(Mathf.InverseLerp(1.0f, 1.6f, shore)));
                float mossNoise = JNoise.Fbm2(wx * 0.08f, wz * 0.08f, 3, Seed + 6);
                float moss = Mathf.Max(1f - inside, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.72f, mossNoise)));

                float wRock = rock;
                float wMud = mud * (1f - rock);
                float wMoss = moss * (1f - mud) * (1f - rock);
                float wFloor = (1f - mud) * (1f - moss) * (1f - rock);
                float sum = wRock + wMud + wMoss + wFloor + 1e-5f;
                maps[z, x, 0] = wFloor / sum;
                maps[z, x, 1] = wMud / sum;
                maps[z, x, 2] = wMoss / sum;
                maps[z, x, 3] = wRock / sum;
            }
            td.SetAlphamaps(0, 0, maps);

            string path = $"{TerrainFolder}/Jungle_TerrainData.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(td, path);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(-half, TerrainBaseY, -half);
            var terrain = go.GetComponent<Terrain>();
            if (mats.terrain != null) terrain.materialTemplate = mats.terrain;
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 160f;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            terrain.Flush();
            return terrain;
        }

        static TerrainLayer Layer(string name, JungleTextureFactory.LayerTextures tex, float tile, float smoothness)
        {
            string path = $"{TerrainFolder}/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer { name = name };
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = tex.albedo;
            layer.normalMapTexture = tex.normal;
            layer.normalScale = 1f;
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = smoothness;
            layer.metallic = 0f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        // ───────── 模型變體 ─────────

        sealed class VariantSet
        {
            public readonly List<Variant> giant = new List<Variant>(), medium = new List<Variant>(), palm = new List<Variant>(),
                rock = new List<Variant>(), log = new List<Variant>(), bush = new List<Variant>(), fern = new List<Variant>(),
                grass = new List<Variant>(), broad = new List<Variant>(), lily = new List<Variant>();
        }

        static VariantSet BuildVariants()
        {
            var set = new VariantSet();
            for (int i = 0; i < 5; i++)
            {
                var b = JungleMeshFactory.GiantTree(Seed + 100 + i, out float r, out float h);
                set.giant.Add(new Variant { data = b, mesh = SaveMesh(b, $"Tree_Giant_{i}"), radius = r, height = h });
            }
            for (int i = 0; i < 5; i++)
            {
                var b = JungleMeshFactory.MediumTree(Seed + 200 + i, out float r, out float h);
                set.medium.Add(new Variant { data = b, mesh = SaveMesh(b, $"Tree_Medium_{i}"), radius = r, height = h });
            }
            for (int i = 0; i < 4; i++)
            {
                var b = JungleMeshFactory.Palm(Seed + 300 + i, out float h);
                set.palm.Add(new Variant { data = b, mesh = SaveMesh(b, $"Tree_Palm_{i}"), radius = 0.28f, height = h });
            }
            for (int i = 0; i < 6; i++)
            {
                var b = JungleMeshFactory.Rock(Seed + 400 + i, out float r);
                set.rock.Add(new Variant { data = b, mesh = SaveMesh(b, $"Rock_{i}"), radius = r });
            }
            for (int i = 0; i < 3; i++)
            {
                var b = JungleMeshFactory.FallenLog(Seed + 500 + i, out float len, out float r);
                set.log.Add(new Variant { data = b, mesh = SaveMesh(b, $"Log_{i}"), radius = r, length = len });
            }
            for (int i = 0; i < 6; i++) set.bush.Add(new Variant { data = JungleMeshFactory.Bush(Seed + 600 + i) });
            for (int i = 0; i < 6; i++) set.fern.Add(new Variant { data = JungleMeshFactory.Fern(Seed + 700 + i) });
            for (int i = 0; i < 5; i++) set.grass.Add(new Variant { data = JungleMeshFactory.GrassTuft(Seed + 800 + i) });
            for (int i = 0; i < 5; i++) set.broad.Add(new Variant { data = JungleMeshFactory.BroadLeafPlant(Seed + 900 + i) });
            for (int i = 0; i < 4; i++) set.lily.Add(new Variant { data = JungleMeshFactory.LilyPad(Seed + 1000 + i) });
            return set;
        }

        static Mesh SaveMesh(MeshBuilder b, string name, string folder = MeshFolder)
        {
            var mesh = b.ToMesh(name);
            string path = $"{folder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = name;
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ───────── 擺放 ─────────

        /// <summary>樹幹等實體物件的佔位（避免互相重疊）。</summary>
        sealed class Occupancy
        {
            const float Cell = 8f;
            readonly Dictionary<(int, int), List<(Vector2 p, float r)>> _grid = new Dictionary<(int, int), List<(Vector2, float)>>();

            public bool Free(Vector2 p, float r)
            {
                int cx = Mathf.FloorToInt(p.x / Cell), cz = Mathf.FloorToInt(p.y / Cell);
                for (int dx = -2; dx <= 2; dx++)
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (!_grid.TryGetValue((cx + dx, cz + dz), out var list)) continue;
                    foreach (var (q, qr) in list)
                        if ((q - p).sqrMagnitude < (r + qr) * (r + qr)) return false;
                }
                return true;
            }

            public void Add(Vector2 p, float r)
            {
                var key = (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell));
                if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = new List<(Vector2, float)>();
                list.Add((p, r));
            }
        }

        /// <summary>在「邊緣半徑 + 偏移」的環帶內取點（offMin 可為很小的負數 = 從中心開始）。</summary>
        static bool RingPoint(Rng rng, float offMin, float offMax, out Vector2 p)
        {
            float limit = TerrainSize * 0.5f - 6f;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                float ang = rng.Range(0f, Mathf.PI * 2f);
                float edge = EdgeRadius(ang);
                float a = Mathf.Max(0f, edge + offMin), b = Mathf.Max(a + 0.1f, edge + offMax);
                float r = Mathf.Sqrt(Mathf.Lerp(a * a, b * b, rng.Value));
                p = Center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                if (Mathf.Abs(p.x) < limit && Mathf.Abs(p.y) < limit) return true;
            }
            p = Center;
            return false;
        }

        static bool InWater(Terrain t, Vector2 p) => Ground(t, p) < WaterLevel + 0.08f;

        sealed class ChunkSet
        {
            readonly string _name;
            readonly Dictionary<(int, int), MeshBuilder> _chunks = new Dictionary<(int, int), MeshBuilder>();
            public ChunkSet(string name) => _name = name;

            public void Add(MeshBuilder src, Vector3 pos, float yaw, float scale)
            {
                var key = (Mathf.FloorToInt(pos.x / ChunkSize), Mathf.FloorToInt(pos.z / ChunkSize));
                if (!_chunks.TryGetValue(key, out var b)) _chunks[key] = b = new MeshBuilder();
                b.Append(src, Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale));
            }

            public void Emit(Transform parent, Material[] mats, bool castShadows)
            {
                var group = new GameObject(_name).transform;
                group.SetParent(parent, false);
                foreach (var kv in _chunks)
                {
                    var mesh = SaveMesh(kv.Value, $"{_name}_{kv.Key.Item1}_{kv.Key.Item2}", GenFolder);
                    var go = new GameObject($"{_name}_{kv.Key.Item1}_{kv.Key.Item2}");
                    go.transform.SetParent(group, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                    mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                }
            }
        }

        static GameObject PlaceMesh(Transform parent, string name, Mesh mesh, Material[] mats, Vector3 pos, float yaw, float scale, bool castShadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        static void AddTrunkCollider(GameObject go, float radius, float height)
        {
            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = radius;
            cap.height = height;
            cap.center = new Vector3(0f, height * 0.5f, 0f);
        }

        static void Scatter(Transform root, Terrain terrain, Mats mats, VariantSet v)
        {
            var rng = new Rng(Seed + 7);
            var occ = new Occupancy();
            // 保留獵人 / 怪物出生點附近的空地
            occ.Add(new Vector2(0f, 0f), 4f);
            occ.Add(new Vector2(0f, 10f), 3f);
            occ.Add(new Vector2(10f, 22f), 6f);
            occ.Add(new Vector2(-10f, 24f), 6f);
            occ.Add(new Vector2(-12f, 22f), 6f);
            occ.Add(PondCenter, PondRadius + 1f);

            var trees = new GameObject("Trees").transform;
            trees.SetParent(root, false);
            var stones = new GameObject("Rocks & Logs").transform;
            stones.SetParent(root, false);

            // 地標巨木（場內 3 棵，可以繞著打）
            float[] landmarkAngles = { 35f, 200f, 300f };
            for (int i = 0; i < landmarkAngles.Length; i++)
            {
                float ang = landmarkAngles[i] * Mathf.Deg2Rad;
                for (int tries = 0; tries < 6; tries++, ang += 25f * Mathf.Deg2Rad)
                {
                    float r = Mathf.Min(24f, EdgeRadius(ang) - 10f);
                    var p = Center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                    var variant = v.giant[i % v.giant.Count];
                    float scale = 1.2f;
                    float footprint = (variant.radius + 2.5f) * scale;
                    if (!occ.Free(p, footprint)) continue;
                    occ.Add(p, footprint);
                    var go = PlaceMesh(trees, $"Landmark_Tree_{i}", variant.mesh, mats.Tree, new Vector3(p.x, Ground(terrain, p) - 0.4f, p.y), rng.Range(0f, 360f), scale);
                    AddTrunkCollider(go, variant.radius * 1.05f, variant.height);
                    break;
                }
            }

            int placed = 0;
            for (int i = 0; i < 400 && placed < 65; i++)
            {
                if (!RingPoint(rng, -1f, 45f, out var p)) continue;
                var variant = v.giant[rng.Range(0, v.giant.Count)];
                float scale = rng.Range(0.85f, 1.2f);
                float footprint = (variant.radius + 2.2f) * scale;
                if (!occ.Free(p, footprint) || Steepness(terrain, p) > 42f) continue;
                occ.Add(p, footprint);
                var go = PlaceMesh(trees, $"Tree_Giant_{placed}", variant.mesh, mats.Tree, new Vector3(p.x, Ground(terrain, p) - 0.4f, p.y), rng.Range(0f, 360f), scale);
                AddTrunkCollider(go, variant.radius * 1.05f, variant.height);
                placed++;
            }

            placed = 0;
            for (int i = 0; i < 800 && placed < 140; i++)
            {
                if (!RingPoint(rng, -3f, 45f, out var p)) continue;
                var variant = v.medium[rng.Range(0, v.medium.Count)];
                float scale = rng.Range(0.8f, 1.25f);
                if (!occ.Free(p, 2.2f * scale) || Steepness(terrain, p) > 48f || InWater(terrain, p)) continue;
                occ.Add(p, 1.4f * scale);
                var go = PlaceMesh(trees, $"Tree_Medium_{placed}", variant.mesh, mats.Tree, new Vector3(p.x, Ground(terrain, p) - 0.2f, p.y), rng.Range(0f, 360f), scale);
                AddTrunkCollider(go, variant.radius * 1.1f, variant.height);
                placed++;
            }

            placed = 0;
            for (int i = 0; i < 500 && placed < 40; i++)
            {
                if (!RingPoint(rng, -6f, 18f, out var p)) continue;
                var variant = v.palm[rng.Range(0, v.palm.Count)];
                float scale = rng.Range(0.85f, 1.2f);
                if (!occ.Free(p, 1.5f) || Steepness(terrain, p) > 45f || InWater(terrain, p)) continue;
                occ.Add(p, 0.8f);
                var go = PlaceMesh(trees, $"Palm_{placed}", variant.mesh, mats.Tree, new Vector3(p.x, Ground(terrain, p) - 0.1f, p.y), rng.Range(0f, 360f), scale);
                AddTrunkCollider(go, 0.3f, variant.height);
                placed++;
            }
            // 水池邊的棕櫚
            for (int i = 0; i < 5; i++)
            {
                float ang = i * Mathf.PI * 2f / 5f + rng.Range(-0.3f, 0.3f);
                var p = PondCenter + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (PondRadius * 1.3f + rng.Range(0.5f, 2.5f));
                if (InWater(terrain, p) || !occ.Free(p, 1f)) continue;
                occ.Add(p, 0.8f);
                var variant = v.palm[i % v.palm.Count];
                var go = PlaceMesh(trees, $"Palm_Pond_{i}", variant.mesh, mats.Tree, new Vector3(p.x, Ground(terrain, p) - 0.1f, p.y), rng.Range(0f, 360f), rng.Range(0.9f, 1.15f));
                AddTrunkCollider(go, 0.3f, variant.height);
            }

            // 大岩石（邊緣，有碰撞）
            placed = 0;
            for (int i = 0; i < 300 && placed < 38; i++)
            {
                if (!RingPoint(rng, -2f, 14f, out var p)) continue;
                var variant = v.rock[rng.Range(0, v.rock.Count)];
                float scale = rng.Range(1.5f, 3.8f);
                if (!occ.Free(p, scale * 0.9f)) continue;
                occ.Add(p, scale * 0.9f);
                var go = PlaceMesh(stones, $"Rock_{placed}", variant.mesh, mats.Stone, new Vector3(p.x, Ground(terrain, p) - scale * 0.15f, p.y), rng.Range(0f, 360f), scale);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = variant.mesh;
                mc.convex = true;
                placed++;
            }

            // 倒木（靠近場地邊緣）
            placed = 0;
            for (int i = 0; i < 200 && placed < 6; i++)
            {
                if (!RingPoint(rng, -13f, -5f, out var p)) continue;
                var variant = v.log[rng.Range(0, v.log.Count)];
                if (!occ.Free(p, variant.length * 0.55f) || InWater(terrain, p)) continue;
                occ.Add(p, variant.length * 0.5f);
                // 大致沿著邊緣方向擺，不擋住場地中央
                Vector2 radial = (p - Center).normalized;
                float yaw = Mathf.Atan2(radial.x, radial.y) * Mathf.Rad2Deg + 90f + rng.Range(-25f, 25f);
                var go = PlaceMesh(stones, $"Log_{placed}", variant.mesh, mats.Tree, new Vector3(p.x, Ground(terrain, p) - 0.15f, p.y), yaw, 1f);
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, variant.radius * 0.8f, 0f);
                box.size = new Vector3(variant.radius * 2f, variant.radius * 1.8f, variant.length);
                placed++;
            }

            // ── 小型植被：合併成區塊網格（大幅減少 Draw Call）──
            var lowFoliage = new ChunkSet("Foliage_Low");     // 草、蕨（不投影）
            var highFoliage = new ChunkSet("Foliage_High");   // 灌木、大葉植物、小石頭（投影）

            for (int i = 0; i < 520; i++)
            {
                if (!RingPoint(rng, -10f, 40f, out var p) || !occ.Free(p, 0.6f) || InWater(terrain, p) || Steepness(terrain, p) > 50f) continue;
                var variant = v.bush[rng.Range(0, v.bush.Count)];
                highFoliage.Add(variant.data, new Vector3(p.x, Ground(terrain, p) - 0.1f, p.y), rng.Range(0f, 360f), rng.Range(0.8f, 1.6f));
            }
            for (int i = 0; i < 45; i++)
            {
                if (!RingPoint(rng, -1000f, -8f, out var p) || !occ.Free(p, 1f) || InWater(terrain, p)) continue;
                highFoliage.Add(v.bush[rng.Range(0, v.bush.Count)].data, new Vector3(p.x, Ground(terrain, p) - 0.1f, p.y), rng.Range(0f, 360f), rng.Range(0.6f, 1.1f));
            }
            for (int i = 0; i < 360; i++)
            {
                if (!RingPoint(rng, -14f, 30f, out var p) || !occ.Free(p, 0.4f) || InWater(terrain, p) || Steepness(terrain, p) > 50f) continue;
                highFoliage.Add(v.broad[rng.Range(0, v.broad.Count)].data, new Vector3(p.x, Ground(terrain, p) - 0.05f, p.y), rng.Range(0f, 360f), rng.Range(0.8f, 1.5f));
            }
            for (int i = 0; i < 40; i++)
            {
                if (!RingPoint(rng, -1000f, -6f, out var p) || !occ.Free(p, 0.5f) || InWater(terrain, p)) continue;
                highFoliage.Add(v.rock[rng.Range(0, v.rock.Count)].data, new Vector3(p.x, Ground(terrain, p) - 0.1f, p.y), rng.Range(0f, 360f), rng.Range(0.25f, 0.7f));
            }
            for (int i = 0; i < 2000; i++)
            {
                if (!RingPoint(rng, -1000f, 35f, out var p) || !occ.Free(p, 0.3f) || InWater(terrain, p) || Steepness(terrain, p) > 52f) continue;
                float r = (p - Center).magnitude;
                if (r < EdgeAt(p) - 15f && !rng.Chance(0.35f)) continue;   // 場地中央稀疏一點
                lowFoliage.Add(v.fern[rng.Range(0, v.fern.Count)].data, new Vector3(p.x, Ground(terrain, p) - 0.02f, p.y), rng.Range(0f, 360f), rng.Range(0.7f, 1.4f));
            }
            for (int i = 0; i < 3800; i++)
            {
                if (!RingPoint(rng, -1000f, 8f, out var p) || InWater(terrain, p) || Steepness(terrain, p) > 45f) continue;
                lowFoliage.Add(v.grass[rng.Range(0, v.grass.Count)].data, new Vector3(p.x, Ground(terrain, p) - 0.02f, p.y), rng.Range(0f, 360f), rng.Range(0.8f, 1.5f));
            }

            var foliageRoot = new GameObject("Foliage").transform;
            foliageRoot.SetParent(root, false);
            lowFoliage.Emit(foliageRoot, mats.Stone, false);
            highFoliage.Emit(foliageRoot, mats.Stone, true);
        }

        // ───────── 水池 ─────────

        static void BuildPond(Transform root, Terrain terrain, Mats mats, VariantSet v)
        {
            const int seg = 48;
            float radius = PondRadius * 1.5f;
            var verts = new Vector3[seg + 1];
            var normals = new Vector3[seg + 1];
            var tris = new int[seg * 3];
            verts[0] = Vector3.zero;
            normals[0] = Vector3.up;
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                verts[i + 1] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                normals[i + 1] = Vector3.up;
                tris[i * 3] = 0;
                tris[i * 3 + 1] = (i + 1) % seg + 1;
                tris[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = "Pond_Water", vertices = verts, normals = normals, triangles = tris };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{GenFolder}/Pond_Water.asset");

            var water = new GameObject("Pond_Water");
            water.transform.SetParent(root, false);
            water.transform.position = new Vector3(PondCenter.x, WaterLevel, PondCenter.y);
            water.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = water.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mats.water;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            // 睡蓮葉
            var rng = new Rng(Seed + 11);
            var lilies = new MeshBuilder();
            for (int i = 0; i < 22; i++)
            {
                var p = PondCenter + rng.InsideUnitCircle() * PondRadius * 0.85f;
                if (!InWater(terrain, p)) continue;
                var src = v.lily[rng.Range(0, v.lily.Count)].data;
                lilies.Append(src, Matrix4x4.TRS(new Vector3(p.x, WaterLevel + 0.015f, p.y), Quaternion.Euler(0f, rng.Range(0f, 360f), 0f), Vector3.one * rng.Range(0.8f, 1.3f)));
            }
            if (lilies.VertexCount > 0)
            {
                var lilyMesh = SaveMesh(lilies, "Pond_Lilies", GenFolder);
                var go = new GameObject("Pond_Lilies");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = lilyMesh;
                var lr = go.AddComponent<MeshRenderer>();
                lr.sharedMaterials = mats.Stone;
                lr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ───────── 光束 ─────────

        static void BuildLightShafts(Transform root, Terrain terrain, Mats mats)
        {
            const float length = 32f;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int q = 0; q < 2; q++)
            {
                Quaternion rot = Quaternion.Euler(0f, q * 90f, 0f);
                int s = verts.Count;
                verts.Add(rot * new Vector3(-0.5f, 0f, 0f)); uvs.Add(new Vector2(0f, 0f));
                verts.Add(rot * new Vector3(0.5f, 0f, 0f)); uvs.Add(new Vector2(1f, 0f));
                verts.Add(rot * new Vector3(0.5f, length, 0f)); uvs.Add(new Vector2(1f, 1f));
                verts.Add(rot * new Vector3(-0.5f, length, 0f)); uvs.Add(new Vector2(0f, 1f));
                tris.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2, s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            var mesh = new Mesh { name = "LightShaft" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, $"{GenFolder}/LightShaft.asset");

            var group = new GameObject("Light Shafts").transform;
            group.SetParent(root, false);
            var rng = new Rng(Seed + 13);
            Vector3 toSun = -(Quaternion.Euler(SunEuler) * Vector3.forward);
            Quaternion tilt = Quaternion.FromToRotation(Vector3.up, toSun);
            for (int i = 0; i < 12; i++)
            {
                if (!RingPoint(rng, -1000f, -4f, out var p)) continue;
                var go = new GameObject($"Shaft_{i}");
                go.transform.SetParent(group, false);
                go.transform.position = new Vector3(p.x, Ground(terrain, p) - 0.5f, p.y);
                go.transform.rotation = tilt * Quaternion.Euler(0f, rng.Range(0f, 90f), 0f);
                go.transform.localScale = new Vector3(rng.Range(2.5f, 5.5f), 1f, rng.Range(2.5f, 5.5f));
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats.shaft;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        // ───────── 粒子：浮塵、螢火蟲 ─────────

        static void BuildParticles(Transform root, Terrain terrain, Mats mats)
        {
            MakeParticles(root, "Dust Motes", new Vector3(Center.x, 4f, Center.y), new Vector3(80f, 8f, 80f),
                          mats.dust, 70f, 900, new Vector2(0.04f, 0.1f), new Color(1f, 0.95f, 0.78f, 0.5f), 0.3f);
            float pondY = Ground(terrain, PondCenter);
            MakeParticles(root, "Fireflies", new Vector3(PondCenter.x, Mathf.Max(pondY, WaterLevel) + 1.5f, PondCenter.y), new Vector3(PondRadius * 2.4f, 2.5f, PondRadius * 2.4f),
                          mats.firefly, 6f, 60, new Vector2(0.06f, 0.12f), new Color(1f, 1f, 0.6f, 1f), 0.8f);
        }

        static void MakeParticles(Transform root, string name, Vector3 position, Vector3 box, Material mat, float rate, int max,
                                  Vector2 size, Color color, float noiseStrength)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = position;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = color;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = noiseStrength;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.1f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
        }

        // ───────── 邊界 ─────────

        static void BuildBoundary(Transform root, Terrain terrain)
        {
            int layer = EditorAssetUtil.EnsureLayer("Boundary");
            var group = new GameObject("Boundary (invisible)").transform;
            group.SetParent(root, false);
            const int seg = 72;
            var pts = new Vector2[seg];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                pts[i] = Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (EdgeRadius(a) + 3f);
            }
            for (int i = 0; i < seg; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % seg];
                Vector2 mid = (a + b) * 0.5f;
                var go = new GameObject($"Wall_{i}");
                go.transform.SetParent(group, false);
                go.transform.position = new Vector3(mid.x, Ground(terrain, mid) + 10f, mid.y);
                Vector2 dir = b - a;
                go.transform.rotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(1.5f, 40f, dir.magnitude + 0.8f);
                if (layer >= 0) go.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }

            // 鏡頭不要被隱形牆擋住
            var cam = Camera.main;
            var rig = cam != null ? cam.GetComponent<ThirdPersonCameraRig>() : null;
            if (rig != null && layer >= 0)
            {
                var so = new SerializedObject(rig);
                var mask = so.FindProperty("collisionMask");
                if (mask != null)
                {
                    mask.intValue &= ~(1 << layer);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        // ───────── 光照 / 霧 / 天空 ─────────

        static void SetupLighting(Mats mats)
        {
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null)
            {
                var go = new GameObject("Directional Light");
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(SunEuler);
            sun.color = new Color(1f, 0.92f, 0.78f);
            sun.intensity = 1.5f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            EditorUtility.SetDirty(sun);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.46f, 0.56f, 0.50f);
            RenderSettings.ambientEquatorColor = new Color(0.30f, 0.38f, 0.24f);
            RenderSettings.ambientGroundColor = new Color(0.11f, 0.10f, 0.07f);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.014f;
            RenderSettings.fogColor = new Color(0.47f, 0.56f, 0.47f);

            if (mats.sky != null) RenderSettings.skybox = mats.sky;
            DynamicGI.UpdateEnvironment();
        }

        static void SetupVolume(Transform root)
        {
            string path = $"{MatFolder}/Jungle_VolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            var tone = Comp<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.ACES);

            var color = Comp<ColorAdjustments>(profile);
            color.postExposure.Override(0.2f);
            color.contrast.Override(14f);
            color.saturation.Override(10f);
            color.colorFilter.Override(new Color(1f, 0.98f, 0.93f));

            var wb = Comp<WhiteBalance>(profile);
            wb.temperature.Override(8f);
            wb.tint.Override(-6f);

            var bloom = Comp<Bloom>(profile);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.5f);
            bloom.scatter.Override(0.65f);

            var vignette = Comp<Vignette>(profile);
            vignette.intensity.Override(0.28f);
            vignette.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);

            var go = new GameObject("Jungle Volume");
            go.transform.SetParent(root, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;
        }

        static T Comp<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing)) return existing;
            var c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        static void SetupCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 400f);
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                EditorUtility.SetDirty(data);
            }
            EditorUtility.SetDirty(cam);
        }

        // ───────── 舊場景物件 ─────────

        static void DisableOldTestGeometry()
        {
            // 舊做法只是停用地板 / 柱子；現在直接移除所有方塊・圓球替身
            Debug.Log(PlaceholderCleanup.CleanCurrentScene());
        }

        /// <summary>把獵人、怪物、木樁等貼齊新地形（可重複執行）。</summary>
        static void SnapActors(Terrain terrain)
        {
            var done = new HashSet<Transform>();

            foreach (var pc in Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                SnapFeet(pc.transform, terrain, 0.05f, done);
            foreach (var mc in Object.FindObjectsByType<MonsterController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                SnapFeet(mc.transform, terrain, 0.1f, done);

            var day1 = GameObject.Find("[Day1 Test]");
            if (day1 == null) return;
            foreach (Transform child in day1.transform)
            {
                if (!child.gameObject.activeSelf || done.Contains(child)) continue;
                if (child.GetComponentInChildren<PlayerController>() != null || child.GetComponentInChildren<MonsterController>() != null) continue;
                var renderers = child.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) continue;
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                var p = new Vector2(child.position.x, child.position.z);
                float dy = Ground(terrain, p) - bounds.min.y;
                child.position += Vector3.up * dy;
                EditorUtility.SetDirty(child);
            }
        }

        static void SnapFeet(Transform t, Terrain terrain, float lift, HashSet<Transform> done)
        {
            var p = new Vector2(t.position.x, t.position.z);
            var pos = t.position;
            pos.y = Ground(terrain, p) + lift;
            t.position = pos;
            done.Add(t);
            EditorUtility.SetDirty(t);
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
