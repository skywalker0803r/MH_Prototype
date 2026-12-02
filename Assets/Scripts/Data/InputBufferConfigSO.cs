using System;
using MH.Input;
using UnityEngine;

namespace MH.Data
{
    [CreateAssetMenu(fileName = "InputBufferConfig", menuName = "MH/Config/Input Buffer")]
    public class InputBufferConfigSO : ScriptableObject
    {
        [Tooltip("指令預設有效時間（秒）。例：在後搖結束前 0.2 秒內按下的翻滾仍會在取消窗口開啟時執行。")]
        [Min(0f)] public float defaultWindow = 0.2f;

        [Tooltip("個別指令覆寫有效時間。")]
        public CommandWindowOverride[] overrides = Array.Empty<CommandWindowOverride>();

        [Serializable]
        public struct CommandWindowOverride
        {
            public CommandType command;
            [Min(0f)] public float window;
        }

        public float GetWindow(CommandType type)
        {
            if (overrides != null)
            {
                for (int i = 0; i < overrides.Length; i++)
                    if (overrides[i].command == type) return overrides[i].window;
            }
            return defaultWindow;
        }
    }
}
