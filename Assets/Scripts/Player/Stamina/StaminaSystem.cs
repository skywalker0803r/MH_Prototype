using System;
using MH.Data;
using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 耐力。只提供「事實」（夠不夠、是否歸零），不切換狀態：
    /// 是否進入喘氣由當前狀態決定（衝刺中立即喘氣、翻滾則做完才喘）。
    /// 由 PlayerController 每幀以角色本地時間 Tick。
    /// </summary>
    public class StaminaSystem
    {
        readonly StaminaConfigSO _config;
        float _timeSinceSpend;

        public float Current { get; private set; }
        public float Max => _config.maxStamina;
        public float Normalized => Max > 0f ? Current / Max : 0f;
        public bool IsDepleted => Current <= 0f;
        public bool IsRegenerating { get; private set; }
        public StaminaConfigSO Config => _config;

        /// <summary>(current, max)</summary>
        public event Action<float, float> OnChanged;
        public event Action OnDepleted;

        public StaminaSystem(StaminaConfigSO config)
        {
            _config = config;
            Current = config.maxStamina;
            _timeSinceSpend = config.regenDelay;
        }

        public bool CanAfford(float cost)
        {
            if (cost <= 0f) return true;
            return _config.allowActionWithPartialStamina ? Current > 0f : Current >= cost;
        }

        /// <summary>一次性消耗（翻滾、耗耐力的招式）。</summary>
        public bool TrySpend(float cost)
        {
            if (!CanAfford(cost)) return false;
            if (cost > 0f)
            {
                Apply(-cost);
                _timeSinceSpend = 0f;
            }
            return true;
        }

        /// <summary>持續消耗（衝刺）。amount 已乘上 dt。</summary>
        public void Drain(float amount)
        {
            if (amount <= 0f) return;
            Apply(-amount);
            _timeSinceSpend = 0f;
        }

        /// <summary>直接回滿（重生用）。</summary>
        public void Refill()
        {
            Apply(Max - Current);
            _timeSinceSpend = _config.regenDelay;
        }

        /// <summary>略過恢復延遲，下一次 Tick 立即開始恢復（喘氣用）。</summary>
        public void SkipRegenDelay() => _timeSinceSpend = _config.regenDelay;

        public void Tick(float dt, bool regenBlocked, float regenMultiplier = 1f)
        {
            if (dt <= 0f) return;

            if (regenBlocked)
            {
                IsRegenerating = false;
                return;
            }

            _timeSinceSpend += dt;
            if (_timeSinceSpend >= _config.regenDelay && Current < Max)
            {
                IsRegenerating = true;
                Apply(_config.regenPerSecond * regenMultiplier * dt);
            }
            else
            {
                IsRegenerating = false;
            }
        }

        void Apply(float delta)
        {
            float before = Current;
            Current = Mathf.Clamp(Current + delta, 0f, Max);
            if (Mathf.Approximately(before, Current)) return;

            OnChanged?.Invoke(Current, Max);
            if (before > 0f && Current <= 0f) OnDepleted?.Invoke();
        }
    }
}
