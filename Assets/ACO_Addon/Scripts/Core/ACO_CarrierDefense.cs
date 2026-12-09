using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 모항(출격 항모) 방어 공용 부품(6-359 ①) — 항모를 노리는 보스(잠수함 LEVIATHAN · 폭격기 HYDRA)가 같이 쓴다.
    ///  - 항모 자리 계산: 모항 기준 자리(HomePoint — 위치 + 방위만, HomeBase는 안전지대 콜라이더라 크기가 100배), 선체 가운데 · 들어오는 쪽 뱃전(ImpactToward).
    ///  - 항모 화재: 보스 모듈이 살아 있는 동안 ReportCarrierHp(체력 %)를 부르면 70 · 40 · 15% 아래에서 연기가 하나씩 는다. 보고가 끊기면(페이즈 끝) 끈다.
    ///  - 순양함 CIWS의 SLCM 붙잡기: 사거리 안에 들어온 SLCM 하나를 맡아 SlcmInterceptTime 붙잡으면 떨어뜨린다(체력 오너 화면 — 체력 0이 동기화된다).
    ///    한 문은 한 번에 한 발, 떨어뜨린 뒤 SlcmInterceptCooldown 쉰다. 예광탄은 CIWS가 공중 표적(SLCM 마커)을 스스로 노려 쏜다.
    ///    SLCM은 보스마다 풀(잠수함 · 폭격기)이 따로지만 Bake가 모두 Slcms에 모은다.
    /// 모든 클라이언트에서 같이 돈다(동기화 없음 — 격추는 SLCM 체력 오너의 Explode가 퍼뜨린다).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_CarrierDefense : UdonSharpBehaviour
    {
        [Header("모항 (Bake)")]
        public Transform HomeBase;
        [Tooltip("항모 선체 가운데(HomeBase 기준)")]
        public Vector3 CarrierCenter = new Vector3(0f, 0f, 7.6f);
        [Tooltip("선체 반폭 · 반길이(m) — 명중 자리는 이 타원 위(들어오는 쪽 뱃전)")]
        public float CarrierHalfWidth = 17f;
        public float CarrierHalfLength = 145f;
        [Tooltip("명중 높이(m, 해수면 기준)")]
        public float ImpactHeight = 8f;

        [Header("순양함 CIWS의 SLCM 붙잡기 (Bake)")]
        [Tooltip("아군 요격 CIWS(InterceptProtectLayers에 26 — 순양함). 보스 자신의 포대는 빠진다")]
        public ACO_AAGunSite[] InterceptSites;
        [Tooltip("모든 보스의 SLCM 풀")]
        public ACO_Slcm[] Slcms;
        [Tooltip("CIWS가 SLCM 하나를 붙잡아야 떨어뜨리는 시간(초)")]
        public float SlcmInterceptTime = 2.5f;
        [Tooltip("떨어뜨린 뒤 쉬는 시간(초)")]
        public float SlcmInterceptCooldown = 1f;

        [Header("항모 화재 (빌더)")]
        [Tooltip("체력 CarrierFireAt[i] % 아래에서 차례로 켠다. 자리 = 모항 기준 CarrierFireOffset")]
        public GameObject[] CarrierFire;
        public Vector3[] CarrierFireOffset;
        public float[] CarrierFireAt = new float[] { 70f, 40f, 15f };
        [Tooltip("보고가 이만큼(초) 끊기면 화재를 끈다")]
        public float ReportTimeout = 1.5f;

        private bool _initialized;
        private int[] _icClaim;      // CIWS마다 맡은 SLCM 칸(-1 = 없음)
        private float[] _icProgress;
        private float[] _icBusyUntil;
        private float _lastReport = -100f;
        private int _fireLevel = -1;
        private bool _firePlaced;

        void Start() { Init(); }

        private void Init()
        {
            if (_initialized) { return; }
            _initialized = true;
            int c = InterceptSites != null ? InterceptSites.Length : 0;
            _icClaim = new int[c];
            _icProgress = new float[c];
            _icBusyUntil = new float[c];
            for (int i = 0; i < c; i++) { _icClaim[i] = -1; }
            SetFire(0);
        }

        // ───────────── 항모 자리 ─────────────

        /// 모항 기준 자리(m) — 위치 + 방위만 쓴다.
        public Vector3 HomePoint(Vector3 local)
        {
            if (HomeBase == null) { return local; }
            return HomeBase.position + Quaternion.Euler(0f, HomeBase.eulerAngles.y, 0f) * local;
        }

        public Vector3 CarrierPoint() { return HomePoint(CarrierCenter); }

        /// from에서 항모로 곧게 왔을 때 닿는 뱃전(선체 타원 위, 높이 y).
        public Vector3 ImpactToward(Vector3 from, float y)
        {
            Vector3 c = CarrierPoint();
            Quaternion rot = HomeBase != null ? Quaternion.Euler(0f, HomeBase.eulerAngles.y, 0f) : Quaternion.identity;
            Vector3 u = Quaternion.Inverse(rot) * new Vector3(from.x - c.x, 0f, from.z - c.z);
            float len = u.magnitude;
            if (len < 1f) { return new Vector3(c.x, y, c.z); }
            u /= len;
            float a = Mathf.Max(CarrierHalfWidth, 1f);
            float b = Mathf.Max(CarrierHalfLength, 1f);
            float t = 1f / Mathf.Sqrt((u.x / a) * (u.x / a) + (u.z / b) * (u.z / b));
            Vector3 w = c + rot * (u * t);
            return new Vector3(w.x, y, w.z);
        }

        // ───────────── 항모 화재 ─────────────

        /// 보스 모듈(살아 있는 동안 — 0.25초쯤마다, 모든 클라이언트): 지금 항모 체력(%).
        public void ReportCarrierHp(float hp)
        {
            Init();
            _lastReport = Time.time;
            if (!_firePlaced && HomeBase != null && CarrierFire != null && CarrierFireOffset != null)
            {
                _firePlaced = true;
                for (int i = 0; i < CarrierFire.Length && i < CarrierFireOffset.Length; i++)
                {
                    if (CarrierFire[i]) { CarrierFire[i].transform.position = HomePoint(CarrierFireOffset[i]); }
                }
            }
            int level = 0;
            if (CarrierFireAt != null) { for (int i = 0; i < CarrierFireAt.Length; i++) { if (hp <= CarrierFireAt[i]) { level = i + 1; } } }
            SetFire(level);
        }

        private void SetFire(int level)
        {
            if (level == _fireLevel || CarrierFire == null) { return; }
            _fireLevel = level;
            for (int i = 0; i < CarrierFire.Length; i++)
            {
                bool on = i < level;
                if (CarrierFire[i] && CarrierFire[i].activeSelf != on) { CarrierFire[i].SetActive(on); }
            }
        }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            if (!_initialized) { return; }
            if (_fireLevel > 0 && Time.time - _lastReport > ReportTimeout) { SetFire(0); }
            // 보스(잠수함 · HYDRA)가 살아 있는 동안만 — 보고가 끊기면 SLCM을 쏠 보스가 없다(예전엔 잠수함이 살아 있을 때만 봤다 — 보스 없는 미션에서 매 프레임 포대 × SLCM을 훑지 않게)
            if (Time.time - _lastReport > ReportTimeout) { return; }
            UpdateIntercepts(Time.deltaTime);
        }

        private void UpdateIntercepts(float dt)
        {
            if (InterceptSites == null || Slcms == null) { return; }
            float now = Time.time;
            for (int i = 0; i < InterceptSites.Length; i++)
            {
                ACO_AAGunSite site = InterceptSites[i];
                if (site == null || !site.gameObject.activeInHierarchy || (site.TargetHealth != null && site.TargetHealth.Health <= 0f)) { _icClaim[i] = -1; continue; }
                Vector3 p = site.transform.position;
                float rangeSq = site.InterceptRange * site.InterceptRange;
                int c = _icClaim[i];
                if (c >= 0)
                {
                    ACO_Slcm m = Slcms[c];
                    if (m == null || !m.IsFlying() || (m.transform.position - p).sqrMagnitude > rangeSq) { _icClaim[i] = -1; continue; }
                    _icProgress[i] += dt;
                    if (_icProgress[i] < SlcmInterceptTime) { continue; }
                    m.InterceptKill();
                    _icClaim[i] = -1;
                    _icBusyUntil[i] = now + SlcmInterceptCooldown;
                    continue;
                }
                if (now < _icBusyUntil[i]) { continue; }
                int best = -1;
                float bestSq = rangeSq;
                for (int k = 0; k < Slcms.Length; k++)
                {
                    ACO_Slcm m = Slcms[k];
                    if (m == null || !m.IsFlying() || IsClaimed(k)) { continue; }
                    float sq = (m.transform.position - p).sqrMagnitude;
                    if (sq < bestSq) { bestSq = sq; best = k; }
                }
                if (best < 0) { continue; }
                _icClaim[i] = best;
                _icProgress[i] = 0f;
            }
        }

        private bool IsClaimed(int k)
        {
            for (int i = 0; i < _icClaim.Length; i++) { if (_icClaim[i] == k) { return true; } }
            return false;
        }
    }
}
