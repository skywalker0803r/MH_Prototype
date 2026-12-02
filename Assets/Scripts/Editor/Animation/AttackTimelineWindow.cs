using MH.Data;
using MH.Player;
using UnityEditor;
using UnityEngine;

namespace MH.EditorTools
{
    /// <summary>
    /// MH ▸ Animation ▸ Attack Timeline
    /// 在 Scene 中把角色擺到某招 Release 段的任一時間點，對照劍的位置設定判定 / 取消 / 霸體區間。
    ///
    /// 使用：選招式 → 勾 Preview → 拖動時間軸（Scene 會即時更新姿勢，WeaponTracer 的黃點標出劍身）→
    ///       在劍剛要碰到目標時按「Hit 開始 = 這裡」，揮過去後按「Hit 結束 = 這裡」。
    /// 只在 Edit 模式使用（Play 中會自動停止預覽）。
    /// </summary>
    public class AttackTimelineWindow : EditorWindow
    {
        AttackActionSO _action;
        PlayerAnimationSetSO _set;
        Animator _animator;
        float _n;
        bool _preview;
        int _selectedHit;
        Vector2 _scroll;

        // 預覽時暫時把武器移到手上（結束後還原）
        WeaponSocketSwitcher _switcher;
        Transform _weaponOriginalParent;
        Vector3 _weaponOriginalPos;
        Quaternion _weaponOriginalRot;

        [MenuItem("MH/Animation/Attack Timeline", priority = 110)]
        static void Open()
        {
            var w = GetWindow<AttackTimelineWindow>("Attack Timeline");
            w.minSize = new Vector2(420f, 360f);
            w.AutoAssign();
        }

        void AutoAssign()
        {
            if (_set == null) _set = AssetDatabase.LoadAssetAtPath<PlayerAnimationSetSO>(AnimationPipeline.AnimationSetPath);
            if (_animator == null)
            {
                var pa = FindAnyObjectByType<PlayerAnimator>();
                if (pa != null) _animator = pa.Animator;
            }
            if (_action == null && Selection.activeObject is AttackActionSO selected) _action = selected;
        }

        void OnEnable() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            StopPreview();
        }

        void OnSelectionChange()
        {
            if (Selection.activeObject is AttackActionSO a && a != _action)
            {
                _action = a;
                _selectedHit = 0;
                Repaint();
            }
        }

        void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) StopPreview();
        }

        void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUI.BeginChangeCheck();
            _action = (AttackActionSO)EditorGUILayout.ObjectField("招式", _action, typeof(AttackActionSO), false);
            _set = (PlayerAnimationSetSO)EditorGUILayout.ObjectField("Animation Set", _set, typeof(PlayerAnimationSetSO), false);
            _animator = (Animator)EditorGUILayout.ObjectField("角色 Animator", _animator, typeof(Animator), true);
            if (EditorGUI.EndChangeCheck()) SampleIfPreviewing();

            if (_action == null || _set == null)
            {
                EditorGUILayout.HelpBox("選擇一個 AttackActionSO（也可以在 Project 視窗點選）。", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }

            bool hasEntry = _set.TryGetAttack(_action, out var entry);
            if (!hasEntry)
                EditorGUILayout.HelpBox($"PlayerAnimationSet 沒有 {_action.actionId} 的動畫。", MessageType.Warning);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(!hasEntry || _animator == null || Application.isPlaying))
            {
                bool p = EditorGUILayout.Toggle("Preview（Scene 中擺姿勢）", _preview);
                if (p != _preview)
                {
                    if (p) StartPreview(); else StopPreview();
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Release 段正規化時間（duration {_action.duration:F2}s）", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _n = EditorGUILayout.Slider(_n, 0f, 1f);
            if (EditorGUI.EndChangeCheck()) SampleIfPreviewing();

            var barRect = GUILayoutUtility.GetRect(position.width - 20f, 70f);
            DrawTimeline(barRect);

            if (hasEntry)
            {
                float clipN = entry.ReleaseToClip(_n, _action.isChargeable);
                EditorGUILayout.LabelField($"= {entry.clip.name} 第 {clipN * entry.clip.length * entry.clip.frameRate:F0} 格（clip {clipN:F3}）");
            }

            EditorGUILayout.Space();
            DrawHitWindowEditor();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("動畫段落", EditorStyles.boldLabel);
            if (hasEntry) DrawEntryEditor(entry);

            EditorGUILayout.EndScrollView();
        }

        // ───── 時間軸 ─────

        void DrawTimeline(Rect rect)
        {
            EditorGUI.DrawRect(rect, new Color(0.15f, 0.15f, 0.15f));
            float rowH = rect.height / 3f;

            // Row 0：判定
            if (_action.hitWindows != null)
                for (int i = 0; i < _action.hitWindows.Length; i++)
                {
                    var w = _action.hitWindows[i];
                    var col = i == _selectedHit ? new Color(1f, 0.3f, 0.25f) : new Color(0.7f, 0.2f, 0.2f);
                    DrawSpan(rect, 0, rowH, w.startNormalized, w.endNormalized, col);
                }

            // Row 1：取消窗口
            if (_action.cancelWindows != null)
                foreach (var w in _action.cancelWindows)
                    DrawSpan(rect, 1, rowH, w.startNormalized, w.endNormalized, new Color(0.25f, 0.7f, 0.35f));

            // Row 2：霸體
            if (_action.HasHyperArmor)
                DrawSpan(rect, 2, rowH, _action.hyperArmorStart, _action.hyperArmorEnd, new Color(0.9f, 0.75f, 0.1f));

            var labelStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Color.white } };
            GUI.Label(new Rect(rect.x + 4f, rect.y, 80f, rowH), "判定", labelStyle);
            GUI.Label(new Rect(rect.x + 4f, rect.y + rowH, 80f, rowH), "取消", labelStyle);
            GUI.Label(new Rect(rect.x + 4f, rect.y + rowH * 2f, 80f, rowH), "霸體", labelStyle);

            float x = Mathf.Lerp(rect.x, rect.xMax, _n);
            EditorGUI.DrawRect(new Rect(x - 1f, rect.y, 2f, rect.height), Color.white);

            // 點擊時間軸直接跳到該時間
            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && rect.Contains(e.mousePosition))
            {
                _n = Mathf.InverseLerp(rect.x, rect.xMax, e.mousePosition.x);
                SampleIfPreviewing();
                e.Use();
                Repaint();
            }
        }

        static void DrawSpan(Rect rect, int row, float rowH, float start, float end, Color color)
        {
            float x0 = Mathf.Lerp(rect.x, rect.xMax, Mathf.Clamp01(start));
            float x1 = Mathf.Lerp(rect.x, rect.xMax, Mathf.Clamp01(end));
            EditorGUI.DrawRect(new Rect(x0, rect.y + row * rowH + 2f, Mathf.Max(2f, x1 - x0), rowH - 4f), color);
        }

        // ───── 判定編輯 ─────

        void DrawHitWindowEditor()
        {
            EditorGUILayout.LabelField("判定窗口", EditorStyles.boldLabel);
            var windows = _action.hitWindows ?? new HitWindow[0];

            if (windows.Length > 0)
            {
                var labels = new string[windows.Length];
                for (int i = 0; i < windows.Length; i++)
                    labels[i] = $"Hit {i}  ({windows[i].startNormalized:F2}–{windows[i].endNormalized:F2})";
                _selectedHit = Mathf.Clamp(_selectedHit, 0, windows.Length - 1);
                _selectedHit = GUILayout.SelectionGrid(_selectedHit, labels, 1);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Hit 開始 = 這裡")) ModifyHit(w => { w.startNormalized = _n; if (w.endNormalized < _n) w.endNormalized = Mathf.Min(1f, _n + 0.05f); return w; });
                    if (GUILayout.Button("Hit 結束 = 這裡")) ModifyHit(w => { w.endNormalized = Mathf.Max(_n, w.startNormalized); return w; });
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("新增判定（從這裡開始）"))
                {
                    Undo.RecordObject(_action, "Add Hit Window");
                    var list = new System.Collections.Generic.List<HitWindow>(windows) { new HitWindow(_n, Mathf.Min(1f, _n + 0.1f)) };
                    _action.hitWindows = list.ToArray();
                    _selectedHit = list.Count - 1;
                    EditorUtility.SetDirty(_action);
                }
                using (new EditorGUI.DisabledScope(windows.Length == 0))
                {
                    if (GUILayout.Button("刪除選取的判定"))
                    {
                        Undo.RecordObject(_action, "Remove Hit Window");
                        var list = new System.Collections.Generic.List<HitWindow>(windows);
                        list.RemoveAt(_selectedHit);
                        _action.hitWindows = list.ToArray();
                        _selectedHit = Mathf.Max(0, _selectedHit - 1);
                        EditorUtility.SetDirty(_action);
                    }
                }
            }
        }

        void ModifyHit(System.Func<HitWindow, HitWindow> modify)
        {
            Undo.RecordObject(_action, "Edit Hit Window");
            var windows = _action.hitWindows;
            windows[_selectedHit] = modify(windows[_selectedHit]);
            _action.hitWindows = windows;
            EditorUtility.SetDirty(_action);
        }

        // ───── 段落編輯 ─────

        void DrawEntryEditor(AttackAnimEntry entry)
        {
            int index = System.Array.FindIndex(_set.attacks, a => a.action == _action);
            if (index < 0) return;

            EditorGUI.BeginChangeCheck();
            float start = EditorGUILayout.Slider("Clip 開始", entry.clipStart, 0f, 1f);
            float end = EditorGUILayout.Slider("Clip 結束", entry.SafeEnd, 0f, 1f);
            float hold = entry.chargeHold;
            if (_action.isChargeable)
                hold = EditorGUILayout.Slider("蓄力停格（舉劍最高點）", entry.chargeHold, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_set, "Edit Attack Anim Entry");
                entry.clipStart = start;
                entry.clipEnd = end;
                entry.chargeHold = hold;
                _set.attacks[index] = entry;
                EditorUtility.SetDirty(_set);
                SampleIfPreviewing();
            }

            // 自動偵測：一支動畫可能有好幾刀，列出來讓你選
            var swings = SwingDetector.Detect(entry.clip);
            if (swings.Count == 0)
            {
                EditorGUILayout.HelpBox($"{entry.clip.name} 無法自動偵測揮擊（不是 Humanoid 動畫？）", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.LabelField($"自動偵測：{entry.clip.name} 共 {swings.Count} 刀（點選即套用：截段 / 蓄力停格 / 判定）", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int i = 0; i < swings.Count; i++)
                    {
                        var sw = swings[i];
                        string label = $"第 {i + 1} 刀\n{sw.Peak * entry.clip.length:F2}s  強度 {sw.Strength * 100f:F0}%";
                        if (GUILayout.Button(label, GUILayout.Height(34f)))
                        {
                            SwingDetector.Apply(_set, index, i);
                            AssetDatabase.SaveAssets();
                            SampleIfPreviewing();
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }

            if (_action.isChargeable && GUILayout.Button("把「目前預覽位置」設為蓄力停格"))
            {
                Undo.RecordObject(_set, "Set Charge Hold");
                entry.chargeHold = entry.ReleaseToClip(_n, true);
                _set.attacks[index] = entry;
                EditorUtility.SetDirty(_set);
            }

            float releaseLen = entry.clip.length * (entry.SafeEnd - entry.ReleaseStart(_action.isChargeable));
            EditorGUILayout.HelpBox(
                $"Release 段動畫原長 {releaseLen:F2}s，目前 duration {_action.duration:F2}s → 播放速度 ×{releaseLen / Mathf.Max(0.01f, _action.duration):F2}",
                MessageType.None);

            if (GUILayout.Button("Sync Duration To Clip（以動畫原速播放）"))
            {
                Undo.RecordObject(_action, "Sync Duration");
                _action.duration = Mathf.Max(0.05f, releaseLen);
                if (_action.isChargeable)
                    _action.windupDuration = Mathf.Max(0.05f, entry.clip.length * (entry.SafeHold - entry.clipStart));
                EditorUtility.SetDirty(_action);
            }
        }

        // ───── 預覽 ─────

        void StartPreview()
        {
            if (_animator == null) return;
            _preview = true;
            AnimationMode.StartAnimationMode();

            _switcher = FindAnyObjectByType<WeaponSocketSwitcher>();
            if (_switcher != null && _switcher.WeaponRoot != null)
            {
                var w = _switcher.WeaponRoot;
                _weaponOriginalParent = w.parent;
                _weaponOriginalPos = w.localPosition;
                _weaponOriginalRot = w.localRotation;
                _switcher.Attach(true);
            }

            SampleIfPreviewing();
        }

        void StopPreview()
        {
            if (!_preview) return;
            _preview = false;
            if (AnimationMode.InAnimationMode()) AnimationMode.StopAnimationMode();

            if (_switcher != null && _switcher.WeaponRoot != null && _weaponOriginalParent != null)
            {
                var w = _switcher.WeaponRoot;
                w.SetParent(_weaponOriginalParent, false);
                w.localPosition = _weaponOriginalPos;
                w.localRotation = _weaponOriginalRot;
            }
            _switcher = null;
            SceneView.RepaintAll();
        }

        void SampleIfPreviewing()
        {
            if (!_preview || _animator == null || _action == null || _set == null) return;
            if (!_set.TryGetAttack(_action, out var entry)) return;
            if (!AnimationMode.InAnimationMode()) AnimationMode.StartAnimationMode();

            float time = entry.ReleaseToClip(_n, _action.isChargeable) * entry.clip.length;
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(_animator.gameObject, entry.clip, time);
            AnimationMode.EndSampling();
            SceneView.RepaintAll();
        }
    }
}
