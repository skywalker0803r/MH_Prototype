using System.Collections.Generic;
using MH.Data;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// 自動偵測攻擊動畫的揮擊段落（Humanoid 上半身肌肉曲線的「動作量」分析）。
    ///
    /// Mixamo 的攻擊動畫常是「多刀連段」且全程都在動（例如 Great Sword Slash：3.5 秒、三刀），
    /// 所以不能用「動作量低於全域峰值 X%」來切。這裡改用「峰值 / 谷值」分段：
    ///
    ///   動作量 ▂▃▅▃▂▃▅██▅▂▁▂▅███▅▃▂▃▅██▇▅▃▂
    ///                 ↑p1       ↑p2        ↑p3      每個峰值 = 一刀
    ///             ↑hold     ↑end                     hold = 峰值前的谷（舉劍最高點 / 蓄力停格）
    ///                                                end  = 峰值後的谷（收招）
    ///   判定窗口 = 該峰值附近動作量 ≥ 55% 的區間
    ///
    /// 每招選哪一刀：蓄力斬 / 真蓄力斬 / 鐵山靠 → 最強那刀；強蓄力斬 → 最後一刀；橫掃 → 第一刀。
    /// 在 Attack Timeline 視窗可以改選其他刀。
    /// </summary>
    public static class SwingDetector
    {
        const int Samples = 180;
        const float MinPeakRatio = 0.35f;      // 峰值至少要有全域最大值的 35%
        const float UsableSwingRatio = 0.6f;   // 自動選刀時只考慮夠大的揮擊
        const float HitThreshold = 0.55f;      // 判定 = 峰值 55% 以上
        const float WindupSeconds = 0.45f;     // 蓄力招式的舉劍段最長取多少
        const float LeadSeconds = 0.08f;       // 不可蓄力招式在谷值前多留一點預備

        public struct Swing
        {
            public float Start, Hold, Peak, End;   // clip 正規化時間
            public float HitStart, HitEnd;
            public float Strength;                 // 相對最強一刀 0~1
        }

        [MenuItem("MH/Animation/5. Auto-Detect Attack Timing", priority = 105)]
        static void Menu()
        {
            int n = DetectAll(onlyUntouched: false);
            Debug.Log($"[MH] 已自動偵測 {n} 招的揮擊段落（clip 截段、蓄力停格、判定窗口）。可在 Attack Timeline 改選其他刀或微調。");
        }

        /// <summary>onlyUntouched：只處理尚未截段的招式（clipStart 0 且 clipEnd ≥ 0.99），避免覆蓋手動調整。</summary>
        public static int DetectAll(bool onlyUntouched)
        {
            var set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationPipeline.AnimationSetPath);
            if (set == null || set.attacks == null) return 0;

            int count = 0;
            for (int i = 0; i < set.attacks.Length; i++)
            {
                var entry = set.attacks[i];
                if (entry.action == null || entry.clip == null) continue;
                if (onlyUntouched && (entry.clipStart > 0.001f || (entry.clipEnd > 0f && entry.clipEnd < 0.99f))) continue;
                if (Apply(set, i, -1)) count++;
            }

            AssetDatabase.SaveAssets();
            return count;
        }

        /// <summary>swingIndex &lt; 0：依招式自動選刀。</summary>
        public static bool Apply(PlayerAnimationSetSO set, int index, int swingIndex)
        {
            var entry = set.attacks[index];
            var action = entry.action;
            var swings = Detect(entry.clip);
            if (swings.Count == 0) return false;

            if (swingIndex < 0 || swingIndex >= swings.Count) swingIndex = AutoChoose(action.actionId, swings);
            var sw = swings[swingIndex];

            Undo.RecordObject(set, "Auto-Detect Swing");
            Undo.RecordObject(action, "Auto-Detect Swing");

            float len = entry.clip.length;
            float holdN = sw.Hold;
            float startN = action.isChargeable
                ? Mathf.Max(sw.Start, holdN - WindupSeconds / len)
                : Mathf.Max(sw.Start, holdN - LeadSeconds / len);

            entry.clipStart = Mathf.Clamp01(startN);
            entry.clipEnd = Mathf.Clamp01(sw.End);
            entry.chargeHold = action.isChargeable ? holdN : 0f;
            set.attacks[index] = entry;

            // 判定窗口：換算成 Release 段的正規化時間
            float relStart = entry.ReleaseStart(action.isChargeable);
            float relLen = Mathf.Max(0.0001f, entry.SafeEnd - relStart);
            float h0 = Mathf.Clamp01((sw.HitStart - relStart) / relLen);
            float h1 = Mathf.Clamp01((sw.HitEnd - relStart) / relLen);
            if (h1 - h0 < 0.05f) h1 = Mathf.Min(1f, h0 + 0.08f);

            if (action.hitWindows == null || action.hitWindows.Length <= 1)
            {
                action.hitWindows = new[] { new HitWindow(h0, h1) };
            }
            else
            {
                // 多段攻擊（真蓄力斬）：最後一段 = 主揮擊，前面的段落等比例放在主揮擊之前
                var windows = action.hitWindows;
                int last = windows.Length - 1;
                windows[last] = new HitWindow(h0, h1, windows[last].motionValueScale);
                float span = Mathf.Max(0.04f, h0 / (last + 1));
                for (int w = 0; w < last; w++)
                {
                    float s = Mathf.Max(0f, h0 - span * (last - w) - 0.02f);
                    windows[w] = new HitWindow(s, s + span * 0.7f, windows[w].motionValueScale);
                }
                action.hitWindows = windows;
            }

            // 取消窗口不可早於判定結束（否則還沒砍到就能取消）
            if (action.cancelWindows != null)
            {
                var cancels = action.cancelWindows;
                for (int c = 0; c < cancels.Length; c++)
                {
                    if (cancels[c].startNormalized < h1 + 0.05f)
                    {
                        cancels[c].startNormalized = Mathf.Min(0.95f, h1 + 0.1f);
                        if (cancels[c].endNormalized < cancels[c].startNormalized) cancels[c].endNormalized = 1f;
                    }
                }
                action.cancelWindows = cancels;
            }

            float releaseSeconds = (entry.SafeEnd - relStart) * len;
            Debug.Log($"[MH] {action.actionId} ← {entry.clip.name} 第 {swingIndex + 1}/{swings.Count} 刀：" +
                      $"截取 {entry.clipStart * len:F2}s ~ {entry.SafeEnd * len:F2}s" +
                      (action.isChargeable ? $"，蓄力停格 {holdN * len:F2}s" : string.Empty) +
                      $"，出招段原長 {releaseSeconds:F2}s（duration {action.duration:F2}s → ×{releaseSeconds / Mathf.Max(0.01f, action.duration):F2}）" +
                      $"，判定 {h0:F2}~{h1:F2}");

            EditorUtility.SetDirty(set);
            EditorUtility.SetDirty(action);
            return true;
        }

        static int AutoChoose(string actionId, List<Swing> swings)
        {
            var usable = new List<int>();
            for (int i = 0; i < swings.Count; i++)
                if (swings[i].Strength >= UsableSwingRatio) usable.Add(i);
            if (usable.Count == 0) usable.Add(Strongest(swings));

            switch (actionId)
            {
                case "GS_WideSlash": return usable[0];
                case "GS_StrongChargeSlash": return usable[usable.Count - 1];
                default: return Strongest(swings);
            }
        }

        static int Strongest(List<Swing> swings)
        {
            int best = 0;
            for (int i = 1; i < swings.Count; i++) if (swings[i].Strength > swings[best].Strength) best = i;
            return best;
        }

        // ───── 分析 ─────

        public static List<Swing> Detect(AnimationClip clip)
        {
            var result = new List<Swing>();
            if (clip == null || clip.length <= 0.05f) return result;

            var bindings = AnimationUtility.GetCurveBindings(clip);
            var curves = new List<AnimationCurve>();
            foreach (var b in bindings)
            {
                if (!IsUpperBodyCurve(b)) continue;
                var c = AnimationUtility.GetEditorCurve(clip, b);
                if (c != null && c.length > 1) curves.Add(c);
            }

            // Generic 骨架（怪物素材）：改用所有骨骼的旋轉曲線
            if (curves.Count == 0)
            {
                foreach (var b in bindings)
                {
                    if (b.type != typeof(Transform)) continue;
                    if (!b.propertyName.StartsWith("m_LocalRotation") && !b.propertyName.StartsWith("localEulerAngles")) continue;
                    var c = AnimationUtility.GetEditorCurve(clip, b);
                    if (c != null && c.length > 1) curves.Add(c);
                }
            }
            if (curves.Count == 0) return result;

            float len = clip.length;
            float dt = len / Samples;
            var raw = new float[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float t0 = i * dt, t1 = (i + 1) * dt;
                float sum = 0f;
                foreach (var c in curves) sum += Mathf.Abs(c.Evaluate(t1) - c.Evaluate(t0));
                raw[i] = sum;
            }
            var e = Smooth(raw, 4);

            float globalMax = 0f;
            foreach (var v in e) globalMax = Mathf.Max(globalMax, v);
            if (globalMax <= 0.0001f) return result;

            // 峰值（局部最大，且夠大）
            var peaks = new List<int>();
            int minSep = Mathf.Max(1, Mathf.RoundToInt(0.3f / len * Samples));
            for (int i = 1; i < Samples - 1; i++)
            {
                if (e[i] < e[i - 1] || e[i] < e[i + 1] || e[i] < globalMax * MinPeakRatio) continue;

                if (peaks.Count > 0)
                {
                    int q = peaks[peaks.Count - 1];
                    float valley = MinValue(e, q, i);
                    // 太近、或中間沒有明顯的谷 → 視為同一刀，保留較高者
                    if (i - q < minSep || valley > 0.8f * Mathf.Min(e[i], e[q]))
                    {
                        if (e[i] > e[q]) peaks[peaks.Count - 1] = i;
                        continue;
                    }
                }
                peaks.Add(i);
            }

            for (int k = 0; k < peaks.Count; k++)
            {
                int p = peaks[k];
                int lo = k > 0 ? peaks[k - 1] : 0;
                int hi = k + 1 < peaks.Count ? peaks[k + 1] : Samples - 1;

                int hold = MinIndex(e, lo, p);
                int end = MinIndex(e, p, hi);

                float thr = e[p] * HitThreshold;
                int h0 = p, h1 = p;
                while (h0 > hold && e[h0 - 1] >= thr) h0--;
                while (h1 < end && e[h1 + 1] >= thr) h1++;

                float N(int i) => Mathf.Clamp01((float)i / Samples);
                result.Add(new Swing
                {
                    Start = N(lo),
                    Hold = N(hold),
                    Peak = N(p),
                    End = N(Mathf.Min(Samples, end + 3)),
                    HitStart = N(h0),
                    HitEnd = N(h1 + 1),
                    Strength = e[p] / globalMax,
                });
            }
            return result;
        }

        static float MinValue(float[] e, int from, int to)
        {
            float m = float.MaxValue;
            for (int i = from; i <= to; i++) m = Mathf.Min(m, e[i]);
            return m;
        }

        static int MinIndex(float[] e, int from, int to)
        {
            int best = from;
            for (int i = from; i <= to; i++) if (e[i] < e[best]) best = i;
            return best;
        }

        static bool IsUpperBodyCurve(EditorCurveBinding b)
        {
            if (b.type != typeof(Animator)) return false;               // Humanoid 肌肉曲線
            var n = b.propertyName;
            if (n.StartsWith("Root") || n.Contains(".")) return false;  // RootT/RootQ、手指、IK 目標
            return n.Contains("Arm") || n.Contains("Shoulder") || n.Contains("Hand")
                   || n.Contains("Spine") || n.Contains("Chest");
        }

        static float[] Smooth(float[] src, int radius)
        {
            var dst = new float[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                float sum = 0f;
                int n = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int j = i + k;
                    if (j < 0 || j >= src.Length) continue;
                    sum += src[j];
                    n++;
                }
                dst[i] = sum / n;
            }
            return dst;
        }
    }
}
