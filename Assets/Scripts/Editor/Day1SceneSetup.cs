using MH.CameraSystem;
using MH.Data;
using MH.Input;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Day 1 ▸ Build Test Scene（= MH ▸ Rebuild Full Test Scene，會一併執行 Day 2、Day 3 的設定）
    /// 在「目前開啟的場景」建立：地板、獵人膠囊、幾根柱子（測試鏡頭防穿牆）、訓練木樁（測試鎖定），
    /// 並建立 / 指定 Config 資產（Assets/Data/Player/）。可重複執行：會先移除上一次建立的物件。
    /// </summary>
    public static class Day1SceneSetup
    {
        const string RootName = "[Day1 Test]";
        const string DataFolder = "Assets/Data/Player";

        [MenuItem("MH/Day 1/Build Test Scene")]
        public static void Build()
        {
            var existing = GameObject.Find(RootName);
            if (existing != null) Undo.DestroyObjectImmediate(existing);
            var oldHunter = GameObject.Find("Hunter");
            if (oldHunter != null && oldHunter.GetComponent<PlayerController>() != null)
                Undo.DestroyObjectImmediate(oldHunter);

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Build Day1 Test Scene");

            // ── 環境 ──
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(root.transform);
            ground.transform.localScale = new Vector3(6f, 1f, 6f); // 60m x 60m

            CreateBox(root.transform, "Pillar_A", new Vector3(-4f, 1.5f, 4f), new Vector3(1f, 3f, 1f));
            CreateBox(root.transform, "Pillar_B", new Vector3(5f, 1.5f, -3f), new Vector3(1.2f, 3f, 1.2f));
            CreateBox(root.transform, "Wall", new Vector3(0f, 1f, -8f), new Vector3(8f, 2f, 0.5f));

            var dummy = CreateBox(root.transform, "TrainingDummy", new Vector3(0f, 1f, 10f), new Vector3(1f, 2f, 1f));
            dummy.AddComponent<LockOnTarget>();
            EditorAssetUtil.SetMaterialColor(dummy, new Color(0.8f, 0.3f, 0.2f));

            // ── 獵人 ──
            var hunter = new GameObject("Hunter");
            Undo.RegisterCreatedObjectUndo(hunter, "Build Day1 Test Scene");
            hunter.transform.position = Vector3.zero;

            var cc = hunter.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1f, 0f);
            cc.height = 2f;
            cc.radius = 0.4f;
            cc.skinWidth = 0.04f;
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 45f;

            hunter.AddComponent<PlayerMotor>();
            hunter.AddComponent<PlayerInputReader>();
            var controller = hunter.AddComponent<PlayerController>();
            hunter.AddComponent<PlayerDebugHUD>();

            var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(hunter.transform);
            visual.transform.localPosition = new Vector3(0f, 1f, 0f);
            EditorAssetUtil.SetMaterialColor(visual, new Color(0.25f, 0.55f, 0.85f));

            // 「鼻子」：標示角色正面，也讓翻滾的旋轉看得出來
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Nose";
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            nose.transform.SetParent(visual.transform);
            nose.transform.localPosition = new Vector3(0f, 0.45f, 0.45f);
            nose.transform.localScale = new Vector3(0.25f, 0.2f, 0.35f);
            EditorAssetUtil.SetMaterialColor(nose, new Color(0.95f, 0.85f, 0.3f));

            var cameraTarget = new GameObject("CameraTarget").transform;
            cameraTarget.SetParent(hunter.transform);
            cameraTarget.localPosition = new Vector3(0f, 1.6f, 0f);

            // ── Config 資產 ──
            var locomotion = EditorAssetUtil.LoadOrCreate<PlayerLocomotionConfigSO>(DataFolder, "PlayerLocomotionConfig");
            var dodge = EditorAssetUtil.LoadOrCreate<DodgeConfigSO>(DataFolder, "DodgeConfig");
            var buffer = EditorAssetUtil.LoadOrCreate<InputBufferConfigSO>(DataFolder, "InputBufferConfig");

            var so = new SerializedObject(controller);
            so.FindProperty("locomotionConfig").objectReferenceValue = locomotion;
            so.FindProperty("dodgeConfig").objectReferenceValue = dodge;
            so.FindProperty("inputBufferConfig").objectReferenceValue = buffer;
            so.FindProperty("visualRoot").objectReferenceValue = visual.transform;
            so.FindProperty("cameraTarget").objectReferenceValue = cameraTarget;
            so.ApplyModifiedPropertiesWithoutUndo();

            // ── 鏡頭 ──
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                Undo.RegisterCreatedObjectUndo(camGo, "Build Day1 Test Scene");
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            var rig = cam.GetComponent<ThirdPersonCameraRig>();
            if (rig == null) rig = Undo.AddComponent<ThirdPersonCameraRig>(cam.gameObject);
            var rigSo = new SerializedObject(rig);
            rigSo.FindProperty("target").objectReferenceValue = cameraTarget;
            rigSo.FindProperty("input").objectReferenceValue = hunter.GetComponent<PlayerInputReader>();
            rigSo.ApplyModifiedPropertiesWithoutUndo();

            cam.transform.SetPositionAndRotation(new Vector3(0f, 2.5f, -4.5f), Quaternion.Euler(12f, 0f, 0f));

            // Day 2：大劍、耐力；Day 3–5：判定、受擊、木樁、鐵山靠 / 真蓄力斬
            Day2GreatswordSetup.SetupOn(controller);
            Day3CombatSetup.SetupOn(controller);

            // Day 7：怪物
            // 有龍素材包就用有模型的夢魘角龍，沒有才用方塊岩顎龍
            if (DragonMonsterSetup.TrySpawnNightmare() == null) Day7MonsterSetup.SpawnInScene();

            Selection.activeGameObject = hunter;
            EditorSceneManager.MarkSceneDirty(hunter.scene);

            // 角色動畫：Mixamo 資產已處理過的話，自動換上角色模型
            CharacterModelSetup.SetupIfAssetsReady();

            // 有叢林地形（正式場景）時，移除方塊地板 / 柱子 / 木樁 / 膠囊等替身
            if (Object.FindAnyObjectByType<Terrain>() != null)
                Debug.Log(PlaceholderCleanup.CleanCurrentScene());

            Selection.activeGameObject = hunter;
            EditorSceneManager.MarkSceneDirty(hunter.scene);

            Debug.Log("[MH] 完整測試場景建立完成（Day 1–7）。按 Play 開始；F3 木樁反擊、F4 怪物重生、F5 暫停怪物 AI。");
        }

        static GameObject CreateBox(Transform parent, string name, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.position = position;
            go.transform.localScale = scale;
            return go;
        }
    }
}
