using UnityEngine;

namespace MH.Input
{
    public struct BufferedCommand
    {
        public CommandType Type;

        /// <summary>按下時的 Time.unscaledTime。</summary>
        public float Timestamp;

        /// <summary>按下「那一刻」的搖桿方向（翻滾方向以此為準，而不是執行那一刻）。</summary>
        public Vector2 MoveInput;

        public bool Consumed;

        public BufferedCommand(CommandType type, float timestamp, Vector2 moveInput)
        {
            Type = type;
            Timestamp = timestamp;
            MoveInput = moveInput;
            Consumed = false;
        }

        public override string ToString() => $"{Type}@{Timestamp:F2}";
    }
}
