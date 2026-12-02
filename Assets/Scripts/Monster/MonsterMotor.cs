using UnityEngine;

namespace MH.Monster
{
    /// <summary>怪物移動（CharacterController）。狀態設定期望速度 / 轉向，MonsterController 每幀 Step。</summary>
    [RequireComponent(typeof(CharacterController))]
    public class MonsterMotor : MonoBehaviour
    {
        CharacterController _cc;
        Vector3 _planar;
        float _vertical;
        float _gravity = -25f;

        public float PlanarSpeed => _planar.magnitude;
        public Vector3 PlanarVelocity => _planar;

        public void Init(float gravity)
        {
            _cc = GetComponent<CharacterController>();
            _gravity = gravity;
        }

        public void MoveTowardsVelocity(Vector3 target, float acceleration, float dt)
        {
            target.y = 0f;
            _planar = Vector3.MoveTowards(_planar, target, acceleration * dt);
        }

        public void SetPlanarVelocity(Vector3 v)
        {
            v.y = 0f;
            _planar = v;
        }

        public void Stop() => _planar = Vector3.zero;

        public void RotateTowards(Vector3 direction, float degreesPerSecond, float dt)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            var target = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, degreesPerSecond * dt);
        }

        public void RotateBy(float degrees) => transform.Rotate(0f, degrees, 0f, Space.World);

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            if (_cc != null) _cc.enabled = true;
            _planar = Vector3.zero;
            _vertical = 0f;
        }

        public void Step(float dt)
        {
            if (dt <= 0f || _cc == null || !_cc.enabled) return;

            if (_cc.isGrounded && _vertical < 0f) _vertical = -2f;
            else _vertical = Mathf.Max(_vertical + _gravity * dt, -40f);

            _cc.Move((_planar + Vector3.up * _vertical) * dt);
        }
    }
}
