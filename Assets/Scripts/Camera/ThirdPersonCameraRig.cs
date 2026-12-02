using System;
using MH.Combat;
using MH.Input;
using MH.Player;
using UnityEngine;

namespace MH.CameraSystem
{
    /// <summary>
    /// 第三人稱環繞鏡頭（不依賴 Cinemachine）：
    /// - 自由環繞：滑鼠 / 右搖桿控制 yaw、pitch
    /// - 防穿牆：SphereCast，遇障礙立即拉近、離開後平滑拉回
    /// - 聚焦鍵（Q / LB）：
    ///     有可鎖定目標 → 鎖定（鏡頭持續朝向目標，角色仍以鏡頭相對方向自由移動，同魔物獵人「目標鏡頭」）
    ///     已鎖定       → 解除
    ///     無目標       → 鏡頭快速回正到角色背後
    /// 放在 Main Camera 上。執行順序排在玩家之後。
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class ThirdPersonCameraRig : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("跟隨點（Player 的 CameraTarget）。留空則自動尋找 PlayerController。")]
        [SerializeField] Transform target;
        [SerializeField] PlayerInputReader input;

        [Header("Orbit")]
        [SerializeField] float distance = 4.5f;
        [SerializeField] float defaultPitch = 12f;
        [SerializeField] float minPitch = -35f;
        [SerializeField] float maxPitch = 70f;
        [SerializeField] bool invertY = false;
        [Tooltip("跟隨點平滑時間，數值越小越緊")]
        [SerializeField] float followSmoothTime = 0.05f;

        [Header("Collision")]
        [SerializeField] float collisionRadius = 0.25f;
        [SerializeField] LayerMask collisionMask = ~0;
        [SerializeField] float minDistance = 0.6f;
        [Tooltip("離開障礙後距離恢復速度 (m/s)")]
        [SerializeField] float distanceRecoverSpeed = 6f;

        [Header("Lock-On")]
        [SerializeField] float lockOnRange = 30f;
        [Tooltip("只鎖定鏡頭前方此角度內的目標")]
        [SerializeField] float lockOnMaxAngle = 100f;
        [Tooltip("鎖定時額外往下看的角度，讓角色不會擋住目標")]
        [SerializeField] float lockOnPitchBias = 8f;
        [Tooltip("鎖定追蹤靈敏度（越大越快轉向目標）")]
        [SerializeField] float lockOnTrackSharpness = 10f;
        [Tooltip("鎖定中右搖桿 / 滑鼠可偏移鏡頭的最大角度（左右）")]
        [SerializeField] float lockOnLookYawRange = 70f;
        [Tooltip("鎖定中可偏移的最大角度（上下）")]
        [SerializeField] float lockOnLookPitchRange = 25f;
        [Tooltip("放開右搖桿多久後，鏡頭開始轉回目標（秒）")]
        [SerializeField] float lockOnLookReturnDelay = 0.8f;
        [Tooltip("轉回目標的速度（越大越快）")]
        [SerializeField] float lockOnLookReturnSharpness = 3f;

        [Header("Reset")]
        [SerializeField] float resetSharpness = 14f;

        [Header("Shake（命中時）")]
        [SerializeField] bool shakeOnHit = true;
        [Tooltip("CameraShake 1.0 對應的位移量（m）")]
        [SerializeField] float shakeAmplitude = 0.12f;
        [SerializeField] float shakeDuration = 0.22f;
        [SerializeField] float shakeFrequency = 28f;

        float _yaw;
        float _pitch;
        Vector3 _pivot;
        Vector3 _pivotVelocity;
        float _currentDistance;

        bool _resetting;
        float _resetYaw;

        float _shakeStrength;
        float _shakeRemaining;
        float _shakeSeed;

        LockOnTarget _lockTarget;
        float _lockYawOffset;
        float _lockPitchOffset;
        float _lockLookIdle;
        Transform _ignoreRoot;
        readonly RaycastHit[] _hits = new RaycastHit[16];

        public LockOnTarget CurrentLockTarget => _lockTarget;
        public event Action<LockOnTarget> OnLockTargetChanged;

        void Start()
        {
            if (target == null)
            {
                var player = FindAnyObjectByType<PlayerController>();
                if (player != null) target = player.CameraTarget;
            }

            if (target == null)
            {
                Debug.LogError("[Camera] 找不到跟隨目標（請指定 target 或在場景中放置 PlayerController）。", this);
                enabled = false;
                return;
            }

            if (input == null) input = target.GetComponentInParent<PlayerInputReader>();
            if (input != null) input.OnCameraFocus += HandleFocus;

            CombatEvents.HitLanded += HandleHitLanded;

            _ignoreRoot = target.root;
            _yaw = _ignoreRoot.eulerAngles.y;
            _pitch = defaultPitch;
            _pivot = target.position;
            _currentDistance = distance;

            ApplyTransform();
        }

        void OnDestroy()
        {
            if (input != null) input.OnCameraFocus -= HandleFocus;
            CombatEvents.HitLanded -= HandleHitLanded;
        }

        void HandleHitLanded(HitInfo hit)
        {
            if (shakeOnHit && hit.CameraShake > 0f) Shake(hit.CameraShake);
        }

        /// <summary>鏡頭震動。strength 1.0 ≈ shakeAmplitude 公尺；重複呼叫取較大者。</summary>
        public void Shake(float strength, float duration = -1f)
        {
            float d = duration > 0f ? duration : shakeDuration;
            if (strength >= _shakeStrength * (_shakeRemaining / Mathf.Max(0.0001f, shakeDuration)))
            {
                _shakeStrength = strength;
                _shakeRemaining = d;
                _shakeSeed = UnityEngine.Random.value * 100f;
            }
        }

        Vector3 ComputeShakeOffset(float dt)
        {
            if (_shakeRemaining <= 0f) return Vector3.zero;
            _shakeRemaining -= dt;
            float fade = Mathf.Clamp01(_shakeRemaining / shakeDuration);
            float t = Time.unscaledTime * shakeFrequency;
            var noise = new Vector3(
                Mathf.PerlinNoise(_shakeSeed, t) - 0.5f,
                Mathf.PerlinNoise(_shakeSeed + 31.7f, t) - 0.5f,
                0f) * 2f;
            return transform.rotation * noise * (_shakeStrength * shakeAmplitude * fade * fade);
        }

        void LateUpdate()
        {
            // 鏡頭不吃角色頓幀，但吃全域 timeScale（方便用慢動作除錯）
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            ValidateLockTarget();

            if (_lockTarget != null)
            {
                UpdateLockLookOffset(input != null ? input.LookDelta : Vector2.zero, dt);
                TrackLockTarget(dt);
            }
            else
            {
                Vector2 look = input != null ? input.LookDelta : Vector2.zero;

                if (_resetting)
                {
                    // 玩家主動轉鏡頭就中止回正
                    if (look.sqrMagnitude > 0.01f) _resetting = false;
                    else
                    {
                        float k = 1f - Mathf.Exp(-resetSharpness * dt);
                        _yaw = Mathf.LerpAngle(_yaw, _resetYaw, k);
                        _pitch = Mathf.Lerp(_pitch, defaultPitch, k);
                        if (Mathf.Abs(Mathf.DeltaAngle(_yaw, _resetYaw)) < 0.5f) _resetting = false;
                    }
                }

                if (!_resetting)
                {
                    _yaw += look.x;
                    _pitch += invertY ? look.y : -look.y;
                }
            }

            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
            _pivot = Vector3.SmoothDamp(_pivot, target.position, ref _pivotVelocity, followSmoothTime, Mathf.Infinity, dt);

            ApplyTransform(dt);
        }

        void ApplyTransform(float dt = 0f)
        {
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 back = rotation * Vector3.back;

            float allowed = ComputeCollisionDistance(back);
            if (allowed < _currentDistance || dt <= 0f)
                _currentDistance = allowed;                              // 撞到：立即拉近
            else
                _currentDistance = Mathf.MoveTowards(_currentDistance, allowed, distanceRecoverSpeed * dt); // 平滑拉回

            Vector3 shake = dt > 0f ? ComputeShakeOffset(dt) : Vector3.zero;
            transform.SetPositionAndRotation(_pivot + back * _currentDistance + shake, rotation);
        }

        float ComputeCollisionDistance(Vector3 back)
        {
            int count = Physics.SphereCastNonAlloc(
                _pivot, collisionRadius, back, _hits, distance, collisionMask, QueryTriggerInteraction.Ignore);

            float nearest = distance;
            for (int i = 0; i < count; i++)
            {
                var hit = _hits[i];
                if (_ignoreRoot != null && hit.transform.IsChildOf(_ignoreRoot)) continue;
                if (hit.distance <= 0f) continue; // 起點就重疊的碰撞體（多半是角色本身）
                if (hit.distance < nearest) nearest = hit.distance;
            }

            return Mathf.Max(nearest, minDistance);
        }

        // ───── Lock-On ─────

        void HandleFocus()
        {
            if (_lockTarget != null)
            {
                SetLockTarget(null);
                return;
            }

            var best = FindBestTarget();
            if (best != null)
            {
                _resetting = false;
                SetLockTarget(best);
            }
            else
            {
                _resetYaw = _ignoreRoot.eulerAngles.y;
                _resetting = true;
                Debug.Log("<color=#ffa0c8>[Camera]</color> 無可鎖定目標 → 鏡頭回正");
            }
        }

        LockOnTarget FindBestTarget()
        {
            LockOnTarget best = null;
            float bestScore = float.MaxValue;
            Vector3 camForward = transform.forward;
            Vector3 origin = target.position;

            var all = LockOnTarget.All;
            for (int i = 0; i < all.Count; i++)
            {
                var candidate = all[i];
                if (candidate == null || candidate.transform.IsChildOf(_ignoreRoot)) continue;

                Vector3 toTarget = candidate.LockPoint - origin;
                float dist = toTarget.magnitude;
                if (dist > lockOnRange || dist < 0.01f) continue;

                float angle = Vector3.Angle(camForward, toTarget);
                if (angle > lockOnMaxAngle) continue;

                // 角度為主、距離為輔
                float score = angle + dist * 0.5f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best;
        }

        void ValidateLockTarget()
        {
            if (_lockTarget == null) return;

            bool invalid = !_lockTarget.isActiveAndEnabled
                           || (_lockTarget.LockPoint - target.position).sqrMagnitude > lockOnRange * lockOnRange * 1.21f;
            if (invalid) SetLockTarget(null);
        }

        /// <summary>鎖定中仍可用右搖桿 / 滑鼠暫時偏移鏡頭；放開一段時間後慢慢轉回目標。</summary>
        void UpdateLockLookOffset(Vector2 look, float dt)
        {
            if (look.sqrMagnitude > 0.0001f)
            {
                _lockYawOffset = Mathf.Clamp(_lockYawOffset + look.x, -lockOnLookYawRange, lockOnLookYawRange);
                _lockPitchOffset = Mathf.Clamp(_lockPitchOffset + (invertY ? look.y : -look.y), -lockOnLookPitchRange, lockOnLookPitchRange);
                _lockLookIdle = 0f;
                return;
            }

            _lockLookIdle += dt;
            if (_lockLookIdle < lockOnLookReturnDelay) return;
            float k = 1f - Mathf.Exp(-lockOnLookReturnSharpness * dt);
            _lockYawOffset = Mathf.Lerp(_lockYawOffset, 0f, k);
            _lockPitchOffset = Mathf.Lerp(_lockPitchOffset, 0f, k);
        }

        void TrackLockTarget(float dt)
        {
            Vector3 toTarget = _lockTarget.LockPoint - _pivot;
            if (toTarget.sqrMagnitude < 0.01f) return;

            float desiredYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
            float horizontal = new Vector2(toTarget.x, toTarget.z).magnitude;
            float desiredPitch = -Mathf.Atan2(toTarget.y, horizontal) * Mathf.Rad2Deg + lockOnPitchBias;
            desiredYaw += _lockYawOffset;
            desiredPitch += _lockPitchOffset;

            float k = 1f - Mathf.Exp(-lockOnTrackSharpness * dt);
            _yaw = Mathf.LerpAngle(_yaw, desiredYaw, k);
            _pitch = Mathf.Lerp(_pitch, desiredPitch, k);
        }

        void SetLockTarget(LockOnTarget newTarget)
        {
            if (_lockTarget == newTarget) return;
            var old = _lockTarget;
            _lockTarget = newTarget;
            _lockYawOffset = 0f;
            _lockPitchOffset = 0f;
            _lockLookIdle = 0f;

            if (newTarget != null)
                Debug.Log($"<color=#ffa0c8>[Camera]</color> Lock-On → {newTarget.name}");
            else
                Debug.Log($"<color=#ffa0c8>[Camera]</color> Lock-On 解除（{(old != null ? old.name : "—")}）");

            OnLockTargetChanged?.Invoke(newTarget);
        }

        void OnGUI()
        {
            if (_lockTarget == null) return;
            var cam = GetComponent<Camera>();
            if (cam == null) return;

            Vector3 screen = cam.WorldToScreenPoint(_lockTarget.LockPoint);
            if (screen.z <= 0f) return;

            var rect = new Rect(screen.x - 12f, Screen.height - screen.y - 14f, 24f, 28f);
            var style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = new Color(1f, 0.45f, 0.25f);
            GUI.Label(rect, "◆", style);
        }
    }
}
