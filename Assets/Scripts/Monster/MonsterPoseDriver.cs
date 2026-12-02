using MH.Core;
using MH.Data;
using UnityEngine;

namespace MH.Monster
{
    public enum MonsterPose
    {
        Locomotion,
        BiteWindup, BiteStrike,
        TailWindup, TailSpin,
        ChargeWindup, Charging,
        RoarWindup, Roar,
        Flinch,
        Down,
        Dead,
    }

    /// <summary>
    /// 方塊怪物的程式化動作（沒有模型動畫時的替身，和獵人的膠囊揮劍同一個概念）。
    /// 由 MonsterController 以怪物本地時間 Tick（頓幀時會停住）。
    /// 控制：脖子（俯仰 / 擺頭）、尾巴兩節、四條腿的步行週期、身體傾斜 / 翻倒、眼睛顏色。
    /// </summary>
    public class MonsterPoseDriver : MonoBehaviour, IMonsterVisual
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Transform visual;
        [SerializeField] Transform neck;
        [SerializeField] Transform tail1;
        [SerializeField] Transform tail2;
        [Tooltip("順序：左前、右前、左後、右後")]
        [SerializeField] Transform[] legs = new Transform[4];
        [SerializeField] Renderer[] eyes = System.Array.Empty<Renderer>();
        [SerializeField] float sharpness = 10f;

        // 目前值
        float _neckPitch, _neckYaw, _tailYaw, _tailPitch, _bodyPitch, _bodyRoll, _bodyDrop, _legAmp;
        float _walkPhase, _time;

        // 靜止姿勢
        Quaternion _neckRest, _tail1Rest, _tail2Rest, _visualRest;
        Vector3 _visualRestPos;
        Quaternion[] _legRest;
        MaterialPropertyBlock _mpb;

        public MonsterPose Pose { get; set; }
        /// <summary>目前姿勢的進度 0~1（預備 / 出招 / 硬直）。</summary>
        public float PoseT { get; set; }
        public float MoveSpeed { get; set; }

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (neck != null) _neckRest = neck.localRotation;
            if (tail1 != null) _tail1Rest = tail1.localRotation;
            if (tail2 != null) _tail2Rest = tail2.localRotation;
            if (visual != null)
            {
                _visualRest = visual.localRotation;
                _visualRestPos = visual.localPosition;
            }
            _legRest = new Quaternion[legs.Length];
            for (int i = 0; i < legs.Length; i++) _legRest[i] = legs[i] != null ? legs[i].localRotation : Quaternion.identity;
            SetEyes(new Color(1f, 0.85f, 0.2f));
        }

        // ───── IMonsterVisual ─────
        public void Bind(LocalClock clock, MonsterDataSO data) { }
        public void SetPose(MonsterPose pose) => Pose = pose;
        public void SetPoseT(float t) => PoseT = t;
        public void SetMoveSpeed(float metersPerSecond) => MoveSpeed = metersPerSecond;
        public void OnAttackPhase(MonsterAttackSO attack, int phase, float duration)
        {
            // 程式化版的預備 / 出招姿勢由 SetPose 驅動；收招時回到移動姿勢
            if (phase == 2) Pose = MonsterPose.Locomotion;
        }

        public void SetEyes(Color color)
        {
            foreach (var r in eyes)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, color);
                _mpb.SetColor(EmissionId, color * 2f);
                r.SetPropertyBlock(_mpb);
            }
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            _time += dt;
            float t = Mathf.Clamp01(PoseT);

            // ── 目標姿勢 ──
            float neckPitch = Mathf.Sin(_time * 1.3f) * 3f, neckYaw = Mathf.Sin(_time * 0.7f) * 6f;
            float tailYaw = Mathf.Sin(_time * 1.7f) * 12f, tailPitch = 0f;
            float bodyPitch = 0f, bodyRoll = 0f, bodyDrop = 0f;
            float legAmp = Mathf.Clamp01(MoveSpeed / 3f) * 28f;
            float shake = 0f;

            switch (Pose)
            {
                case MonsterPose.BiteWindup:
                    neckPitch = -30f * t; bodyPitch = -5f * t; break;
                case MonsterPose.BiteStrike:
                    neckPitch = Mathf.Lerp(-30f, 35f, Mathf.Clamp01(t * 3f)); bodyPitch = 6f; break;
                case MonsterPose.TailWindup:
                    tailYaw = -45f * t; neckYaw = 20f * t; break;
                case MonsterPose.TailSpin:
                    tailYaw = 35f; tailPitch = -8f; neckYaw = -15f; break;
                case MonsterPose.ChargeWindup:
                    neckPitch = 20f * t; bodyPitch = -8f * t; legAmp = 10f; break;
                case MonsterPose.Charging:
                    neckPitch = 25f; bodyPitch = 6f; legAmp = 40f; break;
                case MonsterPose.RoarWindup:
                    neckPitch = -15f * t; bodyPitch = -4f * t; break;
                case MonsterPose.Roar:
                    neckPitch = -50f; bodyPitch = -12f; shake = 3f; break;
                case MonsterPose.Flinch:
                    neckPitch = -20f; neckYaw = Mathf.Sin(_time * 35f) * 18f * (1f - t); bodyRoll = Mathf.Sin(_time * 28f) * 5f * (1f - t); break;
                case MonsterPose.Down:
                    bodyRoll = 75f; bodyDrop = 0.75f; neckPitch = 10f; tailYaw = Mathf.Sin(_time * 6f) * 20f; legAmp = 35f; break;
                case MonsterPose.Dead:
                    bodyRoll = 85f; bodyDrop = 0.85f; neckPitch = 20f; tailYaw = 0f; legAmp = 0f; break;
            }

            // ── 平滑趨近 ──
            float k = 1f - Mathf.Exp(-sharpness * dt);
            float fast = 1f - Mathf.Exp(-sharpness * 2.5f * dt);
            bool snappy = Pose == MonsterPose.BiteStrike || Pose == MonsterPose.TailSpin || Pose == MonsterPose.Flinch;
            float kk = snappy ? fast : k;

            _neckPitch = Mathf.Lerp(_neckPitch, neckPitch, kk);
            _neckYaw = Mathf.Lerp(_neckYaw, neckYaw, kk);
            _tailYaw = Mathf.Lerp(_tailYaw, tailYaw, kk);
            _tailPitch = Mathf.Lerp(_tailPitch, tailPitch, kk);
            _bodyPitch = Mathf.Lerp(_bodyPitch, bodyPitch, k);
            _bodyRoll = Mathf.Lerp(_bodyRoll, bodyRoll, k * 0.6f);
            _bodyDrop = Mathf.Lerp(_bodyDrop, bodyDrop, k * 0.6f);
            _legAmp = Mathf.Lerp(_legAmp, legAmp, k);

            // ── 套用 ──
            if (neck != null)
            {
                var roarShake = shake > 0f ? Quaternion.Euler(Random.Range(-shake, shake), Random.Range(-shake, shake), 0f) : Quaternion.identity;
                neck.localRotation = _neckRest * Quaternion.Euler(_neckPitch, _neckYaw, 0f) * roarShake;
            }
            if (tail1 != null) tail1.localRotation = _tail1Rest * Quaternion.Euler(_tailPitch, _tailYaw, 0f);
            if (tail2 != null) tail2.localRotation = _tail2Rest * Quaternion.Euler(_tailPitch * 0.5f, _tailYaw * 1.2f, 0f);

            float walkRate = Pose == MonsterPose.Charging ? 3.2f : 1.6f;
            _walkPhase += dt * Mathf.Max(MoveSpeed, Pose == MonsterPose.Down ? 4f : 0f) * walkRate;
            for (int i = 0; i < legs.Length; i++)
            {
                if (legs[i] == null) continue;
                // 對角步態：左前 + 右後 同相
                float phase = (i == 0 || i == 3) ? 0f : Mathf.PI;
                legs[i].localRotation = _legRest[i] * Quaternion.Euler(Mathf.Sin(_walkPhase + phase) * _legAmp, 0f, 0f);
            }

            if (visual != null)
            {
                float bob = Mathf.Abs(Mathf.Sin(_walkPhase)) * Mathf.Clamp01(MoveSpeed / 6f) * 0.12f;
                visual.localRotation = _visualRest * Quaternion.Euler(_bodyPitch, 0f, _bodyRoll);
                visual.localPosition = _visualRestPos + Vector3.up * (bob - _bodyDrop);
            }
        }
    }
}
