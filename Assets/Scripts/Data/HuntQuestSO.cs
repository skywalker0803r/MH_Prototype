using UnityEngine;

namespace MH.Data
{
    /// <summary>狩獵任務設定：目標、時限、力盡次數、逃跑時機。</summary>
    [CreateAssetMenu(fileName = "NewQuest", menuName = "MH/Hunt/Quest")]
    public class HuntQuestSO : ScriptableObject
    {
        [Tooltip("任務名稱（開場顯示）")]
        public string questName = "叢林的夢魘";
        [Tooltip("任務目標說明")]
        public string objective = "討伐夢魘角龍";

        [Header("規則")]
        [Min(1f)] public float timeLimitMinutes = 50f;
        [Tooltip("力盡幾次任務失敗")]
        [Min(1)] public int maxFaints = 3;

        [Header("力盡")]
        [Tooltip("倒下後幾秒開始轉暗")]
        [Min(0f)] public float faintDelay = 2.5f;
        [Tooltip("畫面全黑停留秒數（運送回營地）")]
        [Min(0f)] public float carryDuration = 1.5f;

        [Header("怪物逃跑（換區域）")]
        [Tooltip("血量比例低於這些值時各逃跑一次（由高到低）")]
        public float[] retreatAtHealth = { 0.6f, 0.3f };

        [Header("結束")]
        [Tooltip("任務完成 / 失敗畫面出現後，多少秒後可以按鍵重新開始")]
        [Min(0f)] public float resultInputDelay = 2f;
    }
}
