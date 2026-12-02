using System;

namespace MH.Input
{
    /// <summary>會進入輸入緩衝的「離散指令」。連續輸入（搖桿、按住）不在此列。</summary>
    public enum CommandType : byte
    {
        None = 0,
        Attack = 1,
        Special = 2,
        Dodge = 3,
        Sheathe = 4,
        UseItem = 5,
    }

    [Flags]
    public enum CommandMask
    {
        None = 0,
        Attack = 1 << (int)CommandType.Attack,
        Special = 1 << (int)CommandType.Special,
        Dodge = 1 << (int)CommandType.Dodge,
        Sheathe = 1 << (int)CommandType.Sheathe,
        UseItem = 1 << (int)CommandType.UseItem,
        All = ~0,
    }

    public static class CommandTypeExtensions
    {
        public static CommandMask ToMask(this CommandType type)
            => type == CommandType.None ? CommandMask.None : (CommandMask)(1 << (int)type);

        public static bool Contains(this CommandMask mask, CommandType type)
            => (mask & type.ToMask()) != 0;
    }
}
