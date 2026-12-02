using System.Collections.Generic;
using System.IO;
using System.Linq;
using MH.Data;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// MH ▸ Animation ▸ 2. Auto-Fill Animation Set
    /// 依 clip 名稱（= 檔名）把動畫填進 PlayerAnimationSet 的空槽位。
    /// 規則：每組關鍵字全部出現才算符合，「-字」表示不能出現；依序嘗試，第一個符合的勝出。
    /// 填錯或沒填到的，直接在 Inspector 拖曳修正即可（之後再跑也不會覆蓋已填的槽位）。
    /// </summary>
    public static class AnimationSetAutoFill
    {
        [MenuItem("MH/Animation/2. Auto-Fill Animation Set", priority = 102)]
        public static void AutoFill()
        {
            var clips = AnimationPipeline.LoadAllClips();
            var set = AnimationPipeline.LoadOrCreateSet();

            if (set.characterModel == null)
            {
                var charPath = AnimationPipeline.FindCharacterPath(AnimationPipeline.FindFbxPaths());
                if (charPath != null) set.characterModel = AssetDatabase.LoadAssetAtPath<GameObject>(charPath);
            }

            if (clips.Count == 0)
            {
                EditorUtility.DisplayDialog("MH", $"{AnimationPipeline.ArtFolder} 中沒有動畫 clip。請先執行 1. Fix Mixamo Imports。", "OK");
                return;
            }

            var used = new HashSet<AnimationClip>();
            var log = new List<string>();

            void Fill(ref AnimationClip slot, string slotName, params string[] rules)
            {
                if (slot != null) { used.Add(slot); return; }
                slot = Match(clips, used, rules);
                if (slot != null) { used.Add(slot); log.Add($"{slotName} ← {slot.name}"); }
                else log.Add($"<color=#ff8080>{slotName} ← （沒找到）</color>");
            }

            // 先填「拔刀」類（含 sword 字樣），避免被一般 idle / walk 搶走
            Fill(ref set.drawnIdle, "Drawn Idle", "great sword idle", "sword idle", "sword|idle");
            Fill(ref set.drawnWalk, "Drawn Walk", "great sword walk", "sword|walk");
            Fill(ref set.draw, "Draw", "draw|sword", "unsheath", "withdraw", "draw");
            Fill(ref set.sheathe, "Sheathe", "sheath|-unsheath", "sheathe", "put away");

            Fill(ref set.idle, "Idle", "breathing idle", "idle|-sword", "idle");
            Fill(ref set.walk, "Walk", "walking|-sword", "walk|-sword");
            Fill(ref set.jog, "Jog", "jog", "standard run", "running|-sword|-fast", "run|-sword|-fast");
            Fill(ref set.sprint, "Sprint", "sprint", "fast run", "run|fast");
            Fill(ref set.roll, "Roll", "roll", "dodg", "dive");
            Fill(ref set.exhausted, "Exhausted", "out of breath", "tired", "exhaust");
            Fill(ref set.drink, "Drink", "drinking", "drink");

            Fill(ref set.hitKnockdown, "Hit Knockdown", "knocked down", "knockdown", "falling back", "fall|back");
            Fill(ref set.getUp, "Get Up", "getting up", "get up", "standing up", "stand up");
            Fill(ref set.hitKnockback, "Hit Knockback", "big hit", "knockback", "knock back", "stumble");
            Fill(ref set.hitFlinch, "Hit Flinch", "sword|impact", "hit reaction", "impact", "hit");

            // ── 攻擊 ──
            var actions = AnimationPipeline.LoadAttackActions();
            var entries = (set.attacks ?? new AttackAnimEntry[0]).ToList();

            foreach (var action in actions)
            {
                int idx = entries.FindIndex(e => e.action == action);
                if (idx >= 0 && entries[idx].clip != null) continue;

                var rules = AttackRules(action.actionId);
                // 攻擊動畫可以共用（例如三種蓄力斬都用同一支 Slash），所以不排除已使用的 clip
                var clip = Match(clips, null, rules);
                var entry = AttackAnimEntry.Create(action, clip, action.isChargeable ? 0.3f : 0f);

                if (idx >= 0) entries[idx] = entry;
                else entries.Add(entry);

                log.Add(clip != null ? $"{action.actionId} ← {clip.name}" : $"<color=#ff8080>{action.actionId} ← （沒找到）</color>");
            }
            set.attacks = entries.ToArray();

            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            Selection.activeObject = set;

            Debug.Log("[MH] Auto-Fill Animation Set 完成（已填的槽位不會被覆蓋）：\n" + string.Join("\n", log));
        }

        static string[] AttackRules(string actionId) => actionId switch
        {
            "GS_ChargeSlash" => new[] { "downward slash", "great sword slash", "sword|slash", "slash", "attack" },
            "GS_StrongChargeSlash" => new[] { "power slash", "high spin", "sword|slash", "slash", "attack" },
            "GS_TrueChargeSlash" => new[] { "jump attack", "power slash", "sword|attack", "slash", "attack" },
            "GS_WideSlash" => new[] { "horizontal", "spin", "sword|slash", "slash", "attack" },
            "GS_Tackle" => new[] { "kick", "shoulder", "sword|casting", "impact", "attack" },
            _ => new[] { "sword|slash", "slash", "attack" },
        };

        /// <summary>規則格式："a|b|-c" = 名稱同時包含 a 與 b，且不包含 c。</summary>
        static AnimationClip Match(List<AnimationClip> clips, HashSet<AnimationClip> exclude, string[] rules)
        {
            foreach (var rule in rules)
            {
                var parts = rule.Split('|');
                foreach (var clip in clips)
                {
                    if (exclude != null && exclude.Contains(clip)) continue;
                    var name = clip.name.ToLowerInvariant().Replace('_', ' ');
                    bool ok = true;
                    foreach (var part in parts)
                    {
                        if (part.StartsWith("-"))
                        {
                            if (name.Contains(part.Substring(1))) { ok = false; break; }
                        }
                        else if (!name.Contains(part)) { ok = false; break; }
                    }
                    if (ok) return clip;
                }
            }
            return null;
        }
    }
}
