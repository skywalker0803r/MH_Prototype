using MH.Core;
using UnityEngine;

namespace MH.Combat
{
    /// <summary>可受傷的實體（玩家、魔物、木樁）。一個實體可以有多個 Hurtbox，但只有一個 IDamageable。</summary>
    public interface IDamageable
    {
        /// <summary>實體根物件（用來排除「打到自己」）。</summary>
        GameObject Root { get; }

        /// <summary>回傳 true 表示傷害成立；false 表示被過濾（無敵幀、已死亡…）。</summary>
        bool ReceiveHit(in HitInfo hit);
    }

    /// <summary>擁有本地時鐘的實體（頓幀凍結對象）。</summary>
    public interface IClockOwner
    {
        LocalClock Clock { get; }
    }
}
