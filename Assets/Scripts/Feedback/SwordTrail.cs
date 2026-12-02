using System.Collections.Generic;
using MH.Combat;
using MH.Player;
using UnityEngine;

namespace MH.Feedback
{
    /// <summary>
    /// 刀光：攻擊判定期間，記錄劍身（劍根 → 劍尖）每幀的位置，組成一條漸隱的帶狀網格。
    /// 兩幀之間以劍根為圓心做弧形插值，快速揮砍也是平滑的弧線。顏色跟著蓄力段數變化。
    /// </summary>
    [DefaultExecutionOrder(300)]
    public class SwordTrail : MonoBehaviour
    {
        [SerializeField] WeaponTracer tracer;
        [SerializeField] PlayerController player;
        [SerializeField] Material material;
        [Tooltip("刀光殘留秒數")]
        [SerializeField] float lifetime = 0.16f;
        [Tooltip("從第幾個採樣點開始畫（0 = 劍根；1 = 避開護手）")]
        [SerializeField] int baseIndex = 1;
        [Tooltip("劍尖往外延伸（m）")]
        [SerializeField] float tipExtend = 0.12f;
        [Range(0f, 1f)] [SerializeField] float startAlpha = 0.7f;
        [Min(0)] [SerializeField] int subdivisions = 3;

        static readonly Color[] LevelColors =
        {
            new Color(0.80f, 0.90f, 1.00f),
            new Color(1.00f, 0.92f, 0.50f),
            new Color(1.00f, 0.60f, 0.20f),
            new Color(1.00f, 0.28f, 0.14f),
        };

        struct Sample
        {
            public Vector3 Base, Tip;
            public float Time;
        }

        readonly List<Sample> _samples = new();
        readonly List<Vector3> _verts = new();
        readonly List<Color> _colors = new();
        readonly List<Vector2> _uvs = new();
        readonly List<int> _tris = new();
        Mesh _mesh;
        MeshRenderer _renderer;
        Transform _meshTransform;
        Color _color = LevelColors[0];

        void Awake()
        {
            if (player == null) player = FindAnyObjectByType<PlayerController>();

            var go = new GameObject("SwordTrailMesh");
            go.transform.SetParent(transform, false);
            _meshTransform = go.transform;
            _mesh = new Mesh { name = "SwordTrail" };
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        void LateUpdate()
        {
            if (tracer == null && player != null && player.Context != null) tracer = player.Context.Tracer;
            if (tracer == null) return;

            // 網格用世界座標
            _meshTransform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _meshTransform.localScale = Vector3.one;

            float now = Time.time;
            var pts = tracer.TracePoints;
            if (tracer.IsTracing && pts != null && pts.Count >= 2)
            {
                UpdateColor();
                var a = pts[Mathf.Clamp(baseIndex, 0, pts.Count - 2)];
                var b = pts[pts.Count - 1];
                if (a != null && b != null)
                {
                    Vector3 basePos = a.position;
                    Vector3 tipPos = b.position + (b.position - a.position).normalized * tipExtend;
                    AddSample(basePos, tipPos, now);
                }
            }

            while (_samples.Count > 0 && now - _samples[0].Time > lifetime) _samples.RemoveAt(0);
            Rebuild(now);
        }

        void UpdateColor()
        {
            int level = 0;
            if (player != null && player.StateMachine != null && player.StateMachine.IsRunning
                && player.StateMachine.Current is ChargeSlashState charge)
                level = charge.ChargeLevel;
            _color = LevelColors[Mathf.Clamp(level, 0, LevelColors.Length - 1)];
        }

        void AddSample(Vector3 basePos, Vector3 tipPos, float time)
        {
            if (_samples.Count > 0 && subdivisions > 0)
            {
                var prev = _samples[_samples.Count - 1];
                Vector3 d0 = prev.Tip - prev.Base, d1 = tipPos - basePos;
                for (int i = 1; i <= subdivisions; i++)
                {
                    float s = i / (subdivisions + 1f);
                    Vector3 bp = Vector3.Lerp(prev.Base, basePos, s);
                    Vector3 dir = Vector3.Slerp(d0, d1, s);
                    _samples.Add(new Sample { Base = bp, Tip = bp + dir, Time = Mathf.Lerp(prev.Time, time, s) });
                }
            }
            _samples.Add(new Sample { Base = basePos, Tip = tipPos, Time = time });
        }

        void Rebuild(float now)
        {
            if (_samples.Count < 2)
            {
                _renderer.enabled = false;
                _mesh.Clear();
                return;
            }

            _verts.Clear();
            _colors.Clear();
            _uvs.Clear();
            _tris.Clear();

            for (int i = 0; i < _samples.Count; i++)
            {
                var s = _samples[i];
                float age = Mathf.Clamp01((now - s.Time) / lifetime);
                float alpha = startAlpha * Mathf.Pow(1f - age, 1.5f);
                _verts.Add(s.Base);
                _verts.Add(s.Tip);
                _colors.Add(new Color(_color.r, _color.g, _color.b, alpha * 0.15f));   // 劍根淡
                _colors.Add(new Color(_color.r, _color.g, _color.b, alpha));           // 劍尖亮
                _uvs.Add(new Vector2(age, 0f));
                _uvs.Add(new Vector2(age, 1f));

                if (i == 0) continue;
                int v = i * 2;
                // 正反兩面都畫
                _tris.Add(v - 2); _tris.Add(v - 1); _tris.Add(v);
                _tris.Add(v); _tris.Add(v - 1); _tris.Add(v + 1);
                _tris.Add(v); _tris.Add(v - 1); _tris.Add(v - 2);
                _tris.Add(v + 1); _tris.Add(v - 1); _tris.Add(v);
            }

            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
            _renderer.enabled = true;
        }
    }
}
