using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// MH ▸ Animation ▸ 1. Fix Mixamo Imports
    /// 對 Assets/Art/Hunter 內所有 FBX：
    /// - 角色模型（Hunter.fbx）：Humanoid、Create From This Model、不匯入動畫
    /// - 動畫：Humanoid、Copy From Other（共用角色的 Avatar）、clip 改名為檔名（Mixamo 預設全叫 mixamo.com）、
    ///         Idle/Walk/Run 等自動 Loop、Root 的旋轉 / 高度 Bake Into Pose、水平位移不烘（被 applyRootMotion = false 捨棄）
    ///         → 動畫原地播放，角色位移完全由程式（PlayerMotor）控制。
    /// </summary>
    public static class MixamoImportTool
    {
        [MenuItem("MH/Animation/1. Fix Mixamo Imports", priority = 101)]
        static void Menu() => FixImports();

        public static bool FixImports()
        {
            var fbx = AnimationPipeline.FindFbxPaths();
            if (fbx.Count == 0)
            {
                EditorUtility.DisplayDialog("MH", $"在 {AnimationPipeline.ArtFolder} 找不到任何 FBX。\n請依 MIXAMO_SETUP.md 下載並放入該資料夾。", "OK");
                return false;
            }

            var characterPath = AnimationPipeline.FindCharacterPath(fbx);
            if (characterPath == null)
            {
                EditorUtility.DisplayDialog("MH", $"找不到角色模型。請把 Mixamo 角色（With Skin、T-Pose）命名為 {AnimationPipeline.CharacterFileName}.fbx。", "OK");
                return false;
            }

            // ── 角色 ──
            var charImporter = (ModelImporter)AssetImporter.GetAtPath(characterPath);
            charImporter.animationType = ModelImporterAnimationType.Human;
            charImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            charImporter.importAnimation = false;
            charImporter.SaveAndReimport();

            // 角色貼圖：抽出 FBX 內嵌貼圖，否則 URP 材質會是全白
            string textureFolder = Path.GetDirectoryName(characterPath)?.Replace('\\', '/') + "/Textures";
            if (!AssetDatabase.IsValidFolder(textureFolder))
            {
                EditorAssetUtil.EnsureFolder(textureFolder);
                if (charImporter.ExtractTextures(textureFolder))
                {
                    AssetDatabase.Refresh();
                    charImporter.SaveAndReimport();
                    Debug.Log($"[MH] 已抽出角色貼圖到 {textureFolder}");
                }
            }

            var avatar = AssetDatabase.LoadAllAssetsAtPath(characterPath).OfType<Avatar>().FirstOrDefault();
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                EditorUtility.DisplayDialog("MH", $"{Path.GetFileName(characterPath)} 無法建立 Humanoid Avatar。\n請確認下載時選 T-Pose、With Skin。", "OK");
                return false;
            }

            // ── 動畫 ──
            int count = 0;
            try
            {
                for (int i = 0; i < fbx.Count; i++)
                {
                    var path = fbx[i];
                    if (path == characterPath) continue;
                    EditorUtility.DisplayProgressBar("MH ▸ Fix Mixamo Imports", Path.GetFileName(path), (float)i / fbx.Count);

                    var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    importer.sourceAvatar = avatar;
                    importer.importAnimation = true;
                    importer.SaveAndReimport();

                    string baseName = Path.GetFileNameWithoutExtension(path);
                    var defaults = importer.defaultClipAnimations;
                    if (defaults == null || defaults.Length == 0) continue;

                    var clips = new ModelImporterClipAnimation[defaults.Length];
                    for (int c = 0; c < defaults.Length; c++)
                    {
                        var clip = defaults[c];
                        clip.name = defaults.Length == 1 ? baseName : $"{baseName}_{c}";
                        clip.loopTime = AnimationPipeline.IsLoopName(baseName);
                        clip.loopPose = false;

                        // Root Motion 全部烘進姿勢 → 原地播放
                        clip.lockRootRotation = true;
                        clip.keepOriginalOrientation = true;
                        clip.lockRootHeightY = true;
                        clip.keepOriginalPositionY = true;
                        // 水平位移「不」烘進姿勢：留在 Root Motion，而 applyRootMotion = false 會把它丟掉 → 身體原地不動。
                        // （若烘進姿勢，跑步 / 翻滾的位移會讓模型一路往前跑出 CharacterController，
                        //   動畫 Loop 或切狀態時瞬間彈回原位 = 看起來像瞬間移動。）
                        clip.lockRootPositionXZ = false;
                        clip.keepOriginalPositionXZ = false;
                        clips[c] = clip;
                    }

                    importer.clipAnimations = clips;
                    importer.SaveAndReimport();
                    count++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Debug.Log($"[MH] Mixamo 匯入設定完成：角色 {Path.GetFileName(characterPath)}，動畫 {count} 個。");
            return true;
        }
    }
}
