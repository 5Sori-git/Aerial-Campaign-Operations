using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 잠수함 발사 순항미사일(SLCM) 한 발 — 잠수함 보스(ACO_Submarine) 풀의 한 칸(설계 6-202). 체력은 같은 오브젝트의 SaccTarget(일반 미사일 2발).
    /// 비행은 서버 시간 함수(발사 시각 · 발사 자리 · 명중 자리)라 위치 동기화가 없다 — 잠수함이 0.25초마다 칸마다 지금 맡은 일제 발사를 Arm으로 넣는다.
    ///  1) 솟구침(PopTime): 물에서 튀어나와 순항 높이 CruiseAltitude(150m — 순양함 51m 위)까지 오르며 가속한다.
    ///  2) 순항: CruiseSpeed(230m/s)로 CruiseAltitude에.
    ///  3) 종말 상승: 명중 자리까지 TerminalDistance(5km) 남으면 같은 속도로 TerminalAltitude(450m)까지 오른다.
    ///  4) 급강하: DiveDistance(1.5km) 남으면 CruiseSpeed → DiveSpeed(750m/s)로 가속하며 뱃전으로 내리꽂는다(처음엔 완만하게, 끝에 가팔라진다 — DiveCurve).
    /// 끝까지 살아 있으면 명중(모든 화면에서 폭발 — 항모 체력은 모듈 오너가 따로 판정한다). 격추되면(SaccTarget 체력 0 — Explode) 그 자리에서 터진다.
    /// 락온 마커(LockMarker — "AAMTarget"이 아닌 이름: SAV Target 애니메이터가 그 이름을 다룬다)와 히트박스는 나는 동안만 켠다.
    /// 공중 발사(HYDRA 대함 미사일, 6-359 ③ — ArmAir): 폭격기 자리 · 속도로 떨어져 나와 처음 AirSlowDistance(3km)에 AirSpeed(280m/s)까지 감속하며 해면 AirSkimAltitude(8m)로 내려가 그대로 명중 자리까지.
    ///  지형(Terrain이 있으면): 발사 때 경로 위 지면 높이 표(AirGroundStep 간격, 지면 + AirLandClearance, AirValleyFill 골짜기 메우기, 경사 AirClimbSlope)를 만들어 뭍 위로는 지형을 따라 난다
    ///  — 사용자 "미사일이 지면을 뚫고 오기도". 명중 자리 AirImpactFree 앞부터는 표를 차츰 놓아 명중 자리로 들어간다.
    ///  연출(발사 · 명중 · 격추)은 Owner(잠수함)가 없으면 FxOwner에 이벤트로 — FxPoint · FxForward를 넣고 SendCustomEvent(OnSlcmLaunch · OnSlcmImpact · OnSlcmShootDown).
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_Slcm : UdonSharpBehaviour
    {
        [Header("참조 (프리팹 빌더)")]
        [Tooltip("체력(일반 미사일 2발 = 200). ExplodeOther에 이 스크립트를 등록해야 격추 통지를 받는다")]
        public SaccTarget TargetHealth;
        [Tooltip("이 미사일을 쓰는 잠수함 — 발사 물기둥 · 폭발 연출을 맡는다")]
        public ACO_Submarine Owner;
        [Tooltip("Owner가 없을 때 연출을 맡는 것(HYDRA 모듈) — FxPoint · FxForward 변수와 OnSlcmLaunch · OnSlcmImpact · OnSlcmShootDown 이벤트")]
        public UdonSharpBehaviour FxOwner;
        [Tooltip("탄체 · 불꽃(나는 동안만 켠다)")]
        public GameObject Model;
        [Tooltip("연기 궤적(월드 공간) — 탄체(Model) 밖에 둔다: 나는 동안만 뿜고, 터지거나 명중하면 뿜기만 멈춰 남은 연기는 수명대로 사라진다(탄체와 같이 끄면 궤적까지 한꺼번에 사라졌다)")]
        public ParticleSystem Trail;
        [Tooltip("공중 락온 마커(레이어 29, 이름 LockMarker)")]
        public GameObject LockMarker;
        public Collider Hitbox;

        [Header("표적 정보")]
        [Tooltip("플레이어가 격추하면 팀 점수(모듈 오너가 준다 — 순양함 CIWS가 떨어뜨리면 없음)")]
        public int ScoreValue = 300;
        public string MarkerLabel = "SLCM";

        [Header("비행 (서버 시간 함수)")]
        [Tooltip("물 밖으로 솟구쳐 순항 높이에 닿는 시간(초)")]
        public float PopTime = 3f;
        [Tooltip("물속 출발 깊이(m)")]
        public float StartDepth = -4f;
        [Tooltip("순항 높이(m, 해수면 기준 — 순양함 마스트 51m 위) · 속도(m/s)")]
        public float CruiseAltitude = 150f;
        public float CruiseSpeed = 230f;
        [Tooltip("명중 자리까지 이 거리(m)가 남으면 종말 상승을 시작한다")]
        public float TerminalDistance = 5000f;
        [Tooltip("종말 상승 끝 높이(m)")]
        public float TerminalAltitude = 450f;
        [Tooltip("명중 자리까지 이 거리(m)가 남으면 급강하")]
        public float DiveDistance = 1500f;
        [Tooltip("급강하 끝 속도(m/s) — CruiseSpeed에서 고르게 가속한다")]
        public float DiveSpeed = 750f;
        [Tooltip("급강하 곡선(1 = 곧은 선, 클수록 처음 완만 · 끝 가파름)")]
        public float DiveCurve = 1.6f;

        [Header("공중 발사 비행 (ArmAir — HYDRA)")]
        [Tooltip("감속 끝 속도(m/s) — 빠를수록 순양함 CIWS(2.5초 붙잡기)를 잘 뚫는다(사용자 \"미사일 속도를 좀 빠르게\" — 280 → 450)")]
        public float AirSpeed = 450f;
        [Tooltip("발사 속도에서 AirSpeed까지 감속하는 거리(m)")]
        public float AirSlowDistance = 3000f;
        [Tooltip("해면 비행 높이(m)")]
        public float AirSkimAltitude = 8f;
        [Tooltip("Bake — 지형 높이(공중 발사 미사일이 뭍 위로 지형을 따라 난다). 비우면 지형을 보지 않는다(잠수함 SLCM)")]
        public ACO_HexTerrain Terrain;
        [Tooltip("뭍 위 높이(지면 위 m)")]
        public float AirLandClearance = 40f;
        [Tooltip("지면 표 간격(m) — 육각 기둥(반경 400m) 모서리를 짧게 스치는 칸도 잡게 촘촘히")]
        public float AirGroundStep = 50f;
        [Tooltip("뭍을 넘을 때 오르내리는 경사(높이/거리) — 0.5 ≈ 27°")]
        public float AirClimbSlope = 0.5f;
        [Tooltip("골짜기 메우기(m) — 이보다 가까운 뭍 사이는 높이를 유지")]
        public float AirValleyFill = 1000f;
        [Tooltip("명중 자리 앞 이 거리(m)부터 지면 표를 차츰 놓는다(항모로 들어가게)")]
        public float AirImpactFree = 300f;
        [Tooltip("높이 다듬기 폭(m) — 비행 높이와 지면 표를 합친 뒤 앞뒤 이만큼 안 최댓값으로 넓히고 같은 폭 평균(꺾이지 않게, 땅 아래로 내려가지 않게)")]
        public float AirSmoothDistance = 300f;
        [System.NonSerialized] public bool AirLiftUnbuilt;   // 에디터 시험용: 지형이 세워지지 않아도 지면 표를 만든다

        private bool _initialized;
        private bool _armed;
        private int _key = -1;
        private int _launchMs;
        private Vector3 _from;
        private Vector3 _impact;
        private Vector3 _dir;
        private float _length;
        private float _sPop;
        private float _sTerm;
        private float _sDive;
        private float _tTerm;
        private float _tDive;
        private float _diveTime;
        private float _diveAccel;
        private float _flightTime;
        private bool _flying;
        private int _trailFrame;   // 이 프레임부터 연기를 뿜는다(ResetTrail)
        private bool _launchShown;
        private bool _exploded;
        private bool _impacted;
        private bool _intercepted;
        private bool _air;
        private float _airV0;
        private float _airA;
        private float _airSlowS;
        private float _airSlowT;
        private float[] _airLift;   // 공중 발사 경로 위 AirGroundStep 간격 최소 높이(없으면 null — 바다만)
        private float _airLiftStep = 250f;
        private bool _airLiftReady;   // 표를 만들 때 지형이 다 세워져 있었나 — 아니면(늦게 들어옴) 세워진 뒤 다시 만든다
        private int _airLiftSeed;

        void Start() { Init(); }

        private void Init()
        {
            if (_initialized) { return; }
            _initialized = true;
            if (!TargetHealth) { TargetHealth = GetComponent<SaccTarget>(); }
            SetFlying(false);
        }

        // ───────────── 잠수함이 넣는다 (모든 클라이언트) ─────────────

        /// 이 칸이 맡을 미사일. key가 같으면 그대로 둔다(0.25초마다 다시 부른다). 이미 끝난 미사일(늦게 들어옴)은 연출 없이 끝난 상태로 둔다.
        public void Arm(int key, int launchMs, Vector3 from, Vector3 impact)
        {
            Init();
            if (_armed && key == _key) { return; }
            _armed = true;
            _air = false;
            _key = key;
            _launchMs = launchMs;
            _from = from;
            _impact = impact;
            Vector3 flat = new Vector3(impact.x - from.x, 0f, impact.z - from.z);
            _length = Mathf.Max(flat.magnitude, 1f);
            _dir = flat / _length;
            float v0 = Mathf.Max(CruiseSpeed, 1f);
            _sPop = v0 * PopTime * 0.5f;
            _sTerm = Mathf.Max(_length - TerminalDistance, _sPop);
            _sDive = Mathf.Max(_length - DiveDistance, _sTerm);
            _tTerm = PopTime + (_sTerm - _sPop) / v0;
            _tDive = PopTime + (_sDive - _sPop) / v0;
            // 급강하: v0에서 DiveSpeed까지 고르게 가속 — 거리 D = (v0 + v1) / 2 × 시간
            float d = Mathf.Max(_length - _sDive, 0f);
            float v1 = Mathf.Max(DiveSpeed, v0);
            _diveTime = 2f * d / (v0 + v1);
            _diveAccel = _diveTime > 0.001f ? (v1 - v0) / _diveTime : 0f;
            _flightTime = _tDive + _diveTime;
            ResetFlight(from);
        }

        /// 공중 발사(HYDRA): from = 발사 자리(폭격기 높이 포함), speed = 발사 순간 폭격기 속도(m/s). key가 같으면 그대로 둔다.
        public void ArmAir(int key, int launchMs, Vector3 from, Vector3 impact, float speed)
        {
            Init();
            if (_armed && key == _key) { return; }
            _armed = true;
            _air = true;
            _key = key;
            _launchMs = launchMs;
            _from = from;
            _impact = impact;
            Vector3 flat = new Vector3(impact.x - from.x, 0f, impact.z - from.z);
            _length = Mathf.Max(flat.magnitude, 1f);
            _dir = flat / _length;
            float v1 = Mathf.Max(AirSpeed, 1f);
            _airV0 = Mathf.Max(speed, v1);
            _airSlowS = Mathf.Min(AirSlowDistance, _length);
            _airA = (v1 * v1 - _airV0 * _airV0) / (2f * Mathf.Max(_airSlowS, 1f));
            _airSlowT = _airA < -0.0001f ? (v1 - _airV0) / _airA : _airSlowS / _airV0;
            _flightTime = _airSlowT + (_length - _airSlowS) / v1;
            _sTerm = _length;
            _sDive = _length;
            _tTerm = _flightTime;
            _tDive = _flightTime;
            BuildAirLift();
            ResetFlight(from);
        }

        /// 공중 발사 경로(발사 자리 → 명중 자리, 수평) 위 지면 높이 표 — 같은 발사 자리 · 같은 지형 씨앗이면 모든 화면이 같은 표를 얻는다. 뭍이 없으면 null.
        private void BuildAirLift()
        {
            _airLift = null;
            _airLiftReady = true;
            if (Terrain == null) { return; }
            _airLiftSeed = Terrain.GetSeed();
            _airLiftReady = Terrain.IsBuilt(_airLiftSeed);
            if (!_airLiftReady && !AirLiftUnbuilt) { return; }   // 짓는 중(늦게 들어옴): 다 세워지면 Update가 다시 만든다
            _airLiftStep = Mathf.Max(AirGroundStep, 50f);
            int n = Mathf.CeilToInt(_length / _airLiftStep) + 1;
            if (n < 2) { return; }
            float[] lift = new float[n];
            Vector3 o = Terrain.transform.position;
            int seed = _airLiftSeed;
            float sea = Terrain.SeaLevel + o.y;
            bool land = false;
            for (int i = 0; i < n; i++)
            {
                // 실제 땅(기둥 윗면 + 이웃 기둥의 경사 치마)
                Vector3 q = _from + _dir * Mathf.Min(i * _airLiftStep, _length) - o;
                float h = Terrain.SurfaceHeightAt(q.x, q.z, seed) + o.y;
                if (h > sea) { lift[i] = h + AirLandClearance; land = true; }
                else { lift[i] = -10000f; }
            }
            if (!land) { return; }
            // 골짜기 메우기: 뒤 w칸 안 마지막 뭍과 앞 w칸 안 첫 뭍 중 낮은 쪽까지
            int w = Mathf.RoundToInt(AirValleyFill / _airLiftStep);
            if (w > 0 && n >= 3)
            {
                float[] back = new float[n];
                int last = -100000;
                float lastH = -10000f;
                for (int i = 0; i < n; i++)
                {
                    if (lift[i] > -9999f) { last = i; lastH = lift[i]; }
                    back[i] = i - last <= w ? lastH : -10000f;
                }
                last = 100000;
                lastH = -10000f;
                for (int i = n - 1; i >= 0; i--)
                {
                    if (lift[i] > -9999f) { last = i; lastH = lift[i]; }
                    float ahead = last - i <= w ? lastH : -10000f;
                    float fill = Mathf.Min(back[i], ahead);
                    if (fill > lift[i]) { lift[i] = fill; }
                }
            }
            float drop = _airLiftStep * Mathf.Max(AirClimbSlope, 0.01f);
            for (int i = 1; i < n; i++) { lift[i] = Mathf.Max(lift[i], lift[i - 1] - drop); }   // 뭍을 지난 뒤 천천히 내려온다
            for (int i = n - 2; i >= 0; i--) { lift[i] = Mathf.Max(lift[i], lift[i + 1] - drop); }  // 뭍 앞에서 미리 올라간다
            // 내려가기만: 앞으로 넘을 땅의 가장 높은 곳 아래로는 먼저 내려가지 않는다(뭍 사이에서 오르내리지 않고 계단처럼 해면까지)
            for (int i = n - 2; i >= 0; i--) { if (lift[i + 1] > lift[i]) { lift[i] = lift[i + 1]; } }
            // 비행 높이와 합쳐 위로만 다듬는다(앞뒤 최댓값으로 넓힌 뒤 같은 폭 평균 — 만나는 곳에서 꺾이지 않고 땅 아래로 내려가지 않는다)
            for (int i = 0; i < n; i++) { lift[i] = Mathf.Max(lift[i], AirProfileY(i * _airLiftStep)); }
            int k = Mathf.RoundToInt(AirSmoothDistance / _airLiftStep);
            if (k > 0)
            {
                float[] d = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float mx = lift[i];
                    int lo = Mathf.Max(0, i - k);
                    int hi = Mathf.Min(n - 1, i + k);
                    for (int j = lo; j <= hi; j++) { if (lift[j] > mx) { mx = lift[j]; } }
                    d[i] = mx;
                }
                float sum = 0f;
                for (int j = -k; j <= k; j++) { sum += d[Mathf.Clamp(j, 0, n - 1)]; }
                float inv = 1f / (2 * k + 1);
                for (int i = 0; i < n; i++)
                {
                    lift[i] = sum * inv;
                    sum += d[Mathf.Clamp(i + k + 1, 0, n - 1)] - d[Mathf.Clamp(i - k, 0, n - 1)];
                }
            }
            _airLift = lift;
        }

        /// 공중 발사 비행 높이(지형 빼고): 발사 높이에서 감속 구간(AirSlowDistance) 동안 해면 높이로.
        private float AirProfileY(float s)
        {
            float k = Mathf.SmoothStep(0f, 1f, s / Mathf.Max(_airSlowS, 1f));
            return Mathf.Lerp(_from.y, Mathf.Max(AirSkimAltitude, _impact.y), k);
        }

        private float AirLiftAt(float s)
        {
            if (_airLift == null) { return -10000f; }
            float f = Mathf.Clamp(s / _airLiftStep, 0f, _airLift.Length - 1.001f);
            int i = (int)f;
            return Mathf.Lerp(_airLift[i], _airLift[i + 1], f - i);
        }

        private void ResetFlight(Vector3 from)
        {
            _exploded = false;
            _impacted = false;
            _intercepted = false;
            _launchShown = false;
            // 지난 미사일의 격추자 기록을 지운다(로컬) — 모듈 오너가 '플레이어가 떨어뜨렸나'를 이 값으로 본다
            if (TargetHealth)
            {
                TargetHealth.LastHitWeaponType = 255;
                TargetHealth.LastHitByPlayer = null;
            }
            float t = (Networking.GetServerTimeInMilliseconds() - _launchMs) * 0.001f;
            if (t > _flightTime) { _impacted = true; }
            else if (t > 1f) { _launchShown = true; }   // 늦게 들어왔다 — 발사 물기둥은 지난 일
            SetFlying(false);
            transform.position = _air ? from : new Vector3(from.x, StartDepth - 20f, from.z);
            if (t > 0f && t < _flightTime) { transform.position = PositionAt(t); }   // 이미 날고 있다(늦게 들어옴): 지금 자리에서 연기를 시작한다(발사 자리 → 지금 자리 띠가 생기지 않게)
            ResetTrail();
        }

        /// 새 비행 준비(자리를 옮긴 직후): 지난 비행의 연기를 지우고 뿜지 않은 채 돌려 둔다. 리본 연기는 살아 있는 파티클을 모두 이어서,
        /// 지우지 않으면 지난 꼬리 끝에서 새 발사 자리까지 띠가 생기고, 옮긴 프레임에 바로 뿜으면 옛 자리 → 새 자리 사이에 파티클이 깔린다
        /// (에디터 시험: 5km 옮겨 바로 뿜으면 2km 띠) — 한 프레임 뿜지 않고 새 자리를 잡은 뒤부터 뿜는다(SetTrailOn).
        private void ResetTrail()
        {
            if (!Trail) { return; }
            Trail.Clear(true);
            ParticleSystem.EmissionModule em = Trail.emission;
            em.enabled = false;
            if (!Trail.isPlaying) { Trail.Play(true); }
            _trailFrame = Time.frameCount + 1;
        }

        /// 연기 뿜기 켜기 · 끄기(끄면 남은 연기는 수명대로 사라진다). ResetTrail 다음 프레임 전에는 켜지 않는다 — 날고 있으면 매 프레임 불러 늦게라도 켠다.
        private void SetTrailOn(bool on)
        {
            if (!Trail) { return; }
            bool want = on && Time.frameCount >= _trailFrame;
            ParticleSystem.EmissionModule em = Trail.emission;
            if (em.enabled != want) { em.enabled = want; }
            if (want && !Trail.isPlaying) { Trail.Play(true); }
        }

        /// 이 칸은 지금 맡은 미사일이 없다.
        public void Disarm()
        {
            Init();
            if (!_armed) { return; }
            _armed = false;
            _key = -1;
            SetFlying(false);
        }

        /// 모듈 오너(체력 오너)가 발사 전에 체력을 채운다. 풀에서 막 켠 직후면 SaccTarget의 Start가 아직이라 2프레임 뒤에.
        public void Revive()
        {
            SendCustomEventDelayedFrames(nameof(_ReviveNow), 2);
        }

        public void _ReviveNow()
        {
            if (TargetHealth) { TargetHealth.RespawnTarget(); }
        }

        /// 순양함 CIWS가 이 미사일을 떨어뜨렸다(체력 오너 화면에서만 부른다 — 체력 0이 동기화되어 모든 화면에서 Explode).
        public void InterceptKill()
        {
            if (!IsFlying() || TargetHealth == null) { return; }
            _intercepted = true;
            if (Networking.IsOwner(TargetHealth.gameObject)) { TargetHealth.Explode(); }
        }

        // ───────────── 상태 (잠수함 · 모듈이 읽는다) ─────────────

        public bool IsArmed() { return _armed; }
        public int GetKey() { return _key; }
        public int GetLaunchMs() { return _launchMs; }
        public float GetFlightTime() { return _flightTime; }
        public int GetArrivalMs() { return _launchMs + Mathf.RoundToInt(_flightTime * 1000f); }
        public bool IsFlying() { return _flying; }
        public bool WasIntercepted() { return _intercepted; }
        /// 떨어졌는가(체력 0 — 발사 1초 뒤부터 본다: 그 전엔 지난 미사일의 체력 0이 남아 있을 수 있다).
        public bool IsDown()
        {
            if (_exploded) { return true; }
            if (!_armed || TargetHealth == null) { return false; }
            float t = (Networking.GetServerTimeInMilliseconds() - _launchMs) * 0.001f;
            return t > 1f && TargetHealth.Health <= 0f;
        }
        /// 플레이어 무장이 마지막으로 맞혔는가(NPC 무장은 무기 번호에 100을 더한다 — ACO_Missile.NPC_WEAPON_OFFSET, 255 = 이번 미사일엔 아직 없음).
        public bool KilledByPlayer()
        {
            if (_intercepted || TargetHealth == null) { return false; }
            byte w = TargetHealth.LastHitWeaponType;
            return w != 255 && w < ACO_Missile.NPC_WEAPON_OFFSET;
        }
        /// 종말 상승 · 급강하 구간인가(명중 자리까지 TerminalDistance 안).
        public bool IsTerminal()
        {
            if (!_flying) { return false; }
            float t = (Networking.GetServerTimeInMilliseconds() - _launchMs) * 0.001f;
            return t >= _tTerm;
        }

        /// 급강하 구간인가.
        public bool IsDiving()
        {
            if (!_flying) { return false; }
            float t = (Networking.GetServerTimeInMilliseconds() - _launchMs) * 0.001f;
            return t >= _tDive;
        }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            if (!_armed || _exploded || _impacted) { return; }
            float t = (Networking.GetServerTimeInMilliseconds() - _launchMs) * 0.001f;
            if (t < 0f)
            {
                if (_flying) { SetFlying(false); }
                return;
            }
            if (t >= _flightTime)
            {
                _impacted = true;
                SetFlying(false);
                transform.position = _impact;
                if (Owner != null) { Owner.PlaySlcmImpact(_impact); }
                else { SendFx("OnSlcmImpact", _impact, _dir); }
                return;
            }
            // 늦게 들어왔는데 이미 격추된 미사일: 연출 없이 끝
            if (t > 1f && TargetHealth != null && TargetHealth.Health <= 0f)
            {
                _exploded = true;
                SetFlying(false);
                return;
            }
            if (!_flying) { SetFlying(true); }
            // 늦게 들어와 지형이 이제 세워졌다: 지면 표를 다시(그 전 표는 씨앗 · 바닷길이 없던 값)
            if (_air && Terrain != null && Time.frameCount % 15 == 0 && (!_airLiftReady || Terrain.GetSeed() != _airLiftSeed) && Terrain.IsBuilt(Terrain.GetSeed())) { BuildAirLift(); }
            if (!_launchShown)
            {
                _launchShown = true;
                if (Owner != null) { Owner.PlaySlcmLaunch(new Vector3(_from.x, 0f, _from.z)); }
                else { SendFx("OnSlcmLaunch", _from, _dir); }
            }
            Vector3 p = PositionAt(t);
            Vector3 q = PositionAt(t + 0.05f);
            transform.position = p;
            SetTrailOn(true);
            Vector3 v = q - p;
            if (v.sqrMagnitude > 0.0001f) { transform.rotation = Quaternion.LookRotation(v, Vector3.up); }
        }

        /// 발사 뒤 t초의 자리(모든 클라이언트가 같은 값).
        public Vector3 PositionAt(float t)
        {
            if (_air) { return AirPositionAt(t); }
            float s;
            if (t < PopTime) { s = CruiseSpeed * t * t / (2f * Mathf.Max(PopTime, 0.01f)); }
            else if (t < _tDive) { s = _sPop + CruiseSpeed * (t - PopTime); }
            else
            {
                float tau = Mathf.Min(t - _tDive, _diveTime);
                s = _sDive + CruiseSpeed * tau + 0.5f * _diveAccel * tau * tau;
            }
            s = Mathf.Clamp(s, 0f, _length);
            float y;
            if (t < PopTime) { y = Mathf.Lerp(StartDepth, CruiseAltitude, Mathf.SmoothStep(0f, 1f, t / Mathf.Max(PopTime, 0.01f))); }
            else if (s < _sTerm) { y = CruiseAltitude; }
            else if (s < _sDive)
            {
                // 종말 상승(순항 높이 → TerminalAltitude)
                float k = (s - _sTerm) / Mathf.Max(_sDive - _sTerm, 1f);
                y = Mathf.Lerp(CruiseAltitude, TerminalAltitude, Mathf.SmoothStep(0f, 1f, k));
            }
            else
            {
                // 급강하: 처음엔 완만하게 넘어가고 끝으로 갈수록 가파르게(u^DiveCurve) 뱃전 높이까지
                float u = Mathf.Clamp01((s - _sDive) / Mathf.Max(_length - _sDive, 1f));
                y = Mathf.Lerp(TerminalAltitude, _impact.y, Mathf.Pow(u, Mathf.Max(DiveCurve, 1f)));
            }
            Vector3 flat = _from + _dir * s;
            return new Vector3(flat.x, y, flat.z);
        }

        /// 공중 발사 비행: 감속(처음 AirSlowDistance) → AirSpeed. 높이는 발사 높이에서 감속 구간 동안 해면 높이로.
        private Vector3 AirPositionAt(float t)
        {
            float s;
            if (t < _airSlowT) { s = _airV0 * t + 0.5f * _airA * t * t; }
            else { s = _airSlowS + Mathf.Max(AirSpeed, 1f) * (t - _airSlowT); }
            s = Mathf.Clamp(s, 0f, _length);
            float y = AirProfileY(s);
            if (_airLift != null)
            {
                // 뭍이 있는 경로: 비행 높이 + 지면을 합쳐 다듬은 표 — 명중 자리 AirImpactFree 앞부터 차츰 놓아 명중 자리로 들어간다
                float hold = Mathf.Clamp01((_length - s) / Mathf.Max(AirImpactFree, 1f));
                y = Mathf.Lerp(y, Mathf.Max(y, AirLiftAt(s)), hold);
            }
            Vector3 flat = _from + _dir * s;
            return new Vector3(flat.x, y, flat.z);
        }

        private void SetFlying(bool on)
        {
            _flying = on;
            if (Model && Model.activeSelf != on) { Model.SetActive(on); }
            SetTrailOn(on);
            if (LockMarker && LockMarker.activeSelf != on) { LockMarker.SetActive(on); }
            if (Hitbox && Hitbox.enabled != on) { Hitbox.enabled = on; }
        }

        /// SaccTarget이 체력 0일 때 ExplodeOther에 보내는 이벤트(모든 클라이언트).
        public void Explode()
        {
            if (!_flying) { return; }   // 지난 미사일의 체력이 늦게 와서 부르는 경우 등
            _exploded = true;
            Vector3 p = transform.position;
            Vector3 f = transform.forward;   // 파편이 날던 방향으로 흩어진다
            SetFlying(false);
            if (Owner != null) { Owner.PlaySlcmShootDown(p, f); }
            else { SendFx("OnSlcmShootDown", p, f); }
        }

        private void SendFx(string ev, Vector3 point, Vector3 forward)
        {
            if (FxOwner == null) { return; }
            FxOwner.SetProgramVariable("FxPoint", point);
            FxOwner.SetProgramVariable("FxForward", forward);
            FxOwner.SendCustomEvent(ev);
        }
    }
}
