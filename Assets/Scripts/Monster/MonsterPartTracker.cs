using System;
using System.Collections.Generic;
using MH.Data;

namespace MH.Monster
{
    [Flags]
    public enum PartEvent
    {
        None = 0,
        Flinch = 1,
        Topple = 2,
        Break = 4,
    }

    /// <summary>
    /// 部位累積傷害：達到門檻 → 硬直（腳 = 倒地），門檻每次乘上 thresholdGrowth；
    /// 總傷害達到 breakThreshold → 部位破壞（只發生一次）。
    /// </summary>
    public class MonsterPartTracker
    {
        public class PartState
        {
            public MonsterPartData Data;
            public float TotalDamage;
            public float FlinchAccumulated;
            public float FlinchThreshold;
            public int FlinchCount;
            public bool Broken;
        }

        readonly MonsterDataSO _data;
        readonly Dictionary<string, PartState> _parts = new();

        public IEnumerable<PartState> Parts => _parts.Values;

        public MonsterPartTracker(MonsterDataSO data)
        {
            _data = data;
            Reset();
        }

        public void Reset()
        {
            _parts.Clear();
            if (_data.parts == null) return;
            foreach (var p in _data.parts)
            {
                if (string.IsNullOrEmpty(p.partId)) continue;
                _parts[p.partId] = new PartState { Data = p, FlinchThreshold = p.flinchThreshold };
            }
        }

        public bool TryGet(string partId, out PartState state) => _parts.TryGetValue(partId ?? string.Empty, out state);

        public PartEvent AddDamage(string partId, float damage)
        {
            if (!TryGet(partId, out var p)) return PartEvent.None;

            var result = PartEvent.None;
            p.TotalDamage += damage;
            p.FlinchAccumulated += damage;

            if (p.FlinchThreshold > 0f && p.FlinchAccumulated >= p.FlinchThreshold)
            {
                p.FlinchAccumulated = 0f;
                p.FlinchCount++;
                p.FlinchThreshold *= _data.thresholdGrowth;
                result |= p.Data.topple ? PartEvent.Topple : PartEvent.Flinch;
            }

            if (!p.Broken && p.Data.breakThreshold > 0f && p.TotalDamage >= p.Data.breakThreshold)
            {
                p.Broken = true;
                result |= PartEvent.Break | PartEvent.Flinch;   // 破壞時必定硬直
            }

            return result;
        }
    }
}
