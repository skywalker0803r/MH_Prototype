using System;
using MH.Combat;
using UnityEngine;

namespace MH.Data
{
    /// <summary>玩家受擊硬直的參數（依反應等級）。</summary>
    [CreateAssetMenu(fileName = "HitReactionConfig", menuName = "MH/Config/Hit Reaction")]
    public class HitReactionConfigSO : ScriptableObject
    {
        public ReactionParams flinch = new ReactionParams
        {
            duration = 0.4f, pushSpeed = 2.5f, visualTilt = -14f, visualDrop = 0f,
            rollOutAfter = -1f, invulnerableFrom = 0f, invulnerableTo = 0f,
        };

        public ReactionParams knockback = new ReactionParams
        {
            duration = 0.9f, pushSpeed = 7f, visualTilt = -38f, visualDrop = 0.1f,
            rollOutAfter = 0.6f, invulnerableFrom = 0f, invulnerableTo = 0f,
        };

        public ReactionParams knockdown = new ReactionParams
        {
            duration = 1.9f, pushSpeed = 6.5f, visualTilt = -85f, visualDrop = 0.55f,
            rollOutAfter = 1.1f, invulnerableFrom = 0.35f, invulnerableTo = 1.6f,
        };

        public ReactionParams Get(HitReactionType type) => type switch
        {
            HitReactionType.Knockdown => knockdown,
            HitReactionType.Knockback => knockback,
            _ => flinch,
        };

        [Serializable]
        public struct ReactionParams
        {
            [Min(0.05f)] public float duration;
            [Tooltip("初速（m/s），隨時間線性衰減到 0")]
            [Min(0f)] public float pushSpeed;
            [Tooltip("膠囊替身後仰角度（負值 = 往後倒）")]
            public float visualTilt;
            [Tooltip("膠囊替身下沉量（倒地時貼近地面）")]
            [Min(0f)] public float visualDrop;
            [Tooltip("此時間後可用緩衝的翻滾取消（受身）。< 0 表示不可取消")]
            public float rollOutAfter;
            [Tooltip("倒地無敵區間（秒）")]
            [Min(0f)] public float invulnerableFrom;
            [Min(0f)] public float invulnerableTo;
        }
    }
}
