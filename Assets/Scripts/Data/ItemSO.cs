using UnityEngine;

namespace MH.Data
{
    /// <summary>道具（目前只有回復類）。數值都在資產上調整。</summary>
    [CreateAssetMenu(fileName = "NewItem", menuName = "MH/Items/Item")]
    public class ItemSO : ScriptableObject
    {
        public string displayName = "回復藥";
        [TextArea] public string description = "回復少量體力。";
        [Tooltip("道具欄圖示顏色（原型用色塊代替圖示）")]
        public Color iconColor = new Color(0.35f, 0.85f, 0.4f);
        [Min(1)] public int maxCarry = 10;

        [Header("回復")]
        [Tooltip("總回復量（HP）")]
        [Min(0f)] public float healAmount = 40f;
        [Tooltip("回復量分幾秒加完（0 = 立即）")]
        [Min(0f)] public float healDuration = 1.5f;

        [Header("使用動作")]
        [Tooltip("使用動作總長（秒）。期間無法攻擊 / 翻滾，只能慢走。")]
        [Min(0.1f)] public float useDuration = 1.9f;
        [Tooltip("開始使用後幾秒生效（喝下去的那一刻）。在這之前被打斷 = 道具消耗但沒有效果。")]
        [Min(0f)] public float effectDelay = 0.7f;
        [Tooltip("使用中的移動速度（m/s）")]
        [Min(0f)] public float moveSpeed = 1.2f;
    }
}
