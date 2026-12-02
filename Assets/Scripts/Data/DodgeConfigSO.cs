using UnityEngine;

namespace MH.Data
{
    [CreateAssetMenu(fileName = "DodgeConfig", menuName = "MH/Config/Dodge")]
    public class DodgeConfigSO : ScriptableObject
    {
        [Header("時間軸（秒）")]
        [Min(0.05f)] public float duration = 0.65f;

        [Tooltip("無敵幀開始（秒）")]
        [Min(0f)] public float iFrameStart = 0.05f;
        [Tooltip("無敵幀結束（秒）")]
        [Min(0f)] public float iFrameEnd = 0.25f;

        [Tooltip("從此時間點起可用緩衝指令取消（連滾、出招）")]
        [Min(0f)] public float cancelStart = 0.45f;

        [Header("位移")]
        [Tooltip("峰值速度 (m/s)")]
        [Min(0f)] public float speed = 7.5f;
        [Tooltip("x = 正規化時間 0~1，y = 速度倍率")]
        public AnimationCurve speedCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.55f, 0.85f),
            new Keyframe(1f, 0.1f));

        [Header("耐力（Day 3 接上 StaminaSystem）")]
        [Min(0f)] public float staminaCost = 25f;

        [Header("膠囊體表現（無動畫時的替身）")]
        [Tooltip("翻滾期間視覺模型前翻的角度")]
        public float visualSpinDegrees = 360f;
    }
}
