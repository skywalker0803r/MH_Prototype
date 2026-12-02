using UnityEngine;

namespace MH.Data
{
    [CreateAssetMenu(fileName = "PlayerLocomotionConfig", menuName = "MH/Config/Player Locomotion")]
    public class PlayerLocomotionConfigSO : ScriptableObject
    {
        [Header("輸入")]
        [Tooltip("搖桿推動量低於此值視為無輸入")]
        [Range(0f, 0.5f)] public float inputDeadzone = 0.1f;
        [Tooltip("搖桿推動量低於此值為「走」，以上為「跑」（鍵盤永遠是跑）")]
        [Range(0.1f, 1f)] public float walkThreshold = 0.55f;

        [Header("納刀速度 (m/s)")]
        [Min(0f)] public float walkSpeed = 1.8f;
        [Min(0f)] public float jogSpeed = 4.2f;
        [Min(0f)] public float sprintSpeed = 6.5f;

        [Header("加減速 (m/s²)")]
        [Min(0f)] public float acceleration = 25f;
        [Min(0f)] public float deceleration = 30f;

        [Header("轉向 (度/秒)")]
        [Min(0f)] public float turnSpeed = 900f;
        [Min(0f)] public float sprintTurnSpeed = 420f;

        [Header("重力")]
        public float gravity = -25f;
        [Tooltip("著地時給的向下速度，讓 CharacterController 穩定貼地（下坡不會飄）")]
        public float groundedStickVelocity = -2f;
        public float maxFallSpeed = -40f;
    }
}
