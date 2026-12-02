using MH.Data;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 唯一負責「實際移動 Transform」的元件。
    /// 狀態只設定期望速度 / 朝向，由 PlayerController 在狀態 Tick 之後呼叫 Step() 套用。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        CharacterController _cc;
        PlayerLocomotionConfigSO _config;

        Vector3 _planarVelocity;
        float _verticalVelocity;

        public Vector3 PlanarVelocity => _planarVelocity;
        public float PlanarSpeed => _planarVelocity.magnitude;
        public bool IsGrounded => _cc != null && _cc.isGrounded;
        public CharacterController CharacterController => _cc;

        public void Init(PlayerLocomotionConfigSO config)
        {
            _config = config;
            _cc = GetComponent<CharacterController>();
        }

        /// <summary>以加速度平滑趨近目標水平速度（移動狀態用）。</summary>
        public void MoveTowardsVelocity(Vector3 targetPlanarVelocity, float acceleration, float dt)
        {
            targetPlanarVelocity.y = 0f;
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, targetPlanarVelocity, acceleration * dt);
        }

        /// <summary>直接指定水平速度（翻滾、擊退等由曲線控制的位移用）。</summary>
        public void SetPlanarVelocity(Vector3 planarVelocity)
        {
            planarVelocity.y = 0f;
            _planarVelocity = planarVelocity;
        }

        public void Stop() => _planarVelocity = Vector3.zero;

        /// <summary>水平與垂直速度都歸零（傳送 / 重生用）。</summary>
        public void Halt()
        {
            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
        }

        public void RotateTowards(Vector3 direction, float degreesPerSecond, float dt)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            var target = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, degreesPerSecond * dt);
        }

        public void SnapRotation(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        /// <summary>套用重力並移動。dt 為角色本地時間（頓幀時為 0 → 角色完全靜止）。</summary>
        public void Step(float dt)
        {
            if (dt <= 0f || _cc == null || !_cc.enabled) return;

            if (_cc.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = _config.groundedStickVelocity;
            else
                _verticalVelocity = Mathf.Max(_verticalVelocity + _config.gravity * dt, _config.maxFallSpeed);

            var motion = (_planarVelocity + Vector3.up * _verticalVelocity) * dt;
            var flags = _cc.Move(motion);

            // 撞牆時把速度投影到牆面，避免「貼牆仍累積速度」
            if ((flags & CollisionFlags.Sides) != 0 && motion.sqrMagnitude > 0f)
            {
                var actual = _cc.velocity;
                actual.y = 0f;
                if (actual.sqrMagnitude < _planarVelocity.sqrMagnitude)
                    _planarVelocity = Vector3.ClampMagnitude(_planarVelocity, actual.magnitude + 0.5f);
            }
        }
    }
}
