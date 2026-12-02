using UnityEngine;

namespace MH.Data
{
    [CreateAssetMenu(fileName = "StaminaConfig", menuName = "MH/Config/Stamina")]
    public class StaminaConfigSO : ScriptableObject
    {
        [Min(1f)] public float maxStamina = 100f;

        [Header("恢復")]
        [Min(0f)] public float regenPerSecond = 28f;
        [Tooltip("最後一次消耗後，經過多久才開始恢復（秒）")]
        [Min(0f)] public float regenDelay = 0.6f;

        [Header("消耗")]
        [Min(0f)] public float sprintCostPerSecond = 16f;
        [Tooltip("true：剩一點耐力也能翻滾（扣到 0，原作手感）。false：需足額。")]
        public bool allowActionWithPartialStamina = true;

        [Header("喘氣（耐力歸零）")]
        [Min(0f)] public float exhaustedDuration = 1.5f;
        [Tooltip("喘氣中的恢復倍率（喘氣時立即開始恢復，不套用恢復延遲）")]
        [Min(0f)] public float exhaustedRegenMultiplier = 1.5f;
    }
}
