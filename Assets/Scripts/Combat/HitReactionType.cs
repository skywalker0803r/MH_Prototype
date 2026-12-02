namespace MH.Combat
{
    /// <summary>命中目標時造成的反應等級（數字越大越強）。</summary>
    public enum HitReactionType
    {
        None = 0,
        Flinch = 1,      // 小硬直
        Knockback = 2,   // 擊退
        Knockdown = 3,   // 倒地
    }

    public enum DamageType
    {
        Sever,   // 斬擊（大劍）
        Blunt,   // 打擊
        Shot,    // 彈
    }
}
