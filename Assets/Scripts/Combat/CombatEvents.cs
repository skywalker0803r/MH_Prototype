using System;
using UnityEngine;

namespace MH.Combat
{
    /// <summary>
    /// 全域戰鬥事件（表現層用：傷害數字、鏡頭震動、音效、HUD）。
    /// 遊戲邏輯不應依賴這裡；邏輯走 DamageReceiver 的實例事件。
    /// </summary>
    public static class CombatEvents
    {
        public static event Action<HitInfo> HitLanded;
        public static event Action<HitInfo> HitEvaded;

        public static void RaiseHit(in HitInfo hit) => HitLanded?.Invoke(hit);
        public static void RaiseEvaded(in HitInfo hit) => HitEvaded?.Invoke(hit);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            HitLanded = null;
            HitEvaded = null;
        }
    }
}
