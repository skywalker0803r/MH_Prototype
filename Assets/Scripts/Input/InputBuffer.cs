using System.Text;
using MH.Data;
using UnityEngine;

namespace MH.Input
{
    /// <summary>
    /// 預輸入緩衝。只負責「記住」指令；何時執行由狀態決定：
    /// 狀態在自己的可取消窗口內，每幀呼叫 TryConsume(allowedMask)。
    /// 過期採「惰性判斷」，不需要每幀清理。零 GC（環狀陣列）。
    /// </summary>
    public class InputBuffer
    {
        const int Capacity = 8;

        public static readonly CommandType[] DefaultPriority =
        {
            CommandType.Dodge,
            CommandType.Special,
            CommandType.Attack,
            CommandType.Sheathe,
            CommandType.UseItem,
        };

        readonly BufferedCommand[] _ring = new BufferedCommand[Capacity];
        readonly InputBufferConfigSO _config;
        int _head;   // 下一個寫入位置
        int _count;

        public bool VerboseLog { get; set; }

        public InputBuffer(InputBufferConfigSO config)
        {
            _config = config;
        }

        public void Push(CommandType type, Vector2 moveInput)
        {
            if (type == CommandType.None) return;

            _ring[_head] = new BufferedCommand(type, Time.unscaledTime, moveInput);
            _head = (_head + 1) % Capacity;
            if (_count < Capacity) _count++;

            if (VerboseLog)
                Debug.Log($"<color=#c8a2ff>[InputBuffer]</color> Push {type}  move=({moveInput.x:F2},{moveInput.y:F2})  t={Time.unscaledTime:F2}");
        }

        /// <summary>依預設優先序（Dodge > Special > Attack > Sheathe）消費一個允許的指令。</summary>
        public bool TryConsume(CommandMask allowed, out BufferedCommand command)
            => TryConsume(allowed, DefaultPriority, out command);

        /// <summary>
        /// 依 priority 順序，從「最新」往舊找第一個未過期、未消費且被允許的指令。
        /// 消費成功時，比它更早的所有指令一併作廢（避免舊輸入在之後突然觸發）。
        /// </summary>
        public bool TryConsume(CommandMask allowed, CommandType[] priority, out BufferedCommand command)
        {
            float now = Time.unscaledTime;

            for (int p = 0; p < priority.Length; p++)
            {
                var type = priority[p];
                if (!allowed.Contains(type)) continue;

                for (int i = 0; i < _count; i++)
                {
                    int idx = IndexFromNewest(i);
                    ref var c = ref _ring[idx];
                    if (c.Type != type || !IsAlive(c, now)) continue;

                    command = c;
                    InvalidateOlderOrEqual(c.Timestamp);

                    if (VerboseLog)
                        Debug.Log($"<color=#c8a2ff>[InputBuffer]</color> Consume {type}  (等待 {now - command.Timestamp:F3}s)");
                    return true;
                }
            }

            command = default;
            return false;
        }

        /// <summary>只查看，不消費。</summary>
        public bool Peek(CommandType type)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < _count; i++)
            {
                ref var c = ref _ring[IndexFromNewest(i)];
                if (c.Type == type && IsAlive(c, now)) return true;
            }
            return false;
        }

        public void Clear()
        {
            for (int i = 0; i < Capacity; i++) _ring[i] = default;
            _head = 0;
            _count = 0;
        }

        /// <summary>除錯用（會配置字串）。</summary>
        public string Describe()
        {
            float now = Time.unscaledTime;
            var sb = new StringBuilder();
            for (int i = 0; i < _count; i++)
            {
                ref var c = ref _ring[IndexFromNewest(i)];
                if (!IsAlive(c, now)) continue;
                float remain = _config.GetWindow(c.Type) - (now - c.Timestamp);
                if (sb.Length > 0) sb.Append("  ");
                sb.Append(c.Type).Append('(').Append(remain.ToString("F2")).Append("s)");
            }
            return sb.Length == 0 ? "—" : sb.ToString();
        }

        int IndexFromNewest(int i) => (_head - 1 - i + Capacity * 2) % Capacity;

        bool IsAlive(in BufferedCommand c, float now)
            => c.Type != CommandType.None
               && !c.Consumed
               && now - c.Timestamp <= _config.GetWindow(c.Type);

        void InvalidateOlderOrEqual(float timestamp)
        {
            for (int i = 0; i < _count; i++)
            {
                ref var c = ref _ring[IndexFromNewest(i)];
                if (c.Timestamp <= timestamp) c.Consumed = true;
            }
        }
    }
}
