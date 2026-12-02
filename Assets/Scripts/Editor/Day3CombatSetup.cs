using MH.CameraSystem;
using MH.Combat;
using MH.Data;
using MH.Enemy;
using MH.Input;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Day 3 ▸ Setup Combat（Day 3–5 的場景與資產設定，可重複執行）
    /// 1. Layer：PlayerHurtbox、EnemyHurtbox
    /// 2. 玩家：DamageReceiver、Hurtbox、WeaponTracer（劍身 5 個採樣點）、AnimationEventRelay、HitReactionConfig
    /// 3. 訓練木樁：重建為「可受擊 + 可反擊」版本（頭 = 弱點、身體）
    /// 4. 鏡頭：DamageNumberDisplay
    /// 5. 招式資產：補上判定時間軸、鏡頭震動；新增鐵山靠、真蓄力斬並串好蓄力連段
    ///    （只填「空欄位」，你在 Inspector 調過的數值不會被覆蓋）
    /// </summary>
    public static class Day3CombatSetup
    {
        const string PlayerDataFolder = "Assets/Data/Player";
        const string WeaponFolder = "Assets/Data/Weapons/Greatsword";
        const string DummyName = "TrainingDummy";

        [MenuItem("MH/Day 3/Setup Combat")]
        public static void Setup()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                EditorUtility.DisplayDialog("MH", "場景中找不到 PlayerController。\n請先執行 MH ▸ Rebuild Full Test Scene。", "OK");
                return;
            }

            var so = new SerializedObject(player);
            if (so.FindProperty("weaponPose").objectReferenceValue == null)
                Day2GreatswordSetup.SetupOn(player);

            SetupOn(player);
            Selection.activeGameObject = player.gameObject;
            Debug.Log("[MH] Day 3–5 戰鬥設定完成。按 Play 開始；F3 開關木樁反擊。");
        }

        [MenuItem("MH/Rebuild Full Test Scene", priority = 0)]
        public static void RebuildFullScene() => Day1SceneSetup.Build();

        public static void SetupOn(PlayerController player)
        {
            int playerHurtLayer = EditorAssetUtil.EnsureLayer("PlayerHurtbox");
            int enemyHurtLayer = EditorAssetUtil.EnsureLayer("EnemyHurtbox");
            LayerMask enemyMask = enemyHurtLayer >= 0 ? (LayerMask)(1 << enemyHurtLayer) : (LayerMask)~0;
            LayerMask playerMask = playerHurtLayer >= 0 ? (LayerMask)(1 << playerHurtLayer) : (LayerMask)~0;

            SetupAssets(out var hitReactions);
            SetupPlayer(player, playerHurtLayer, enemyMask, hitReactions);
            // 方塊訓練木樁只放在沒有叢林地形的測試場景（正式場景打怪物）
            if (Object.FindAnyObjectByType<Terrain>() == null)
                SetupDummy(enemyHurtLayer, playerMask);
            SetupCamera();

            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        }

        // ───── 資產 ─────

        static void SetupAssets(out HitReactionConfigSO hitReactions)
        {
            hitReactions = EditorAssetUtil.LoadOrCreate<HitReactionConfigSO>(PlayerDataFolder, "HitReactionConfig");

            var charge = AssetDatabase.LoadAssetAtPath<AttackActionSO>($"{WeaponFolder}/GS_ChargeSlash.asset");
            var strong = AssetDatabase.LoadAssetAtPath<AttackActionSO>($"{WeaponFolder}/GS_StrongChargeSlash.asset");
            var wide = AssetDatabase.LoadAssetAtPath<AttackActionSO>($"{WeaponFolder}/GS_WideSlash.asset");

            var tackle = EditorAssetUtil.LoadOrCreate<AttackActionSO>(WeaponFolder, "GS_Tackle", out bool newTackle);
            var trueCharge = EditorAssetUtil.LoadOrCreate<AttackActionSO>(WeaponFolder, "GS_TrueChargeSlash", out bool newTrue);

            if (newTackle) ConfigureTackle(tackle);
            if (newTrue) ConfigureTrueChargeSlash(trueCharge);

            // 判定時間軸 + 鏡頭震動（只補空的）
            FillHits(charge, 0.15f, new HitWindow(0.02f, 0.17f));
            FillHits(strong, 0.2f, new HitWindow(0.02f, 0.16f));
            FillHits(wide, 0.1f, new HitWindow(0.2f, 0.4f));

            // 連段：蓄力中 Special → 鐵山靠 → Attack → 下一段蓄力
            if (charge != null)
            {
                if (charge.followUpOnSpecialWhileCharging == null) charge.followUpOnSpecialWhileCharging = tackle;
                if (charge.chainNextCharge == null) charge.chainNextCharge = strong;
            }
            if (strong != null)
            {
                if (strong.followUpOnSpecialWhileCharging == null) strong.followUpOnSpecialWhileCharging = tackle;
                if (strong.chainNextCharge == null) strong.chainNextCharge = trueCharge;
            }
            if (trueCharge.followUpOnSpecialWhileCharging == null) trueCharge.followUpOnSpecialWhileCharging = tackle;
            if (trueCharge.followUpOnSpecial == null) trueCharge.followUpOnSpecial = wide;
            if (tackle.followUpOnAttack == null) tackle.followUpOnAttack = strong;

            foreach (var asset in new Object[] { hitReactions, charge, strong, wide, tackle, trueCharge })
                if (asset != null) EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
        }

        static void FillHits(AttackActionSO action, float cameraShake, params HitWindow[] windows)
        {
            if (action == null) return;
            if (action.hitWindows == null || action.hitWindows.Length == 0) action.hitWindows = windows;
            if (action.cameraShake <= 0f) action.cameraShake = cameraShake;
        }

        static void ConfigureTackle(AttackActionSO a)
        {
            a.actionId = "GS_Tackle";
            a.animStateName = "GS_Tackle";
            a.duration = 0.8f;
            a.windupDuration = 0f;
            a.rotationLockNormalized = 0.1f;
            a.motionValue = 26f;
            a.hitReaction = HitReactionType.Flinch;
            a.damageType = DamageType.Blunt;
            a.isChargeable = false;
            a.chargeLevels = System.Array.Empty<ChargeLevelData>();
            a.hitstopDuration = 0.05f;
            a.cameraShake = 0.1f;

            a.hitWindows = new[] { new HitWindow(0.15f, 0.35f) };
            a.hyperArmorStart = 0f;
            a.hyperArmorEnd = 0.45f;
            a.hyperArmorDamageScale = 0.7f;

            a.usesChargeChain = true;
            a.cancelWindows = new[]
            {
                new CancelWindow(0.35f, 1f, CommandMask.Attack | CommandMask.Dodge),
            };

            a.stepDistance = 1.3f;
            a.stepStart = 0.05f;
            a.stepEnd = 0.35f;

            // 劍橫在身前，肩膀往前撞
            a.placeholderSwing = new PlaceholderSwing
            {
                windupEuler = new Vector3(-20f, -70f, 80f),
                endEuler = new Vector3(-10f, -80f, 85f),
                swingStart = 0.08f,
                swingEnd = 0.3f,
            };
        }

        static void ConfigureTrueChargeSlash(AttackActionSO a)
        {
            a.actionId = "GS_TrueChargeSlash";
            a.animStateName = "GS_TrueChargeSlash_Release";
            a.duration = 1.5f;
            a.windupDuration = 0.4f;
            a.rotationLockNormalized = 0.05f;
            a.motionValue = 100f;
            a.hitReaction = HitReactionType.Flinch;
            a.damageType = DamageType.Sever;

            a.isChargeable = true;
            a.chargeLevels = new[]
            {
                new ChargeLevelData(0.00f, 1.00f, 0.08f),
                new ChargeLevelData(0.55f, 1.30f, 0.10f, HitReactionType.Knockback),
                new ChargeLevelData(1.10f, 1.80f, 0.14f, HitReactionType.Knockback),
                new ChargeLevelData(1.65f, 2.30f, 0.22f, HitReactionType.Knockdown),
            };
            a.overchargeGrace = 0.4f;
            a.overchargeFallbackLevel = 2;
            a.overchargeRecoveryPenalty = 0.35f;
            a.maxHoldTime = 3f;
            a.canDodgeWhileCharging = true;
            a.chargeTurnSpeed = 80f;
            a.cameraShake = 0.3f;

            // 兩段命中：先輕砍（30% MV），再重劈（100% MV）
            a.hitWindows = new[]
            {
                new HitWindow(0.03f, 0.10f, 0.3f),
                new HitWindow(0.14f, 0.24f, 1.0f),
            };

            a.cancelWindows = new[]
            {
                new CancelWindow(0.6f, 1f, CommandMask.Dodge | CommandMask.Special),
            };

            a.stepDistance = 0.8f;
            a.stepStart = 0.0f;
            a.stepEnd = 0.2f;

            a.placeholderSwing = new PlaceholderSwing
            {
                windupEuler = new Vector3(-150f, 0f, -25f),
                endEuler = new Vector3(78f, 0f, 20f),
                swingStart = 0f,
                swingEnd = 0.24f,
            };
        }

        // ───── 玩家 ─────

        static void SetupPlayer(PlayerController player, int playerHurtLayer, LayerMask enemyMask, HitReactionConfigSO hitReactions)
        {
            var go = player.gameObject;

            if (go.GetComponent<DamageReceiver>() == null)
            {
                var receiver = Undo.AddComponent<DamageReceiver>(go);
                var rso = new SerializedObject(receiver);
                rso.FindProperty("maxHealth").floatValue = 150f;
                rso.ApplyModifiedPropertiesWithoutUndo();
            }

            // Hurtbox
            var oldHurt = go.transform.Find("Hurtbox_Body");
            if (oldHurt != null) Undo.DestroyObjectImmediate(oldHurt.gameObject);
            var hurt = new GameObject("Hurtbox_Body");
            Undo.RegisterCreatedObjectUndo(hurt, "Setup Combat");
            hurt.transform.SetParent(go.transform, false);
            var capsule = hurt.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.center = new Vector3(0f, 0.95f, 0f);
            capsule.height = 1.8f;
            capsule.radius = 0.45f;
            var hb = hurt.AddComponent<Hurtbox>();
            var hbso = new SerializedObject(hb);
            hbso.FindProperty("partId").stringValue = "Hunter";
            hbso.FindProperty("hitzone").floatValue = 100f;
            hbso.ApplyModifiedPropertiesWithoutUndo();
            EditorAssetUtil.SetLayerRecursively(hurt, playerHurtLayer);

            var pso = new SerializedObject(player);

            // WeaponTracer（在 WeaponPivot 上）
            WeaponTracer tracer = null;
            var pose = pso.FindProperty("weaponPose").objectReferenceValue as WeaponPoseDriver;
            if (pose != null)
            {
                var pivot = pose.transform;
                for (int i = pivot.childCount - 1; i >= 0; i--)
                {
                    var child = pivot.GetChild(i);
                    if (child.name.StartsWith("TracePoint_")) Undo.DestroyObjectImmediate(child.gameObject);
                }

                var points = new Transform[5];
                for (int i = 0; i < points.Length; i++)
                {
                    var p = new GameObject($"TracePoint_{i}").transform;
                    p.SetParent(pivot, false);
                    p.localPosition = new Vector3(0f, 0f, Mathf.Lerp(0.25f, 1.68f, i / (points.Length - 1f)));
                    points[i] = p;
                }

                tracer = pivot.GetComponent<WeaponTracer>();
                if (tracer == null) tracer = Undo.AddComponent<WeaponTracer>(pivot.gameObject);
                var tso = new SerializedObject(tracer);
                var arr = tso.FindProperty("tracePoints");
                arr.arraySize = points.Length;
                for (int i = 0; i < points.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
                tso.FindProperty("hurtboxMask").intValue = enemyMask.value;
                tso.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning("[MH] Hunter 上沒有 WeaponPoseDriver，略過 WeaponTracer 設定。");
            }

            // AnimationEventRelay（在視覺模型上，之後換成有 Animator 的角色模型時一併搬過去）
            var visual = pso.FindProperty("visualRoot").objectReferenceValue as Transform;
            if (visual != null && visual.GetComponent<AnimationEventRelay>() == null)
                Undo.AddComponent<AnimationEventRelay>(visual.gameObject);

            pso.Update();
            pso.FindProperty("hitReactionConfig").objectReferenceValue = hitReactions;
            if (tracer != null) pso.FindProperty("weaponTracer").objectReferenceValue = tracer;
            pso.ApplyModifiedProperties();
        }

        // ───── 訓練木樁 ─────

        static void SetupDummy(int enemyHurtLayer, LayerMask playerMask)
        {
            Vector3 position = new Vector3(0f, 0f, 10f);
            Quaternion rotation = Quaternion.Euler(0f, 180f, 0f);
            Transform parent = null;

            var old = GameObject.Find(DummyName);
            if (old != null)
            {
                position = new Vector3(old.transform.position.x, 0f, old.transform.position.z);
                parent = old.transform.parent;
                Undo.DestroyObjectImmediate(old);
            }
            else
            {
                var root = GameObject.Find("[Day1 Test]");
                if (root != null) parent = root.transform;
            }

            var dummy = new GameObject(DummyName);
            Undo.RegisterCreatedObjectUndo(dummy, "Setup Combat");
            dummy.transform.SetParent(parent, false);
            dummy.transform.SetPositionAndRotation(position, rotation);

            var visual = new GameObject("Visual").transform;
            visual.SetParent(dummy.transform, false);

            var body = EditorAssetUtil.CreatePrimitiveChild(PrimitiveType.Cube, "Body", visual,
                new Vector3(0f, 0.8f, 0f), new Vector3(1f, 1.6f, 1f), keepCollider: true);
            EditorAssetUtil.SetMaterialColor(body, new Color(0.65f, 0.45f, 0.3f));

            var head = EditorAssetUtil.CreatePrimitiveChild(PrimitiveType.Sphere, "Head", visual,
                new Vector3(0f, 1.95f, 0f), new Vector3(0.7f, 0.7f, 0.7f), keepCollider: true);
            EditorAssetUtil.SetMaterialColor(head, new Color(0.85f, 0.3f, 0.2f));

            // Hurtbox（Trigger，獨立 Layer）
            var hurtBody = new GameObject("Hurtbox_Body");
            hurtBody.transform.SetParent(visual, false);
            hurtBody.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            var box = hurtBody.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1.1f, 1.65f, 1.1f);
            ConfigureHurtbox(hurtBody.AddComponent<Hurtbox>(), "Body", 45f, false);

            var hurtHead = new GameObject("Hurtbox_Head");
            hurtHead.transform.SetParent(visual, false);
            hurtHead.transform.localPosition = new Vector3(0f, 1.95f, 0f);
            var sphere = hurtHead.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.4f;
            ConfigureHurtbox(hurtHead.AddComponent<Hurtbox>(), "Head", 80f, true);

            EditorAssetUtil.SetLayerRecursively(hurtBody, enemyHurtLayer);
            EditorAssetUtil.SetLayerRecursively(hurtHead, enemyHurtLayer);

            // 地面預警圈
            var warning = EditorAssetUtil.CreatePrimitiveChild(PrimitiveType.Cylinder, "AttackWarning", dummy.transform,
                new Vector3(0f, 0.02f, 1.8f), new Vector3(3.4f, 0.01f, 3.4f));
            EditorAssetUtil.SetMaterialColor(warning, new Color(1f, 0.85f, 0.2f));
            warning.SetActive(false);

            // 元件
            var receiver = dummy.AddComponent<DamageReceiver>();
            var rso = new SerializedObject(receiver);
            rso.FindProperty("maxHealth").floatValue = 99999f;
            rso.FindProperty("autoRefill").boolValue = true;
            rso.ApplyModifiedPropertiesWithoutUndo();

            var controller = dummy.AddComponent<DummyController>();
            var cso = new SerializedObject(controller);
            cso.FindProperty("visualRoot").objectReferenceValue = visual;
            var renderers = cso.FindProperty("flashRenderers");
            renderers.arraySize = 2;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = body.GetComponent<Renderer>();
            renderers.GetArrayElementAtIndex(1).objectReferenceValue = head.GetComponent<Renderer>();
            cso.ApplyModifiedPropertiesWithoutUndo();

            var attacker = dummy.AddComponent<DummyAttacker>();
            var aso = new SerializedObject(attacker);
            aso.FindProperty("targetMask").intValue = playerMask.value;
            aso.FindProperty("warningIndicator").objectReferenceValue = warning.transform;
            aso.FindProperty("warningRenderer").objectReferenceValue = warning.GetComponent<Renderer>();
            aso.ApplyModifiedPropertiesWithoutUndo();

            var lockOn = dummy.AddComponent<LockOnTarget>();
            var lso = new SerializedObject(lockOn);
            lso.FindProperty("lockPointOffset").vector3Value = new Vector3(0f, 1.4f, 0f);
            lso.ApplyModifiedPropertiesWithoutUndo();
        }

        static void ConfigureHurtbox(Hurtbox hurtbox, string partId, float hitzone, bool weak)
        {
            var so = new SerializedObject(hurtbox);
            so.FindProperty("partId").stringValue = partId;
            so.FindProperty("hitzone").floatValue = hitzone;
            so.FindProperty("isWeakPoint").boolValue = weak;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───── 鏡頭 ─────

        static void SetupCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (cam.GetComponent<DamageNumberDisplay>() == null)
                Undo.AddComponent<DamageNumberDisplay>(cam.gameObject);
        }
    }
}
