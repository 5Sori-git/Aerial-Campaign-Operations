using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// HYDRA 초음속 전략폭격기 한 기(6-359 ②). 체력 · 부위 · 스폰은 같은 오브젝트의 ACO_Warship(ExternalPose)이 맡고, 이 스크립트는 자리를 옮기고 엔진 · 추락을 다룬다.
    /// 위치는 동기화하지 않는다 — 보스 모듈이 동기화한 "공격 한 번(런)" 계획 + 서버 시각으로 모든 클라이언트가 같은 자리를 계산한다(공중 요새 · SLCM · TEL과 같은 방식).
    /// 런 하나 = 시작점 S에서 진행 방향으로 곧게(가속 · 강하 → 해면 순항 → 항모 옆 PassOffset를 스쳐 지남 → 감속 · 상승하며 ExitDistance) → 반경 TurnRadius 선회(호) → 다음 런.
    ///  - 높이(경로 위 거리 기준): 구름 위 HighAltitude로 오다가 발사 자리 LevelMargin 앞에서 해면 수평이 되게 DiveAngle로 재진입 강하 → 뇌격(해면) → 통과 직후 ClimbAngle로 급상승 → 구름 위에서 감속 · 선회.
    ///    사용자 "지면이 울퉁불퉁하니까 이상한 기동 — 뇌격하고 급상승해서 구름 위까지 올라가서 선회하고 재진입하면서 하강".
    ///  - 편대: Slot 1(윙맨)은 진행 방향 오른쪽으로 FormationOffset만큼 비켜 같은 계획을 난다(선회 안쪽이면 반경이 그만큼 작다).
    ///  - 지형: 앞쪽 LookAhead까지 땅이 있으면 지면 + LandClearance로 미리 올라간다(뭍이면 피하지 않고 넘어간다 — 사용자 "그 위로 상승").
    ///  - 엔진: 좌 · 우 묶음(ACO_FortressPart, 늘 드러남). 하나가 부서지면 연기 · 다음 런부터 느려진다(모듈이 계획할 때 GetMaxSpeed).
    ///    본체 체력은 함선 부위 피해로 깎인다(ACO_Warship.PartHullDamages — 엔진 하나 50%): 둘 다 부서지면 0 → 추락. 함선이 "살아 있는 걸 본 뒤 부서질 때"만 깎으므로
    ///    풀에서 다시 쓸 때 지난 미션의 엔진 체력 0이 먼저 보여도 본체가 깎이지 않고, 마지막 엔진을 부순 조종사가 격추자가 된다.
    ///  - 몸통 · 날개 · 덕트 명중은 피해가 없다(선체 Hull의 자체 SaccTarget이 흡수 — 사용자 "엔진만").
    ///  - 토잉 디코이(6-359 ④): 경로를 따라 DecoyDistance 뒤(지나온 자리 — 선회 중에도 꼬리를 따라온다)에 줄로 끈다. 디코이는 부위(ACO_FortressPart — 체력 · 락온 마커 · 히트박스) + 적 재머.
    ///    살아 있으면 드러나고(락온 · 피해), 부서지면 숨는다. 예비는 모듈 오너가 선회 때 체력을 채워 다시 내보낸다(ReviveDecoy) — 줄이 DecoyDeployTime 동안 풀려 나간다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_HydraBomber : UdonSharpBehaviour
    {
        public const int SEG_NONE = -1;
        public const int SEG_ACCEL = 0;
        public const int SEG_CRUISE = 1;
        public const int SEG_EXIT = 2;
        public const int SEG_ARC = 3;
        public const int SEG_HOLD = 4;   // 호가 끝나고 다음 런을 기다리는 동안(선회 속도로 곧게)

        [Header("참조")]
        public ACO_Warship Warship;
        [Tooltip("본체 체력(엔진 둘이 다 부서지면 터뜨린다 — 직접은 맞지 않는다)")]
        public SaccTarget TargetHealth;
        [Tooltip("엔진 묶음 [0] = 왼쪽 5기, [1] = 오른쪽 5기")]
        public ACO_FortressPart[] Engines;
        [Tooltip("Bake — 지형 높이(뭍 위로 올라갈 때)")]
        public ACO_HexTerrain Terrain;
        [Tooltip("편대 자리: 0 = 편대장, 1 = 윙맨(런 계획의 편대 쪽으로 FormationOffset — 항모 반대쪽)")]
        public int Slot;

        [Header("비행")]
        [Tooltip("최고 속도(m/s) — 마하 2")]
        public float MaxSpeed = 680f;
        [Tooltip("엔진 하나를 잃었을 때 최고 속도(m/s) — 마하 1.3")]
        public float DamagedMaxSpeed = 442f;
        [Tooltip("선회 속도(m/s) — 사용자 \"선회 시는 느리게\"(한때 380으로 올렸다가 사용자 \"원래대로\" — 200)")]
        public float TurnSpeed = 200f;
        [Tooltip("엔진 하나를 잃었을 때 선회 속도(m/s)")]
        public float DamagedTurnSpeed = 160f;
        public float SeaAltitude = 60f;
        [Tooltip("고공 높이(m) — 구름(1300~2600m) 위. 1500 → 3200(재진입 강하 · 급상승 프로필). 가장 높은 지형(약 1700m) + LandClearance보다 높아 고공에서는 지형으로 오르내리지 않는다")]
        public float HighAltitude = 3200f;
        [Tooltip("재진입 강하 각(도) — 발사 자리 LevelMargin 앞에서 해면 수평이 되게 거꾸로 시작점을 잡는다")]
        public float DiveAngle = 35f;
        [Tooltip("직선이 짧을 때 키울 수 있는 강하 각(도) — 그래도 모자라면 수평에 들어간 뒤 쏜다(모듈 — 최소 MinLaunchDistance)")]
        public float MaxDiveAngle = 45f;
        [Tooltip("통과 직후 급상승 각(도)")]
        public float ClimbAngle = 30f;
        [Tooltip("강하 · 상승의 시작과 끝에서 기수를 부드럽게 꺾는 거리(m)")]
        public float PitchEase = 1000f;
        [Tooltip("발사 자리 몇 m 앞에서 해면 수평에 들어가나(뇌격 자세)")]
        public float LevelMargin = 1500f;
        [Tooltip("골짜기 메우기(m) — 지면 표에서 이보다 가까운 뭍 사이(섬 사이 바다 · 골짜기)는 높이를 유지해 오르내리지 않는다")]
        public float ValleyFill = 3000f;
        [Tooltip("높이 다듬기 폭(m): 비행 높이와 지면 표를 합친 뒤 앞뒤 이만큼 안 최댓값으로 넓히고 같은 폭 평균 — 필요한 높이 아래로 내려가지 않고 기수가 꺾이지 않는다(사용자 \"울퉁불퉁한 지형에서 막 튄다\"). 통과 뒤 상승도 이만큼 늦게 시작한다(항모 옆은 해면 그대로)")]
        public float SmoothDistance = 600f;
        [System.NonSerialized] public bool BuildLiftUnbuilt;   // 에디터 시험용: 지형이 세워지지 않아도 지면 표를 만든다
        [Tooltip("뭍 위 높이(지면 위 m) — 지형 높이는 20m 계단 · 건물 무시 · 표 간격(GroundStep) 사이 봉우리를 놓치므로 넉넉히. 150 → 300(사용자 \"울퉁불퉁한 지형에서 거의 부딪힌다, 2배 여유\")")]
        public float LandClearance = 300f;
        [Tooltip("땅을 미리 보는 거리(m) — 선회 · 대기 구간(높이 HighAltitude)에서만 쓴다. 직선 구간은 런마다 만든 높이 표(GroundStep · ClimbSlope · ValleyFill)")]
        public float LookAhead = 2000f;
        [Tooltip("직선 구간 지면 표 간격(m)")]
        public float GroundStep = 200f;
        [Tooltip("뭍을 넘을 때 오르내리는 경사(높이/거리) — 0.3 ≈ 17°. 높이가 한 번에 튀지 않고 이 경사로 미리 올라가고 천천히 내려온다")]
        public float ClimbSlope = 0.3f;
        [Tooltip("선회 속도에서 최고 속도까지 가속하며 내려가는 거리(m)")]
        public float AccelDistance = 5000f;
        public float FormationOffset = 1500f;
        [Tooltip("선회 때 최대 기울기(도)")]
        public float MaxBank = 50f;
        [Tooltip("기울기가 바뀌는 빠르기(도/초)")]
        public float BankRate = 25f;

        [Header("추락")]
        public float CrashGravity = 14f;
        [Tooltip("부서진 디코이가 앞으로 가던 속도가 줄어드는 빠르기(1/초) — 0.8이면 1초 뒤 약 45%, 3초 뒤 약 9%")]
        public float DecoyFallDrag = 0.8f;
        public float CrashPitchRate = 5f;
        [Tooltip("충돌로 치는 층: 지형(Default) + 수면(Water)")]
        public LayerMask ImpactLayers = 17;
        public float ImpactClearance = 15f;
        public float SecondaryInterval = 1.2f;
        public ACO_FortressBlast Blast;
        [Tooltip("충돌 대폭발 크기 배율(공중 요새 = 1)")]
        public float BlastScale = 0.45f;
        [Tooltip("격추 때 숨길 것(엔진 불빛 등)")]
        public GameObject[] HideOnCrash;
        [Tooltip("부술 수 없는 무장(날개 런처 — 함선 부위 목록 밖): 스폰 때 AttachedSpawn(부활), 추락 때 Silence, 디스폰 때 MissionDespawn을 이 스크립트가 보낸다")]
        public UdonSharpBehaviour[] FixedWeapons;
        [Tooltip("다른 기체가 떨어졌을 때 되살리는 포탑(레이저 CIWS · 기총 — 6-359 재무장)")]
        public ACO_AAGunSite[] RearmGuns;
        [Tooltip("다른 기체가 떨어졌을 때 되살리고 탄을 채우는 발사기(후방 VLS)")]
        public ACO_SAMSite[] RearmLaunchers;

        [Header("비행운")]
        [Tooltip("엔진 묶음마다 비행운(미사일 연기 리본 사본 — 빌더) [0] 왼쪽 · [1] 오른쪽 — 그 엔진이 살아 있고 날 때만 뿜는다(사용자 \"엔진 뒤에 비행운\")")]
        public ParticleSystem[] Contrails;

        [Header("폭탄창 (무인기 사출 — 2페이즈)")]
        [Tooltip("문 [0] 왼쪽 · [1] 오른쪽(바깥 경첩 원점) — 열면 바깥으로 BayOpenAngle만큼 내려간다")]
        public Transform[] BayDoors;
        public float BayOpenAngle = 80f;
        [Tooltip("문이 열리고 닫히는 시간(초)")]
        public float BayMoveTime = 1.2f;
        [Tooltip("무인기가 나오는 자리 · 방향(폭탄창 아래, 진행 방향)")]
        public Transform DroneLaunchPoint;

        [Header("토잉 디코이")]
        [Tooltip("디코이 부위(체력 · 마커 · 히트박스 — 폭격기 자식이지만 자리는 이 스크립트가 경로 뒤로 옮긴다)")]
        public ACO_FortressPart Decoy;
        [Tooltip("줄(LineRenderer, 월드 좌표 2점)")]
        public LineRenderer DecoyRope;
        [Tooltip("줄이 나오는 꼬리 자리")]
        public Transform DecoyTowPoint;
        public float DecoyDistance = 300f;
        [Tooltip("다시 내보낼 때 줄이 다 풀리는 시간(초)")]
        public float DecoyDeployTime = 4f;
        [Tooltip("디코이 높이 — 경로 높이에서 이만큼 아래(줄이 처진다)")]
        public float DecoyDrop = 25f;
        [Tooltip("디코이 표시등(재밍 중 깜빡 — 1초에 한 번)")]
        public GameObject DecoyLight;
        [Tooltip("디코이 앞 끝(줄 고리)까지 거리(m)")]
        public float DecoyNose = 5.7f;

        // 런 계획(모듈이 SetRun — 모든 클라이언트 같은 값)
        private bool _hasRun;
        private int _runMs;
        private Vector3 _s;
        private Vector3 _dir;
        private float _v0;
        private float _vMax;
        private float _vTurn;
        private float _lenA;
        private float _lenB;
        private float _arcR;
        private float _arcSweep;   // 부호 = 선회 방향(+ = 오른쪽)
        private float _formSide = 1f;   // 윙맨 쪽(+ = 진행 방향 오른쪽)
        // 런 계획에서 한 번 계산
        private float _da, _a1, _a2, _tA, _tC, _tB, _tArc;
        private Vector3 _arcCenter;
        private float _arcA0;
        private Vector3 _arcEndPos;
        private Vector3 _arcEndDir;
        private float _diveS, _diveL, _climbL;   // 강하 시작 자리 · 강하 길이 · 상승 길이(직선 위 거리 m)
        private float[] _lift;      // 직선 구간(시작 → 이탈 끝) GroundStep 간격의 최소 높이(지면 + 여유, 앞뒤로 ClimbSlope 경사) — 이 기체(편대 자리 포함) 경로 위
        private float _liftStep = 200f;
        private bool _liftReady;      // 표를 만들 때 지형이 다 세워져 있었나 — 아니면(늦게 들어와 씨앗 · 지형이 아직) 세워진 뒤 다시 만든다
        private int _liftSeed;
        private int _liftFrame = -1;  // 이 프레임에 표를 만든다(윙맨은 런 계획 다음 프레임 — 두 기를 한 프레임에 만들면 멈칫)
        private const float TELEPORT_DISTANCE = 500f;   // 한 프레임에 이보다 멀리 옮겨지면(새 오너가 런을 새로 세움 등) 비행운을 끊는다

        // 상태
        private bool _initialized;
        private bool _spawned;
        private bool _crashing;
        private bool _impacted;
        private float _impactAt;
        private float _liveAt = -100f;
        private float _pendingExplodeAt = -1f;
        private const float SPAWN_DOWN_GRACE = 1f;
        private const float DOWN_CONFIRM = 5f;
        private float _bank;
        private Vector3 _velocity;
        private Vector3 _lastPos;
        private bool _hasLast;
        private float _secondaryTimer;
        private int _bayFromMs;
        private int _bayUntilMs;
        private float _bayOpen;
        private bool _decoyAlive;
        private float _decoyAliveAt = -100f;
        private bool _decoyFirst;
        private float _decoyDeadAt = -100f;
        private int _contrailFrame;   // 이 프레임부터 비행운을 뿜는다(ResetContrails)
        private Vector3 _decoyFall;
        private Vector3 _decoyDeadPos;   // 부서진 디코이의 월드 자리(폭격기 자식이라 transform.position은 부모를 따라 움직인다 — 따로 적분한다)

        // 평가 결과(U#은 out 매개변수를 피한다)
        [System.NonSerialized] public Vector3 EvalPos;
        [System.NonSerialized] public Vector3 EvalFwd;
        [System.NonSerialized] public float EvalSpeed;
        [System.NonSerialized] public int EvalSeg = SEG_NONE;
        [System.NonSerialized] public float EvalTurnSign;

        void Start() { Init(); }

        private void Init()
        {
            if (_initialized) { return; }
            _initialized = true;
            if (!Warship) { Warship = GetComponent<ACO_Warship>(); }
            if (!TargetHealth) { TargetHealth = GetComponent<SaccTarget>(); }
        }

        // ───────────── 런 계획 ─────────────

        /// 모듈이 런 계획을 넣는다(모든 클라이언트, 동기화 값으로). dir은 수평 단위 벡터. sweep 부호 = 선회 방향(+ 오른쪽). formSide = 윙맨 쪽(+ 오른쪽 — 모듈은 항모 반대쪽을 준다).
        /// launchBack = 통과 자리(lenA)에서 거꾸로 잰 대함 미사일 발사 자리까지 거리(m) — 그 LevelMargin 앞에서 해면 수평이 되게 강하를 잡는다.
        public void SetRun(int runMs, Vector3 start, Vector3 dir, float v0, float vMax, float vTurn, float lenA, float lenB, float arcR, float arcSweep, float formSide, float launchBack)
        {
            _runMs = runMs;
            _s = new Vector3(start.x, 0f, start.z);
            _dir = new Vector3(dir.x, 0f, dir.z).normalized;
            _vMax = Mathf.Max(vMax, 1f);
            _v0 = Mathf.Clamp(v0, 1f, _vMax);
            _vTurn = Mathf.Clamp(vTurn, 1f, _vMax);
            _lenA = Mathf.Max(lenA, 1f);
            _lenB = Mathf.Max(lenB, 1f);
            _arcR = Mathf.Max(arcR, 100f);
            _arcSweep = arcSweep;
            _formSide = formSide >= 0f ? 1f : -1f;
            // 속도 구간
            _da = _v0 < _vMax - 0.5f ? Mathf.Min(AccelDistance, _lenA * 0.8f) : 0f;
            _a1 = _da > 0f ? (_vMax * _vMax - _v0 * _v0) / (2f * _da) : 0f;
            _tA = _da > 0f ? (_vMax - _v0) / _a1 : 0f;
            _tC = (_lenA - _da) / _vMax;
            _a2 = (_vTurn * _vTurn - _vMax * _vMax) / (2f * _lenB);
            _tB = _a2 < -0.0001f ? (_vTurn - _vMax) / _a2 : _lenB / _vMax;
            _tArc = Mathf.Abs(_arcSweep) * _arcR / _vTurn;
            // 높이 프로필: 발사 자리 LevelMargin 앞에서 수평이 되게 강하 — 직선이 짧으면 MaxDiveAngle까지, 그래도 모자라면 런 시작부터 강하(수평이 늦다 — 모듈이 GetLevelDistance로 발사를 늦춘다)
            float dh = Mathf.Max(HighAltitude - SeaAltitude, 0f);
            float want = _lenA - Mathf.Max(launchBack, 0f) - LevelMargin;
            _diveL = PitchLength(dh, DiveAngle);
            if (want < _diveL) { _diveL = Mathf.Max(want, PitchLength(dh, MaxDiveAngle)); }
            _diveL = Mathf.Min(_diveL, _lenA);
            _diveS = Mathf.Clamp(want - _diveL, 0f, _lenA - _diveL);
            _climbL = Mathf.Min(PitchLength(dh, ClimbAngle), Mathf.Max(_lenB - SmoothDistance, 0f));
            // 지면 표: 편대장은 지금, 윙맨은 다음 프레임(런 시작은 구름 위 HighAltitude라 한 프레임 표가 없어도 같은 자리)
            if (Slot == 0) { BuildLift(); }
            else { _lift = null; _liftFrame = Time.frameCount + 1; }
            // 호: 직선 끝(X)에서 선회 방향 쪽으로 반경만큼이 중심
            Vector3 x = _s + _dir * (_lenA + _lenB);
            Vector3 right = new Vector3(_dir.z, 0f, -_dir.x);
            float side = _arcSweep >= 0f ? 1f : -1f;
            _arcCenter = x + right * (_arcR * side);
            Vector3 r0 = x - _arcCenter;
            _arcA0 = Mathf.Atan2(r0.z, r0.x);
            // 호 끝(다음 런의 출발점) — 시간으로 재면 부동소수 오차로 호 다음 구간(지난 호 끝 값)을 읽을 수 있어 각도로 바로 구한다
            float aEnd = _arcA0 - side * Mathf.Abs(_arcSweep);
            Vector3 radialEnd = new Vector3(Mathf.Cos(aEnd), 0f, Mathf.Sin(aEnd));
            _arcEndPos = _arcCenter + radialEnd * _arcR;
            _arcEndDir = new Vector3(-radialEnd.z, 0f, radialEnd.x) * -side;
            _hasRun = true;
        }

        /// 높이 dh를 각 angle(도)로 오르내리는 수평 거리(양 끝 PitchEase 포함).
        private float PitchLength(float dh, float angle)
        {
            if (dh <= 0f) { return 0f; }
            return dh / Mathf.Tan(Mathf.Clamp(angle, 5f, 80f) * Mathf.Deg2Rad) + Mathf.Max(PitchEase, 0f);
        }

        /// 길이 len에 걸쳐 dh만큼 오르내린 양(x = 0 ~ len) — 양 끝 PitchEase는 경사가 0에서 차츰 늘고 가운데는 일정(높이가 튀거나 기수가 꺾이지 않는다).
        private float Ramp(float x, float len, float dh)
        {
            if (len <= 0.01f || x >= len) { return dh; }
            if (x <= 0f) { return 0f; }
            float e = Mathf.Min(Mathf.Max(PitchEase, 0f), len * 0.5f);
            if (e < 0.01f) { return dh * x / len; }
            float m = dh / (len - e);
            if (x < e) { return m * x * x / (2f * e); }
            if (x > len - e) { float r = len - x; return dh - m * r * r / (2f * e); }
            return m * e * 0.5f + m * (x - e);
        }

        /// 직선 구간 높이 표: 지면 + LandClearance를 GroundStep마다 재고, ValleyFill보다 가까운 뭍 사이는 메운 뒤, 앞뒤로 ClimbSlope 경사를 넘지 않게 펴 두고(두 번 훑기 — 앞에서 뒤로, 뒤에서 앞으로),
        /// 진입은 내려가기만 · 이탈은 오르기만 하게 다듬는다(강하 · 상승 중에 오르내리지 않는다).
        /// 같은 런 계획 · 같은 지형 씨앗이면 모든 클라이언트가 같은 표를 얻는다. 지형이 없으면 표를 비운다(바다만).
        private void BuildLift()
        {
            _lift = null;
            _liftFrame = -1;
            _liftReady = true;
            if (Terrain == null) { return; }
            _liftSeed = Terrain.GetSeed();
            _liftReady = Terrain.IsBuilt(_liftSeed);
            if (!_liftReady && !BuildLiftUnbuilt) { return; }   // 짓는 중(늦게 들어옴): 값도 틀리고 무겁다 — 다 세워지면 Update가 다시 만든다(그동안 구름 위 · 프로필)
            float total = _lenA + _lenB;
            _liftStep = Mathf.Max(GroundStep, 50f);
            int n = Mathf.CeilToInt(total / _liftStep) + 1;
            if (n < 2) { return; }
            float[] lift = new float[n];
            Vector3 side = Slot != 0 ? new Vector3(_dir.z, 0f, -_dir.x) * (FormationOffset * _formSide) : Vector3.zero;
            Vector3 o = Terrain.transform.position;
            int seed = _liftSeed;
            float sea = Terrain.SeaLevel + o.y;
            bool land = false;
            for (int i = 0; i < n; i++)
            {
                // 실제 땅(기둥 윗면 + 이웃 기둥의 경사 치마) — 칸 사이 높은 곳은 아래 다듬기(최댓값으로 넓히기)가 잡는다
                Vector3 q = _s + _dir * (i * _liftStep) + side - o;
                float h = Terrain.SurfaceHeightAt(q.x, q.z, seed) + o.y;
                if (h > sea) { lift[i] = h + LandClearance; land = true; }
                else { lift[i] = -10000f; }
            }
            if (!land) { return; }   // 바다만: 프로필 그대로
            FillValleys(lift, Mathf.RoundToInt(ValleyFill / _liftStep));
            float drop = _liftStep * Mathf.Max(ClimbSlope, 0.01f);
            for (int i = 1; i < n; i++) { lift[i] = Mathf.Max(lift[i], lift[i - 1] - drop); }   // 뭍을 지난 뒤 천천히 내려온다
            for (int i = n - 2; i >= 0; i--) { lift[i] = Mathf.Max(lift[i], lift[i + 1] - drop); }  // 뭍 앞에서 미리 올라간다
            // 진입(통과 자리 앞)은 내려가기만, 이탈(뒤)은 오르기만: 앞으로 넘을 땅의 가장 높은 곳 아래로는 먼저 내려가지 않는다
            int ip = Mathf.Clamp(Mathf.RoundToInt(_lenA / _liftStep), 0, n - 1);
            for (int i = ip - 1; i >= 0; i--) { if (lift[i + 1] > lift[i]) { lift[i] = lift[i + 1]; } }
            for (int i = ip + 1; i < n; i++) { if (lift[i - 1] > lift[i]) { lift[i] = lift[i - 1]; } }
            // 비행 높이와 합쳐 다듬는다: 두 높이 중 큰 쪽을 그대로 쓰면 만나는 곳에서 기수가 꺾였다(강하가 고원을 만나 1초 안에 수평 — 초당 180°)
            for (int i = 0; i < n; i++) { lift[i] = Mathf.Max(lift[i], ProfileAltitude(i * _liftStep)); }
            SmoothUp(lift, Mathf.RoundToInt(SmoothDistance / _liftStep));
            _lift = lift;
        }

        /// 위로만 다듬기: 앞뒤 k칸 안 최댓값으로 넓힌 뒤 같은 폭 평균(끝은 끝 값으로 늘인다). 넓힌 값의 평균이라 어느 칸도 원래 값 아래로 내려가지 않고 기울기가 이어진다.
        private void SmoothUp(float[] a, int k)
        {
            int n = a.Length;
            if (k <= 0 || n < 2) { return; }
            float[] d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float mx = a[i];
                int lo = Mathf.Max(0, i - k);
                int hi = Mathf.Min(n - 1, i + k);
                for (int j = lo; j <= hi; j++) { if (a[j] > mx) { mx = a[j]; } }
                d[i] = mx;
            }
            float sum = 0f;
            for (int j = -k; j <= k; j++) { sum += d[Mathf.Clamp(j, 0, n - 1)]; }
            float inv = 1f / (2 * k + 1);
            for (int i = 0; i < n; i++)
            {
                a[i] = sum * inv;
                sum += d[Mathf.Clamp(i + k + 1, 0, n - 1)] - d[Mathf.Clamp(i - k, 0, n - 1)];
            }
        }

        /// 골짜기 메우기: 뒤 w칸 안의 마지막 뭍 높이와 앞 w칸 안의 첫 뭍 높이 중 낮은 쪽까지 올린다(뭍 사이 바다 · 골짜기에서 내려갔다 다시 오르지 않게). 한 번씩만 훑는다.
        private void FillValleys(float[] a, int w)
        {
            int n = a.Length;
            if (w <= 0 || n < 3) { return; }
            float[] back = new float[n];
            int last = -100000;
            float lastH = -10000f;
            for (int i = 0; i < n; i++)
            {
                if (a[i] > -9999f) { last = i; lastH = a[i]; }
                back[i] = i - last <= w ? lastH : -10000f;
            }
            last = 100000;
            lastH = -10000f;
            for (int i = n - 1; i >= 0; i--)
            {
                if (a[i] > -9999f) { last = i; lastH = a[i]; }
                float ahead = last - i <= w ? lastH : -10000f;
                float fill = Mathf.Min(back[i], ahead);
                if (fill > a[i]) { a[i] = fill; }
            }
        }

        /// 직선 위 거리 s의 최소 높이(표 사이는 선형). 표 밖(런 시작 전)은 첫 칸.
        private float LiftAt(float s)
        {
            if (_lift == null) { return -10000f; }
            float f = Mathf.Clamp(s / _liftStep, 0f, _lift.Length - 1.001f);
            int i = (int)f;
            return Mathf.Lerp(_lift[i], _lift[i + 1], f - i);
        }

        public bool HasRun() { return _hasRun; }
        public int GetRunMs() { return _runMs; }
        /// 런 전체 시간(초) — 직선 + 호.
        public float GetRunDuration() { return _tA + _tC + _tB + _tArc; }
        /// 런 시작부터 항모 옆을 스치는 자리(직선 lenA)까지 걸리는 시간(초).
        public float GetPassTime() { return _tA + _tC; }
        /// 런 시작부터 해면 수평에 들어가는 직선 위 거리(m) — 모듈이 대함 미사일을 이보다 앞에서 쏘지 않는다(강하 중 발사 막기).
        public float GetLevelDistance() { return _diveS + _diveL + Mathf.Max(SmoothDistance, 0f); }   // 다듬기로 강하 끝이 그만큼 늦어진다
        /// 런 시작부터 직선 위 거리 s에 닿는 시각(초) — 대함 미사일 발사 시각 계산용.
        public float TimeAtDistance(float s)
        {
            if (s <= _da && _da > 0f) { return (-_v0 + Mathf.Sqrt(Mathf.Max(_v0 * _v0 + 2f * _a1 * s, 0f))) / _a1; }
            if (s <= _lenA) { return _tA + (s - _da) / _vMax; }
            float u = Mathf.Min(s - _lenA, _lenB);
            if (_a2 < -0.0001f) { return _tA + _tC + (-_vMax + Mathf.Sqrt(Mathf.Max(_vMax * _vMax + 2f * _a2 * u, 0f))) / _a2; }
            return _tA + _tC + u / _vMax;
        }
        public Vector3 GetArcEndPos() { return _arcEndPos; }
        public Vector3 GetArcEndDir() { return _arcEndDir; }
        public Vector3 GetRunStart() { return _s; }
        public Vector3 GetRunDir() { return _dir; }

        /// 지금 엔진 상태로 다음 런에 쓸 최고 · 선회 속도.
        public float GetMaxSpeed() { return CountEnginesAlive() >= 2 ? MaxSpeed : DamagedMaxSpeed; }
        public float GetTurnSpeed() { return CountEnginesAlive() >= 2 ? TurnSpeed : DamagedTurnSpeed; }

        public int CountEnginesAlive()
        {
            if (Engines == null) { return 0; }
            int n = 0;
            for (int i = 0; i < Engines.Length; i++) { if (Engines[i] != null && !Engines[i].IsDestroyed()) { n++; } }
            return n;
        }

        // ───────────── 경로 평가(높이 · 편대 빼고) ─────────────

        /// 런 시작 t초 뒤 편대장 자리(높이 0)와 진행 방향 · 속도 · 구간. 결과는 EvalPos · EvalFwd · EvalSpeed · EvalSeg · EvalTurnSign.
        public void EvaluateFlat(float t)
        {
            EvalTurnSign = 0f;
            if (t < 0f)
            {
                // 런 시작 전: 지난 런의 호 끝과 이어지게 시작점에서 진행 방향 반대로(시작 속도) — 경로 뒤를 따르는 디코이가 런이 바뀔 때 튀지 않게
                EvalPos = _s + _dir * (_v0 * t);
                EvalFwd = _dir;
                EvalSpeed = _v0;
                EvalSeg = SEG_ACCEL;
                return;
            }
            float s;
            if (t < _tA)
            {
                s = _v0 * t + 0.5f * _a1 * t * t;
                EvalSpeed = _v0 + _a1 * t;
                EvalSeg = SEG_ACCEL;
            }
            else if (t < _tA + _tC)
            {
                s = _da + _vMax * (t - _tA);
                EvalSpeed = _vMax;
                EvalSeg = SEG_CRUISE;
            }
            else if (t < _tA + _tC + _tB)
            {
                float u = t - _tA - _tC;
                s = _lenA + _vMax * u + 0.5f * _a2 * u * u;
                EvalSpeed = _vMax + _a2 * u;
                EvalSeg = SEG_EXIT;
            }
            else
            {
                float u = t - _tA - _tC - _tB;
                if (u <= _tArc)
                {
                    float side = _arcSweep >= 0f ? 1f : -1f;
                    float ang = _arcA0 - side * (_vTurn * u / _arcR);   // 오른쪽 선회 = 시계 방향(xz 평면 위에서 각도 감소)
                    EvalPos = _arcCenter + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * _arcR;
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    EvalFwd = new Vector3(-radial.z, 0f, radial.x) * -side;
                    EvalSpeed = _vTurn;
                    EvalSeg = SEG_ARC;
                    EvalTurnSign = side;
                    return;
                }
                // 호 다음: 선회 속도로 곧게(다음 런을 기다린다)
                EvalPos = _arcEndPos + _arcEndDir * (_vTurn * (u - _tArc));
                EvalFwd = _arcEndDir;
                EvalSpeed = _vTurn;
                EvalSeg = SEG_HOLD;
                return;
            }
            EvalPos = _s + _dir * s;
            EvalFwd = _dir;
        }

        /// 직선 위 거리 s의 높이(지형 빼고): 구름 위 HighAltitude → 재진입 강하(_diveS부터 _diveL) → 해면 SeaAltitude(뇌격) → 통과(lenA) 직후 급상승(_climbL) → HighAltitude.
        /// 런 시작 전(s < 0 — 지난 호 끝과 이어지는 자리)은 HighAltitude.
        private float ProfileAltitude(float s)
        {
            float dh = Mathf.Max(HighAltitude - SeaAltitude, 0f);
            if (s < _lenA)
            {
                if (s <= _diveS) { return HighAltitude; }
                return HighAltitude - Ramp(s - _diveS, _diveL, dh);
            }
            return SeaAltitude + Ramp(s - _lenA - Mathf.Max(SmoothDistance, 0f), _climbL, dh);   // 통과 뒤 SmoothDistance부터 상승(다듬기가 상승을 그만큼 앞당긴다)
        }

        /// 이 기체(편대 자리 포함)의 런 시작 t초 뒤 자리. 지형 위로 올라가는 것까지.
        public Vector3 PositionAt(float t)
        {
            EvaluateFlat(t);
            Vector3 fwd = EvalFwd;
            Vector3 p = EvalPos;
            if (Slot != 0) { p += new Vector3(fwd.z, 0f, -fwd.x) * (FormationOffset * _formSide); }
            if (EvalSeg == SEG_ARC || EvalSeg == SEG_HOLD) { p.y = Mathf.Max(HighAltitude, GroundAhead(p, fwd) + LandClearance); }   // 선회 · 대기는 구름 위 HighAltitude — 지형보다 높아 보통 그대로
            else
            {
                // 직선(가속 · 순항 · 이탈): 거리 기준 프로필 + 런 높이 표 — 뭍 앞에서 경사로 미리 올라가고 지난 뒤 천천히 내려온다(높이가 한 번에 튀지 않는다)
                float sAlong = Vector3.Dot(new Vector3(EvalPos.x - _s.x, 0f, EvalPos.z - _s.z), _dir);
                p.y = _lift != null && sAlong >= 0f ? LiftAt(sAlong) : ProfileAltitude(sAlong);   // 표 = 비행 높이 + 지면을 합쳐 다듬은 높이(뭍이 없으면 표 없음)
            }
            return p;
        }

        /// 지금 자리와 앞쪽 LookAhead 안(4곳)의 가장 높은 지면(m). 지형이 없으면 아주 낮은 값.
        private float GroundAhead(Vector3 p, Vector3 fwd)
        {
            if (Terrain == null || (!_liftReady && !BuildLiftUnbuilt)) { return -10000f; }   // 짓는 중엔 건너뛴다(구름 위 HighAltitude가 지형보다 높다)
            Vector3 o = Terrain.transform.position;
            int seed = Terrain.GetSeed();
            float best = -10000f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 q = p + fwd * (LookAhead * i / 3f);
                float h = Terrain.SurfaceHeightAt(q.x - o.x, q.z - o.z, seed) + o.y;
                if (h > Terrain.SeaLevel + o.y && h > best) { best = h; }
            }
            return best;
        }

        // ───────────── 함선 이벤트 ─────────────

        public void ShipSpawned()
        {
            Init();
            _spawned = true;
            _crashing = false;
            _impacted = false;
            _hasLast = false;
            _velocity = Vector3.zero;
            _bank = 0f;
            _liveAt = Time.time;
            if (_pendingExplodeAt >= 0f) { _pendingExplodeAt = Time.time; }
            _bayFromMs = 0;
            _bayUntilMs = 0;
            _bayOpen = 0.001f;
            SetAll(HideOnCrash, true);
            if (Engines != null) { for (int i = 0; i < Engines.Length; i++) { if (Engines[i] != null) { Engines[i].SetExposed(true); } } }
            _decoyAlive = false;
            _decoyFirst = true;
            if (FixedWeapons != null)
            {
                for (int i = 0; i < FixedWeapons.Length; i++)
                {
                    if (FixedWeapons[i] == null) { continue; }
                    FixedWeapons[i].SetProgramVariable("MissionRevive", Warship == null || Warship.MissionRevive);
                    FixedWeapons[i].SendCustomEvent("AttachedSpawn");
                }
            }   // 처음 디코이는 다 풀린 채로 나온다
            if (_hasRun) { UpdatePose(0f); }
            // 늦게 들어왔는데 이미 떨어진 폭격기(Warship.MissionRevive false + 본체 체력 0): 5초 날다 다시 추락하는 연출 없이 바로 떨어진 뒤 상태로
            if (Warship != null && !Warship.MissionRevive && IsDown()) { SettleDown(); }
        }

        /// 이미 떨어진 상태로 둔다(연출 · 대폭발 없이): 불빛 · 화염 끄기, 날개 런처 멈춤, 동체를 지하로.
        private void SettleDown()
        {
            _pendingExplodeAt = -1f;
            _crashing = false;
            _impacted = true;
            _impactAt = Time.time - 100f;
            SetAll(HideOnCrash, false);
            if (Engines != null) { for (int i = 0; i < Engines.Length; i++) { if (Engines[i] != null) { Engines[i].SetExposed(false); } } }
            if (Decoy != null) { Decoy.SetExposed(false); }
            if (DecoyRope != null) { DecoyRope.enabled = false; }
            SendAll(FixedWeapons, "Silence");
            transform.position = new Vector3(transform.position.x, -3000f, transform.position.z);
            ResetContrails();   // 지우고 뿜지 않는다(Update가 멈춰 있다)
        }

        public void ShipDespawned()
        {
            _spawned = false;
            _crashing = false;
            _impacted = false;
            _hasRun = false;
            _pendingExplodeAt = -1f;
            RefillFixedWeapons();
            SendAll(FixedWeapons, "MissionDespawn");
            ResetContrails();
        }

        /// 6-403 풀 복귀 로컬 채우기(모든 화면, 동기화 없음 — 6-338과 같다): 날개 런처는 부위 목록 밖이라 생성기 채우기를 못 받는다.
        /// 추락 때 Silence로 0이 된 채 풀에 남으면 방장 교체 · 늦은 동기화로 다음 출격에 퍼질 수 있다.
        private void RefillFixedWeapons()
        {
            if (FixedWeapons == null) { return; }
            int n = 0;
            for (int i = 0; i < FixedWeapons.Length; i++)
            {
                if (FixedWeapons[i] == null) { continue; }
                SaccTarget t = FixedWeapons[i].GetComponent<SaccTarget>();
                if (t == null || t.FullHealth <= 0f || t.Health >= t.FullHealth) { continue; }
                if (t.GetProgramVariable("TargetAnimator") == null) { continue; }   // Start 전(월드 시작 풀 숨김)
                t.Health = t.FullHealth;
                t.SendCustomEvent("_onDeserialization");
                n++;
            }
            if (n > 0) { Debug.Log("[ACO_SYNC] HYDRA 날개 런처 풀 복귀 채우기: " + gameObject.name + " " + n + "문"); }
        }

        private void SendAll(UdonSharpBehaviour[] list, string ev)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] != null) { list[i].SendCustomEvent(ev); } }
        }

        /// 본체 파괴(SaccTarget.ExplodeOther — 모든 클라이언트): 지금 속도로 떨어진다.
        public void Explode()
        {
            if (_impacted || _crashing) { return; }
            if (!_spawned || Time.time - _liveAt < SPAWN_DOWN_GRACE) { if (_pendingExplodeAt < 0f) { _pendingExplodeAt = Time.time; } return; }
            ApplyExplode();
        }

        private void ApplyExplode()
        {
            _pendingExplodeAt = -1f;
            if (_impacted || _crashing) { return; }
            _crashing = true;
            _secondaryTimer = 0f;
            SetAll(HideOnCrash, false);
            if (Engines != null) { for (int i = 0; i < Engines.Length; i++) { if (Engines[i] != null) { Engines[i].SetExposed(false); } } }
            if (Decoy != null) { Decoy.SetExposed(false); }
            if (DecoyRope != null) { DecoyRope.enabled = false; }
            SendAll(FixedWeapons, "Silence");
            UpdateContrails(false);   // 남은 비행운은 수명대로 사라진다
        }

        void OnEnable() { _liveAt = Time.time; }

        /// 비행운을 지우고 뿜지 않은 채 돌려 둔다 — 다음 프레임부터 UpdateContrails가 켠다. 리본 연기는 살아 있는 파티클을 모두 이어서,
        /// 지우지 않으면 지난 미션의 꼬리와 새 자리가 이어지고, 자리를 옮긴 프레임에 뿜으면 옛 자리 → 새 자리 사이에 깔린다(ACO_Slcm.ResetTrail과 같은 이유).
        private void ResetContrails()
        {
            if (Contrails == null) { return; }
            for (int i = 0; i < Contrails.Length; i++)
            {
                ParticleSystem ps = Contrails[i];
                if (ps == null) { continue; }
                ps.Clear(true);
                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = false;
                if (!ps.isPlaying) { ps.Play(true); }
            }
            _contrailFrame = Time.frameCount + 1;
        }

        /// 비행운 뿜기: 날고 있고 그 엔진이 살아 있을 때만(엔진이 부서지거나 추락하면 멈추고, 남은 비행운은 수명대로 사라진다).
        private void UpdateContrails(bool flying)
        {
            if (Contrails == null) { return; }
            bool ready = flying && Time.frameCount >= _contrailFrame;
            for (int i = 0; i < Contrails.Length; i++)
            {
                ParticleSystem ps = Contrails[i];
                if (ps == null) { continue; }
                bool want = ready && Engines != null && i < Engines.Length && Engines[i] != null && !Engines[i].IsDestroyed();
                ParticleSystem.EmissionModule em = ps.emission;
                if (em.enabled != want) { em.enabled = want; }
                if (want && !ps.isPlaying) { ps.Play(true); }
            }
        }

        public bool IsCrashing() { return _crashing || _impacted; }
        public bool IsDown() { return TargetHealth != null && TargetHealth.Health <= 0f; }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            if (!_spawned || _impacted) { return; }
            float dt = Time.deltaTime;
            if (_pendingExplodeAt >= 0f)
            {
                if (!IsDown()) { _pendingExplodeAt = -1f; }
                else if (Time.time - _pendingExplodeAt >= DOWN_CONFIRM) { ApplyExplode(); }
            }
            if (_crashing) { UpdateCrash(dt); return; }
            if (_hasRun && Terrain != null)
            {
                if (_liftFrame >= 0 && Time.frameCount >= _liftFrame) { BuildLift(); }
                else if ((Time.frameCount + Slot * 15) % 30 == 0 && (!_liftReady || Terrain.GetSeed() != _liftSeed) && Terrain.IsBuilt(Terrain.GetSeed())) { BuildLift(); }   // 늦게 들어와 지형이 이제 세워졌다
            }
            if (_hasRun) { UpdatePose(dt); }
            UpdateContrails(_hasRun);
            UpdateBay(dt);
            UpdateDecoy();
        }

        private void UpdatePose(float dt)
        {
            if (!_hasLast) { ResetContrails(); }   // 스폰 · 늦게 들어온 뒤 첫 자세: 풀 자리 → 경로 자리로 옮기는 프레임엔 뿜지 않는다
            float t = (Networking.GetServerTimeInMilliseconds() - _runMs) * 0.001f;
            Vector3 pos = PositionAt(t);
            float turnSign = EvalTurnSign;
            float speed = EvalSpeed;
            Vector3 ahead = PositionAt(t + 0.25f);
            Vector3 fwd = ahead - pos;
            if (fwd.sqrMagnitude < 0.01f) { fwd = EvalFwd; }
            float targetBank = 0f;
            if (turnSign != 0f)
            {
                float b = Mathf.Atan(speed * speed / (9.81f * Mathf.Max(_arcR, 1f))) * Mathf.Rad2Deg;
                targetBank = -turnSign * Mathf.Min(b, MaxBank);
            }
            _bank = dt > 0f ? Mathf.MoveTowards(_bank, targetBank, BankRate * dt) : targetBank;
            Quaternion rot = Quaternion.LookRotation(fwd.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, _bank);
            // 자리가 튀었다 — 비행운이 그 사이를 잇지 않게. 문턱은 프레임 시간만큼 늘린다(마하 2 · 약 680m/s — 프레임이 0.7초 넘게 멈추면 정상 비행도 500m를 넘어 비행운이 통째로 지워졌다)
            float jump = TELEPORT_DISTANCE + 1000f * Mathf.Max(dt, 0f);
            bool jumped = _hasLast && (pos - _lastPos).sqrMagnitude > jump * jump;
            if (jumped) { ResetContrails(); }
            transform.SetPositionAndRotation(pos, rot);
            // 속도: 자리가 튄 프레임은 위치 차(수 km ÷ 한 프레임)를 쓰지 않고 경로 속도로 맞춘다 — 기총 · VLS 탄 물려받기와 디코이 낙하가 초속 수 km로 튀었다(2026-11-24 검토)
            if (jumped) { _velocity = fwd.normalized * speed; }
            else if (_hasLast && dt > 0f) { _velocity = Vector3.Lerp(_velocity, (pos - _lastPos) / dt, 1f - Mathf.Exp(-dt * 4f)); }
            _lastPos = pos;
            _hasLast = true;
        }

        // ───────────── 폭탄창 ─────────────

        /// 모듈이 사출 계획으로 넣는다(모든 클라이언트, 서버 시각): fromMs부터 untilMs까지 열려 있다(앞뒤로 BayMoveTime 동안 움직인다).
        public void SetBayWindow(int fromMs, int untilMs)
        {
            _bayFromMs = fromMs;
            _bayUntilMs = untilMs;
        }

        private void UpdateBay(float dt)
        {
            if (BayDoors == null || BayDoors.Length == 0) { return; }
            int now = Networking.GetServerTimeInMilliseconds();
            bool open = _bayUntilMs != 0 && now - _bayFromMs >= 0 && now - _bayUntilMs < 0;
            float target = open ? 1f : 0f;
            if (Mathf.Approximately(_bayOpen, target)) { return; }
            _bayOpen = Mathf.MoveTowards(_bayOpen, target, dt / Mathf.Max(BayMoveTime, 0.05f));
            float a = Mathf.SmoothStep(0f, 1f, _bayOpen) * BayOpenAngle;
            for (int i = 0; i < BayDoors.Length; i++)
            {
                if (BayDoors[i] == null) { continue; }
                float side = i == 0 ? -1f : 1f;   // 안쪽 끝이 내려간다: 왼쪽 문(경첩 x -4.5, 안쪽 +x)은 z축 음의 방향, 오른쪽은 양의 방향
                BayDoors[i].localRotation = Quaternion.Euler(0f, 0f, side * a);
            }
        }

        // ───────────── 재무장 ─────────────

        /// 편대의 다른 기체가 떨어졌다(6-359 — 모든 클라이언트, 모듈이 부른다): 포탑을 모두 되살린다(부서진 것은 부활, 깎인 것은 가득). 발사기는 탄도 채운다. 엔진 · 디코이는 그대로.
        public void RearmTurrets()
        {
            if (_crashing || _impacted || IsDown()) { return; }
            if (RearmGuns != null) { for (int i = 0; i < RearmGuns.Length; i++) { if (RearmGuns[i] != null) { RearmGuns[i].NetRespawn(); } } }
            if (RearmLaunchers == null) { return; }
            for (int i = 0; i < RearmLaunchers.Length; i++)
            {
                ACO_SAMSite l = RearmLaunchers[i];
                if (l == null) { continue; }
                l.NetRespawn();
                if (l.MissileLauncher != null) { l.MissileLauncher.ResetAmmo(); }
            }
        }

        // ───────────── 디코이 ─────────────

        /// 디코이가 살아 있는가(체력 > 0).
        public bool IsDecoyAlive() { return Decoy != null && !Decoy.IsDestroyed(); }

        /// 예비 디코이를 내보낸다(모듈 오너 — 체력을 채우면 동기화돼 모든 화면에서 다시 드러난다).
        public void ReviveDecoy()
        {
            if (Decoy == null || Decoy.TargetHealth == null || !Decoy.IsDestroyed()) { return; }
            Decoy.TargetHealth.RespawnTarget();
        }

        /// 디코이 자리 · 드러남 · 줄. 살아 있는지는 체력에서 바로 본다(예비를 채운 것도 동기화된 체력으로 모든 화면이 안다).
        private void UpdateDecoy()
        {
            if (Decoy == null) { return; }
            bool alive = !_crashing && !_impacted && _hasRun && !Decoy.IsDestroyed();
            if (alive != _decoyAlive)
            {
                if (!alive && _decoyAlive && Decoy.IsDestroyed())   // 방금 부서졌다: 끌려가던 속도 그대로 놓아 떨어뜨린다
                {
                    _decoyDeadAt = Time.time;
                    _decoyDeadPos = Decoy.transform.position;
                    _decoyFall = _velocity;
                }
                _decoyAlive = alive;
                if (alive) { _decoyAliveAt = _decoyFirst ? Time.time - DecoyDeployTime : Time.time; _decoyFirst = false; }
                Decoy.SetExposed(alive);
                if (DecoyRope != null) { DecoyRope.enabled = alive; }
            }
            if (!alive)
            {
                // 부서진 디코이(폭격기 자식이라 그대로 두면 연기를 뿜으며 꼬리에 붙어 다닌다): 줄이 끊겨 떨어지고, 바다에 닿거나 8초 뒤 지하로
                if (Time.time - _decoyDeadAt < 8f)
                {
                    // 자리는 월드에서 따로 적분한다(예전엔 dd.position에 더해 부모 이동이 그대로 실려 — 8초 동안 꼬리 뒤에 매달려 천천히 가라앉았다, 2026-11-24 검토)
                    Transform dd = Decoy.transform;
                    float ddt = Time.deltaTime;
                    float drag = Mathf.Exp(-DecoyFallDrag * ddt);   // 앞으로 가던 속도는 공기 저항으로 빠르게 준다
                    _decoyFall.x *= drag;
                    _decoyFall.z *= drag;
                    _decoyFall += Vector3.down * (CrashGravity * ddt);
                    _decoyDeadPos += _decoyFall * ddt;
                    Vector3 np = _decoyDeadPos;
                    if (np.y <= 0f) { _decoyDeadAt = -100f; np.y = -3000f; }
                    if (_decoyFall.sqrMagnitude > 1f) { dd.SetPositionAndRotation(np, Quaternion.LookRotation(_decoyFall.normalized, Vector3.up)); }   // 떨어지는 쪽으로 기수
                    else { dd.position = np; }
                }
                else if (Decoy.transform.position.y > -2000f && Decoy.IsDestroyed()) { Decoy.transform.position = new Vector3(Decoy.transform.position.x, -3000f, Decoy.transform.position.z); }
                return;
            }
            if (DecoyLight != null)
            {
                bool blink = Mathf.Repeat(Time.time, 1f) < 0.5f;
                if (DecoyLight.activeSelf != blink) { DecoyLight.SetActive(blink); }
            }
            float k = Mathf.Clamp01((Time.time - _decoyAliveAt) / Mathf.Max(DecoyDeployTime, 0.1f));
            float t = (Networking.GetServerTimeInMilliseconds() - _runMs) * 0.001f;
            Vector3 tail = DecoyTowPoint != null ? DecoyTowPoint.position : transform.position - transform.forward * 90f;
            // 지나온 경로 위 DecoyDistance 뒤(지금 속도로 거슬러) — 풀리는 동안은 꼬리에서 그만큼까지
            float back = DecoyDistance * Mathf.SmoothStep(0f, 1f, k) / Mathf.Max(EvalSpeedNow(t), 50f);
            Vector3 p = PositionAt(t - back);
            p.y -= DecoyDrop * k;
            Vector3 q = PositionAt(t - back - 0.2f);
            q.y -= DecoyDrop * k;   // 같은 만큼 내려 방향을 잰다(예전엔 지금 자리만 내려 늘 기수를 숙였다 — 선회 중 약 30°)
            Transform d = Decoy.transform;
            Vector3 f = p - q;
            d.SetPositionAndRotation(p, f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f.normalized, Vector3.up) : d.rotation);
            if (DecoyRope != null)
            {
                DecoyRope.SetPosition(0, tail);
                DecoyRope.SetPosition(1, d.position + d.forward * DecoyNose);
            }
        }

        /// 런 t초의 속력(m/s) — 디코이 거리를 시간으로 바꿀 때.
        private float EvalSpeedNow(float t)
        {
            EvaluateFlat(t);
            return EvalSpeed;
        }

        public Vector3 GetDroneLaunchPoint() { return DroneLaunchPoint != null ? DroneLaunchPoint.position : transform.position + Vector3.down * 12f; }
        public float GetDroneLaunchYaw() { return (DroneLaunchPoint != null ? DroneLaunchPoint : transform).eulerAngles.y; }

        /// 지금 속도(m/s, 월드) — 기총 · VLS가 탄에 더한다.
        public Vector3 GetVelocity() { return _velocity; }

        private void UpdateCrash(float dt)
        {
            _velocity += Vector3.down * (CrashGravity * dt);
            _velocity *= 1f - Mathf.Min(0.08f * dt, 0.5f);
            _secondaryTimer -= dt;
            if (_secondaryTimer <= 0f)
            {
                _secondaryTimer = SecondaryInterval;
                if (Blast != null) { Blast.PlaySecondary(transform.position + Random.insideUnitSphere * 40f); }
            }
            Vector3 from = transform.position;
            Vector3 step = _velocity * dt;
            float len = step.magnitude;
            RaycastHit hit;
            if (len > 0f && Physics.Raycast(from, step / len, out hit, len + ImpactClearance, ImpactLayers.value, QueryTriggerInteraction.Collide))
            {
                Impact(hit.point, hit.collider.gameObject.layer == 4);
                return;
            }
            // 안전장치: 수면 · 지면을 못 찾고 한참 내려갔다
            if (from.y < -100f) { Impact(new Vector3(from.x, 0f, from.z), true); return; }
            Quaternion spin = Quaternion.Euler(CrashPitchRate * dt, 0f, (_bank >= 0f ? 8f : -8f) * dt);
            transform.SetPositionAndRotation(from + step, transform.rotation * spin);
        }

        /// 충돌: 대폭발을 재생하고 동체를 지하로 치운다(부위가 자식이라 끄지 않는다 — 공중 요새와 같다). 다음 스폰 때 SetRun이 다시 놓는다.
        private void Impact(Vector3 point, bool water)
        {
            _impacted = true;
            _crashing = false;
            _impactAt = Time.time;
            if (Blast != null) { Blast.Play(point, water, BlastScale); }
            transform.position = point + Vector3.down * 3000f;
        }

        /// 충돌한 뒤 지난 시간(초). 아직이면 -1.
        public float GetImpactAge() { return _impacted ? Time.time - _impactAt : -1f; }

        private void SetAll(GameObject[] list, bool on)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] && list[i].activeSelf != on) { list[i].SetActive(on); } }
        }
    }
}
