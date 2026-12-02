using System.Collections.Generic;

namespace MH.Combat
{
    /// <summary>
    /// 單次揮擊的重複命中過濾。以「受擊者本體」為鍵（不是 Collider）：
    /// 魔物有多個 Hurtbox（頭、腹、尾），同一段判定只能打中同一隻一次。
    /// </summary>
    public class HitList
    {
        readonly HashSet<IDamageable> _hit = new();

        public int Count => _hit.Count;

        public bool Contains(IDamageable target) => _hit.Contains(target);

        /// <summary>第一次加入回傳 true。</summary>
        public bool TryAdd(IDamageable target) => target != null && _hit.Add(target);

        public void Clear() => _hit.Clear();
    }
}
