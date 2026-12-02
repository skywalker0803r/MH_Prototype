using System;
using UnityEngine;

namespace MH.Core
{
    /// <summary>
    /// 角色本地時鐘。頓幀（Hitstop）時只凍結這個角色，不動 Time.timeScale。
    /// 所有狀態邏輯都應使用 DeltaTime，而非 Time.deltaTime。
    /// 每幀由擁有者在最前面呼叫一次 Tick()。
    /// </summary>
    public class LocalClock
    {
        float _freezeRemaining;

        /// <summary>角色自身的時間倍率（例如緩速 debuff），預設 1。</summary>
        public float TimeScale { get; set; } = 1f;

        public bool IsFrozen => _freezeRemaining > 0f;

        /// <summary>本幀的角色時間增量；凍結時為 0。</summary>
        public float DeltaTime { get; private set; }

        /// <summary>true = 進入凍結, false = 解除凍結。Animator 等表現層訂閱此事件。</summary>
        public event Action<bool> OnFrozenChanged;

        /// <summary>請求凍結；重複請求取較長者，不疊加。</summary>
        public void Freeze(float duration)
        {
            if (duration <= 0f) return;
            bool wasFrozen = IsFrozen;
            _freezeRemaining = Mathf.Max(_freezeRemaining, duration);
            if (!wasFrozen) OnFrozenChanged?.Invoke(true);
        }

        public void Tick()
        {
            if (_freezeRemaining > 0f)
            {
                // 凍結倒數用真實時間，避免受 timeScale 影響
                _freezeRemaining -= Time.unscaledDeltaTime;
                DeltaTime = 0f;
                if (_freezeRemaining <= 0f)
                {
                    _freezeRemaining = 0f;
                    OnFrozenChanged?.Invoke(false);
                }
                return;
            }

            DeltaTime = Time.deltaTime * TimeScale;
        }
    }
}
