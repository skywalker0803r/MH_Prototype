using System.Linq;
using MH.Feedback;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Feedback ▸ Setup Hit Feedback（打擊感：特效・音效・刀光）
    /// 建立特效材質（Assets/Art/FX/）並在目前場景建立 [Feedback]：HitFeedback（命中特效 / 音效 / 咆哮）+ SwordTrail（刀光）。
    /// 音效在 Assets/Audio/SFX/（程式合成的原型音效，之後可直接替換同名檔案）。
    /// MH ▸ Hunt ▸ Setup Hunt 也會一併執行這一步。
    /// </summary>
    public static class FeedbackSetup
    {
        const string RootName = "[Feedback]";
        const string FxFolder = "Assets/Art/FX";
        const string SfxFolder = "Assets/Audio/SFX";
        const string SoftDotPath = "Assets/Art/Environment/Jungle/Textures/FX_SoftDot.png";
        const string RingPath = FxFolder + "/FX_Ring.png";

        [MenuItem("MH/Feedback/Setup Hit Feedback（打擊感：特效・音效・刀光）", priority = 510)]
        static void Menu()
        {
            if (!SetupInScene()) return;
            var scene = SceneManagerActive();
            EditorSceneManager.SaveScene(scene);
        }

        static UnityEngine.SceneManagement.Scene SceneManagerActive() => UnityEngine.SceneManagement.SceneManager.GetActiveScene();

        public static bool SetupInScene()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                Debug.LogWarning("[MH] 場景中沒有獵人（PlayerController），略過打擊感設定。");
                return false;
            }

            EditorAssetUtil.EnsureFolder(FxFolder);
            var softDot = AssetDatabase.LoadAssetAtPath<Texture2D>(SoftDotPath);
            var ring = AssetDatabase.LoadAssetAtPath<Texture2D>(RingPath);
            if (softDot == null) Debug.LogWarning($"[MH] 找不到 {SoftDotPath}，火花會是方形。");

            var additive = Mat("FX_HitAdditive", softDot, additive: true);
            var blood = Mat("FX_Blood", softDot, additive: false);
            var shock = Mat("FX_Shockwave", ring != null ? ring : softDot, additive: true);
            var trail = Mat("FX_SwordTrail", null, additive: true);
            AssetDatabase.SaveAssets();

            var scene = player.gameObject.scene;
            var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Setup Hit Feedback");

            var fb = root.AddComponent<HitFeedback>();
            var so = new SerializedObject(fb);
            so.FindProperty("additiveMaterial").objectReferenceValue = additive;
            so.FindProperty("bloodMaterial").objectReferenceValue = blood;
            so.FindProperty("ringMaterial").objectReferenceValue = shock;
            so.FindProperty("hitLight").objectReferenceValue = Clip("SFX_Hit_Light");
            so.FindProperty("hitHeavy").objectReferenceValue = Clip("SFX_Hit_Heavy");
            so.FindProperty("hitWeakRing").objectReferenceValue = Clip("SFX_Hit_WeakRing");
            so.FindProperty("playerHurt").objectReferenceValue = Clip("SFX_Player_Hurt");
            so.FindProperty("swing").objectReferenceValue = Clip("SFX_Swing");
            so.FindProperty("chargeLevel").objectReferenceValue = Clip("SFX_Charge_Level");
            so.FindProperty("partBreak").objectReferenceValue = Clip("SFX_Part_Break");
            so.FindProperty("monsterRoar").objectReferenceValue = Clip("SFX_Monster_Roar");
            so.FindProperty("itemDrink").objectReferenceValue = Clip("SFX_Item_Drink");
            so.FindProperty("itemHeal").objectReferenceValue = Clip("SFX_Item_Heal");
            so.ApplyModifiedPropertiesWithoutUndo();

            var trailGo = new GameObject("SwordTrail");
            trailGo.transform.SetParent(root.transform, false);
            var st = trailGo.AddComponent<SwordTrail>();
            var tso = new SerializedObject(st);
            tso.FindProperty("player").objectReferenceValue = player;
            tso.FindProperty("tracer").objectReferenceValue = new SerializedObject(player).FindProperty("weaponTracer").objectReferenceValue;
            tso.FindProperty("material").objectReferenceValue = trail;
            tso.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[MH] 打擊感設定完成：命中火花 / 血花 / 閃光、打擊音、揮劍聲、蓄力升段音、咆哮衝擊波、部位破壞、刀光。");
            return true;
        }

        static AudioClip Clip(string name)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{SfxFolder}/{name}.wav");
            if (clip == null) Debug.LogWarning($"[MH] 找不到音效 {SfxFolder}/{name}.wav");
            return clip;
        }

        /// <summary>URP Particles/Unlit 透明材質（已存在就只更新貼圖，保留你調過的顏色）。</summary>
        static Material Mat(string name, Texture2D texture, bool additive)
        {
            string path = $"{FxFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = false;
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
                created = true;
            }
            else if (shader != null && mat.shader != shader) mat.shader = shader;

            if (created) mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", texture);

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
