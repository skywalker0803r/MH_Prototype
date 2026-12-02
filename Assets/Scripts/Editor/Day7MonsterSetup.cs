using System.Collections.Generic;
using MH.CameraSystem;
using MH.Combat;
using MH.Data;
using MH.Monster;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Day 7 ▸ Spawn Monster（可重複執行）
    /// 建立原創方塊怪物「岩顎龍」：身體、脖子 + 頭（角）、兩節尾巴、四條腿，
    /// 各部位 Hurtbox（肉質不同）、頭 / 尾 / 身體的攻擊判定（WeaponTracer），以及資料資產：
    ///   Assets/Data/Monsters/Rockjaw/Rockjaw_Data + 咬擊 / 甩尾 / 衝撞 / 咆哮
    /// 資產只在第一次建立時寫入預設數值。
    /// </summary>
    public static class Day7MonsterSetup
    {
        const string Folder = "Assets/Data/Monsters/Rockjaw";
        const string MonsterName = "Rockjaw";

        static readonly Color SkinColor = new Color(0.36f, 0.42f, 0.33f);
        static readonly Color BellyColor = new Color(0.55f, 0.5f, 0.38f);
        static readonly Color HornColor = new Color(0.85f, 0.8f, 0.65f);

        [MenuItem("MH/Day 7/Spawn Monster")]
        public static void Spawn()
        {
            SpawnInScene();
            Debug.Log("[MH] 已生成岩顎龍。按 Play，靠近後牠會咆哮並開始追擊。F4 重生、F5 暫停 AI。");
        }

        public static GameObject SpawnInScene()
        {
            int playerHurt = EditorAssetUtil.EnsureLayer("PlayerHurtbox");
            int enemyHurt = EditorAssetUtil.EnsureLayer("EnemyHurtbox");
            LayerMask playerMask = playerHurt >= 0 ? (LayerMask)(1 << playerHurt) : (LayerMask)~0;

            var data = SetupAssets();

            Vector3 position = new Vector3(10f, 0f, 22f);
            Quaternion rotation = Quaternion.Euler(0f, 200f, 0f);
            Transform parent = null;

            var old = GameObject.Find(MonsterName);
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

            var monster = new GameObject(MonsterName);
            Undo.RegisterCreatedObjectUndo(monster, "Spawn Monster");
            monster.transform.SetParent(parent, false);
            monster.transform.SetPositionAndRotation(position, rotation);

            var cc = monster.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1.6f, 0f);
            cc.height = 3.2f;
            cc.radius = 1.4f;
            cc.stepOffset = 0.5f;
            cc.skinWidth = 0.08f;

            // ── 外型 ──
            var visual = Child(monster.transform, "Visual", Vector3.zero);

            var body = Box(visual, "Body", new Vector3(0f, 1.9f, 0f), new Vector3(2.2f, 1.5f, 3.4f), SkinColor);
            Box(visual, "Belly", new Vector3(0f, 1.35f, 0.1f), new Vector3(1.8f, 0.5f, 2.8f), BellyColor);

            var neck = Child(visual, "NeckPivot", new Vector3(0f, 2.3f, 1.6f));
            Box(neck, "Neck", new Vector3(0f, 0f, 0.5f), new Vector3(0.85f, 0.85f, 1.1f), SkinColor);
            Box(neck, "Head", new Vector3(0f, 0.1f, 1.5f), new Vector3(1.1f, 0.9f, 1.4f), SkinColor);
            Box(neck, "Jaw", new Vector3(0f, -0.45f, 1.45f), new Vector3(0.9f, 0.3f, 1.15f), BellyColor);

            var horns = Child(neck, "Horns", new Vector3(0f, 0.55f, 1.1f));
            var hornL = Prim(PrimitiveType.Cylinder, horns, "Horn_L", new Vector3(0.38f, 0.2f, -0.1f), new Vector3(0.16f, 0.45f, 0.16f), HornColor);
            hornL.transform.localRotation = Quaternion.Euler(-35f, 0f, -12f);
            var hornR = Prim(PrimitiveType.Cylinder, horns, "Horn_R", new Vector3(-0.38f, 0.2f, -0.1f), new Vector3(0.16f, 0.45f, 0.16f), HornColor);
            hornR.transform.localRotation = Quaternion.Euler(-35f, 0f, 12f);

            var eyeL = Prim(PrimitiveType.Sphere, neck, "Eye_L", new Vector3(0.42f, 0.3f, 2.0f), Vector3.one * 0.18f, new Color(1f, 0.85f, 0.2f));
            var eyeR = Prim(PrimitiveType.Sphere, neck, "Eye_R", new Vector3(-0.42f, 0.3f, 2.0f), Vector3.one * 0.18f, new Color(1f, 0.85f, 0.2f));
            EnableEmission(eyeL);
            EnableEmission(eyeR);

            var tail1 = Child(visual, "TailPivot", new Vector3(0f, 2.0f, -1.7f));
            Box(tail1, "Tail1", new Vector3(0f, -0.1f, -1.0f), new Vector3(0.9f, 0.8f, 2.0f), SkinColor);
            var tail2 = Child(tail1, "Tail2Pivot", new Vector3(0f, -0.1f, -2.0f));
            Box(tail2, "Tail2", new Vector3(0f, -0.1f, -0.9f), new Vector3(0.55f, 0.5f, 1.8f), SkinColor);
            Box(tail2, "TailSpike", new Vector3(0f, 0.2f, -1.5f), new Vector3(0.12f, 0.45f, 0.5f), HornColor);

            var legs = new Transform[4];
            var legPos = new[]
            {
                new Vector3(0.95f, 1.4f, 1.0f), new Vector3(-0.95f, 1.4f, 1.0f),
                new Vector3(0.95f, 1.4f, -1.0f), new Vector3(-0.95f, 1.4f, -1.0f),
            };
            string[] legNames = { "Leg_FL", "Leg_FR", "Leg_BL", "Leg_BR" };
            for (int i = 0; i < 4; i++)
            {
                legs[i] = Child(visual, legNames[i] + "Pivot", legPos[i]);
                Box(legs[i], legNames[i], new Vector3(0f, -0.7f, 0f), new Vector3(0.55f, 1.4f, 0.65f), SkinColor);
            }

            // ── 受擊判定（Hurtbox，各部位肉質） ──
            Hurt(neck, "Hurtbox_Head", new Vector3(0f, 0f, 1.45f), new Vector3(1.25f, 1.35f, 1.7f), "Head", 70f, true, enemyHurt);
            Hurt(visual, "Hurtbox_Body", new Vector3(0f, 1.8f, 0f), new Vector3(2.35f, 1.7f, 3.5f), "Body", 40f, false, enemyHurt);
            Hurt(tail1, "Hurtbox_Tail1", new Vector3(0f, -0.1f, -1.0f), new Vector3(1.05f, 0.95f, 2.1f), "Tail", 35f, false, enemyHurt);
            Hurt(tail2, "Hurtbox_Tail2", new Vector3(0f, -0.1f, -0.9f), new Vector3(0.75f, 0.7f, 1.9f), "Tail", 35f, false, enemyHurt);
            for (int i = 0; i < 4; i++)
                Hurt(legs[i], "Hurtbox_" + legNames[i], new Vector3(0f, -0.7f, 0f), new Vector3(0.7f, 1.45f, 0.8f), i < 2 ? "LegFront" : "LegBack", 45f, false, enemyHurt);

            // ── 攻擊判定（WeaponTracer） ──
            var headTracer = Tracer(neck.gameObject, playerMask, 1.1f, 1.0f,
                Point(neck, "HeadTrace_0", new Vector3(0f, -0.1f, 0.8f)),
                Point(neck, "HeadTrace_1", new Vector3(0f, -0.1f, 1.5f)),
                Point(neck, "HeadTrace_2", new Vector3(0f, -0.1f, 2.25f)));

            var tailTracer = Tracer(tail1.gameObject, playerMask, 1.0f, 1.0f,
                Point(tail1, "TailTrace_0", new Vector3(0f, -0.1f, -0.3f)),
                Point(tail1, "TailTrace_1", new Vector3(0f, -0.1f, -1.6f)),
                Point(tail2, "TailTrace_2", new Vector3(0f, -0.1f, -0.6f)),
                Point(tail2, "TailTrace_3", new Vector3(0f, -0.1f, -1.75f)));

            var bodyTracer = Tracer(visual.gameObject, playerMask, 2.6f, 2.2f,
                Point(visual, "BodyTrace_0", new Vector3(0f, 1.6f, 2.4f)),
                Point(visual, "BodyTrace_1", new Vector3(0f, 1.6f, 0.4f)),
                Point(visual, "BodyTrace_2", new Vector3(0f, 1.6f, -1.6f)));

            // ── 元件 ──
            var receiver = monster.AddComponent<DamageReceiver>();
            var rso = new SerializedObject(receiver);
            rso.FindProperty("maxHealth").floatValue = data.maxHealth;
            rso.FindProperty("autoRefill").boolValue = false;
            rso.ApplyModifiedPropertiesWithoutUndo();

            monster.AddComponent<MonsterMotor>();

            var pose = monster.AddComponent<MonsterPoseDriver>();
            var pso = new SerializedObject(pose);
            pso.FindProperty("visual").objectReferenceValue = visual;
            pso.FindProperty("neck").objectReferenceValue = neck;
            pso.FindProperty("tail1").objectReferenceValue = tail1;
            pso.FindProperty("tail2").objectReferenceValue = tail2;
            var legsProp = pso.FindProperty("legs");
            legsProp.arraySize = 4;
            for (int i = 0; i < 4; i++) legsProp.GetArrayElementAtIndex(i).objectReferenceValue = legs[i];
            var eyesProp = pso.FindProperty("eyes");
            eyesProp.arraySize = 2;
            eyesProp.GetArrayElementAtIndex(0).objectReferenceValue = eyeL.GetComponent<Renderer>();
            eyesProp.GetArrayElementAtIndex(1).objectReferenceValue = eyeR.GetComponent<Renderer>();
            pso.ApplyModifiedPropertiesWithoutUndo();

            var controller = monster.AddComponent<MonsterController>();
            var cso = new SerializedObject(controller);
            cso.FindProperty("data").objectReferenceValue = data;
            cso.FindProperty("pose").objectReferenceValue = pose;
            cso.FindProperty("targetMask").intValue = playerMask.value;
            var tracersProp = cso.FindProperty("tracers");
            var named = new (string, WeaponTracer)[] { ("Head", headTracer), ("Tail", tailTracer), ("Body", bodyTracer) };
            tracersProp.arraySize = named.Length;
            for (int i = 0; i < named.Length; i++)
            {
                var el = tracersProp.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("name").stringValue = named[i].Item1;
                el.FindPropertyRelative("tracer").objectReferenceValue = named[i].Item2;
            }
            cso.ApplyModifiedPropertiesWithoutUndo();

            var lockOn = monster.AddComponent<LockOnTarget>();
            var lso = new SerializedObject(lockOn);
            lso.FindProperty("lockPointOffset").vector3Value = new Vector3(0f, 2.2f, 0f);
            lso.ApplyModifiedPropertiesWithoutUndo();

            monster.AddComponent<MonsterDebugHUD>();

            EditorSceneManager.MarkSceneDirty(monster.scene);
            Selection.activeGameObject = monster;
            return monster;
        }

        // ───── 資產 ─────

        static MonsterDataSO SetupAssets()
        {
            var data = EditorAssetUtil.LoadOrCreate<MonsterDataSO>(Folder, "Rockjaw_Data", out bool newData);
            var bite = EditorAssetUtil.LoadOrCreate<MonsterAttackSO>(Folder, "RJ_Bite", out bool newBite);
            var tail = EditorAssetUtil.LoadOrCreate<MonsterAttackSO>(Folder, "RJ_TailSpin", out bool newTail);
            var charge = EditorAssetUtil.LoadOrCreate<MonsterAttackSO>(Folder, "RJ_Charge", out bool newCharge);
            var roar = EditorAssetUtil.LoadOrCreate<MonsterAttackSO>(Folder, "RJ_Roar", out bool newRoar);

            if (newBite) Configure(bite, "Bite", MonsterAttackType.Bite, range: (0f, 5.5f), angle: (0f, 35f), weight: 3f, cooldown: 2.5f,
                windup: 0.65f, active: 0.25f, recover: 0.9f, move: 6f, spin: 0f, tracer: "Head",
                damage: 28f, reaction: HitReactionType.Knockback, hitstop: 0.08f, shake: 0.3f);

            if (newTail) Configure(tail, "TailSpin", MonsterAttackType.TailSpin, range: (0f, 6.5f), angle: (50f, 180f), weight: 2.5f, cooldown: 5f,
                windup: 0.7f, active: 0.55f, recover: 1.3f, move: 0f, spin: 360f, tracer: "Tail",
                damage: 32f, reaction: HitReactionType.Knockdown, hitstop: 0.1f, shake: 0.4f);

            if (newCharge) Configure(charge, "Charge", MonsterAttackType.Charge, range: (7f, 24f), angle: (0f, 25f), weight: 2f, cooldown: 7f,
                windup: 0.9f, active: 1.3f, recover: 1.6f, move: 13f, spin: 0f, tracer: "Body",
                damage: 40f, reaction: HitReactionType.Knockdown, hitstop: 0.1f, shake: 0.6f);

            if (newRoar)
            {
                Configure(roar, "Roar", MonsterAttackType.Roar, range: (0f, 999f), angle: (0f, 180f), weight: 0f, cooldown: 0f,
                    windup: 0.45f, active: 1.4f, recover: 0.5f, move: 0f, spin: 0f, tracer: "",
                    damage: 0f, reaction: HitReactionType.Flinch, hitstop: 0f, shake: 0.8f);
                roar.hitShape = MonsterHitShape.Sphere;
                roar.sphereOffset = new Vector3(0f, 1.5f, 0f);
                roar.sphereRadius = 9f;
                roar.canBeFlinched = false;
                roar.trackTargetDuringWindup = true;
            }

            if (newData)
            {
                data.displayName = "岩顎龍";
                data.maxHealth = 2500f;
                data.parts = new[]
                {
                    new MonsterPartData { partId = "Head", flinchThreshold = 160f, breakThreshold = 380f, breakHideObject = "Horns", breakName = "頭部（角）" },
                    new MonsterPartData { partId = "Body", flinchThreshold = 320f },
                    new MonsterPartData { partId = "Tail", flinchThreshold = 200f, breakThreshold = 330f, breakHideObject = "Tail2Pivot", breakName = "尾巴（斬斷）" },
                    new MonsterPartData { partId = "LegFront", flinchThreshold = 230f, topple = true },
                    new MonsterPartData { partId = "LegBack", flinchThreshold = 230f, topple = true },
                };
            }
            if (data.attacks == null || data.attacks.Length == 0) data.attacks = new[] { bite, tail, charge };
            if (data.roar == null) data.roar = roar;

            foreach (var a in new Object[] { data, bite, tail, charge, roar }) EditorUtility.SetDirty(a);
            AssetDatabase.SaveAssets();
            return data;
        }

        static void Configure(MonsterAttackSO a, string id, MonsterAttackType type, (float, float) range, (float, float) angle,
                              float weight, float cooldown, float windup, float active, float recover, float move, float spin,
                              string tracer, float damage, HitReactionType reaction, float hitstop, float shake)
        {
            a.attackId = id;
            a.type = type;
            a.minRange = range.Item1; a.maxRange = range.Item2;
            a.minAngle = angle.Item1; a.maxAngle = angle.Item2;
            a.weight = weight;
            a.cooldown = cooldown;
            a.windup = windup; a.active = active; a.recover = recover;
            a.moveSpeed = move;
            a.spinDegrees = spin;
            a.hitShape = MonsterHitShape.Tracer;
            a.tracerName = tracer;
            a.damage = damage;
            a.reaction = reaction;
            a.hitstop = hitstop;
            a.cameraShake = shake;
            a.canBeFlinched = true;
        }

        // ───── 建構工具 ─────

        static Transform Child(Transform parent, string name, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
            => Prim(PrimitiveType.Cube, parent, name, pos, scale, color);

        static GameObject Prim(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = EditorAssetUtil.CreatePrimitiveChild(type, name, parent, pos, scale);
            EditorAssetUtil.SetMaterialColor(go, color);
            return go;
        }

        static void EnableEmission(GameObject go)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null) return;
            r.sharedMaterial.EnableKeyword("_EMISSION");
            r.sharedMaterial.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.2f) * 2f);
        }

        static void Hurt(Transform parent, string name, Vector3 center, Vector3 size, string partId, float hitzone, bool weak, int layer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var hb = go.AddComponent<Hurtbox>();
            var so = new SerializedObject(hb);
            so.FindProperty("partId").stringValue = partId;
            so.FindProperty("hitzone").floatValue = hitzone;
            so.FindProperty("isWeakPoint").boolValue = weak;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (layer >= 0) go.layer = layer;
        }

        static Transform Point(Transform parent, string name, Vector3 pos) => Child(parent, name, pos);

        static WeaponTracer Tracer(GameObject host, LayerMask mask, float width, float thickness, params Transform[] points)
        {
            var tracer = host.AddComponent<WeaponTracer>();
            var so = new SerializedObject(tracer);
            var arr = so.FindProperty("tracePoints");
            arr.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            so.FindProperty("hurtboxMask").intValue = mask.value;
            so.FindProperty("bladeWidth").floatValue = width;
            so.FindProperty("bladeThickness").floatValue = thickness;
            so.ApplyModifiedPropertiesWithoutUndo();
            return tracer;
        }
    }
}
