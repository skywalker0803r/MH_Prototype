using System.Collections.Generic;
using MH.Combat;
using UnityEngine;

namespace MH.Enemy
{
    /// <summary>
    /// 會反擊的木樁（測試受擊硬直、無敵幀翻滾、霸體用）。
    /// 週期：Idle →（interval）→ Windup（轉向玩家、地面預警圈變大變紅）→ Active（球形判定）→ Recover。
    /// 反應等級依序循環：Flinch → Knockback → Knockdown。
    /// 使用 DummyController 的本地時鐘：被玩家頓幀時，反擊也會跟著停。
    /// F3（PlayerDebugHUD）切換所有木樁是否反擊。
    /// </summary>
    [RequireComponent(typeof(DummyController))]
    public class DummyAttacker : MonoBehaviour
    {
        static readonly List<DummyAttacker> s_all = new();

        enum Phase { Idle, Windup, Active, Recover }

        [SerializeField] bool attackEnabled;
        [SerializeField] float interval = 2.5f;
        [SerializeField] float windup = 0.9f;
        [SerializeField] float activeTime = 0.12f;
        [SerializeField] float recover = 0.6f;

        [Header("判定")]
        [SerializeField] float reach = 1.8f;
        [SerializeField] float radius = 1.7f;
        [SerializeField] float height = 1f;
        [SerializeField] LayerMask targetMask = ~0;
        [SerializeField] float damage = 22f;
        [SerializeField] float hitstop = 0.08f;
        [SerializeField] float cameraShake = 0.25f;
        [SerializeField] HitReactionType[] reactionCycle = { HitReactionType.Flinch, HitReactionType.Knockback, HitReactionType.Knockdown };

        [Header("表現")]
        [SerializeField] Transform warningIndicator;
        [SerializeField] Renderer warningRenderer;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        readonly Collider[] _results = new Collider[16];
        readonly HashSet<IDamageable> _hitThisSwing = new();

        DummyController _controller;
        Phase _phase;
        float _timer;
        int _cycleIndex;
        Transform _player;
        MaterialPropertyBlock _mpb;

        public static bool AnyEnabled
        {
            get
            {
                for (int i = 0; i < s_all.Count; i++) if (s_all[i].attackEnabled) return true;
                return false;
            }
        }

        public static void SetAllEnabled(bool enabled)
        {
            for (int i = 0; i < s_all.Count; i++) s_all[i].SetEnabled(enabled);
        }

        public string PhaseName => attackEnabled ? _phase.ToString() : "Off";
        public HitReactionType NextReaction => reactionCycle.Length > 0 ? reactionCycle[_cycleIndex % reactionCycle.Length] : HitReactionType.Flinch;

        void Awake()
        {
            _controller = GetComponent<DummyController>();
            _mpb = new MaterialPropertyBlock();
            ShowWarning(false, 0f);
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

        public void SetEnabled(bool enabled)
        {
            attackEnabled = enabled;
            _phase = Phase.Idle;
            _timer = 0f;
            ShowWarning(false, 0f);
            Debug.Log($"<color=#ff6b6b>[Dummy]</color> {name} 反擊 {(enabled ? "ON" : "OFF")}");
        }

        void Update()
        {
            if (!attackEnabled) return;

            float dt = _controller.Clock.DeltaTime;
            if (dt <= 0f) return;

            if (_player == null)
            {
                var pc = FindAnyObjectByType<MH.Player.PlayerController>();
                if (pc != null) _player = pc.transform;
                if (_player == null) return;
            }

            _timer += dt;

            switch (_phase)
            {
                case Phase.Idle:
                    if (_timer >= interval) Enter(Phase.Windup);
                    break;

                case Phase.Windup:
                    FacePlayer(dt);
                    ShowWarning(true, _timer / windup);
                    if (_timer >= windup) Enter(Phase.Active);
                    break;

                case Phase.Active:
                    DoHitCheck();
                    if (_timer >= activeTime) Enter(Phase.Recover);
                    break;

                case Phase.Recover:
                    if (_timer >= recover) Enter(Phase.Idle);
                    break;
            }
        }

        void Enter(Phase phase)
        {
            _phase = phase;
            _timer = 0f;

            switch (phase)
            {
                case Phase.Windup:
                    Debug.Log($"<color=#ff6b6b>[Dummy]</color> 預備攻擊（{NextReaction}）…");
                    break;
                case Phase.Active:
                    _hitThisSwing.Clear();
                    ShowWarning(true, 1f);
                    break;
                case Phase.Recover:
                    ShowWarning(false, 0f);
                    _cycleIndex++;
                    break;
            }
        }

        void FacePlayer(float dt)
        {
            Vector3 to = _player.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return;
            var target = Quaternion.LookRotation(to);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, 360f * dt);
        }

        Vector3 HitCenter => transform.position + transform.forward * reach + Vector3.up * height;

        void DoHitCheck()
        {
            int count = Physics.OverlapSphereNonAlloc(HitCenter, radius, _results, targetMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (!Hurtbox.TryGet(_results[i], out var hurtbox)) continue;
                var owner = hurtbox.Owner;
                if (owner == null || owner.Root == gameObject) continue;
                if (!_hitThisSwing.Add(owner)) continue;

                Vector3 dir = owner.Root.transform.position - transform.position;
                dir.y = 0f;

                var hit = new HitInfo
                {
                    Attacker = gameObject,
                    Hurtbox = hurtbox,
                    PartId = hurtbox.PartId,
                    Damage = damage,
                    Hitzone = 100f,
                    Point = _results[i].ClosestPoint(HitCenter),
                    Direction = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward,
                    Reaction = NextReaction,
                    DamageType = DamageType.Blunt,
                    Hitstop = hitstop,
                    CameraShake = cameraShake,
                    ActionId = "Dummy_Slam",
                };

                if (owner.ReceiveHit(hit))
                    HitstopService.Apply(_controller, owner.Root.GetComponent<IClockOwner>(), hitstop, true);
            }
        }

        void ShowWarning(bool show, float progress)
        {
            if (warningIndicator == null) return;
            warningIndicator.gameObject.SetActive(show);
            if (!show) return;

            Vector3 pos = transform.position + transform.forward * reach;
            pos.y = transform.position.y + 0.02f;
            warningIndicator.position = pos;
            float d = radius * 2f * Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(progress));
            warningIndicator.localScale = new Vector3(d, 0.01f, d);

            if (warningRenderer != null)
            {
                var color = Color.Lerp(new Color(1f, 0.85f, 0.2f, 1f), new Color(1f, 0.1f, 0.05f, 1f), Mathf.Clamp01(progress));
                warningRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, color);
                warningRenderer.SetPropertyBlock(_mpb);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.1f, 0.5f);
            Gizmos.DrawWireSphere(HitCenter, radius);
        }
    }
}
