using System.Collections.Generic;
using System.IO;
using System.Linq;
using MH.Data;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// Mixamo → Unity 動畫管線的共用路徑與工具。
    ///   1. Fix Mixamo Imports      — Humanoid、共用 Avatar、Loop、Bake Into Pose（原地播放）、clip 改名
    ///   2. Auto-Fill Animation Set — 依檔名把 clip 填進 PlayerAnimationSet 槽位（只填空的）
    ///   3. Build Animator Controller — 依槽位產生 Animator（無轉換線，程式 CrossFade）
    ///   4. Setup Character Model   — 角色放進 Hunter、武器掛手骨 / 背上、隱藏膠囊
    ///   5. Auto-Detect Attack Timing — 依動作量自動截取攻擊動畫、蓄力停格、判定窗口
    /// </summary>
    internal static class AnimationPipeline
    {
        public const string ArtFolder = "Assets/Art/Hunter";
        public const string CharacterFileName = "Hunter";
        public const string AnimationSetPath = "Assets/Data/Player/PlayerAnimationSet.asset";
        public const string ControllerFolder = "Assets/Animations/Player";
        public const string ControllerPath = ControllerFolder + "/MH_Player.controller";
        public const string WeaponFolder = "Assets/Data/Weapons/Greatsword";

        static readonly string[] CharacterHints = { "character", "model", "tpose", "t-pose", "ybot", "xbot", "skin" };
        static readonly string[] LoopHints = { "idle", "walk", "run", "jog", "sprint", "loop", "tired", "breath", "exhaust" };

        [MenuItem("MH/Animation/Run All (1 → 4)", priority = 100)]
        public static void RunAll()
        {
            if (!MixamoImportTool.FixImports()) return;
            AnimationSetAutoFill.AutoFill();
            SwingDetector.DetectAll(onlyUntouched: true);
            AnimatorControllerBuilder.Build();
            CharacterModelSetup.Setup();
        }

        public static List<string> FindFbxPaths()
        {
            if (!AssetDatabase.IsValidFolder(ArtFolder)) return new List<string>();
            return AssetDatabase.FindAssets("t:Model", new[] { ArtFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();
        }

        /// <summary>找出角色模型 FBX：優先 Hunter.fbx，其次檔名含 character / model / tpose 等提示。</summary>
        public static string FindCharacterPath(List<string> fbxPaths)
        {
            var set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationSetPath);
            if (set != null && set.characterModel != null)
            {
                var p = AssetDatabase.GetAssetPath(set.characterModel);
                if (!string.IsNullOrEmpty(p)) return p;
            }

            var exact = fbxPaths.FirstOrDefault(p =>
                string.Equals(Path.GetFileNameWithoutExtension(p), CharacterFileName, System.StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;

            return fbxPaths.FirstOrDefault(p =>
            {
                var n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                return CharacterHints.Any(n.Contains);
            });
        }

        public static bool IsLoopName(string name)
        {
            var n = name.ToLowerInvariant();
            return LoopHints.Any(n.Contains);
        }

        /// <summary>取得資料夾內所有動畫 clip（排除角色模型與 __preview__）。</summary>
        public static List<AnimationClip> LoadAllClips()
        {
            var fbx = FindFbxPaths();
            var character = FindCharacterPath(fbx);
            var clips = new List<AnimationClip>();

            foreach (var path in fbx)
            {
                if (path == character) continue;
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                        clips.Add(clip);
                }
            }
            return clips;
        }

        public static PlayerAnimationSetSO LoadOrCreateSet()
        {
            EditorAssetUtil.EnsureFolder(Path.GetDirectoryName(AnimationSetPath)?.Replace('\\', '/'));
            var set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationSetPath);
            if (set != null) return set;
            set = ScriptableObject.CreateInstance<PlayerAnimationSetSO>();
            AssetDatabase.CreateAsset(set, AnimationSetPath);
            return set;
        }

        public static List<AttackActionSO> LoadAttackActions()
        {
            if (!AssetDatabase.IsValidFolder(WeaponFolder)) return new List<AttackActionSO>();
            return AssetDatabase.FindAssets("t:AttackActionSO", new[] { WeaponFolder })
                .Select(g => AssetDatabase.LoadAssetAtPath<AttackActionSO>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(a => a != null)
                .ToList();
        }
    }
}
