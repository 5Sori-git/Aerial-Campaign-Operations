using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// F-14 RIO 피닉스(6-415): 후방석 가운데 화면의 장거리 레이더 스코프 + AIM-54 장착 자리 + 유도 원(기수 45° — 2026-12-06 사용자 "60도는 너무 넓다").
    ///  - 스코프(RIO 화면만): 기수 위 방향(heading-up) ±45° 부채꼴, 30 km, 10 km마다 링. 적 항공기(무장 Targets)만. 화면 전체를 셰이더 한 장(ACO/PhoenixScope)이 그린다 —
    ///    접촉점 · 커서 · 락온 링 · 미사일 · 글자까지 한 면이라 겹친 면끼리의 z-파이팅이 없다(2026-12-06 사용자).
    ///    화면 면(렌더러)도 RIO 본인 화면에서만 켠다 — 조종사 · 다른 플레이어 화면엔 빈 부채꼴도 그리지 않는다(2026-12-06 사용자 "빈 화면도 끄게 하자 최적화를 위해").
    ///  - 입력(RIO): VR 왼쪽 스틱 = 커서(놓으면 그 자리), 왼쪽 트리거 = 커서에 가장 가까운 적 락온 시작(무장 LockTime — 락온 속도 강화 반영).
    ///    락온(시도 포함) 중에 다시 당기면 지금 표적이 아닌 것 중 커서에 가장 가까운 적으로 옮긴다 — 다른 적이 없으면 그대로(2026-12-06 사용자).
    ///    데스크톱 WASD · F. 발사는 무장(오른쪽 트리거 · 스페이스 — ACO_DFUNC_Missile.RadarDesignate).
    ///    확대(6-444): 오른쪽 스틱 위/아래(데스크톱 E/Q)로 ×1 · ×4 · ×8 — 커서 지점이 그림 칸 가운데에 오고 커서를 따라간다. 화면 밖 적은 안 그리고 못 고른다(락온 표적 · 미사일은 가장자리).
    ///  - 락온 해제: 표적 격추 · 사라짐 · 30 km 밖 · 2 km 안 · 기수 45° 원뿔 밖 · 부채꼴 밖. 커서는 그대로.
    ///  - 중간유도(ACO_Missile.PhoenixGuide → CarrierOk · InCone): 기체가 살아 있고 · 뒷자리에 사람이 있고 · 표적이 기수 45° 원뿔 안(밖이어도 CONE_GRACE 2초는 봐준다). 모든 화면이 같은 규칙으로 본다.
    ///  - 유도 원(조종사 · RIO 화면만): 락온(시도 포함) 중이거나 중간유도 중인 미사일이 있으면. 초록 / 가장자리 10° 안 노랑 / 밖 빨강 — 스코프 부채꼴 가장자리도 같은 색.
    ///    조종 HUD처럼 기체 앞 고정(매 프레임 내 머리 위치 + 기체 자세) · 사물에 가려지지 않고 늘 맨 위(2026-12-06 사용자).
    ///  - 장착 자리(모든 화면): 특수무장이 동체 아래(BellyModuleIds)면 글러브 파일런 2발, 아니면 동체 아래 4발(앞 2발 = 슬롯, 뒤 2발 = 장식).
    ///  - 동기화(Manual, 오너 = 지금 RIO): 락온 표적(조종사 화면의 유도 원) · 장전 슬롯 · 남은 탄(늦게 들어온 화면의 모형).
    /// 이 오브젝트는 F-14 모델 묶음 안이라 다른 형식이면 꺼져 있다 — 켜지면 후방석 전방 카메라 화면 · 카메라 · 지도 범례(HideWhileActive)를 끄고, 꺼지면 되돌린다
    /// (2026-12-06 사용자 — F-14 후방석 아래 화면은 지도, 위 화면이 이 스코프. 처음엔 지도 · 범례를 껐다).
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_PhoenixScope : UdonSharpBehaviour
    {
        [Header("참조 (설치 도구가 넣는다)")]
        public SaccEntity Entity;
        public ACO_AirframeVariant Airframe;
        [Tooltip("피닉스 무장(RadarDesignate)")]
        public ACO_DFUNC_Missile Module;
        public ACO_DFUNC_Special Special;
        [Tooltip("스코프 화면(ACO/PhoenixScope 셰이더 사각형)")]
        public MeshRenderer ScopeRenderer;
        [Tooltip("F-14일 때 끄는 것(후방석 전방 카메라 화면 · 카메라 · 지도 범례) — 이 오브젝트가 꺼지면 다시 켠다")]
        public GameObject[] HideWhileActive;
        [Tooltip("유도 원(ACO/PhoenixRing — ConeAngle 원뿔 가장자리) — 기체 자식, 기수 축")]
        public MeshRenderer Ring;

        [Header("장착 자리")]
        [Tooltip("이 특수무장(ModuleIds)을 달면 동체 아래가 차 있다 → 피닉스는 글러브 파일런")]
        public string[] BellyModuleIds;
        public GameObject BellyGroup;
        public GameObject GloveGroup;
        [Tooltip("동체 아래 발사 지점(앞 R, 앞 L) · 슬롯 표시(그 AIM-54)")]
        public Transform[] BellyPoints;
        public GameObject[] BellyIndicators;
        [Tooltip("글러브 발사 지점(R, L) · 슬롯 표시")]
        public Transform[] GlovePoints;
        public GameObject[] GloveIndicators;

        [Header("레이더 · 유도 (설계 6-415)")]
        public float Range = 30000f;
        public float MinRange = 2000f;
        [Tooltip("스코프 부채꼴 반각(도)")]
        public float FanAngle = 45f;
        [Tooltip("중간유도 원뿔 반각(도) — 기수 축. 유도 원 메시(설치 도구)와 같은 값")]
        public float ConeAngle = 45f;
        [Tooltip("원뿔 가장자리 경고 폭(도) — 이 안이면 노랑")]
        public float WarnMargin = 10f;
        [Tooltip("커서 속도(스코프 반지름/초) — 부채꼴 폭(1.41)을 약 1.7초에(2026-12-06 사용자 — 처음 값 1.7의 절반)")]
        public float CursorSpeed = 0.85f;
        [Tooltip("ACTIVE 거리(m): 표적까지 이 안이면 미사일이 스스로 쫓는다")]
        public float ActiveDistance = 4000f;
        // 속도 · 가속은 ACTIVE에서 바꾸지 않는다(6-443 — 예전 ActiveSpeed 2400 · ActiveAcceleration 1500 삭제). 무장 MaxSpeed · Acceleration 그대로
        public float ActiveTurnRate = 300f;
        public float ActiveSeekerAngle = 120f;
        [Tooltip("로프트: 남은 거리 × 이 비율만큼 요격점 위를 겨눈다(최대 LoftMax m), ACTIVE 거리 + LoftFade m부터 줄어 0")]
        public float LoftRatio = 0.2f;
        public float LoftMax = 5000f;
        public float LoftFade = 4000f;

        [Header("글자(레이더 용어 — 언어와 무관)")]
        public string LabelAmmo = "PHX";
        public string LabelNoTarget = "NO TGT";
        public string LabelLocking = "LOCKING";
        public string LabelLock = "LOCK";
        public string LabelTti = "TTI";
        public string LabelActive = "ACTIVE";
        public string LabelLost = "LOST";

        [Header("색")]
        public Color RingGreen = new Color(0.3f, 1f, 0.4f, 0.45f);
        public Color RingYellow = new Color(1f, 0.85f, 0.15f, 0.6f);
        public Color RingRed = new Color(1f, 0.2f, 0.15f, 0.75f);

        [UdonSynced] private short _syncTarget = -1;
        [UdonSynced] private bool _syncLocked;
        [UdonSynced] private byte _syncLoaded;
        [UdonSynced] private byte _syncAmmo = 255;

        public const int MAX_CONTACTS = 16;
        private const int FLIGHTS = ACO_DFUNC_Missile.MAX_FLIGHTS;
        private const int ROWS = 3;       // 글자 줄 수(셰이더 _T0~_T5 — 한 줄 24자)
        private const int TEXT_COL = 12;  // 둘째 칸이 시작하는 글자 자리
        private const float CONTACT_SCAN = 0.1f;
        private const float STATION_CHECK = 0.25f;
        private const float SYNC_CHECK = 0.25f;
        private const float LATE_JOIN_WINDOW = 20f;
        private const string CHARS = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ./-:";

        private Transform _veh;
        private GameObject[] _targets;
        private bool _started;
        private float _startTime;
        private bool _restored;
        private MaterialPropertyBlock _mpb;
        private MaterialPropertyBlock _ringMpb;
        private string[] _cNames;
        private string[] _mNames;
        private string[] _mtNames;   // 미사일별 표적 자리(6-445 — 미사일 ↔ 표적 선)
        private string[] _tNames;

        // RIO 상태(이 화면)
        private bool _rio;
        private Vector2 _cursor;
        private int _cand = -1;        // 락온 중(진행) 또는 락온된 표적 번호
        private float _lockProg;
        private bool _locked;
        private bool _trigLast;
        private int _preview = -1;
        // 접촉점(0.1초마다)
        private int[] _cIdx = new int[MAX_CONTACTS];
        private Vector2[] _cPos = new Vector2[MAX_CONTACTS];
        private bool[] _cLockable = new bool[MAX_CONTACTS];
        private int _cCount;
        private float _scanTimer;
        private SaccEntity[] _ents;
        private ACO_LockGate[] _gates;   // 표적의 락온 제한(보스 ECM · 거리 제한 — 일반 락온과 같은 규칙)
        private bool[] _entLooked;
        // 그 밖
        private float _stationTimer;
        private int _stationState = -1;   // 0 동체 아래, 1 글러브
        private float _syncTimer;
        private string[] _rows = new string[ROWS];
        private string[] _rowsSent = new string[ROWS];
        private int _edge = -1;
        // 확대(6-444 — 2026-12-08 사용자 "전체스코프에서 특정지점만 줌" A안): 오른쪽 스틱 위/아래(데스크톱 E/Q)로 ×1 · ×4 · ×8(처음 ×2 · ×4 → ×16 → 2026-12-08 사용자 "A안으로 1,4,8배율로가자").
        // 확대하면 커서 지점이 화면 기준점(그림 칸 가운데)에 오고 커서를 움직이면 보이는 곳이 따라간다. 화면에만 — 락온 · 유도 규칙은 그대로, 동기화 없음
        private int _zoomStep;
        private float _zoom = 1f;
        private bool _zoomLast;
        private Vector2 _view;
        // 확대 중 커서 고정점(월드 수평 자리, 6-444 A안 — 2026-12-08 사용자 "줌인했을때 기체의 상대적방향으로 스크롤링" → "A안으로"):
        // 확대 중엔 커서가 하늘의 한 지점에 꽂혀 기체가 날거나 돌아도 그 지점이 화면 가운데에 남는다(적 자체의 움직임은 보정하지 않는다)
        private Vector3 _anchor;
        private bool _anchored;
        private const int ZOOM_MAX_STEP = 2;
        private const float ZOOM_FLICK = 0.7f;      // 스틱을 이만큼 넘기면 한 단계
        private const float ZOOM_REARM = 0.3f;      // 이 안으로 돌아와야 다음 단계
        // 셰이더 배치와 같은 값(ACO_PhoenixScope.shader — 꼭짓점 · 반지름), 그림 칸(글자 줄 아래 0.765) · 기준점 y(칸 가운데)
        private const float SCR_OX = 0.5f, SCR_OY = 0.045f, SCR_R = 0.675f, VIEW_TOP = 0.765f, VIEW_CY = 0.39f;
        private bool _ringOn;
        private int _ringColor = -1;

        void Start() { Init(); }

        private void Init()
        {
            if (_started) { return; }
            _started = true;
            _startTime = Time.time;
            _veh = Entity != null ? Entity.transform : transform;
            _cNames = new string[MAX_CONTACTS];
            for (int i = 0; i < MAX_CONTACTS; i++) { _cNames[i] = "_C" + i; }
            _mNames = new string[FLIGHTS];
            for (int i = 0; i < FLIGHTS; i++) { _mNames[i] = "_M" + i; }
            _mtNames = new string[FLIGHTS];
            for (int i = 0; i < FLIGHTS; i++) { _mtNames[i] = "_MT" + i; }
            _tNames = new string[ROWS * 2];
            for (int i = 0; i < ROWS * 2; i++) { _tNames[i] = "_T" + i; }
            _targets = Module != null && Module.Targets != null ? Module.Targets : new GameObject[0];
            int n = _targets.Length;
            _ents = new SaccEntity[n];
            _gates = new ACO_LockGate[n];
            _entLooked = new bool[n];
            for (int r = 0; r < ROWS; r++) { _rows[r] = ""; _rowsSent[r] = null; }
            if (Ring) { Ring.enabled = false; }
            if (ScopeRenderer) { ScopeRenderer.enabled = false; }   // RIO 본인 화면에서만 켠다(EnterRio) — 다른 화면은 빈 부채꼴도 그리지 않는다
        }

        void OnEnable()
        {
            if (HideWhileActive != null) { for (int i = 0; i < HideWhileActive.Length; i++) { if (HideWhileActive[i]) { HideWhileActive[i].SetActive(false); } } }
            _stationState = -1;
            _stationTimer = 0f;
        }

        void OnDisable()
        {
            if (HideWhileActive != null) { for (int i = 0; i < HideWhileActive.Length; i++) { if (HideWhileActive[i]) { HideWhileActive[i].SetActive(true); } } }
            if (_rio) { LeaveRio(); }
            ShowRing(false, 0);
        }

        void Update()
        {
            Init();
            float dt = Time.deltaTime;
            _stationTimer -= dt;
            if (_stationTimer <= 0f) { _stationTimer = STATION_CHECK; UpdateStations(); }

            bool rio = Airframe != null && Airframe.IsLocalPassenger() && Module != null && Module.IsWsoActive();
            if (rio && !_rio) { EnterRio(); }
            else if (!rio && _rio) { LeaveRio(); }
            if (_rio) { RioUpdate(dt); }

            bool crew = _rio || (Entity != null && Entity.Piloting);
            UpdateRing(crew);
        }

        /// 유도 원 자리(보이는 동안만): 조종 HUD(ACO_FlightHud)와 같은 시준 — 내 머리 위치 + 기체 자세. 머리 추적이 끝난 뒤라 이 때 놓는다.
        public override void PostLateUpdate()
        {
            if (!_ringOn) { return; }
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!Utilities.IsValid(lp)) { return; }
            Ring.transform.SetPositionAndRotation(lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position, _veh.rotation);
        }

        // ───────────── 장착 자리 ─────────────

        private void UpdateStations()
        {
            string id = Special != null ? Special.GetModuleId() : "";
            bool bellyTaken = false;
            if (BellyModuleIds != null) { for (int i = 0; i < BellyModuleIds.Length; i++) { if (BellyModuleIds[i] == id) { bellyTaken = true; break; } } }
            int want = bellyTaken ? 1 : 0;
            if (want == _stationState) { return; }
            _stationState = want;
            if (BellyGroup) { BellyGroup.SetActive(want == 0); }
            if (GloveGroup) { GloveGroup.SetActive(want == 1); }
            if (Module != null)
            {
                Module.LaunchPoints = want == 0 ? BellyPoints : GlovePoints;
                Module.SlotReadyIndicators = want == 0 ? BellyIndicators : GloveIndicators;
            }
        }

        // ───────────── RIO ─────────────

        private void EnterRio()
        {
            _rio = true;
            _cursor = new Vector2(0f, 0.5f);
            _zoomStep = 0;
            _zoom = 1f;
            _zoomLast = true;   // 앉는 순간 넘겨 둔 스틱으로 바로 확대하지 않는다
            _anchored = false;
            _cand = -1;
            _lockProg = 0f;
            _locked = false;
            _preview = -1;
            _trigLast = true;   // 앉는 순간 쥐고 있던 트리거로 바로 락온하지 않는다
            _scanTimer = 0f;
            _syncTimer = 0f;
            for (int r = 0; r < ROWS; r++) { _rowsSent[r] = null; }
            _syncTarget = -2;   // 첫 동기화를 꼭 보낸다(지난번 LeaveRio의 "표적 없음"이 격추 · 접속 끊김으로 못 갔을 수 있다 — 보내기 전에 덮어쓴다)
            if (ScopeRenderer) { ScopeRenderer.enabled = true; }
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
        }

        private void LeaveRio()
        {
            _rio = false;
            _cand = -1;
            _locked = false;
            _lockProg = 0f;
            if (Module != null) { Module.Designate(-1, 0f, false); }
            if (Networking.IsOwner(gameObject) && (_syncTarget != -1 || _syncLocked))
            {
                _syncTarget = -1;
                _syncLocked = false;
                RequestSerialization();
            }
            if (ScopeRenderer) { ScopeRenderer.enabled = false; }
        }

        private void RioUpdate(float dt)
        {
            // 커서
            VRCPlayerApi lp = Networking.LocalPlayer;
            bool vr = Utilities.IsValid(lp) && lp.IsUserInVR();
            Vector2 move = Vector2.zero;
            if (vr)
            {
                move.x = Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryThumbstickHorizontal");
                move.y = Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryThumbstickVertical");
                if (move.magnitude < 0.15f) { move = Vector2.zero; }
            }
            else
            {
                if (Input.GetKey(KeyCode.A)) { move.x -= 1f; }
                if (Input.GetKey(KeyCode.D)) { move.x += 1f; }
                if (Input.GetKey(KeyCode.W)) { move.y += 1f; }
                if (Input.GetKey(KeyCode.S)) { move.y -= 1f; }
            }
            if (move.sqrMagnitude > 1f) { move = move.normalized; }
            // 확대(6-444): 오른쪽 스틱 위 = 확대, 아래 = 축소(튕길 때 한 단계 — 가운데로 돌아와야 다음), 데스크톱 E/Q
            int zdir = 0;
            if (vr)
            {
                float zy = Input.GetAxisRaw("Oculus_CrossPlatform_SecondaryThumbstickVertical");
                if (Mathf.Abs(zy) >= ZOOM_FLICK) { zdir = zy > 0f ? 1 : -1; }
                else if (Mathf.Abs(zy) > ZOOM_REARM) { zdir = 2; }   // 사이 — 지난 상태 유지
            }
            else
            {
                if (Input.GetKey(KeyCode.E)) { zdir = 1; }
                else if (Input.GetKey(KeyCode.Q)) { zdir = -1; }
            }
            if (zdir == 1 || zdir == -1)
            {
                if (!_zoomLast) { _zoomStep = Mathf.Clamp(_zoomStep + zdir, 0, ZOOM_MAX_STEP); _zoom = _zoomStep == 0 ? 1f : (_zoomStep == 1 ? 4f : 8f); }   // ×1 · ×4 · ×8
                _zoomLast = true;
            }
            else if (zdir == 0) { _zoomLast = false; }
            // 커서 속도는 화면 기준(확대하면 실제로는 더 세밀하게)
            // 확대 중: 고정점을 지금 기체 기준 자리로 다시 읽는다(기체 이동 · 선회 보정) — 스틱으로 움직이면 그 자리로 고정점을 옮긴다
            if (_zoom > 1f && _anchored) { _cursor = ScopePos(_anchor); }
            _cursor += move * (CursorSpeed * dt / _zoom);
            _cursor = ClampToFan(_cursor);
            if (_zoom > 1f) { _anchor = ScopeWorld(_cursor); _anchored = true; }
            else { _anchored = false; }
            _view = _zoom > 1f ? _cursor : ViewAnchor();

            _scanTimer -= dt;
            if (_scanTimer <= 0f) { _scanTimer = CONTACT_SCAN; ScanContacts(); }
            else { RefreshContacts(); }
            // 다음에 당기면 고를 적: 지금 표적(락온 · 락온 중)이 아닌 것 중 커서에 가장 가까운 것 — 다시 당길 때마다 다른 표적으로 옮긴다(다른 적이 없으면 -1 = 그대로)
            _preview = NearestToCursor(_cand);

            // 락온 시작 · 표적 바꾸기(왼쪽 트리거 · F — 누르는 순간)
            bool pressed = vr ? Input.GetAxisRaw("Oculus_CrossPlatform_PrimaryIndexTrigger") > 0.75f : Input.GetKey(KeyCode.F);
            if (pressed && !_trigLast && _preview >= 0)
            {
                _cand = _preview;
                _lockProg = 0f;
                _locked = false;
            }
            _trigLast = pressed;

            // 락온 진행 · 유지
            if (_cand >= 0)
            {
                if (!Lockable(_cand)) { _cand = -1; _locked = false; _lockProg = 0f; }
                else if (!_locked)
                {
                    float lt = Mathf.Max(Module.LockTime, 0.05f);
                    _lockProg += dt / lt;
                    if (_lockProg >= 1f) { _lockProg = 1f; _locked = true; }
                }
            }
            if (_cand >= 0) { Module.Designate(_cand, _lockProg, _locked); }
            else if (Module.GetDesignated() >= 0) { Module.Designate(-1, 0f, false); }

            // 동기화(락온 표적 · 장전 · 남은 탄)
            _syncTimer -= dt;
            if (_syncTimer <= 0f)
            {
                _syncTimer = SYNC_CHECK;
                short t = (short)_cand;
                byte loaded = (byte)Module.GetLoadedMask();
                byte ammo = (byte)Mathf.Clamp(Module.GetAmmo(), 0, 254);
                if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(Networking.LocalPlayer, gameObject); }
                else if (t != _syncTarget || _locked != _syncLocked || loaded != _syncLoaded || ammo != _syncAmmo)
                {
                    _syncTarget = t;
                    _syncLocked = _locked;
                    _syncLoaded = loaded;
                    _syncAmmo = ammo;
                    RequestSerialization();
                }
            }

            DrawScope();
        }

        public override void OnDeserialization()
        {
            Init();
            if (_restored) { return; }
            _restored = true;
            // 늦게 들어온 화면: 남은 미사일 모형을 RIO 화면과 맞춘다(처음 받은 한 번만)
            if (_syncAmmo != 255 && Module != null && Time.time - _startTime < LATE_JOIN_WINDOW && !Networking.IsOwner(gameObject))
            {
                Module.RestoreAmmo(_syncLoaded, _syncAmmo);
            }
        }

        /// 표적 i의 스코프 자리(부채꼴 좌표 — 반지름 1 = Range). 기체 진행 방향 위(수평).
        private Vector2 ScopePos(Vector3 world)
        {
            Vector3 d = world - _veh.position;
            Vector3 f = _veh.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) { f = _veh.up; f.y = 0f; }
            f = f.normalized;
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            return new Vector2(Vector3.Dot(d, r), Vector3.Dot(d, f)) / Range;
        }

        // ───────────── 확대 화면(6-444) ─────────────

        /// 화면 기준점(그림 칸 가운데)의 부채꼴 좌표 — 확대 없을 때 보이는 곳의 기준.
        private Vector2 ViewAnchor() { return new Vector2(0f, (VIEW_CY - SCR_OY) / SCR_R); }

        /// 부채꼴 좌표 → 화면 uv(셰이더와 같은 식: O + (S + (p - V) × Z) × R).
        private Vector2 ToScreen(Vector2 p)
        {
            Vector2 sp = ViewAnchor() + (p - _view) * _zoom;
            return new Vector2(SCR_OX + sp.x * SCR_R, SCR_OY + sp.y * SCR_R);
        }

        /// 확대 화면 그림 칸(글자 줄 아래) 안에 보이는가. 확대가 없으면 늘 참(예전 그대로).
        private bool InView(Vector2 p)
        {
            if (_zoom <= 1f) { return true; }
            Vector2 u = ToScreen(p);
            return u.x >= 0.01f && u.x <= 0.99f && u.y >= 0.01f && u.y <= VIEW_TOP - 0.015f;
        }

        /// 확대 화면 밖이면 그림 칸 가장자리로 붙인 부채꼴 좌표(락온 표적 · 미사일 — 방향을 알린다).
        private Vector2 ClampView(Vector2 p)
        {
            Vector2 u = ToScreen(p);
            u.x = Mathf.Clamp(u.x, 0.045f, 0.955f);   // 락온 상자(반폭 0.032 + 선)가 화면 안에 다 들어오게
            u.y = Mathf.Clamp(u.y, 0.045f, VIEW_TOP - 0.045f);
            Vector2 sp = new Vector2((u.x - SCR_OX) / SCR_R, (u.y - SCR_OY) / SCR_R);
            return _view + (sp - ViewAnchor()) / _zoom;
        }

        /// ScopePos의 거꾸로: 부채꼴 좌표 → 월드 수평 자리(높이는 기체 높이 — 스코프는 수평만 본다).
        private Vector3 ScopeWorld(Vector2 p)
        {
            Vector3 f = _veh.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) { f = _veh.up; f.y = 0f; }
            f = f.normalized;
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            return _veh.position + (r * p.x + f * p.y) * Range;
        }

        private bool InFan(Vector2 p)
        {
            if (p.y <= 0f || p.sqrMagnitude > 1f) { return false; }
            return Mathf.Atan2(Mathf.Abs(p.x), p.y) * Mathf.Rad2Deg <= FanAngle;
        }

        private Vector2 ClampToFan(Vector2 p)
        {
            if (p.y < 0.02f) { p.y = 0.02f; }
            float a = Mathf.Atan2(p.x, p.y) * Mathf.Rad2Deg;
            float r = p.magnitude;
            if (Mathf.Abs(a) > FanAngle || r > 1f)
            {
                a = Mathf.Clamp(a, -FanAngle, FanAngle) * Mathf.Deg2Rad;
                r = Mathf.Min(r, 1f);
                p = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            }
            return p;
        }

        private bool Alive(int i)
        {
            GameObject g = _targets[i];
            if (!g || !g.activeInHierarchy) { return false; }
            if (!_entLooked[i])
            {
                _entLooked[i] = true;
                _ents[i] = g.GetComponentInParent<SaccEntity>();
                _gates[i] = g.GetComponentInParent<ACO_LockGate>();   // 켜진 뒤 한 번(풀에 꺼져 있던 적도 — ACO_DFUNC_Missile.LookUpTarget과 같다)
            }
            SaccEntity e = _ents[i];
            return !(e && (e.dead || e == Entity));
        }

        /// 표적의 락온 제한(ACO_LockGate)이 이 기체 자리에서 락온을 허락하는가(Alive 뒤에 부른다). 일반 락온과 같은 규칙 —
        /// 교전 전 C.K.W · 숨은 보스(어디서도 안 됨), BORDERLESS ECM(정면 원뿔), HYDRA(3 km 안) 등.
        private bool GateOk(int i)
        {
            ACO_LockGate gate = _gates[i];
            return gate == null || gate.CanBeLockedFrom(_veh.position);
        }

        /// 락온할 수 있는가: 살아 있고 · 2~30 km · 부채꼴 안 · 기수 원뿔 안 · 표적의 락온 제한을 통과.
        private bool Lockable(int i)
        {
            if (i < 0 || i >= _targets.Length || !Alive(i)) { return false; }
            Vector3 p = _targets[i].transform.position;
            Vector3 d = p - _veh.position;
            float dist = d.magnitude;
            if (dist < MinRange || dist > Range) { return false; }
            if (!InFan(ScopePos(p))) { return false; }
            return Vector3.Angle(_veh.forward, d) <= ConeAngle && GateOk(i);
        }

        private void ScanContacts()
        {
            _cCount = 0;
            GameObject[] targets = _targets;
            for (int i = 0; i < targets.Length && _cCount < MAX_CONTACTS; i++)
            {
                if (!Alive(i)) { continue; }
                Vector3 p = targets[i].transform.position;
                Vector2 s = ScopePos(p);
                if (!InFan(s)) { continue; }
                _cIdx[_cCount] = i;
                _cPos[_cCount] = s;
                Vector3 d = p - _veh.position;
                float dist = d.magnitude;
                _cLockable[_cCount] = dist >= MinRange && Vector3.Angle(_veh.forward, d) <= ConeAngle && GateOk(i);
                _cCount++;
            }
        }

        /// 스캔 사이 프레임: 찾아 둔 접촉점의 자리만 지금 기체 기준으로 다시 잰다(목록 · 락온 가능 여부는 스캔 때 것).
        /// 확대 중 고정점은 매 프레임 움직이는데 접촉점이 0.1초마다만 움직이면, 선회할 때 ×8에서 멈춘 적도 수십 픽셀씩 흔들렸다(6-444 점검).
        private void RefreshContacts()
        {
            if (_cCount == 0) { return; }
            // 기준 축은 한 번만(ScopePos와 같은 식 — Udon은 벡터 연산 하나하나가 비싸다)
            Vector3 o = _veh.position;
            Vector3 f = _veh.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 0.0001f) { f = _veh.up; f.y = 0f; }
            f = f.normalized / Range;
            Vector3 r = new Vector3(f.z, 0f, -f.x);
            for (int k = 0; k < _cCount; k++)
            {
                GameObject g = _targets[_cIdx[k]];
                if (!g) { continue; }
                Vector3 d = g.transform.position - o;
                _cPos[k] = new Vector2(d.x * r.x + d.z * r.z, d.x * f.x + d.z * f.z);
            }
        }

        /// 커서에 가장 가까운 락온 가능한 적(표적 번호). exclude(지금 표적)는 뺀다. 없으면 -1.
        private int NearestToCursor(int exclude)
        {
            int best = -1;
            float bestSq = float.MaxValue;
            for (int k = 0; k < _cCount; k++)
            {
                if (!_cLockable[k] || _cIdx[k] == exclude) { continue; }
                if (!InView(_cPos[k])) { continue; }   // 확대 화면 밖은 고를 수 없다(6-444)
                float d = (_cPos[k] - _cursor).sqrMagnitude;
                if (d < bestSq) { bestSq = d; best = _cIdx[k]; }
            }
            return best;
        }

        // ───────────── 중간유도 (미사일이 묻는다 — 모든 화면) ─────────────

        /// 원뿔 밖 유예(초, 6-443b — 2026-12-08 사용자 "2초동안은 원밖으로나가도 유도 되게하자, 싱크때문에 기수가 튀거나해도 잠시는 봐주게"):
        /// 표적이 원뿔 밖에 이만큼 계속 있어야 놓친다. 안으로 돌아오면 다시 0부터. 기체 격추 · 뒷자리 비움은 유예 없이 바로.
        public const float CONE_GRACE = 2f;

        /// 피닉스가 중간유도를 받을 수 있는 기체인가: 기체가 살아 있고 · 뒷자리에 사람이 있다.
        public bool CarrierOk()
        {
            return Entity != null && !Entity.dead && Airframe != null && Airframe.HasPassenger();
        }

        /// 표적이 기수 원뿔 안인가.
        public bool InCone(Vector3 targetPos)
        {
            Transform v = Entity.transform;
            return Vector3.Angle(v.forward, targetPos - v.position) <= ConeAngle;
        }

        // ───────────── 유도 원 · 부채꼴 가장자리 색 ─────────────

        /// 지금 지켜볼 표적들(락온 · 중간유도 중인 미사일의 표적) 중 기수에서 가장 벗어난 각도. 없으면 -1.
        private float WorstAngle()
        {
            float worst = -1f;
            Vector3 vp = _veh.position, vf = _veh.forward;
            // 조종사 화면: 뒷자리에 사람이 있을 때만 받은 표적을 본다 — RIO가 접속이 끊기면 LeaveRio가 돌지 않아 예전 표적이 남는다
            int t = _rio ? _cand : (Airframe != null && Airframe.HasPassenger() ? _syncTarget : -1);
            if (t >= 0 && t < _targets.Length && Alive(t))
            {
                worst = Vector3.Angle(vf, _targets[t].transform.position - vp);
            }
            if (Module != null)
            {
                for (int k = 0; k < FLIGHTS; k++)
                {
                    ACO_Missile m = Module.GetFlight(k);
                    if (m == null || m.GetPhoenixState() != 0) { continue; }
                    Transform tt = m.GetTargetTransform();
                    if (tt == null) { continue; }
                    worst = Mathf.Max(worst, Vector3.Angle(vf, tt.position - vp));
                }
            }
            return worst;
        }

        private void UpdateRing(bool crew)
        {
            float worst = crew ? WorstAngle() : -1f;
            _edge = worst < 0f ? -1 : (worst > ConeAngle ? 2 : (worst > ConeAngle - WarnMargin ? 1 : 0));
            ShowRing(_edge >= 0, _edge);
        }

        private void ShowRing(bool on, int color)
        {
            if (!Ring) { return; }
            if (on != _ringOn) { _ringOn = on; Ring.enabled = on; }
            if (!on || color == _ringColor) { return; }
            _ringColor = color;
            if (_ringMpb == null) { _ringMpb = new MaterialPropertyBlock(); }
            _ringMpb.SetColor("_Color", color == 2 ? RingRed : (color == 1 ? RingYellow : RingGreen));
            Ring.SetPropertyBlock(_ringMpb);
        }

        // ───────────── 스코프 그리기(셰이더 값) ─────────────

        /// 부채꼴 반각 · 최소 거리는 이 스크립트 값이 기준 — 셰이더(머티리얼)에 남은 예전 값과 어긋나지 않게 매번 넣는다.
        private void PushFan()
        {
            _mpb.SetFloat("_FanAngle", FanAngle);
            _mpb.SetFloat("_MinRange", MinRange / Mathf.Max(Range, 1f));
        }

        private void DrawScope()
        {
            if (!ScopeRenderer) { return; }
            if (_mpb == null) { _mpb = new MaterialPropertyBlock(); }
            PushFan();
            // 접촉점: z = 0 보통, 1 커서에 가장 가까움(괄호), 2 락온 중, 3 락온, 4 락온 불가(흐리게)
            for (int k = 0; k < MAX_CONTACTS; k++)
            {
                if (k >= _cCount) { _mpb.SetVector(_cNames[k], Vector4.zero); continue; }
                int i = _cIdx[k];
                float flag = !_cLockable[k] ? 4f : 0f;
                if (i == _cand) { flag = _locked ? 3f : 2f; }
                else if (i == _preview) { flag = 1f; }
                Vector2 p = _cPos[k];   // 매 프레임 다시 잰 자리(RefreshContacts)
                // 확대 화면 밖: 락온 표적은 가장자리에 붙이고, 나머지는 그리지 않는다(6-444)
                if (!InView(p))
                {
                    if (i != _cand) { _mpb.SetVector(_cNames[k], Vector4.zero); continue; }
                    p = ClampView(p);
                }
                _mpb.SetVector(_cNames[k], new Vector4(p.x, p.y, flag, 1f));
            }
            _mpb.SetFloat("_CN", _cCount);
            _mpb.SetVector("_Cur", new Vector4(_cursor.x, _cursor.y, _cand >= 0 ? _lockProg : 0f, 1f));
            _mpb.SetVector("_View", new Vector4(_view.x, _view.y, _zoom, ViewAnchor().y));
            _mpb.SetFloat("_Edge", _edge);
            _mpb.SetFloat("_On", 1f);

            // 미사일(z = 0 중간유도, 1 ACTIVE, 2 LOST) · 글자
            string ammo = LabelAmmo + " " + Module.GetAmmo().ToString();
            if (_zoom > 1f) { ammo += " X" + ((int)_zoom).ToString(); }   // 확대 배율(6-444 — 스코프 글꼴에 ×가 없어 X)
            string status = "";
            if (_cand >= 0 && _targets[_cand])
            {
                float km = (_targets[_cand].transform.position - _veh.position).magnitude / 1000f;
                status = _locked ? LabelLock + " " + km.ToString("F1") : LabelLocking;
            }
            else if (_cCount == 0) { status = LabelNoTarget; }
            // 글자 3줄(화면 위쪽 — 부채꼴을 크게 쓰려고 미사일은 한 줄에 둘씩, 12자 칸): 탄 · 락온 / M1 · M2 / M3 · M4
            _rows[0] = ammo.PadRight(TEXT_COL) + status;
            for (int r = 1; r < ROWS; r++) { _rows[r] = ""; }
            int shown = 0;
            int mn = 0;
            for (int k = 0; k < FLIGHTS; k++)
            {
                ACO_Missile m = Module.GetFlight(k);
                int st = m != null ? m.GetPhoenixState() : 3;
                if (st == 3)
                {
                    _mpb.SetVector(_mNames[k], Vector4.zero);
                    _mpb.SetVector(_mtNames[k], Vector4.zero);
                    continue;
                }
                // 미사일 ↔ 표적 선(6-445): 중간유도(점선) · ACTIVE(실선)일 때 표적의 실제 자리(화면 밖이면 셰이더가 잘라 그린다), LOST는 선 없음
                Transform mtt = st <= 1 ? m.GetTargetTransform() : null;
                if (mtt != null) { Vector2 tp = ScopePos(mtt.position); _mpb.SetVector(_mtNames[k], new Vector4(tp.x, tp.y, st, 1f)); }
                else { _mpb.SetVector(_mtNames[k], Vector4.zero); }
                Vector2 p = ScopePos(m.transform.position);
                p = _zoom > 1f ? (InView(p) ? p : ClampView(p)) : ClampDraw(p);   // 확대 중엔 화면 가장자리로(6-444)
                _mpb.SetVector(_mNames[k], new Vector4(p.x, p.y, st, 1f));
                mn++;
                int row = 1 + shown / 2;
                if (row >= ROWS) { continue; }
                string line = "M" + (k + 1) + " ";
                if (st == 1) { line += LabelActive; }
                else if (st == 2) { line += LabelLost; }
                else
                {
                    Transform tt = m.GetTargetTransform();
                    float tti = 0f;
                    if (tt != null) { tti = Tti(m, (tt.position - m.transform.position).magnitude); }
                    line += LabelTti + " " + Mathf.CeilToInt(tti).ToString();
                }
                _rows[row] = (shown & 1) == 0 ? line : _rows[row].PadRight(TEXT_COL) + line;
                shown++;
            }
            _mpb.SetFloat("_MN", mn);
            for (int r = 0; r < ROWS; r++)
            {
                if (_rows[r] == _rowsSent[r]) { continue; }
                _rowsSent[r] = _rows[r];
                _mpb.SetVector(_tNames[r * 2], Pack(_rows[r], 0));
                _mpb.SetVector(_tNames[r * 2 + 1], Pack(_rows[r], 12));
            }
            ScopeRenderer.SetPropertyBlock(_mpb);
        }

        /// 남은 거리 dist(m)까지 걸릴 시간(초) — 지금 속력에서 무장 가속으로 최고 속도까지 오르며 간다(6-443 이후 발사 직후엔 느려 "거리 ÷ 지금 속력"이 몇 배 크게 나왔다).
        /// 표적의 움직임 · 로프트 곡선은 넣지 않는다(예전과 같은 어림).
        private float Tti(ACO_Missile m, float dist)
        {
            float v0 = Mathf.Max(m.GetSpeed(), 50f);
            float vm = Mathf.Max(m.MaxSpeed, v0);
            float a = m.Acceleration;
            if (a <= 0.01f || vm - v0 < 0.5f) { return dist / v0; }
            float t1 = (vm - v0) / a;
            float d1 = (v0 + vm) * 0.5f * t1;
            if (dist >= d1) { return t1 + (dist - d1) / vm; }
            return (Mathf.Sqrt(v0 * v0 + 2f * a * dist) - v0) / a;
        }

        private Vector2 ClampDraw(Vector2 p)
        {
            if (p.sqrMagnitude > 1f) { p = p.normalized; }
            if (p.y < 0f) { p.y = 0f; }
            return p;
        }

        /// 글자 12자를 float4 하나로: 칸마다 3자(6비트씩 — 18비트라 float에 정확히 들어간다). 없는 글자는 빈칸. 글자는 대문자로 넣는다.
        private Vector4 Pack(string s, int start)
        {
            return new Vector4(Pack3(s, start), Pack3(s, start + 3), Pack3(s, start + 6), Pack3(s, start + 9));
        }

        private float Pack3(string s, int start)
        {
            float f = 0f;
            float mul = 1f;
            for (int j = 0; j < 3; j++)
            {
                int idx = start + j;
                int code = 0;
                if (idx < s.Length)
                {
                    code = CHARS.IndexOf(s[idx]);
                    if (code < 0) { code = 0; }
                }
                f += code * mul;
                mul *= 64f;
            }
            return f;
        }
    }
}
