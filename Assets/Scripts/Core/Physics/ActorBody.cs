using System.Collections.Generic;
using MH.Monster;
using MH.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MH.Core
{
    /// <summary>
    /// 角色之間的「軟碰撞」。
    ///
    /// 問題：CharacterController 彼此是硬碰撞，大型怪物（半徑 2~3m 的膠囊）很容易被擠到獵人或另一隻怪物頭上，
    /// 然後就一直站在上面、落不了地（追擊時距離 = 0，所以永遠待在獵人正上方）。
    ///
    /// 做法：角色之間的 CharacterController 互相忽略碰撞（Physics.IgnoreCollision），
    /// 改成每幀在水平面上把重疊的角色推開。依 weight 分配推開量：怪物很重，所以幾乎只推開獵人。
    ///
    /// 不需要手動掛：進入 Play 時會自動掛到所有 PlayerController / MonsterController 上。
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(CharacterController))]
    public class ActorBody : MonoBehaviour
    {
        static readonly List<ActorBody> s_all = new();
        static int s_lastResolvedFrame = -1;

        [Tooltip("推開時的重量：數值越大越不容易被推動")]
        [Min(0.01f)] [SerializeField] float weight = 1f;
        [Tooltip("水平半徑倍率（1 = CharacterController 半徑）")]
        [Min(0.1f)] [SerializeField] float radiusScale = 1f;

        CharacterController _cc;

        public float Weight { get => weight; set => weight = Mathf.Max(0.01f, value); }

        void Awake() => _cc = GetComponent<CharacterController>();

        void OnEnable()
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            foreach (var other in s_all)
                if (other != null && other._cc != null)
                    Physics.IgnoreCollision(_cc, other._cc, true);
            s_all.Add(this);
        }

        void OnDisable() => s_all.Remove(this);

        void LateUpdate()
        {
            // 每幀只解一次（由第一個執行 LateUpdate 的 ActorBody 負責所有配對）
            if (s_lastResolvedFrame == Time.frameCount) return;
            s_lastResolvedFrame = Time.frameCount;

            for (int i = 0; i < s_all.Count; i++)
            for (int j = i + 1; j < s_all.Count; j++)
                Resolve(s_all[i], s_all[j]);
        }

        float Radius => _cc.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) * radiusScale;

        void VerticalRange(out float bottom, out float top)
        {
            float sy = transform.lossyScale.y;
            float cy = transform.position.y + _cc.center.y * sy;
            float half = _cc.height * 0.5f * sy;
            bottom = cy - half;
            top = cy + half;
        }

        Vector3 CenterXZ
        {
            get
            {
                Vector3 c = transform.TransformPoint(_cc.center);
                c.y = 0f;
                return c;
            }
        }

        static void Resolve(ActorBody a, ActorBody b)
        {
            if (a == null || b == null || a._cc == null || b._cc == null) return;
            if (!a._cc.enabled || !b._cc.enabled) return;

            a.VerticalRange(out float aBottom, out float aTop);
            b.VerticalRange(out float bBottom, out float bTop);
            if (aBottom >= bTop || bBottom >= aTop) return;

            Vector3 delta = b.CenterXZ - a.CenterXZ;
            float minDist = a.Radius + b.Radius;
            float dist = delta.magnitude;
            if (dist >= minDist) return;

            Vector3 dir = dist > 0.001f ? delta / dist : a.transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();

            float penetration = minDist - dist;
            float total = a.weight + b.weight;
            float aShare = b.weight / total;
            float bShare = a.weight / total;

            // 用 Move 推開：仍會被牆壁 / 地形擋住
            if (aShare > 0.001f) a._cc.Move(-dir * (penetration * aShare));
            if (bShare > 0.001f) b._cc.Move(dir * (penetration * bShare));
        }

        // ───────── 自動掛載 ─────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            AttachAll();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachAll();

        static void AttachAll()
        {
            foreach (var pc in FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Ensure(pc.gameObject, 1f);
            foreach (var mc in FindObjectsByType<MonsterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Ensure(mc.gameObject, 30f);
        }

        static void Ensure(GameObject go, float defaultWeight)
        {
            if (go.GetComponent<CharacterController>() == null || go.GetComponent<ActorBody>() != null) return;
            var body = go.AddComponent<ActorBody>();
            body.weight = defaultWeight;
        }
    }
}
