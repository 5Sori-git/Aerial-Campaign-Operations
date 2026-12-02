using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// CIWS 미사일 요격 관리자(6-379 — 2026-11-30 "항모전에서 미사일이 말도 안 되게 날아와 25fps"). 씬에 하나, 동기화 없음(화면마다 각자 — 예전과 같다).
    /// 예전: 미사일마다 0.1초마다 CIWS 60곳을 훑고, 매 프레임 맡은 CIWS에 InterceptTick — 거절(다른 미사일을 쏘는 중)되면 근처 CIWS 전부에 매 프레임 다시 물었다.
    ///       함대전처럼 CIWS가 바쁘면 미사일 한 발이 프레임당 0.18 ms(평소의 3배).
    /// 지금: 미사일은 발사 때 등록 · 터지거나 풀로 돌아갈 때 해제만 한다. 관리자가
    ///  1) 후보(미사일마다, 0.25초 정도마다 — 미사일이 다음 확인 전에 닿을 수 있는 거리 안의 켜진 CIWS, 최대 MAX_CAND곳): 멀리 있는 미사일은 닿을 수 있는 시간까지 다시 보지 않는다.
    ///  2) 짝짓기(매 프레임 — 지연 없음): CIWS가 없는 미사일은 후보 중 비어 있는 것(관리자가 누가 누구와 짝인지 · 재사용 대기를 기억)만 사거리 → CanIntercept 순으로 보고 붙인다.
    ///  3) 진행(매 프레임): 짝지은 CIWS에 시간을 더한다(HubAdvance). 사거리 이탈은 매 프레임 거리로, 좌우 각도 · 방어 반경은 VERIFY_INTERVAL마다 CanIntercept로 다시 본다.
    /// 규칙(반응 · 격추 시간, 자기/남 배율, 재머, 재사용 대기, 시스키밍 무격추, 무음 요격, 잠든 CIWS 깨우기)은 ACO_AAGunSite 그대로다.
    /// 등록 칸이 차거나 관리자가 없으면 미사일이 예전 방식(ACO_Missile.UpdateIntercept)으로 직접 판정한다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_InterceptHub : UdonSharpBehaviour
    {
        [Tooltip("요격 CIWS 목록(InterceptProtectLayers가 있는 ACO_AAGunSite) — Bake가 넣는다(런처 InterceptSites와 같다)")]
        public ACO_AAGunSite[] Sites;

        public const int MAX_MISSILES = 256;
        private const int MAX_CAND = 12;
        private const int MAX_ELIGIBLE = 4;            // 예전 미사일이 기억하던 근처 CIWS 수(_icNear)
        private const float SCAN_INTERVAL = 0.25f;     // 후보를 다시 고르는 주기(후보가 있는 미사일)
        private const float SCAN_FAR_MAX = 1f;         // 멀리 있는 미사일이 후보를 다시 보는 최대 간격
        private const float SCAN_REL_SPEED = 300f;     // CIWS 쪽이 움직이는 속도 여유(가디언 드론 등) m/s
        private const float SITE_REFRESH = 0.25f;      // CIWS 켜짐 · 위치를 한 바퀴 다시 읽는 주기
        private const float VERIFY_INTERVAL = 0.1f;    // 짝지은 쌍의 좌우 각도 · 방어 반경 다시 보기
        private const float COVER_INTERVAL = 0.1f;     // 후보가 덮는지 다시 보기(예전 IC_SCAN_INTERVAL)

        // 미사일(등록 칸)
        private ACO_Missile[] _mis = new ACO_Missile[MAX_MISSILES];
        private int _count;
        private int[] _misSite = new int[MAX_MISSILES];          // 짝지은 CIWS 번호, 없으면 -1
        private int[] _cand = new int[MAX_MISSILES * MAX_CAND];
        private int[] _candN = new int[MAX_MISSILES];
        private bool[] _candCover = new bool[MAX_MISSILES * MAX_CAND];   // 후보가 이 미사일을 덮는가(CanIntercept — COVER_INTERVAL마다, 예전 _icNear처럼)
        private float[] _coverAt = new float[MAX_MISSILES];
        private float[] _nextScan = new float[MAX_MISSILES];
        private float[] _verifyAt = new float[MAX_MISSILES];

        // CIWS(관리자가 기억하는 상태)
        private int _n = -1;
        private bool[] _siteOn;
        private Vector3[] _sitePos;
        private float[] _siteRangeSq;
        private float[] _siteRange;
        private int[] _siteMask;         // 지키는 레이어(InterceptProtectLayers) — 표적 레이어가 안 맞는 CIWS는 후보에서 뺀다
        private int[] _siteMis;          // 짝지은 미사일 칸, 없으면 -1
        private float[] _siteBusyUntil;  // 격추 뒤 재사용 대기
        private int _siteCursor;

        private void EnsureSites()
        {
            if (_n >= 0) { return; }
            _n = Sites != null ? Sites.Length : 0;
            _siteOn = new bool[_n];
            _sitePos = new Vector3[_n];
            _siteRangeSq = new float[_n];
            _siteRange = new float[_n];
            _siteMask = new int[_n];
            _siteMis = new int[_n];
            _siteBusyUntil = new float[_n];
            for (int s = 0; s < _n; s++)
            {
                _siteMis[s] = -1;
                RefreshSite(s);
            }
        }

        private void RefreshSite(int s)
        {
            ACO_AAGunSite site = Sites[s];
            bool on = site != null && site.HubAlive();
            _siteOn[s] = on;
            if (!on) { return; }
            _sitePos[s] = site.transform.position;
            float r = site.InterceptRange;
            _siteRange[s] = r;
            _siteMask[s] = site.InterceptProtectLayers.value;
            _siteRangeSq[s] = r * r;
        }

        // ───────────── 등록 (ACO_Missile이 부른다) ─────────────

        /// 발사 때. 칸 번호(꽉 찼으면 -1 — 미사일은 예전 방식으로 직접 판정한다).
        public int Register(ACO_Missile m)
        {
            if (m == null || _count >= MAX_MISSILES) { return -1; }
            EnsureSites();
            // 쉬는 동안(등록된 미사일 없음)엔 CIWS 위치를 안 읽었다 — 첫 미사일 앞에서 한 번에(가디언 드론 · HYDRA처럼 움직이는 CIWS)
            if (_count == 0) { for (int s = 0; s < _n; s++) { RefreshSite(s); } }
            int i = _count;
            _count++;
            _mis[i] = m;
            _misSite[i] = -1;
            _candN[i] = 0;
            _verifyAt[i] = 0f;
            _nextScan[i] = 0f;
            _coverAt[i] = 0f;
            BuildCandidates(i, Time.time);   // 가까이서 쏜 미사일도 다음 프레임부터 바로
            return i;
        }

        /// 터지거나 풀로 돌아갈 때. 짝지은 CIWS를 바로 풀어 준다. 마지막 칸을 이 자리로 옮긴다(옮긴 미사일의 칸 번호도 고친다).
        public void Unregister(int i, ACO_Missile m)
        {
            if (i < 0 || i >= _count || _mis[i] != m) { return; }
            ReleaseSite(i);
            int last = _count - 1;
            if (i != last)
            {
                ACO_Missile moved = _mis[last];
                _mis[i] = moved;
                _misSite[i] = _misSite[last];
                _candN[i] = _candN[last];
                _nextScan[i] = _nextScan[last];
                _verifyAt[i] = _verifyAt[last];
                _coverAt[i] = _coverAt[last];
                int a = i * MAX_CAND, b = last * MAX_CAND;
                for (int k = 0; k < MAX_CAND; k++) { _cand[a + k] = _cand[b + k]; _candCover[a + k] = _candCover[b + k]; }
                if (_misSite[i] >= 0) { _siteMis[_misSite[i]] = i; }
                if (moved != null) { moved.HubSlot = i; }
            }
            _mis[last] = null;
            _misSite[last] = -1;
            _candN[last] = 0;
            _count = last;
        }

        private void ReleaseSite(int i)
        {
            int s = _misSite[i];
            if (s < 0) { return; }
            _misSite[i] = -1;
            _siteMis[s] = -1;
            if (Sites[s] != null) { Sites[s].HubRelease(_mis[i]); }
        }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            if (_n < 0) { EnsureSites(); }
            if (_n == 0) { return; }
            float now = Time.time;
            float dt = Time.deltaTime;

            // CIWS 켜짐 · 위치: SITE_REFRESH에 한 바퀴(매 프레임 조금씩). 등록된 미사일이 없으면 쉰다
            if (_count > 0)
            {
                int step = Mathf.Clamp(Mathf.CeilToInt(_n * dt / SITE_REFRESH), 1, _n);
                for (int k = 0; k < step; k++)
                {
                    RefreshSite(_siteCursor);
                    _siteCursor++;
                    if (_siteCursor >= _n) { _siteCursor = 0; }
                }
            }

            // 뒤에서부터(요격 · 해제로 칸이 빠지면 마지막 칸 — 이미 본 칸 — 이 이 자리로 온다)
            for (int i = _count - 1; i >= 0; i--)
            {
                if (i >= _count) { continue; }
                ACO_Missile m = _mis[i];
                if (m == null) { Unregister(i, null); continue; }
                int s = _misSite[i];
                bool scan = now >= _nextScan[i];
                if (s < 0 && _candN[i] == 0 && !scan) { continue; }   // 멀리 있는 미사일 — 다음 확인 때까지 아무것도 안 한다
                if (!m.HubTracking())
                {
                    if (s >= 0) { ReleaseSite(i); }
                    _candN[i] = 0;
                    _nextScan[i] = now + SCAN_INTERVAL;
                    continue;
                }
                if (scan) { BuildCandidates(i, now); }
                Vector3 mp = m.transform.position;
                Transform target = m.GetTargetTransform();

                if (s >= 0)
                {
                    ACO_AAGunSite own = Sites[s];
                    if (own != null) { _sitePos[s] = own.transform.position; }   // 짝지은 CIWS는 지금 자리로(움직이는 CIWS가 사거리 끝에서 잘못 풀리지 않게)
                    bool keep = own != null && _siteOn[s] && (mp - _sitePos[s]).sqrMagnitude <= _siteRangeSq[s];
                    if (keep && now >= _verifyAt[i])
                    {
                        _verifyAt[i] = now + VERIFY_INTERVAL;
                        keep = Sites[s] != null && Sites[s].CanIntercept(mp, target);
                    }
                    if (keep)
                    {
                        if (Advance(i, s, dt, now)) { continue; }   // 요격됐다(칸이 빠졌다)
                        continue;
                    }
                    ReleaseSite(i);   // 막을 수 없게 됐다 — 같은 프레임에 다른 CIWS를 찾는다(예전과 같다)
                }

                // 짝짓기: 후보 중 비어 있는 CIWS만. 예전처럼 "덮는 CIWS(CanIntercept 통과)를 목록 순서로 MAX_ELIGIBLE곳"까지만 본다 —
                // 덮는 바쁜 CIWS도 셈한다(예전엔 덮는 4곳이 다 바쁘면 다섯째가 비어 있어도 맡지 않았다 — 밀집 함대 요격률을 그대로). 덮지 못하는 CIWS는 세지 않는다
                int cn = _candN[i];
                int baseIdx = i * MAX_CAND;
                if (cn > 0 && now >= _coverAt[i])
                {
                    // 덮는가(사거리 · 좌우 각도 · 지키는 레이어 · 방어 반경)를 COVER_INTERVAL마다 — 예전 미사일이 0.1초마다 _icNear를 고르던 것과 같다
                    _coverAt[i] = now + COVER_INTERVAL;
                    for (int k = 0; k < cn; k++)
                    {
                        int c = _cand[baseIdx + k];
                        ACO_AAGunSite cs = Sites[c];
                        _candCover[baseIdx + k] = cs != null && _siteOn[c] && (mp - _sitePos[c]).sqrMagnitude <= _siteRangeSq[c] && cs.CanIntercept(mp, target);
                    }
                }
                int eligible = 0;
                for (int k = 0; k < cn && eligible < MAX_ELIGIBLE; k++)
                {
                    if (!_candCover[baseIdx + k]) { continue; }   // 덮지 못하는 CIWS는 4곳에 세지 않는다(예전과 같다)
                    int c = _cand[baseIdx + k];
                    if (!_siteOn[c] || (mp - _sitePos[c]).sqrMagnitude > _siteRangeSq[c]) { continue; }
                    eligible++;
                    if (_siteMis[c] >= 0 || now < _siteBusyUntil[c]) { continue; }   // 관리자가 맡긴 CIWS · 재사용 대기
                    ACO_AAGunSite site = Sites[c];
                    if (site == null || site.HubBusy()) { continue; }   // 예전 방식(꽉 찬 등록 칸)의 미사일을 쏘는 중 · 그 재사용 대기
                    if (!site.CanIntercept(mp, target)) { continue; }
                    _misSite[i] = c;
                    _siteMis[c] = i;
                    _verifyAt[i] = now + VERIFY_INTERVAL;
                    site.HubAssign(m, target);
                    Advance(i, c, dt, now);   // 예전처럼 맡은 프레임부터 시간이 찬다
                    break;
                }
            }
        }

        /// 짝지은 CIWS에 시간을 더한다. 요격됐으면 true(미사일이 터지며 칸이 빠졌다).
        private bool Advance(int i, int s, float dt, float now)
        {
            ACO_Missile m = _mis[i];
            ACO_AAGunSite site = Sites[s];
            if (site == null) { ReleaseSite(i); return false; }
            if (site.HubAdvance(dt, m.HubNoKill()) != 1) { return false; }
            // 요격: CIWS는 재사용 대기에 들어가고 짝이 풀린다(HubAdvance가 CIWS 쪽을 비웠다)
            _siteBusyUntil[s] = now + site.InterceptCooldown;
            _siteMis[s] = -1;
            _misSite[i] = -1;
            m.HubIntercepted(site);   // 터진다 → Unregister(i)
            return true;
        }

        /// 후보: 미사일이 다음 확인 전에 닿을 수 있는 거리 안의 켜진 CIWS(목록 순서, 최대 MAX_CAND곳).
        /// 없으면 가장 가까운 CIWS 사거리에 닿을 수 있는 시간 뒤에 다시 본다(최대 SCAN_FAR_MAX초).
        private void BuildCandidates(int i, float now)
        {
            ACO_Missile m = _mis[i];
            Vector3 mp = m.transform.position;
            Transform tt = m.GetTargetTransform();
            int bit = tt != null ? 1 << tt.gameObject.layer : 0;   // 이 표적을 지키는 레이어의 CIWS만(적 · 아군이 섞인 함대에서 엉뚱한 CIWS가 후보 칸을 채우지 않게)
            _coverAt[i] = 0f;   // 후보가 바뀌었다 — 덮는지 바로 다시 본다
            float speed = m.MaxSpeed + SCAN_REL_SPEED;
            float reach = speed * SCAN_INTERVAL * 1.2f + 50f;   // 다음 확인 전에 움직일 수 있는 거리
            int baseIdx = i * MAX_CAND;
            int cn = 0;
            float nearest = float.MaxValue;
            for (int s = 0; s < _n; s++)
            {
                if (!_siteOn[s] || (_siteMask[s] & bit) == 0) { continue; }
                float d = (mp - _sitePos[s]).magnitude - _siteRange[s];   // 사거리 경계까지(안이면 0 이하)
                if (d <= reach)
                {
                    if (cn < MAX_CAND) { _cand[baseIdx + cn] = s; cn++; }
                }
                else if (d < nearest) { nearest = d; }
            }
            _candN[i] = cn;
            if (cn > 0 || nearest == float.MaxValue) { _nextScan[i] = now + (cn > 0 ? SCAN_INTERVAL : SCAN_FAR_MAX); return; }
            _nextScan[i] = now + Mathf.Clamp((nearest - reach) / Mathf.Max(speed, 1f), SCAN_INTERVAL, SCAN_FAR_MAX);
        }
    }
}
