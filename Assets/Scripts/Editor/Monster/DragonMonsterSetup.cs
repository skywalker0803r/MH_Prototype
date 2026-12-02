using System.Collections.Generic;
using System.IO;
using System.Linq;
using MH.CameraSystem;
using MH.Combat;
using MH.Data;
using MH.Monster;
using MH.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Monster ▸ Spawn Dragon: Nightmare / Terror Bringer
    /// 把 Asset Store「Dragon for Boss Monster : HP」（Assets/FourEvilDragonsHP）的龍接成可狩獵的怪物：
    ///   1. 動畫匯入：移動 / 倒地類設為 Loop，攻擊 / 受擊 / 死亡不 Loop
    ///   2. 材質：Built-in Standard → URP Lit（複製一份，不改原素材）
    ///   3. 資料：MonsterData、各招 MonsterAttack、MonsterAnimationSet（自動偵測每招出手區間，招式時間 = 動畫原速）
    ///   4. Animator Controller（Locomotion BlendTree + 各招狀態，無轉換線）
    ///   5. 場景：放大到怪物尺寸、依骨骼建立部位 Hurtbox 與攻擊判定（WeaponTracer）
    /// 資產只在第一次建立時寫入預設值；重複執行會保留你調過的數值，只重建場景物件。
    /// </summary>
    public static class DragonMonsterSetup
    {
        const string PackRoot = "Assets/FourEvilDragonsHP";

        // ───── 預設組 ─────

        class AttackPreset
        {
            public string Id, Clip, Tracers;
            public MonsterAttackType Type;
            public float MinRange, MaxRange, MinAngle, MaxAngle, Weight, Cooldown;
            public float Damage, MoveSpeed, Spin, ChargeActive;
            public HitReactionType Reaction;
            public bool Sphere, UseRun;
            public Vector3 SphereOffset;   // 以「模型長度」為單位
            public float SphereRadius;     // 以「模型長度」為單位
        }

        class PartPreset
        {
            public string Id, BreakName;
            public float Hitzone, Flinch, Break;
            public bool Weak, Topple;
        }

        class DragonPreset
        {
            public string Key, DisplayName, AnimFolder, Prefab;
            public string Idle, Walk, Run, Flinch, Down, Die, Roar;
            public string[] HeadChain, BodyChain, TailChain;
            public string[] FrontLimbKeys, BackLimbKeys;
            public string FrontPartId;
            public float TargetLength, MaxHealth, WalkSpeed, RunSpeed;
            public AttackPreset[] Attacks;
            public PartPreset[] Parts;
            public Vector3 SpawnPosition;
            public float SpawnYaw;
        }

        static readonly DragonPreset Nightmare = new()
        {
            Key = "Nightmare", DisplayName = "夢魘角龍",
            AnimFolder = "Animations/DragonNightMare", Prefab = "Prefab/DragonNightmare/Green.prefab",
            Idle = "idle01", Walk = "walk", Run = "run", Flinch = "getHit", Down = "Sleep", Die = "die", Roar = "scream",
            HeadChain = new[] { "Neck02", "Head", "UpperHead02" },
            BodyChain = new[] { "Spine01", "Spine02", "Chest", "Neck01" },
            TailChain = new[] { "Tail01", "Tail02", "Tail03", "Tail04" },
            FrontLimbKeys = new[] { "UpperArm" }, BackLimbKeys = new[] { "UpperLeg", "UpperReg" },
            FrontPartId = "LegFront",
            TargetLength = 9f, MaxHealth = 3200f, WalkSpeed = 3f, RunSpeed = 7f,
            SpawnPosition = new Vector3(-10f, 0f, 24f), SpawnYaw = 160f,
            Attacks = new[]
            {
                new AttackPreset { Id = "NM_Bite", Clip = "Basic Attack", Type = MonsterAttackType.Bite, Tracers = "Head",
                    MinRange = 0f, MaxRange = 6f, MinAngle = 0f, MaxAngle = 35f, Weight = 3f, Cooldown = 2.5f,
                    Damage = 28f, MoveSpeed = 3f, Reaction = HitReactionType.Knockback },
                new AttackPreset { Id = "NM_Claw", Clip = "Claw Attack", Type = MonsterAttackType.Bite, Tracers = "LimbL,LimbR",
                    MinRange = 0f, MaxRange = 6.5f, MinAngle = 0f, MaxAngle = 80f, Weight = 2f, Cooldown = 4f,
                    Damage = 32f, Reaction = HitReactionType.Knockdown },
                new AttackPreset { Id = "NM_HornCharge", Clip = "Horn Attack", Type = MonsterAttackType.Charge, Tracers = "Head,Body",
                    MinRange = 8f, MaxRange = 26f, MinAngle = 0f, MaxAngle = 25f, Weight = 2f, Cooldown = 7f,
                    Damage = 40f, MoveSpeed = 13f, ChargeActive = 1.3f, UseRun = true, Reaction = HitReactionType.Knockdown },
                new AttackPreset { Id = "NM_TailSweep", Clip = "Claw Attack", Type = MonsterAttackType.TailSpin, Tracers = "Tail",
                    MinRange = 0f, MaxRange = 8f, MinAngle = 100f, MaxAngle = 180f, Weight = 2f, Cooldown = 5f,
                    Damage = 30f, Spin = 300f, Reaction = HitReactionType.Knockdown },
            },
            Parts = new[]
            {
                new PartPreset { Id = "Head", Hitzone = 70f, Weak = true, Flinch = 180f, Break = 420f, BreakName = "角" },
                new PartPreset { Id = "Body", Hitzone = 40f, Flinch = 360f },
                new PartPreset { Id = "Tail", Hitzone = 35f, Flinch = 220f, Break = 380f, BreakName = "尾巴" },
                new PartPreset { Id = "LegFront", Hitzone = 45f, Flinch = 260f, Topple = true },
                new PartPreset { Id = "LegBack", Hitzone = 45f, Flinch = 260f, Topple = true },
            },
        };

        static readonly DragonPreset TerrorBringer = new()
        {
            Key = "TerrorBringer", DisplayName = "恐懼飛龍",
            AnimFolder = "Animations/DragonTerrorBringer", Prefab = "Prefab/DragonTerrorBringer/Red.prefab",
            Idle = "idle01", Walk = "walk", Run = "Run", Flinch = "GetHit", Down = "sleep", Die = "die", Roar = "scream",
            HeadChain = new[] { "Neck3", "Head", "UpperHead2" },
            BodyChain = new[] { "Spine1", "Spine2", "Chest", "Neck1" },
            TailChain = new[] { "Tail1", "Tail2", "Tail3", "Tail4", "Tail5" },
            FrontLimbKeys = new[] { "Wing1" }, BackLimbKeys = new[] { "UpperLeg" },
            FrontPartId = "Wing",
            TargetLength = 9f, MaxHealth = 3200f, WalkSpeed = 3f, RunSpeed = 7f,
            SpawnPosition = new Vector3(-12f, 0f, 22f), SpawnYaw = 150f,
            Attacks = new[]
            {
                new AttackPreset { Id = "TB_Bite", Clip = "Basic Attack", Type = MonsterAttackType.Bite, Tracers = "Head",
                    MinRange = 0f, MaxRange = 6f, MinAngle = 0f, MaxAngle = 35f, Weight = 3f, Cooldown = 2.5f,
                    Damage = 28f, MoveSpeed = 3f, Reaction = HitReactionType.Knockback },
                new AttackPreset { Id = "TB_WingClaw", Clip = "AttackWingClaw", Type = MonsterAttackType.Bite, Tracers = "LimbL,LimbR",
                    MinRange = 0f, MaxRange = 7f, MinAngle = 0f, MaxAngle = 90f, Weight = 2f, Cooldown = 4f,
                    Damage = 30f, Reaction = HitReactionType.Knockdown },
                new AttackPreset { Id = "TB_FlameBreath", Clip = "Flame Attack", Type = MonsterAttackType.Bite, Sphere = true,
                    SphereOffset = new Vector3(0f, 0.15f, 0.75f), SphereRadius = 0.35f,
                    MinRange = 4f, MaxRange = 15f, MinAngle = 0f, MaxAngle = 30f, Weight = 2f, Cooldown = 7f,
                    Damage = 38f, Reaction = HitReactionType.Knockdown },
                new AttackPreset { Id = "TB_TailSweep", Clip = "AttackWingClaw", Type = MonsterAttackType.TailSpin, Tracers = "Tail",
                    MinRange = 0f, MaxRange = 8f, MinAngle = 100f, MaxAngle = 180f, Weight = 2f, Cooldown = 5f,
                    Damage = 30f, Spin = 300f, Reaction = HitReactionType.Knockdown },
            },
            Parts = new[]
            {
                new PartPreset { Id = "Head", Hitzone = 70f, Weak = true, Flinch = 180f, Break = 420f, BreakName = "頭部" },
                new PartPreset { Id = "Body", Hitzone = 40f, Flinch = 360f },
                new PartPreset { Id = "Tail", Hitzone = 35f, Flinch = 220f, Break = 380f, BreakName = "尾巴" },
                new PartPreset { Id = "Wing", Hitzone = 50f, Flinch = 240f, Break = 400f, BreakName = "翼爪" },
                new PartPreset { Id = "LegBack", Hitzone = 45f, Flinch = 260f, Topple = true },
            },
        };

        [MenuItem("MH/Monster/Spawn Dragon: Nightmare（夢魘角龍）", priority = 200)]
        static void SpawnNightmare() => Spawn(Nightmare);

        [MenuItem("MH/Monster/Spawn Dragon: Terror Bringer（恐懼飛龍）", priority = 201)]
        static void SpawnTerrorBringer() => Spawn(TerrorBringer);

        /// <summary>Day 1 重建測試場景時使用：有龍素材包就生成有模型的夢魘角龍，回傳 null 表示素材包不存在。</summary>
        public static GameObject TrySpawnNightmare()
        {
            if (!AssetDatabase.IsValidFolder(PackRoot)) return null;
            return Spawn(Nightmare);
        }

        /// <summary>把 Day 7 的方塊岩顎龍換成有美術模型的夢魘角龍（綠色），放在原本的位置。</summary>
        [MenuItem("MH/Monster/Replace Box Rockjaw → Dragon Model（方塊岩顎龍換成龍模型）", priority = 202)]
        static void ReplaceRockjaw()
        {
            var rockjaw = GameObject.Find("Rockjaw");
            if (rockjaw == null)
            {
                EditorUtility.DisplayDialog("MH", "場景中找不到方塊岩顎龍（Rockjaw）。", "OK");
                return;
            }
            Vector3 pos = rockjaw.transform.position;
            Quaternion rot = rockjaw.transform.rotation;
            bool hadNightmare = GameObject.Find(Nightmare.Key) != null;

            Undo.DestroyObjectImmediate(rockjaw);
            if (hadNightmare)
            {
                Debug.Log("[MH] 已移除方塊岩顎龍（場景裡已經有夢魘角龍了）。");
                return;
            }

            var go = Spawn(Nightmare);
            if (go == null) return;
            go.transform.SetPositionAndRotation(pos, rot);
            EditorSceneManager.MarkSceneDirty(go.scene);
            Debug.Log("[MH] 方塊岩顎龍已換成夢魘角龍（綠色龍模型），位置不變。");
        }

        static string DataFolder(DragonPreset p) => $"Assets/Data/Monsters/{p.Key}";
        static string ControllerPath(DragonPreset p) => $"Assets/Animations/Monsters/{p.Key}.controller";

        static GameObject Spawn(DragonPreset preset)
        {
            if (!AssetDatabase.IsValidFolder(PackRoot))
            {
                EditorUtility.DisplayDialog("MH", "找不到 Assets/FourEvilDragonsHP。\n請先從 Package Manager 匯入「Dragon for Boss Monster : HP」。", "OK");
                return null;
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackRoot}/{preset.Prefab}");
            if (prefab == null)
            {
                EditorUtility.DisplayDialog("MH", $"找不到 {preset.Prefab}。", "OK");
                return null;
            }

            try
            {
                EditorUtility.DisplayProgressBar("MH ▸ Spawn Dragon", "動畫匯入設定…", 0.1f);
                FixLoopSettings(preset);

                EditorUtility.DisplayProgressBar("MH ▸ Spawn Dragon", "建立資料…", 0.35f);
                var clips = LoadClips(preset);
                var data = SetupData(preset, clips, out var animSet);

                EditorUtility.DisplayProgressBar("MH ▸ Spawn Dragon", "產生 Animator…", 0.6f);
                var controller = BuildController(preset, animSet);

                EditorUtility.DisplayProgressBar("MH ▸ Spawn Dragon", "建立場景物件…", 0.8f);
                var go = BuildSceneObject(preset, prefab, data, animSet, controller);

                Selection.activeGameObject = go;
                EditorSceneManager.MarkSceneDirty(go.scene);
                Debug.Log($"[MH] 已生成 {preset.DisplayName}（{preset.Key}）。資料在 {DataFolder(preset)}。按 Play，靠近後牠會咆哮。");
                return go;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ───── 1. 動畫匯入 ─────

        static bool IsLoopClip(string name)
        {
            var n = name.ToLowerInvariant();
            return n.Contains("idle") || n.Contains("walk") || n.Contains("run") || n.Contains("sleep")
                   || n.Contains("fly") || n.Contains("glide") || n.Contains("float");
        }

        static void FixLoopSettings(DragonPreset p)
        {
            string folder = $"{PackRoot}/{p.AnimFolder}";
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) continue;

                var clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
                if (clips == null || clips.Length == 0) continue;

                bool loop = IsLoopClip(Path.GetFileNameWithoutExtension(path));
                bool changed = false;
                foreach (var c in clips)
                {
                    if (c.loopTime != loop) { c.loopTime = loop; changed = true; }
                }
                if (!changed) continue;

                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }

        static Dictionary<string, AnimationClip> LoadClips(DragonPreset p)
        {
            var result = new Dictionary<string, AnimationClip>(System.StringComparer.OrdinalIgnoreCase);
            string folder = $"{PackRoot}/{p.AnimFolder}";
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                    .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                if (clip != null) result[Path.GetFileNameWithoutExtension(path)] = clip;
            }
            return result;
        }

        static AnimationClip Clip(Dictionary<string, AnimationClip> clips, string name)
            => name != null && clips.TryGetValue(name, out var c) ? c : null;

        // ───── 2 + 3. 資料 ─────

        static MonsterDataSO SetupData(DragonPreset p, Dictionary<string, AnimationClip> clips, out MonsterAnimationSetSO set)
        {
            string folder = DataFolder(p);
            var data = EditorAssetUtil.LoadOrCreate<MonsterDataSO>(folder, $"{p.Key}_Data", out bool newData);
            set = EditorAssetUtil.LoadOrCreate<MonsterAnimationSetSO>(folder, $"{p.Key}_Animations", out bool newSet);

            if (newData)
            {
                data.displayName = p.DisplayName;
                data.maxHealth = p.MaxHealth;
                data.walkSpeed = p.WalkSpeed;
                data.runSpeed = p.RunSpeed;
                data.stopDistance = 4.5f;
                data.parts = p.Parts.Select(x => new MonsterPartData
                {
                    partId = x.Id, flinchThreshold = x.Flinch, breakThreshold = x.Break, topple = x.Topple, breakName = x.BreakName,
                }).ToArray();
            }

            if (newSet)
            {
                set.idle = Clip(clips, p.Idle);
                set.walk = Clip(clips, p.Walk);
                set.run = Clip(clips, p.Run);
                set.flinch = Clip(clips, p.Flinch);
                set.down = Clip(clips, p.Down);
                set.die = Clip(clips, p.Die);
                set.walkAnimSpeed = p.WalkSpeed;
                set.runAnimSpeed = p.RunSpeed;
            }

            var entries = (set.attacks ?? new MonsterAttackAnimEntry[0]).ToList();
            var attacks = new List<MonsterAttackSO>();

            foreach (var ap in p.Attacks)
            {
                var attack = EditorAssetUtil.LoadOrCreate<MonsterAttackSO>(folder, ap.Id, out bool isNew);
                var clip = Clip(clips, ap.Clip);
                attacks.Add(attack);

                int idx = entries.FindIndex(e => e.attack == attack);
                var entry = idx >= 0 ? entries[idx] : new MonsterAttackAnimEntry { attack = attack, clip = clip, useRunDuringActive = ap.UseRun };
                if (entry.clip == null) entry.clip = clip;

                // 偵測出手區間（尚未設定時）
                if (entry.clip != null && entry.hitEnd <= 0f) DetectHit(ref entry);

                if (isNew) ConfigureAttack(attack, ap, entry, p);

                if (idx >= 0) entries[idx] = entry;
                else entries.Add(entry);
            }

            // 咆哮
            var roar = EditorAssetUtil.LoadOrCreate<MonsterAttackSO>(folder, $"{p.Key}_Roar", out bool newRoar);
            {
                int idx = entries.FindIndex(e => e.attack == roar);
                var entry = idx >= 0 ? entries[idx] : new MonsterAttackAnimEntry { attack = roar, clip = Clip(clips, p.Roar) };
                if (entry.clip != null && entry.hitEnd <= 0f) DetectHit(ref entry);
                if (newRoar)
                {
                    var rp = new AttackPreset
                    {
                        Id = $"{p.Key}_Roar", Type = MonsterAttackType.Roar, Sphere = true,
                        SphereOffset = new Vector3(0f, 0.15f, 0f), SphereRadius = 1.1f,
                        MaxRange = 999f, MaxAngle = 180f, Damage = 0f, Reaction = HitReactionType.Flinch,
                    };
                    ConfigureAttack(roar, rp, entry, p);
                    roar.canBeFlinched = false;
                    roar.weight = 0f;
                    roar.hitstop = 0f;
                    roar.cameraShake = 0.8f;
                }
                if (idx >= 0) entries[idx] = entry;
                else entries.Add(entry);
            }

            set.attacks = entries.ToArray();
            if (data.attacks == null || data.attacks.Length == 0) data.attacks = attacks.ToArray();
            if (data.roar == null) data.roar = roar;

            EditorUtility.SetDirty(data);
            EditorUtility.SetDirty(set);
            foreach (var a in attacks) EditorUtility.SetDirty(a);
            EditorUtility.SetDirty(roar);
            AssetDatabase.SaveAssets();
            return data;
        }

        static void DetectHit(ref MonsterAttackAnimEntry entry)
        {
            var swings = SwingDetector.Detect(entry.clip);
            if (swings.Count == 0)
            {
                entry.hitStart = 0.4f;
                entry.hitEnd = 0.6f;
                return;
            }
            var best = swings.OrderByDescending(s => s.Strength).First();
            entry.hitStart = best.HitStart;
            entry.hitEnd = Mathf.Max(best.HitEnd, best.HitStart + 0.05f);
        }

        /// <summary>預設數值；時間軸 = 動畫原速（預備 = 0 ~ hitStart、出手 = hitStart ~ hitEnd、收招 = 剩下）。</summary>
        static void ConfigureAttack(MonsterAttackSO a, AttackPreset ap, MonsterAttackAnimEntry entry, DragonPreset p)
        {
            a.attackId = ap.Id;
            a.type = ap.Type;
            a.minRange = ap.MinRange; a.maxRange = ap.MaxRange;
            a.minAngle = ap.MinAngle; a.maxAngle = ap.MaxAngle;
            a.weight = ap.Weight;
            a.cooldown = ap.Cooldown;
            a.damage = ap.Damage;
            a.reaction = ap.Reaction;
            a.moveSpeed = ap.MoveSpeed;
            a.spinDegrees = ap.Spin;
            a.hitstop = ap.Damage > 0f ? 0.08f : 0f;
            a.cameraShake = ap.Type == MonsterAttackType.Charge ? 0.6f : 0.35f;
            a.canBeFlinched = true;
            a.trackTargetDuringWindup = true;

            if (ap.Sphere)
            {
                a.hitShape = MonsterHitShape.Sphere;
                a.sphereOffset = ap.SphereOffset * p.TargetLength;
                a.sphereRadius = ap.SphereRadius * p.TargetLength;
            }
            else
            {
                a.hitShape = MonsterHitShape.Tracer;
                a.tracerName = ap.Tracers;
            }

            float len = entry.clip != null ? entry.clip.length : 2f;
            float h0 = entry.SafeHitStart, h1 = entry.SafeHitEnd;
            a.windup = Mathf.Max(0.2f, h0 * len);
            a.active = ap.ChargeActive > 0f ? ap.ChargeActive : Mathf.Max(0.12f, (h1 - h0) * len);
            a.recover = Mathf.Max(0.4f, (1f - h1) * len);
        }

        // ───── 4. Animator ─────

        static AnimatorController BuildController(DragonPreset p, MonsterAnimationSetSO set)
        {
            string path = ControllerPath(p);
            EditorAssetUtil.EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            else
            {
                var old = controller.layers[0].stateMachine;
                foreach (var s in old.states) old.RemoveState(s.state);
                controller.parameters = new AnimatorControllerParameter[0];
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (obj is BlendTree) Object.DestroyImmediate(obj, true);
            }

            controller.AddParameter(MonsterAnimator.SpeedParam, AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = MonsterAnimator.ActionSpeedParam, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });

            var sm = controller.layers[0].stateMachine;

            var loco = controller.CreateBlendTreeInController(MonsterAnimator.LocomotionState, out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = MonsterAnimator.SpeedParam;
            tree.useAutomaticThresholds = false;
            if (set.idle != null) tree.AddChild(set.idle, 0f);
            if (set.walk != null) tree.AddChild(set.walk, set.walkAnimSpeed);
            if (set.run != null) tree.AddChild(set.run, set.runAnimSpeed);
            sm.defaultState = loco;

            AddState(sm, MonsterAnimator.FlinchState, set.flinch);
            AddState(sm, MonsterAnimator.DownState, set.down);
            AddState(sm, MonsterAnimator.DieState, set.die);
            foreach (var e in set.attacks)
                if (e.attack != null && e.clip != null) AddState(sm, e.attack.attackId, e.clip);

            var states = sm.states;
            for (int i = 0; i < states.Length; i++) states[i].position = new Vector3(250f + (i % 4) * 230f, 60f + (i / 4) * 70f, 0f);
            sm.states = states;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        static void AddState(AnimatorStateMachine sm, string name, AnimationClip clip)
        {
            if (clip == null || sm.states.Any(s => s.state.name == name)) return;
            var st = sm.AddState(name);
            st.motion = clip;
            st.speedParameterActive = true;
            st.speedParameter = MonsterAnimator.ActionSpeedParam;
        }

        // ───── 5. 場景物件 ─────

        static GameObject BuildSceneObject(DragonPreset p, GameObject prefab, MonsterDataSO data,
                                           MonsterAnimationSetSO set, AnimatorController controller)
        {
            int playerHurt = EditorAssetUtil.EnsureLayer("PlayerHurtbox");
            int enemyHurt = EditorAssetUtil.EnsureLayer("EnemyHurtbox");
            LayerMask playerMask = playerHurt >= 0 ? (LayerMask)(1 << playerHurt) : (LayerMask)~0;

            Vector3 position = p.SpawnPosition;
            Quaternion rotation = Quaternion.Euler(0f, p.SpawnYaw, 0f);
            Transform parent = null;

            var old = GameObject.Find(p.Key);
            if (old != null)
            {
                position = new Vector3(old.transform.position.x, 0f, old.transform.position.z);
                rotation = old.transform.rotation;
                parent = old.transform.parent;
                Undo.DestroyObjectImmediate(old);
            }
            else
            {
                var root = GameObject.Find("[Day1 Test]");
                if (root != null) parent = root.transform;
            }

            var go = new GameObject(p.Key);
            Undo.RegisterCreatedObjectUndo(go, "Spawn Dragon");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.identity);

            // ── 模型 ──
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            model.name = "Model";
            model.transform.SetParent(go.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            var bounds = ComputeBounds(model);
            float length = Mathf.Max(bounds.size.x, bounds.size.z, 0.01f);
            float scale = p.TargetLength / length;
            model.transform.localScale = Vector3.one * scale;
            bounds = ComputeBounds(model);
            // 腳底貼地
            model.transform.position += Vector3.up * (go.transform.position.y - bounds.min.y);
            bounds = ComputeBounds(model);
            float height = bounds.size.y;
            float unit = Mathf.Max(height, 0.5f);

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            ConvertMaterials(model, DataFolder(p) + "/Materials");

            // ── 骨骼 ──
            var rootBone = FindDeep(model.transform, "Root");
            var head = Chain(model.transform, p.HeadChain);
            var body = Chain(model.transform, p.BodyChain);
            var tail = Chain(model.transform, p.TailChain);
            var front = LimbChains(model.transform, p.FrontLimbKeys, 3);
            var back = LimbChains(model.transform, p.BackLimbKeys, 3);

            var hitzones = p.Parts.ToDictionary(x => x.Id, x => x);
            PartPreset Part(string id) => hitzones.TryGetValue(id, out var x) ? x : new PartPreset { Id = id, Hitzone = 45f };

            SegmentHurtboxes(head, unit * 0.22f, Part("Head"), enemyHurt);
            SegmentHurtboxes(body, unit * 0.42f, Part("Body"), enemyHurt);
            SegmentHurtboxes(tail, unit * 0.16f, Part("Tail"), enemyHurt);
            foreach (var limb in front) SegmentHurtboxes(limb, unit * 0.14f, Part(p.FrontPartId), enemyHurt);
            foreach (var limb in back) SegmentHurtboxes(limb, unit * 0.15f, Part("LegBack"), enemyHurt);

            // ── 攻擊判定 ──
            var named = new List<(string, WeaponTracer)>();
            if (head.Count >= 2) named.Add(("Head", Tracer(head, unit * 0.3f, playerMask)));
            if (body.Count >= 2) named.Add(("Body", Tracer(body, unit * 0.55f, playerMask)));
            if (tail.Count >= 2) named.Add(("Tail", Tracer(tail, unit * 0.22f, playerMask)));
            foreach (var limb in front)
            {
                if (limb.Count < 2) continue;
                bool right = go.transform.InverseTransformPoint(limb[0].position).x > 0f;
                named.Add((right ? "LimbR" : "LimbL", Tracer(limb, unit * 0.2f, playerMask)));
            }

            // ── 根物件元件 ──
            go.transform.rotation = rotation;

            var cc = go.AddComponent<CharacterController>();
            float radius = Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * 0.32f, 0.8f, 3f);
            cc.radius = radius;
            cc.height = Mathf.Max(height * 0.85f, radius * 2f + 0.1f);
            cc.center = new Vector3(0f, cc.height * 0.5f, 0f);
            cc.stepOffset = 0.5f;

            var receiver = go.AddComponent<DamageReceiver>();
            var rso = new SerializedObject(receiver);
            rso.FindProperty("maxHealth").floatValue = data.maxHealth;
            rso.FindProperty("autoRefill").boolValue = false;
            rso.ApplyModifiedPropertiesWithoutUndo();

            go.AddComponent<MonsterMotor>();

            var ma = go.AddComponent<MonsterAnimator>();
            var maso = new SerializedObject(ma);
            maso.FindProperty("animator").objectReferenceValue = animator;
            maso.FindProperty("animationSet").objectReferenceValue = set;
            maso.FindProperty("rootBone").objectReferenceValue = rootBone;
            maso.ApplyModifiedPropertiesWithoutUndo();

            var mc = go.AddComponent<MonsterController>();
            var cso = new SerializedObject(mc);
            cso.FindProperty("data").objectReferenceValue = data;
            cso.FindProperty("monsterAnimator").objectReferenceValue = ma;
            cso.FindProperty("targetMask").intValue = playerMask.value;
            var tp = cso.FindProperty("tracers");
            tp.arraySize = named.Count;
            for (int i = 0; i < named.Count; i++)
            {
                var el = tp.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("name").stringValue = named[i].Item1;
                el.FindPropertyRelative("tracer").objectReferenceValue = named[i].Item2;
            }
            cso.ApplyModifiedPropertiesWithoutUndo();

            var lockOn = go.AddComponent<LockOnTarget>();
            var lso = new SerializedObject(lockOn);
            lso.FindProperty("lockPointOffset").vector3Value = new Vector3(0f, height * 0.6f, 0f);
            lso.ApplyModifiedPropertiesWithoutUndo();

            var hud = go.AddComponent<MonsterDebugHUD>();
            var hso = new SerializedObject(hud);
            hso.FindProperty("top").floatValue = 370f;
            hso.ApplyModifiedPropertiesWithoutUndo();

            // Renderer.bounds 對蒙皮網格不準（模型會浮空）：改用待機動畫的實際網格貼地
            var monsterAnimator = go.GetComponent<MonsterAnimator>();
            if (monsterAnimator != null && MonsterGrounding.Align(monsterAnimator, out string groundLog)) Debug.Log(groundLog);

            Debug.Log($"[MH] {p.DisplayName}：模型縮放 ×{scale:F2}（長 {p.TargetLength} m、高 {height:F1} m）" +
                      $"，部位 Hurtbox：頭 {head.Count - 1}、身體 {body.Count - 1}、尾 {tail.Count - 1}、前肢 {front.Count}、後腳 {back.Count}" +
                      $"，攻擊判定：{string.Join(", ", named.Select(n => n.Item1))}");
            return go;
        }

        static Bounds ComputeBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        static List<Transform> Chain(Transform root, string[] names)
        {
            var list = new List<Transform>();
            foreach (var n in names)
            {
                var t = FindDeep(root, n);
                if (t != null) list.Add(t);
            }
            return list;
        }

        /// <summary>找出所有名稱含 key、且父物件不含 key 的骨骼（= 每條肢體的起點），再沿最大的子骨骼往下走 depth 節。</summary>
        static List<List<Transform>> LimbChains(Transform root, string[] keys, int depth)
        {
            var result = new List<List<Transform>>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!keys.Any(k => t.name.Contains(k))) continue;
                if (t.parent != null && keys.Any(k => t.parent.name.Contains(k))) continue;

                var chain = new List<Transform> { t };
                var cur = t;
                for (int i = 0; i < depth && cur.childCount > 0; i++)
                {
                    Transform next = null;
                    int best = -1;
                    foreach (Transform c in cur)
                    {
                        int n = c.GetComponentsInChildren<Transform>(true).Length;
                        if (n > best) { best = n; next = c; }
                    }
                    if (next == null) break;
                    chain.Add(next);
                    cur = next;
                }
                result.Add(chain);
            }
            return result;
        }

        static void SegmentHurtboxes(List<Transform> chain, float thickness, PartPreset part, int layer)
        {
            for (int i = 0; i + 1 < chain.Count; i++)
            {
                var a = chain[i];
                var b = chain[i + 1];
                Vector3 d = b.position - a.position;
                float len = d.magnitude;
                if (len < 0.05f) continue;

                var go = new GameObject($"Hurtbox_{part.Id}_{i}");
                go.transform.SetParent(a, true);
                go.transform.SetPositionAndRotation((a.position + b.position) * 0.5f, Quaternion.LookRotation(d / len));
                float s = Mathf.Max(0.0001f, go.transform.lossyScale.x);

                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(thickness, thickness, len + thickness * 0.5f) / s;

                var hb = go.AddComponent<Hurtbox>();
                var so = new SerializedObject(hb);
                so.FindProperty("partId").stringValue = part.Id;
                so.FindProperty("hitzone").floatValue = part.Hitzone;
                so.FindProperty("isWeakPoint").boolValue = part.Weak;
                so.ApplyModifiedPropertiesWithoutUndo();
                if (layer >= 0) go.layer = layer;
            }
        }

        static WeaponTracer Tracer(List<Transform> chain, float width, LayerMask mask)
        {
            var host = chain[0].gameObject;
            var tracer = host.AddComponent<WeaponTracer>();
            var so = new SerializedObject(tracer);
            var arr = so.FindProperty("tracePoints");
            arr.arraySize = chain.Count;
            for (int i = 0; i < chain.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = chain[i];
            so.FindProperty("hurtboxMask").intValue = mask.value;
            so.FindProperty("bladeWidth").floatValue = width;
            so.FindProperty("bladeThickness").floatValue = width;
            so.ApplyModifiedPropertiesWithoutUndo();
            return tracer;
        }

        /// <summary>Built-in（Standard / Legacy）材質 → URP Lit 複本，套到場景中的模型。原素材不修改。</summary>
        static void ConvertMaterials(GameObject model, string folder)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return;
            EditorAssetUtil.EnsureFolder(folder);

            var cache = new Dictionary<Material, Material>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null || src.shader == null || src.shader.name.StartsWith("Universal Render Pipeline")) continue;

                    if (!cache.TryGetValue(src, out var dst))
                    {
                        string path = $"{folder}/{src.name}_URP.mat";
                        dst = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (dst == null)
                        {
                            dst = new Material(lit) { name = src.name + "_URP" };
                            var tex = src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") : null;
                            if (tex != null) dst.SetTexture("_BaseMap", tex);
                            if (src.HasProperty("_Color")) dst.SetColor("_BaseColor", src.GetColor("_Color"));
                            if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
                            {
                                dst.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
                                dst.EnableKeyword("_NORMALMAP");
                            }
                            if (src.HasProperty("_EmissionMap") && src.GetTexture("_EmissionMap") != null)
                            {
                                dst.SetTexture("_EmissionMap", src.GetTexture("_EmissionMap"));
                                dst.SetColor("_EmissionColor", src.HasProperty("_EmissionColor") ? src.GetColor("_EmissionColor") : Color.white);
                                dst.EnableKeyword("_EMISSION");
                            }
                            dst.SetFloat("_Smoothness", 0.25f);
                            AssetDatabase.CreateAsset(dst, path);
                        }
                        cache[src] = dst;
                    }
                    mats[i] = dst;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
            AssetDatabase.SaveAssets();
        }
    }
}
