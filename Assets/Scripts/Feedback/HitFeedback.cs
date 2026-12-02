using System.Collections;
using System.Collections.Generic;
using MH.CameraSystem;
using MH.Combat;
using MH.Data;
using MH.Monster;
using MH.Player;
using UnityEngine;

namespace MH.Feedback
{
    /// <summary>
    /// 打擊感（表現層，只聽事件、不改遊戲邏輯）：
    /// - 命中：火花 + 血花 + 閃光 + 打擊音（蓄力段數越高越大；弱點 / 會心多一聲金屬響）
    /// - 獵人受擊：火花 + 悶響
    /// - 揮劍：判定開始時的風切聲
    /// - 蓄力升段：叮一聲（每段升高音高）+ 劍尖閃光
    /// - 魔物咆哮：吼聲 + 地面衝擊波 + 鏡頭震動
    /// - 部位破壞：大量碎片 + 碎裂聲 + 鏡頭震動
    /// 粒子系統與 AudioSource 都在執行時建立；材質與音效由 MH ▸ Feedback ▸ Setup Hit Feedback 指定。
    /// </summary>
    [DefaultExecutionOrder(250)]
    public class HitFeedback : MonoBehaviour
    {
        [Header("材質（URP Particles/Unlit）")]
        [SerializeField] Material additiveMaterial;
        [SerializeField] Material bloodMaterial;
        [SerializeField] Material ringMaterial;

        [Header("音效")]
        [SerializeField] AudioClip hitLight;
        [SerializeField] AudioClip hitHeavy;
        [SerializeField] AudioClip hitWeakRing;
        [SerializeField] AudioClip playerHurt;
        [SerializeField] AudioClip swing;
        [SerializeField] AudioClip chargeLevel;
        [SerializeField] AudioClip partBreak;
        [SerializeField] AudioClip monsterRoar;
        [SerializeField] AudioClip itemDrink;
        [SerializeField] AudioClip itemHeal;
        [Range(0f, 1f)] [SerializeField] float volume = 0.85f;
        [Min(2)] [SerializeField] int voices = 12;

        static readonly Color[] ChargeColors =
        {
            new Color(1.00f, 0.95f, 0.70f),
            new Color(1.00f, 0.92f, 0.45f),
            new Color(1.00f, 0.58f, 0.18f),
            new Color(1.00f, 0.25f, 0.12f),
        };

        ParticleSystem _sparks, _blood, _flash, _ring, _heal;
        AudioSource[] _sources;
        int _nextSource;

        PlayerController _player;
        ThirdPersonCameraRig _rig;
        MonsterController[] _monsters = System.Array.Empty<MonsterController>();
        readonly Dictionary<MonsterController, bool> _roaring = new();
        readonly Dictionary<GameObject, Vector3> _lastHitPoint = new();
        bool _wasTracing;
        int _lastChargeLevel;
        bool _wasUsingItem;
        PlayerInventory _inventory;

        void Awake()
        {
            _sparks = MakeSystem("Sparks", additiveMaterial, 0.8f, ParticleSystemRenderMode.Stretch, false);
            _blood = MakeSystem("Blood", bloodMaterial, 2.2f, ParticleSystemRenderMode.Billboard, false);
            _flash = MakeSystem("Flash", additiveMaterial, 0f, ParticleSystemRenderMode.Billboard, true);
            _ring = MakeSystem("Shockwave", ringMaterial, 0f, ParticleSystemRenderMode.HorizontalBillboard, true);
            _heal = MakeSystem("Heal", additiveMaterial, -0.15f, ParticleSystemRenderMode.Billboard, false);

            _sources = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                var go = new GameObject($"Voice{i}");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0.55f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 6f;
                src.maxDistance = 80f;
                src.dopplerLevel = 0f;
                _sources[i] = src;
            }
        }

        void OnEnable() => CombatEvents.HitLanded += HandleHit;
        void OnDisable() => CombatEvents.HitLanded -= HandleHit;

        void Start()
        {
            _player = FindAnyObjectByType<PlayerController>();
            if (_player != null && _player.TryGetComponent(out _inventory))
                _inventory.OnItemEffect += HandleItemEffect;
            _rig = FindAnyObjectByType<ThirdPersonCameraRig>();
            _monsters = FindObjectsByType<MonsterController>(FindObjectsSortMode.None);
            foreach (var m in _monsters)
            {
                var monster = m;
                monster.OnPartBroken += id => HandlePartBroken(monster);
            }
        }

        void Update()
        {
            PollPlayer();
            PollMonsters();
        }

        // ───────── 命中 ─────────

        void HandleHit(HitInfo hit)
        {
            Vector3 p = hit.Point;
            if (p == Vector3.zero && hit.Hurtbox != null) p = hit.Hurtbox.transform.position;
            Vector3 dir = hit.Direction.sqrMagnitude > 0.01f ? hit.Direction.normalized : Vector3.up;

            bool fromPlayer = hit.Attacker != null && hit.Attacker.GetComponent<PlayerController>() != null;
            if (fromPlayer)
            {
                float power = 1f + hit.ChargeLevel * 0.45f + (hit.IsWeakPoint ? 0.35f : 0f) + (hit.IsCritical ? 0.3f : 0f);
                var sparkColor = hit.IsWeakPoint ? new Color(1f, 0.75f, 0.35f) : new Color(1f, 0.95f, 0.75f);

                EmitSparks(p, dir, Mathf.RoundToInt(10 * power), power, sparkColor);
                EmitBlood(p, dir, Mathf.RoundToInt(7 * power), power);
                EmitFlash(p, 0.9f * power, sparkColor);

                bool heavy = hit.ChargeLevel >= 2 || power >= 1.8f;
                Play(heavy ? hitHeavy : hitLight, p, Mathf.Lerp(0.75f, 1f, (power - 1f) / 1.5f), Random.Range(0.92f, 1.08f));
                if (hit.IsWeakPoint || hit.IsCritical)
                    Play(hitWeakRing, p, 0.45f, hit.IsCritical ? 1.15f : 1f);

                if (hit.Hurtbox != null && hit.Hurtbox.Owner != null)
                    _lastHitPoint[hit.Hurtbox.Owner.Root] = p;
            }
            else
            {
                if (hit.Damage <= 0f) return;   // 咆哮的定身判定：不出特效
                EmitSparks(p, dir, 8, 0.8f, new Color(1f, 0.85f, 0.7f));
                EmitFlash(p, 0.7f, new Color(1f, 0.4f, 0.3f));
                Play(playerHurt, p, 0.9f, Random.Range(0.95f, 1.05f));
            }
        }

        void HandlePartBroken(MonsterController monster)
        {
            if (monster == null) return;
            Vector3 p = _lastHitPoint.TryGetValue(monster.gameObject, out var last) ? last : monster.transform.position + Vector3.up * 2f;
            EmitSparks(p, Vector3.up, 40, 2f, new Color(1f, 0.8f, 0.45f));
            EmitBlood(p, Vector3.up, 26, 2f);
            EmitFlash(p, 2.6f, new Color(1f, 0.85f, 0.5f));
            Play(partBreak, p, 1f, 1f);
            if (_rig != null) _rig.Shake(0.9f);
        }

        // ───────── 輪詢（揮劍、蓄力、咆哮）─────────

        void PollPlayer()
        {
            if (_player == null || _player.Context == null || _player.StateMachine == null || !_player.StateMachine.IsRunning) return;

            var tracer = _player.Context.Tracer;
            bool tracing = tracer != null && tracer.IsTracing;
            if (tracing && !_wasTracing)
                Play(swing, tracer.transform.position, 0.55f, Random.Range(0.9f, 1.1f));
            _wasTracing = tracing;

            var charge = _player.StateMachine.Current as ChargeSlashState;
            int level = charge != null && charge.IsCharging ? charge.ChargeLevel : 0;
            if (level > _lastChargeLevel && level > 0)
            {
                Vector3 tip = TipPosition(tracer, _player.transform.position + Vector3.up * 1.6f);
                Play(chargeLevel, tip, 0.7f, Mathf.Pow(1.1225f, (level - 1) * 3));   // 每段升一個小三度
                EmitFlash(tip, 0.6f + level * 0.25f, ChargeColors[Mathf.Min(level, ChargeColors.Length - 1)]);
            }
            _lastChargeLevel = level;

            // 開始使用道具：咕嘟咕嘟
            bool usingItem = _player.StateMachine.CurrentId == PlayerStateId.UseItem;
            if (usingItem && !_wasUsingItem) Play(itemDrink, _player.transform.position + Vector3.up * 1.5f, 0.6f, Random.Range(0.95f, 1.05f), 0.2f);
            _wasUsingItem = usingItem;
        }

        void HandleItemEffect(ItemSO item)
        {
            if (_player == null) return;
            Vector3 root = _player.transform.position;
            Play(itemHeal, root + Vector3.up, 0.6f, 1f, 0.2f);
            if (_heal == null) return;
            var color = item != null ? item.iconColor : new Color(0.4f, 1f, 0.5f);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < 28; i++)
            {
                Vector2 c = Random.insideUnitCircle * 0.6f;
                ep.position = root + new Vector3(c.x, Random.Range(0.1f, 1.6f), c.y);
                ep.velocity = new Vector3(0f, Random.Range(0.8f, 2.2f), 0f);
                ep.startSize = Random.Range(0.06f, 0.14f);
                ep.startLifetime = Random.Range(0.6f, 1.1f);
                ep.startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.4f));
                _heal.Emit(ep, 1);
            }
        }

        void PollMonsters()
        {
            foreach (var m in _monsters)
            {
                if (m == null || m.Context == null || m.StateMachine == null || !m.StateMachine.IsRunning) continue;
                var attack = m.Context.CurrentAttack;
                bool roaring = m.StateMachine.CurrentId == MonsterStateId.Attack && attack != null && attack.type == MonsterAttackType.Roar;
                _roaring.TryGetValue(m, out bool was);
                if (roaring && !was)
                {
                    Play(monsterRoar, m.transform.position + Vector3.up * 3f, 1f, Random.Range(0.95f, 1.05f), 0.25f);
                    StartCoroutine(RoarBlast(m, attack.windup));
                }
                _roaring[m] = roaring;
            }
        }

        IEnumerator RoarBlast(MonsterController monster, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (monster == null) yield break;
            Vector3 p = monster.transform.position + Vector3.up * 0.3f;
            EmitRing(p, 26f, 0.7f, new Color(1f, 0.95f, 0.85f, 0.8f));
            if (_rig != null) _rig.Shake(1.4f, 0.7f);
            yield return new WaitForSeconds(0.22f);
            if (monster != null) EmitRing(monster.transform.position + Vector3.up * 0.3f, 20f, 0.6f, new Color(1f, 0.9f, 0.8f, 0.5f));
        }

        static Vector3 TipPosition(WeaponTracer tracer, Vector3 fallback)
        {
            if (tracer == null) return fallback;
            var pts = tracer.TracePoints;
            return pts != null && pts.Count > 0 && pts[pts.Count - 1] != null ? pts[pts.Count - 1].position : tracer.transform.position;
        }

        // ───────── 粒子 ─────────

        void EmitSparks(Vector3 p, Vector3 dir, int count, float power, Color color)
        {
            if (_sparks == null) return;
            float s = Mathf.Sqrt(power);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (Random.onUnitSphere * 0.7f + dir * 0.8f + Vector3.up * 0.35f).normalized;
                ep.position = p;
                ep.velocity = v * Random.Range(4f, 11f) * s;
                ep.startSize = Random.Range(0.03f, 0.07f) * s;
                ep.startLifetime = Random.Range(0.12f, 0.32f);
                ep.startColor = color;
                _sparks.Emit(ep, 1);
            }
        }

        void EmitBlood(Vector3 p, Vector3 dir, int count, float power)
        {
            if (_blood == null) return;
            float s = Mathf.Sqrt(power);
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (Random.onUnitSphere * 0.8f + dir * 0.6f + Vector3.up * 0.5f).normalized;
                ep.position = p + Random.insideUnitSphere * 0.1f;
                ep.velocity = v * Random.Range(1.5f, 5f) * s;
                ep.startSize = Random.Range(0.07f, 0.18f) * s;
                ep.startLifetime = Random.Range(0.35f, 0.7f);
                float dark = Random.Range(0.35f, 0.6f);
                ep.startColor = new Color(dark, 0.03f, 0.03f, 0.9f);
                _blood.Emit(ep, 1);
            }
        }

        void EmitFlash(Vector3 p, float size, Color color)
        {
            if (_flash == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = p,
                velocity = Vector3.zero,
                startSize = size,
                startLifetime = 0.09f,
                startColor = color,
            };
            _flash.Emit(ep, 1);
        }

        void EmitRing(Vector3 p, float size, float life, Color color)
        {
            if (_ring == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = p,
                velocity = Vector3.zero,
                startSize = size,
                startLifetime = life,
                startColor = color,
            };
            _ring.Emit(ep, 1);
        }

        ParticleSystem MakeSystem(string name, Material material, float gravity, ParticleSystemRenderMode mode, bool growSize)
        {
            if (material == null) return null;

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 800;
            main.gravityModifier = gravity;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = growSize
                ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1f))
                : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.renderMode = mode;
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                r.velocityScale = 0.035f;
                r.lengthScale = 1.5f;
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            ps.Play();
            return ps;
        }

        // ───────── 音效 ─────────

        void Play(AudioClip clip, Vector3 position, float vol, float pitch, float spatial = 0.55f)
        {
            if (clip == null || _sources == null || _sources.Length == 0) return;
            var src = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Length;
            src.transform.position = position;
            src.pitch = pitch;
            src.spatialBlend = spatial;
            src.PlayOneShot(clip, vol * volume);
        }
    }
}
