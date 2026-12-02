using MH.Data;
using MH.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 選單：MH ▸ Items ▸ Setup Items（道具：回復藥）
    /// 建立道具資產（Assets/Data/Items/，已存在就沿用你調過的數值），並在獵人身上加 PlayerInventory、放入初始道具。
    /// MH ▸ Hunt ▸ Setup Hunt 也會一併執行。
    /// </summary>
    public static class ItemSetup
    {
        const string Folder = "Assets/Data/Items";

        [MenuItem("MH/Items/Setup Items（道具：回復藥）", priority = 520)]
        static void Menu()
        {
            if (SetupOnPlayer())
                EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }

        public static bool SetupOnPlayer()
        {
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player == null)
            {
                Debug.LogWarning("[MH] 場景中沒有獵人（PlayerController），略過道具設定。");
                return false;
            }

            var potion = EditorAssetUtil.LoadOrCreate<ItemSO>(Folder, "Item_Potion", out bool newPotion);
            if (newPotion)
            {
                potion.displayName = "回復藥";
                potion.description = "回復少量體力。喝的時候只能慢慢走，被打中會中斷。";
                potion.iconColor = new Color(0.35f, 0.85f, 0.4f);
                potion.maxCarry = 10;
                potion.healAmount = 40f;
                potion.healDuration = 1.5f;
                potion.useDuration = 1.9f;
                potion.effectDelay = 0.7f;
                potion.moveSpeed = 1.2f;
                EditorUtility.SetDirty(potion);
            }

            var mega = EditorAssetUtil.LoadOrCreate<ItemSO>(Folder, "Item_MegaPotion", out bool newMega);
            if (newMega)
            {
                mega.displayName = "回復藥G";
                mega.description = "回復大量體力。";
                mega.iconColor = new Color(0.25f, 0.95f, 0.85f);
                mega.maxCarry = 10;
                mega.healAmount = 80f;
                mega.healDuration = 2f;
                mega.useDuration = 1.9f;
                mega.effectDelay = 0.7f;
                mega.moveSpeed = 1.2f;
                EditorUtility.SetDirty(mega);
            }
            AssetDatabase.SaveAssets();

            var inv = player.GetComponent<PlayerInventory>();
            if (inv == null) inv = Undo.AddComponent<PlayerInventory>(player.gameObject);
            Undo.RecordObject(inv, "Setup Items");
            inv.SetSlots(new[] { (potion, potion.maxCarry), (mega, mega.maxCarry) });
            EditorUtility.SetDirty(inv);
            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);

            Debug.Log($"[MH] 道具設定完成：{potion.displayName} ×{potion.maxCarry}、{mega.displayName} ×{mega.maxCarry}（R 使用、Z / C 切換）。數值：{Folder}/");
            return true;
        }
    }
}
