using MH.Combat;
using MH.Data;
using MH.Input;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Day 2 ▸ Setup Greatsword
    /// 1. 建立 / 載入資產：StaminaConfig、GS_ChargeSlash、GS_StrongChargeSlash、GS_WideSlash、GS_Weapon
    ///    （只有「新建立」的資產會寫入預設數值，之後你在 Inspector 調過的數值不會被覆蓋）
    /// 2. 在場景中的 Hunter 身上建立膠囊替身大劍（WeaponPivot）
    /// 3. 把 Weapon / WeaponPose / StaminaConfig 指定給 PlayerController
    /// 可重複執行。
    /// </summary>
    public static class Day2GreatswordSetup
    {
        const string PlayerDataFolder = "Assets/Data/Player";
        const string WeaponFolder = "Assets/Data/Weapons/Greatsword";

        [MenuItem("MH/Day 2/Setup Greatsword")]
        public static void Setup()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                EditorUtility.DisplayDialog("MH", "場景中找不到 PlayerController。\n請先執行 MH ▸ Day 1 ▸ Build Test Scene。", "OK");
                return;
            }

            SetupOn(player);
            Selection.activeGameObject = player.gameObject;
            Debug.Log("[MH] Day 2 大劍設定完成。資產位於 " + WeaponFolder);
        }

        public static void SetupOn(PlayerController player)
        {
            // ── 資產 ──
            var stamina = EditorAssetUtil.LoadOrCreate<StaminaConfigSO>(PlayerDataFolder, "StaminaConfig");

            var charge = EditorAssetUtil.LoadOrCreate<AttackActionSO>(WeaponFolder, "GS_ChargeSlash", out bool newCharge);
            var strong = EditorAssetUtil.LoadOrCreate<AttackActionSO>(WeaponFolder, "GS_StrongChargeSlash", out bool newStrong);
            var wide = EditorAssetUtil.LoadOrCreate<AttackActionSO>(WeaponFolder, "GS_WideSlash", out bool newWide);
            var weapon = EditorAssetUtil.LoadOrCreate<WeaponDataSO>(WeaponFolder, "GS_Weapon", out bool newWeapon);

            if (newCharge) ConfigureChargeSlash(charge);
            if (newStrong) ConfigureStrongChargeSlash(strong);
            if (newWide) ConfigureWideSlash(wide);

            // 派生鏈（只補空欄位）：蓄力斬 →(Special) 橫掃 →(Attack) 強蓄力斬 →(Special) 橫掃 …
            if (charge.followUpOnSpecial == null) charge.followUpOnSpecial = wide;
            if (wide.followUpOnAttack == null) wide.followUpOnAttack = strong;
            if (strong.followUpOnSpecial == null) strong.followUpOnSpecial = wide;

            if (newWeapon)
            {
                weapon.weaponName = "Greatsword (Prototype)";
                weapon.attack = 220f;
            }
            if (weapon.drawAttack == null) weapon.drawAttack = charge;
            if (weapon.primaryAttack == null) weapon.primaryAttack = charge;
            if (weapon.specialAttack == null) weapon.specialAttack = wide;

            foreach (var asset in new Object[] { stamina, charge, strong, wide, weapon })
                EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            // ── 替身大劍 ──
            var controllerSo = new SerializedObject(player);
            var visual = controllerSo.FindProperty("visualRoot").objectReferenceValue as Transform;
            if (visual == null) visual = player.transform;

            var old = visual.Find("WeaponPivot");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            var pivot = new GameObject("WeaponPivot").transform;
            Undo.RegisterCreatedObjectUndo(pivot.gameObject, "Setup Greatsword");
            pivot.SetParent(visual, false);
            // Visual 原點在膠囊中心（離地 1m），Pivot 放在右肩
            pivot.localPosition = new Vector3(0.38f, 0.4f, -0.05f);

            // 劍身 / 護手 / 握柄：程式產生的大劍網格（取代原本的三個 Cube）
            GreatswordMeshFactory.ApplyTo(pivot);
            var blade = pivot.Find("Blade").gameObject;

            var driver = pivot.gameObject.AddComponent<WeaponPoseDriver>();
            var driverSo = new SerializedObject(driver);
            driverSo.FindProperty("bladeRenderer").objectReferenceValue = blade.GetComponent<Renderer>();
            driverSo.ApplyModifiedPropertiesWithoutUndo();

            // 納刀姿勢（編輯器中也看得到）
            pivot.localRotation = Quaternion.Euler(135f, 0f, 0f);

            // ── 指定給 PlayerController ──
            controllerSo.Update();
            controllerSo.FindProperty("staminaConfig").objectReferenceValue = stamina;
            controllerSo.FindProperty("weapon").objectReferenceValue = weapon;
            controllerSo.FindProperty("weaponPose").objectReferenceValue = driver;
            controllerSo.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
        }

        // ───── 預設招式數值（暫定，之後依手感調整）─────

        static void ConfigureChargeSlash(AttackActionSO a)
        {
            a.actionId = "GS_ChargeSlash";
            a.animStateName = "GS_ChargeSlash_Release";
            a.duration = 1.1f;
            a.windupDuration = 0.35f;
            a.rotationLockNormalized = 0.05f;
            a.motionValue = 48f;
            a.hitReaction = HitReactionType.Flinch;
            a.damageType = DamageType.Sever;
            a.staminaCost = 0f;

            a.isChargeable = true;
            a.chargeLevels = new[]
            {
                new ChargeLevelData(0.00f, 1.00f, 0.05f),
                new ChargeLevelData(0.55f, 1.35f, 0.07f),
                new ChargeLevelData(1.10f, 1.85f, 0.10f, HitReactionType.Knockback),
                new ChargeLevelData(1.65f, 2.30f, 0.16f, HitReactionType.Knockback),
            };
            a.overchargeGrace = 0.4f;
            a.overchargeFallbackLevel = 2;
            a.overchargeRecoveryPenalty = 0.3f;
            a.maxHoldTime = 3f;
            a.canDodgeWhileCharging = true;
            a.chargeTurnSpeed = 90f;

            a.cancelWindows = new[]
            {
                new CancelWindow(0.55f, 1f, CommandMask.Dodge | CommandMask.Special | CommandMask.Sheathe),
            };

            a.stepDistance = 0.5f;
            a.stepStart = 0f;
            a.stepEnd = 0.15f;

            a.placeholderSwing = new PlaceholderSwing
            {
                windupEuler = new Vector3(-120f, 0f, 0f),
                endEuler = new Vector3(65f, 0f, 0f),
                swingStart = 0f,
                swingEnd = 0.15f,
            };
        }

        static void ConfigureStrongChargeSlash(AttackActionSO a)
        {
            ConfigureChargeSlash(a);
            a.actionId = "GS_StrongChargeSlash";
            a.animStateName = "GS_StrongChargeSlash_Release";
            a.duration = 1.25f;
            a.windupDuration = 0.3f;
            a.motionValue = 52f;
            a.chargeLevels = new[]
            {
                new ChargeLevelData(0.00f, 1.00f, 0.06f),
                new ChargeLevelData(0.55f, 1.40f, 0.08f),
                new ChargeLevelData(1.10f, 1.95f, 0.12f, HitReactionType.Knockback),
                new ChargeLevelData(1.65f, 2.50f, 0.18f, HitReactionType.Knockdown),
            };
            a.cancelWindows = new[]
            {
                new CancelWindow(0.6f, 1f, CommandMask.Dodge | CommandMask.Special),
            };
            a.placeholderSwing = new PlaceholderSwing
            {
                windupEuler = new Vector3(-130f, 0f, -20f),
                endEuler = new Vector3(70f, 0f, 15f),
                swingStart = 0f,
                swingEnd = 0.14f,
            };
        }

        static void ConfigureWideSlash(AttackActionSO a)
        {
            a.actionId = "GS_WideSlash";
            a.animStateName = "GS_WideSlash";
            a.duration = 0.95f;
            a.windupDuration = 0f;
            a.rotationLockNormalized = 0.15f;
            a.motionValue = 38f;
            a.hitReaction = HitReactionType.Flinch;
            a.damageType = DamageType.Sever;
            a.staminaCost = 0f;
            a.isChargeable = false;
            a.chargeLevels = System.Array.Empty<ChargeLevelData>();
            a.hitstopDuration = 0.06f;

            a.cancelWindows = new[]
            {
                new CancelWindow(0.5f, 1f, CommandMask.Attack | CommandMask.Dodge),
            };

            a.stepDistance = 0.6f;
            a.stepStart = 0.05f;
            a.stepEnd = 0.3f;

            a.placeholderSwing = new PlaceholderSwing
            {
                windupEuler = new Vector3(10f, 110f, 0f),
                endEuler = new Vector3(15f, -85f, 0f),
                swingStart = 0.18f,
                swingEnd = 0.38f,
            };
        }
    }
}
