using System;
using UnityEngine;

namespace MH.Data
{
    /// <summary>
    /// 怪物動畫槽位表（Generic 骨架，使用素材自帶的動畫）。
    /// 每招攻擊的 clip 依偵測到的出手區間切成三段，分別拉伸到 MonsterAttackSO 的 Windup / Active / Recover：
    ///
    ///   0 ── 預備 ── hitStart ── 出手 ── hitEnd ── 收招 ── 1
    ///        Windup              Active             Recover
    /// </summary>
    [CreateAssetMenu(fileName = "MonsterAnimationSet", menuName = "MH/Monster/Animation Set")]
    public class MonsterAnimationSetSO : ScriptableObject
    {
        [Header("移動（Loop）")]
        public AnimationClip idle;
        public AnimationClip walk;
        public AnimationClip run;

        [Header("反應")]
        public AnimationClip flinch;
        [Tooltip("倒地時循環播放（例如 Sleep）")]
        public AnimationClip down;
        public AnimationClip die;

        [Header("攻擊")]
        public MonsterAttackAnimEntry[] attacks = Array.Empty<MonsterAttackAnimEntry>();

        [Header("移動動畫對應速度（m/s，BlendTree 門檻）")]
        public float walkAnimSpeed = 3f;
        public float runAnimSpeed = 6.5f;

        public bool TryGetAttack(MonsterAttackSO attack, out MonsterAttackAnimEntry entry)
        {
            if (attack != null && attacks != null)
            {
                foreach (var e in attacks)
                {
                    if (e.attack == attack && e.clip != null)
                    {
                        entry = e;
                        return true;
                    }
                }
            }
            entry = default;
            return false;
        }
    }

    [Serializable]
    public struct MonsterAttackAnimEntry
    {
        public MonsterAttackSO attack;
        public AnimationClip clip;
        [Range(0f, 1f)] public float hitStart;
        [Range(0f, 1f)] public float hitEnd;
        [Tooltip("衝撞：Active 期間改播跑步循環（clip 只用在預備與收招）")]
        public bool useRunDuringActive;

        public float SafeHitStart => Mathf.Clamp01(hitStart);
        public float SafeHitEnd => hitEnd > hitStart ? Mathf.Clamp01(hitEnd) : Mathf.Min(1f, hitStart + 0.1f);
    }
}
