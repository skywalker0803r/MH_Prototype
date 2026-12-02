using UnityEngine;

namespace MH.Player
{
    /// <summary>
    /// 膠囊替身的武器姿勢：控制武器 Pivot 的區域旋轉與劍身顏色（蓄力等級提示）。
    /// 之後換成真正的角色動畫後，只保留 SetTint（蓄力發光）即可。
    /// 武器沿 Pivot 的區域 +Z 方向延伸。
    /// </summary>
    public class WeaponPoseDriver : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] Renderer bladeRenderer;
        [Tooltip("納刀：劍斜背在背後（劍尖朝下後方）")]
        [SerializeField] Vector3 sheathedEuler = new Vector3(135f, 0f, 0f);
        [Tooltip("拔刀待機：劍尖朝前下方")]
        [SerializeField] Vector3 drawnEuler = new Vector3(45f, 0f, 0f);
        [SerializeField] float blendSharpness = 14f;

        MaterialPropertyBlock _mpb;
        Quaternion _target;
        bool _blending;

        /// <summary>
        /// true：程式化揮劍（膠囊替身）。false：有角色動畫，武器由手骨帶動，這裡只記錄姿勢、保留劍身變色。
        /// </summary>
        public bool PlaceholderEnabled { get; set; } = true;

        public Vector3 SheathedEuler => sheathedEuler;
        public Vector3 DrawnEuler => drawnEuler;

        /// <summary>最後一次指定的目標姿勢（歐拉角）。攻擊以它作為插值起點。</summary>
        public Vector3 LastEuler { get; private set; }

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            LastEuler = sheathedEuler;
        }

        void Start()
        {
            // Start 時 PlayerController 已決定是否為替身模式
            if (PlaceholderEnabled) SetImmediateEuler(sheathedEuler);
        }

        public void BlendTo(Vector3 euler)
        {
            LastEuler = euler;
            if (!PlaceholderEnabled) return;
            _target = Quaternion.Euler(euler);
            _blending = true;
        }

        public void SetImmediateEuler(Vector3 euler)
        {
            LastEuler = euler;
            if (!PlaceholderEnabled) return;
            _target = Quaternion.Euler(euler);
            transform.localRotation = _target;
            _blending = false;
        }

        public void BlendToSheathed() => BlendTo(sheathedEuler);
        public void BlendToDrawn() => BlendTo(drawnEuler);

        public void SetTint(Color color)
        {
            if (bladeRenderer == null) return;
            bladeRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, color);
            bladeRenderer.SetPropertyBlock(_mpb);
        }

        public void ClearTint()
        {
            if (bladeRenderer == null) return;
            _mpb.Clear();
            bladeRenderer.SetPropertyBlock(_mpb);
        }

        void LateUpdate()
        {
            if (!_blending || !PlaceholderEnabled) return;

            float k = 1f - Mathf.Exp(-blendSharpness * Time.deltaTime);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, _target, k);
            if (Quaternion.Angle(transform.localRotation, _target) < 0.25f)
            {
                transform.localRotation = _target;
                _blending = false;
            }
        }
    }
}
