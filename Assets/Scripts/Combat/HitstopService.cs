namespace MH.Combat
{
    /// <summary>
    /// 頓幀：凍結攻擊者（與受擊者）的本地時鐘，不動 Time.timeScale。
    /// 重複請求取較長者（由 LocalClock.Freeze 保證），不疊加。
    /// </summary>
    public static class HitstopService
    {
        public static void Apply(IClockOwner attacker, IClockOwner target, float duration, bool targetToo)
        {
            if (duration <= 0f) return;
            attacker?.Clock?.Freeze(duration);
            if (targetToo && target != null && !ReferenceEquals(target, attacker))
                target.Clock?.Freeze(duration);
        }
    }
}
