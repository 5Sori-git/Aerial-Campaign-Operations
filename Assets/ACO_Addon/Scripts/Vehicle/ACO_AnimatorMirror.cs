using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 기체 형식 모델 애니메이터 복사(6-374): SAV 애니메이터(E 뼈대용)의 파라미터를 매 프레임 다른 형식 모델의 애니메이터로 옮긴다.
    /// 이름 · 종류가 같은 파라미터만 시작할 때 짝지어 둔다(SAV 표준 이름 — gearup · flaps · canopyopen · vtolangle · throttle …). 트리거는 옮기지 않는다 —
    /// 기어 바로 내리기(instantgeardown — 리스폰 · 기어를 올린 채 재출격)만 따로: SAV 애니메이터 기어 층이 그 상태에 들어가면 모델 애니메이터 기어 층을
    /// 내리는 상태(GearDown)의 끝으로 바로 보낸다(2026-12-06 사용자 — 안 하면 모델만 기어가 접힌 채 갑판에 나와 몇 초 동안 내려왔다. 상태를 보므로 모든 화면이 같다).
    /// 모델의 instantgeardown 상태(빈 상태 · Write Defaults)는 쓰지 않는다 — 트리거로 그 상태에 넣어도 올린 자세가 그대로 남았다(ClientSim 실측).
    /// 이 오브젝트는 그 형식의 부품 묶음 안에 있어 다른 형식일 때는 통째로 꺼진다(비용 없음). 원격 화면에서도 SAV 애니메이터가 돌므로 똑같이 따라간다.
    /// 무장창 문: 무장창에서 나가는 특수무장(BayModules)을 고른 동안 양쪽 문(대공 · 대지 bool 모두)을 연다(2026-11-27 사용자 — 종류 상관없이 둘 다).
    /// 문 안쪽에 붙은 무장(2026-11-27 사용자): F-35B 전용 특수무장 모형(Model/WeaponVis_F35B — E 묶음 복사본)은 무장창 문 뼈 밑에 있어 문 애니메이션을 그대로 따라간다(6-380).
    /// 큰 발사기(레일건 · RGP-D · TLP · 마이크로미사일 포드 · 로켓 포드)는 스윙 레일(평행 팔 두 개)에 실려 문이 열린 뒤 아래로 내려온다(2026-11-27 사용자 — 나이트호크식) —
    /// 레일 받침 · 팔은 모델 애니메이터의 레일 층(설치 도구가 구운 클립)이 RailParam 값(0 접힘 ~ 1 다 내림)으로 움직이고, 이 스크립트는 그 값만 넣는다(6-380 — 2026-11-30 사용자 "35 전용으로").
    /// 무장 모형 밖의 공용 발사 지점(E 호넷 지점)은 옮기지 않는다 — F-35B 전용 지점을 못 만든 무장은 그 자리에서 쏜다(2026-11-30 사용자).
    /// 고른 상태는 무장 모듈이 모든 화면에 보내고(SyncSelected) 바뀔 때 이 스크립트에 알린다(_BayDirty — 매 프레임 묻지 않는다).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_AnimatorMirror : UdonSharpBehaviour
    {
        [Tooltip("SAV 애니메이터(기체 루트)")]
        public Animator Source;
        [Tooltip("이 형식 모델의 애니메이터")]
        public Animator Target;
        [Header("무장창 문")]
        public ACO_DFUNC_Missile[] BayModules;
        [Tooltip("(예전 판 — 쓰지 않음) 문 종류")]
        public int[] BayDoorKind;
        public string AamDoorParam = "AAMSelected";
        public string AgmDoorParam = "AGMSelected";
        [Header("문 묶음 맞춰 바꾸기(F-35B — 2026-11-29)")]
        [Tooltip("STOVL 문 묶음을 보일지(bool — 설치 도구가 컨트롤러 복사본에 더한다). 없으면 이 기능을 쓰지 않는다")]
        public string BayStovlParam = "baystovl";
        [Tooltip("노즐 값(SAV 애니메이터 float) — 이보다 크면 저속 모드 문(STOVL 안쪽 45°)이 열려 있을 자리")]
        public string NozzleParam = "vtolangle";
        public float StovlDoorNozzle = 0.02f;
        [Tooltip("대표 문 뼈(왼쪽): 일반 안쪽 · 일반 바깥쪽 · STOVL 안쪽, 그리고 각 닫힌 자세(로컬). 설치 도구가 넣는다")]
        public Transform BayNormalInner;
        public Transform BayNormalOuter;
        public Transform BayStovlInner;
        public Quaternion BayNormalInnerClosed = Quaternion.identity;
        public Quaternion BayNormalOuterClosed = Quaternion.identity;
        public Quaternion BayStovlInnerClosed = Quaternion.identity;
        [Tooltip("두 문 묶음이 같은 모양으로 보는 각도 차(도)")]
        public float DoorMatchTolerance = 4f;
        [Tooltip("모양이 이 시간(초) 안에 맞지 않으면 그냥 바꾼다")]
        public float BaySwapTimeout = 1.5f;
        [Tooltip("기체(비행 수치 — 고도 · 방위)")]
        public Transform Vehicle;
        [Header("스윙 레일(큰 발사기 — 나이트호크식)")]
        [Tooltip("레일에 실린 무장 모형 — 켜진 것(장착한 무장)이 바뀌면 레일을 접힌 채로 다시 시작한다. 움직임은 모델 애니메이터 레일 층(6-380)")]
        public Transform[] RailWeapons;
        [Tooltip("레일 층 재생 위치(float, 0 접힘 ~ 1 다 내림 — 설치 도구가 컨트롤러 복사본에 더한다). 없으면 레일을 움직이지 않는다")]
        public string RailParam = "aco_raildeploy";
        [Tooltip("문이 열리기 시작하고 레일이 내려오기까지(초)")]
        public float RailDelay = 0.3f;
        [Tooltip("레일이 다 내려오는 데 걸리는 시간(초) — 넣을 때도 같고, 다 들어간 뒤 문이 닫힌다")]
        public float RailTime = 0.6f;
        [Tooltip("늘 false로 두는 모델 전용 bool(사다리 · 프로브 등 — SAV에 없는 값)")]
        public string[] ForceFalse;
        [Header("이름이 다른 값 옮기기 · 계기판 숫자")]
        [Tooltip("SAV 애니메이터의 이 값을(같은 칸의 AliasTo로) — 예: EngineOn → EngineStarting(HF 시동 순서 · 화면 배경)")]
        public string[] AliasFrom;
        public string[] AliasTo;
        [Tooltip("모델 애니메이터 float 값을 숫자로 쓰는 글자(HF AnimatorFloatToTMP 대신 — 0.05초마다)")]
        public TMPro.TextMeshPro[] FloatTexts;
        [Tooltip("FloatTexts와 같은 순서: 읽을 float 이름(모델 애니메이터)")]
        public string[] FloatTextParams;
        [Tooltip("FloatTexts와 같은 순서: 곱할 값(0~1 → 표시 범위)")]
        public float[] FloatTextScale;
        [Tooltip("FloatTexts와 같은 순서: 더할 값(표시 = 더함 + 값 × 배율 — 2026-11-28 화면 빈 칸 계기 수치)")]
        public float[] FloatTextOffset;
        [Header("비행 수치 칸(2026-11-28 — 화면 지도 오른쪽)")]
        [Tooltip("SAV 기체 — 속도 · 고도 · 상승률 · G를 읽는다")]
        public SaccAirVehicle Air;
        [Tooltip("비행 수치 글자")]
        public TMPro.TextMeshPro[] FlightTexts;
        [Tooltip("FlightTexts와 같은 순서: 0 속도(kt) · 1 고도(ft) · 2 방위 · 3 상승률(ft/min) · 4 G · 5 마하")]
        public int[] FlightTextKinds;

        private int[] _aliasFrom;
        private int[] _aliasTo;
        private int[] _aliasKind;   // 1 float · 3 int · 4 bool
        private int _aliasCount;
        private int[] _ftHash;
        private int[] _ftLast;
        private float _ftTimer;
        private float _flTimer;

        private float _openFor;
        private float _railP;
        private int _railSig = -2;

        private int[] _hash;
        private int[] _kind;   // 1 float · 3 int · 4 bool
        private int _count;
        private int _aamHash;
        private int _agmHash;
        private bool _hasAam;
        private bool _hasAgm;
        private int _bayHash;
        private bool _hasBay;
        private int _nozHash;
        private bool _hasNoz;
        private bool _stovlSet;          // 지금 STOVL 문 묶음을 보이는 중
        private float _swapWantSince = -1f;
        private bool _ready;

        [Header("가변익(F-14 — 6-411)")]
        [Tooltip("모델 애니메이터 float(0 다 폄 ~ 1 다 접음 — 설치 도구가 컨트롤러 복사본에 더한 가변익 층). 비면 쓰지 않는다")]
        public string SweepParam = "";
        [Tooltip("이 속도(노트) 아래는 다 펴고, SweepHighKnots 위는 다 접는다(사이는 비례). 속도는 SAV 애니메이터 mach10(모든 화면 같은 값)")]
        public float SweepLowKnots = 250f;
        public float SweepHighKnots = 500f;
        [Tooltip("끝에서 끝까지 움직이는 시간(초)")]
        public float SweepTime = 2f;
        [Tooltip("주기 자세(오버스윕) float(0 ~ 1 — 엔진이 꺼진 채 땅에 있을 때 1). 비면 쓰지 않는다")]
        public string ParkParam = "";
        public float ParkTime = 3f;
        [Tooltip("날개를 따라가는 공용 부품(항법등 · 날개 끝 비행운). 같은 칸 WingFollowBones 뼈 기준 자리(WingFollowPos) · 자세(WingFollowRot)로 — 날개가 움직이는 동안만 놓는다")]
        public Transform[] WingFollowers;
        public Transform[] WingFollowBones;
        public Vector3[] WingFollowPos;
        public Quaternion[] WingFollowRot;
        private int _sweepHash, _parkHash, _machHash, _engHash, _gndHash;
        private bool _hasSweep, _hasPark;
        private float _sweep, _park;
        private bool _wingInit;
        private float _lastSweep = -1f, _lastPark = -1f;
        private int _followFrames;

        [Header("급유 프로브(F-14 — 6-421)")]
        [Tooltip("모델 애니메이터 float(0 접힘 ~ 1 다 폄 — 설치 도구가 더한 재생 위치 층). 비면 쓰지 않는다")]
        public string ProbeParam = "";
        [Tooltip("SAV 애니메이터 bool(급유 프로브를 펴라)")]
        public string ProbeSourceBool = "PROBE";
        [Tooltip("끝에서 끝까지 움직이는 시간(초 — 클립 길이)")]
        public float ProbeTime = 1f;
        private int _probeHash, _probeSrcHash;
        private bool _hasProbe, _probeInit;
        private float _probe;

        // 기어 바로 내리기 옮기기: SAV 애니메이터 층 GEAR_LAYER의 상태 GEAR_INSTANT(SAV 표준) → 모델 애니메이터 같은 이름 층의 상태 GEAR_LOWER 끝
        private const string GEAR_LAYER = "Gear";
        private const string GEAR_INSTANT = "instantgeardown";
        private const string GEAR_LOWER = "GearDown";
        private int _gearLayer = -1;      // SAV 쪽 층
        private int _gearLayerDst = -1;   // 모델 쪽 층
        private int _instantHash;
        private int _lowerHash;
        private bool _hasInstant;
        private int _instantLast = -1;    // -1 모름(켜진 직후 — 그때는 건너뛰지 않는다: 모델은 내린 자세에서 시작한다), 0 아님, 1 그 상태

        [Tooltip("기체 도장 — 이 모델이 켜질 때(형식 전환 · 리스폰) 애니메이터가 프로퍼티 블록을 덮으므로 다시 칠하게 한다(2026-11-28)")]
        public ACO_VehiclePaint Paint;

        void OnEnable()
        {
            _lodFrame = Random.Range(0, LOD_FRAMES);   // 먼 기체들의 파라미터 복사가 같은 프레임에 몰리지 않게
            // 다시 켜지면 애니메이터는 처음 상태(일반 묶음)에서 시작한다
            _stovlSet = false;
            // 스윙 레일도 접힌 상태부터(폭발 · 리스폰으로 꺼졌다 켜지면 내려온 채 남아 문이 열렸다 닫혔다 — 2026-11-29 검토)
            _railP = 0f;
            _openFor = 0f;
            _railSig = -2;
            _textsShown = -1;   // 계기판 글자 보이기를 다시 맞춘다
            _swapWantSince = -1f;
            _instantLast = -1;   // 기어 바로 내리기: 다시 켜지면 지금 SAV 상태부터 다시 본다
            _wingInit = false;   // 가변익: 다시 켜지면(리스폰 · 형식 전환) 지금 속도 · 상태의 자세에서 바로 시작
            _lastSweep = -1f; _lastPark = -1f;   // 날개를 따라가는 부품도 다시 놓는다
            // 다시 켜지면 애니메이터 값이 기본값으로 돌아가므로 보낸 값을 잊고, 선택 · 장착 무장을 다시 센다(6-380)
            _bayDirty = true;
            _sigTimer = 0f;
            _sentInner = -1; _sentOuter = -1; _sentBay = -1; _railSent = -1f;
            if (!_ready) { Build(); }
            if (Paint) { SendCustomEventDelayedFrames(nameof(_RepaintAfterBind), 2); }
        }

        public void _RepaintAfterBind()
        {
            if (Paint && gameObject.activeInHierarchy) { Paint._Reapply(); }
        }

        private void Build()
        {
            if (Source == null || Target == null || Source.runtimeAnimatorController == null || Target.runtimeAnimatorController == null) { return; }
            AnimatorControllerParameter[] src = Source.parameters;
            AnimatorControllerParameter[] dst = Target.parameters;
            _hash = new int[src.Length];
            _kind = new int[src.Length];
            _count = 0;
            _aamHash = Animator.StringToHash(AamDoorParam);
            _agmHash = Animator.StringToHash(AgmDoorParam);
            _hasAam = false;
            _hasAgm = false;
            _bayHash = Animator.StringToHash(BayStovlParam);
            _hasBay = false;
            _nozHash = Animator.StringToHash(NozzleParam);
            _hasNoz = false;
            _railHash = Animator.StringToHash(RailParam);
            _hasRail = false;
            for (int i = 0; i < dst.Length; i++) { if (dst[i].nameHash == _railHash && dst[i].type == AnimatorControllerParameterType.Float) { _hasRail = true; } }
            _sweepHash = Animator.StringToHash(SweepParam); _parkHash = Animator.StringToHash(ParkParam);
            _machHash = Animator.StringToHash("mach10"); _engHash = Animator.StringToHash("EngineOn"); _gndHash = Animator.StringToHash("onground");
            _hasSweep = false; _hasPark = false;
            _probeHash = Animator.StringToHash(ProbeParam); _probeSrcHash = Animator.StringToHash(ProbeSourceBool);
            bool probeDst = false, probeSrc = false;
            for (int i = 0; i < dst.Length; i++) { if (ProbeParam != "" && dst[i].nameHash == _probeHash && dst[i].type == AnimatorControllerParameterType.Float) { probeDst = true; } }
            for (int i = 0; i < src.Length; i++) { if (src[i].nameHash == _probeSrcHash && src[i].type == AnimatorControllerParameterType.Bool) { probeSrc = true; } }
            _hasProbe = probeDst && probeSrc;
            for (int i = 0; i < dst.Length; i++)
            {
                if (dst[i].type != AnimatorControllerParameterType.Float) { continue; }
                if (SweepParam != "" && dst[i].nameHash == _sweepHash) { _hasSweep = true; }
                if (ParkParam != "" && dst[i].nameHash == _parkHash) { _hasPark = true; }
            }
            for (int i = 0; i < src.Length; i++) { if (src[i].nameHash == _nozHash && src[i].type == AnimatorControllerParameterType.Float) { _hasNoz = true; } }
            _instantHash = Animator.StringToHash(GEAR_INSTANT);
            _lowerHash = Animator.StringToHash(GEAR_LOWER);
            _gearLayer = Source.GetLayerIndex(GEAR_LAYER);
            _gearLayerDst = Target.GetLayerIndex(GEAR_LAYER);
            _hasInstant = _gearLayer >= 0 && _gearLayerDst >= 0 && Target.HasState(_gearLayerDst, _lowerHash);
            for (int i = 0; i < dst.Length; i++)
            {
                if (dst[i].nameHash == _aamHash && dst[i].type == AnimatorControllerParameterType.Bool) { _hasAam = true; }
                if (dst[i].nameHash == _agmHash && dst[i].type == AnimatorControllerParameterType.Bool) { _hasAgm = true; }
                if (dst[i].nameHash == _bayHash && dst[i].type == AnimatorControllerParameterType.Bool) { _hasBay = true; }
            }
            for (int i = 0; i < src.Length; i++)
            {
                AnimatorControllerParameterType ty = src[i].type;
                if (ty == AnimatorControllerParameterType.Trigger) { continue; }
                int h = src[i].nameHash;
                if ((h == _aamHash && _hasAam) || (h == _agmHash && _hasAgm)) { continue; }   // 문은 아래에서 따로
                for (int j = 0; j < dst.Length; j++)
                {
                    if (dst[j].nameHash != h || dst[j].type != ty) { continue; }
                    _hash[_count] = h;
                    _kind[_count] = ty == AnimatorControllerParameterType.Float ? 1 : (ty == AnimatorControllerParameterType.Int ? 3 : 4);
                    _count++;
                    break;
                }
            }
            int nf = ForceFalse != null ? ForceFalse.Length : 0;
            _force = new int[nf];
            _forceCount = 0;
            for (int i = 0; i < nf; i++)
            {
                int h = Animator.StringToHash(ForceFalse[i]);
                for (int j = 0; j < dst.Length; j++) { if (dst[j].nameHash == h && dst[j].type == AnimatorControllerParameterType.Bool) { _force[_forceCount] = h; _forceCount++; break; } }
            }
            int na = AliasFrom != null && AliasTo != null ? Mathf.Min(AliasFrom.Length, AliasTo.Length) : 0;
            _aliasFrom = new int[na];
            _aliasTo = new int[na];
            _aliasKind = new int[na];
            _aliasCount = 0;
            for (int i = 0; i < na; i++)
            {
                int hf = Animator.StringToHash(AliasFrom[i]);
                int ht = Animator.StringToHash(AliasTo[i]);
                int kf = 0;
                for (int j = 0; j < src.Length; j++) { if (src[j].nameHash == hf) { kf = ParamKind(src[j].type); break; } }
                int kt = 0;
                for (int j = 0; j < dst.Length; j++) { if (dst[j].nameHash == ht) { kt = ParamKind(dst[j].type); break; } }
                if (kf == 0 || kf != kt) { continue; }
                _aliasFrom[_aliasCount] = hf; _aliasTo[_aliasCount] = ht; _aliasKind[_aliasCount] = kf; _aliasCount++;
            }
            int nt = FloatTexts != null && FloatTextParams != null ? Mathf.Min(FloatTexts.Length, FloatTextParams.Length) : 0;
            _ftHash = new int[nt];
            _ftLast = new int[nt];
            for (int i = 0; i < nt; i++) { _ftHash[i] = Animator.StringToHash(FloatTextParams[i]); _ftLast[i] = int.MinValue; }
            _ready = src.Length > 0 && dst.Length > 0;   // 켜지는 프레임엔 대상 애니메이터 매개변수가 아직 비어 있을 수 있다 — 비면 다음 프레임에 다시(2026-11-30 디버깅)
        }

        private int ParamKind(AnimatorControllerParameterType ty)
        {
            if (ty == AnimatorControllerParameterType.Float) { return 1; }
            if (ty == AnimatorControllerParameterType.Int) { return 3; }
            if (ty == AnimatorControllerParameterType.Bool) { return 4; }
            return 0;
        }

        /// 계기판 숫자: 0.05초마다, 바뀐 정수일 때만 글자를 다시 쓴다(HF AnimatorFloatToTMP와 같은 값 — 반올림 정수).
        private void UpdateFloatTexts()
        {
            int n = _ftHash != null ? _ftHash.Length : 0;
            if (n == 0) { return; }
            _ftTimer += Time.deltaTime;
            if (_ftTimer < 0.05f) { return; }
            _ftTimer = 0f;
            for (int i = 0; i < n; i++)
            {
                TMPro.TextMeshPro t = FloatTexts[i];
                if (!t) { continue; }
                float sc = FloatTextScale != null && i < FloatTextScale.Length ? FloatTextScale[i] : 1f;
                float off = FloatTextOffset != null && i < FloatTextOffset.Length ? FloatTextOffset[i] : 0f;
                int v = Mathf.RoundToInt(off + Mathf.Clamp01(Target.GetFloat(_ftHash[i])) * sc);
                if (v == _ftLast[i]) { continue; }
                _ftLast[i] = v;
                t.text = v.ToString();
            }
        }

        /// 비행 수치(0.1초마다): 속도 · 고도 · 방위 · 상승률 · G · 마하를 SAV 값에서 바로 쓴다(조종석 화면 지도 오른쪽 칸).
        private void UpdateFlightTexts()
        {
            int n = FlightTexts != null && FlightTextKinds != null ? Mathf.Min(FlightTexts.Length, FlightTextKinds.Length) : 0;
            if (n == 0 || !Air || !Vehicle) { return; }
            _flTimer += Time.deltaTime;
            if (_flTimer < 0.1f) { return; }
            _flTimer = 0f;
            Vector3 vel = Air.CurrentVel;
            for (int i = 0; i < n; i++)
            {
                TMPro.TextMeshPro t = FlightTexts[i];
                if (!t) { continue; }
                int k = FlightTextKinds[i];
                string s;
                if (k == 0) { s = Mathf.RoundToInt(Air.AirSpeed * 1.94384f).ToString(); }
                else if (k == 1) { s = (Mathf.RoundToInt((Vehicle.position.y - Air.SeaLevel) * 3.28084f / 10f) * 10).ToString(); }
                else if (k == 2)
                {
                    Vector3 f = Vehicle.forward;
                    int h = Mathf.RoundToInt(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg);
                    if (h < 0) { h += 360; }
                    if (h >= 360) { h -= 360; }
                    s = h.ToString("000");
                }
                else if (k == 3) { s = (Mathf.RoundToInt(vel.y * 196.85f / 10f) * 10).ToString(); }
                else if (k == 4) { s = Air.VertGs.ToString("0.0"); }
                else { s = (Air.AirSpeed / 343f).ToString("0.00"); }
                if (t.text != s) { t.text = s; }
            }
        }

        private int[] _force;
        private int _forceCount;

        /// 가변익(6-411): 속도로 접는 정도, 엔진이 꺼진 채 땅에 있으면 주기 자세. 각 화면이 SAV 애니메이터 값으로 따로 계산한다(동기화 없음).
        private void UpdateWings()
        {
            float kt = Source.GetFloat(_machHash) * 6667.4f;   // mach10 = 속력 / 3430 → 노트(× 3430 × 1.94384)
            float want = Mathf.Clamp01((kt - SweepLowKnots) / Mathf.Max(SweepHighKnots - SweepLowKnots, 1f));
            float wantPark = !Source.GetBool(_engHash) && Source.GetBool(_gndHash) ? 1f : 0f;
            float dt = Time.deltaTime;
            if (!_wingInit) { _wingInit = true; _sweep = want; _park = wantPark; }
            else
            {
                _sweep = Mathf.MoveTowards(_sweep, want, dt / Mathf.Max(SweepTime, 0.01f));
                _park = Mathf.MoveTowards(_park, wantPark, dt / Mathf.Max(ParkTime, 0.01f));
            }
            if (_hasSweep) { Target.SetFloat(_sweepHash, _sweep); }
            if (_hasPark) { Target.SetFloat(_parkHash, _park); }
            // 날개를 따라가는 부품: 값이 바뀐 프레임과 그다음 프레임(애니메이터는 다음 프레임에 새 값으로 뼈를 움직인다)만
            if (_sweep != _lastSweep || _park != _lastPark) { _lastSweep = _sweep; _lastPark = _park; _followFrames = 2; }
            if (_followFrames > 0) { _followFrames--; MoveWingFollowers(); }
        }

        /// 급유 프로브(6-421): SAV PROBE를 따라 0 ↔ 1을 ProbeTime에 걸쳐. 처음(스폰 · 형식 전환)은 그 자리에서 시작 — 접히는 장면 없음.
        /// 모델이 다시 켜지면 애니메이터 값이 기본값으로 돌아가므로 매 프레임 넣는다
        private void UpdateProbe()
        {
            float want = Source.GetBool(_probeSrcHash) ? 1f : 0f;
            if (!_probeInit) { _probeInit = true; _probe = want; }
            else { _probe = Mathf.MoveTowards(_probe, want, Time.deltaTime / Mathf.Max(ProbeTime, 0.01f)); }
            Target.SetFloat(_probeHash, _probe);
        }

        private void MoveWingFollowers()
        {
            int n = WingFollowers != null ? WingFollowers.Length : 0;
            if (WingFollowBones == null || WingFollowPos == null || WingFollowRot == null) { return; }
            for (int i = 0; i < n && i < WingFollowBones.Length && i < WingFollowPos.Length && i < WingFollowRot.Length; i++)
            {
                Transform f = WingFollowers[i];
                Transform b = WingFollowBones[i];
                if (!f || !b) { continue; }
                f.SetPositionAndRotation(b.TransformPoint(WingFollowPos[i]), b.rotation * WingFollowRot[i]);
            }
        }

        void LateUpdate()
        {
            if (!_ready) { Build(); if (!_ready) { return; } }
            bool inside = Air != null && Air.EntityControl != null && Air.EntityControl.InVehicle;
            // 먼 화면 LOD(2026-11-30 — 미션 중 프레임 드랍): 이 기체에 타지 않았고 LOD_DISTANCE보다 멀면 파라미터 복사를 LOD_FRAMES 프레임마다.
            // 문 · 레일(아래)은 시간을 재므로 매 프레임 그대로.
            _lodCheck -= Time.deltaTime;
            if (_lodCheck <= 0f)
            {
                _lodCheck = 0.5f + Random.Range(0f, 0.2f);
                VRC.SDKBase.VRCPlayerApi lp = VRC.SDKBase.Networking.LocalPlayer;
                _lodFar = lp != null && (lp.GetPosition() - transform.position).sqrMagnitude > LOD_DISTANCE * LOD_DISTANCE;
            }
            _lodFrame++;
            if (inside || !_lodFar || _lodFrame % LOD_FRAMES == 0)
            {
                // 오브젝트가 다시 켜지면 애니메이터 값이 기본값으로 돌아가므로 매번 넣는다
                for (int i = 0; i < _forceCount; i++) { Target.SetBool(_force[i], false); }
                for (int i = 0; i < _count; i++)
                {
                    int h = _hash[i];
                    int k = _kind[i];
                    if (k == 1) { Target.SetFloat(h, Source.GetFloat(h)); }
                    else if (k == 3) { Target.SetInteger(h, Source.GetInteger(h)); }
                    else { Target.SetBool(h, Source.GetBool(h)); }
                }
                for (int i = 0; i < _aliasCount; i++)
                {
                    int k = _aliasKind[i];
                    if (k == 1) { Target.SetFloat(_aliasTo[i], Source.GetFloat(_aliasFrom[i])); }
                    else if (k == 3) { Target.SetInteger(_aliasTo[i], Source.GetInteger(_aliasFrom[i])); }
                    else { Target.SetBool(_aliasTo[i], Source.GetBool(_aliasFrom[i])); }
                }
                // 기어 바로 내리기: SAV 기어 층이 그 상태에 들어간 때 한 번(상태는 기어를 올릴 때까지 남아 있어 먼 화면의 3프레임 간격으로도 놓치지 않는다).
                // 내리는 상태의 끝(재생 위치 1)으로 보내면 그 프레임에 내린 자세가 되고 곧 Down으로 넘어간다
                if (_hasInstant)
                {
                    int instant = Source.GetCurrentAnimatorStateInfo(_gearLayer).shortNameHash == _instantHash ? 1 : 0;
                    if (instant == 1 && _instantLast == 0) { Target.Play(_lowerHash, _gearLayerDst, 1f); }
                    _instantLast = instant;
                }
            }
            if (_hasSweep || _hasPark) { UpdateWings(); }
            if (_hasProbe) { UpdateProbe(); }
            // 계기판 글자(조종석 화면 숫자 · 비행 수치)는 이 기체에 탄 사람에게만 — 보이지도 않고 갱신도 하지 않는다(2026-11-29 사용자 · 검토: 원격 기체마다 글자 메시를 초당 수십 번 다시 만들었다)
            ShowCockpitTexts(inside);
            if (inside)
            {
                UpdateFloatTexts();
                UpdateFlightTexts();
            }
            // 고른 무장창 무장(무장 모듈이 모든 화면에 보낸 선택 상태 — ACO_DFUNC_Missile.SyncSelected). 여러 모듈을 OR로 묶어
            // 바꿔 고를 때(앞 무장 끔 · 다음 무장 켬) 원격 화면에서 도착 순서가 바뀌어도 문이 닫히지 않는다.
            // 모듈이 바뀔 때 알려 주므로(_BayDirty) 그때만 다시 센다 — 매 프레임 21개 모듈에 묻던 것이 대당 0.22 ms였다(2026-11-30 실측)
            float dt = Time.deltaTime;
            if (_bayDirty)
            {
                _bayDirty = false;
                _sigTimer = 0f;
                _bayOpen = false;
                if (BayModules != null)
                {
                    for (int i = 0; i < BayModules.Length; i++) { if (BayModules[i] && BayModules[i].IsSelectedGlobal()) { _bayOpen = true; break; } }
                }
            }
            bool open = _bayOpen;
            // 스윙 레일: 문이 열린 RailDelay 뒤 RailTime 동안 내려오고, 놓으면 다 들어간 뒤에 문이 닫힌다.
            // 장착된 큰 발사기(켜진 무장 모형)가 바뀌면 처음부터(접힌 채) 다시 — 다른 무장이 내려온 자세로 튀어나오지 않게. 장착은 리스폰 · 격납고에서만 바뀌어 0.5초마다 본다
            _sigTimer -= dt;
            if (_sigTimer <= 0f)
            {
                _sigTimer = SIG_INTERVAL;
                int found = -1;
                int nr = RailWeapons != null ? RailWeapons.Length : 0;
                for (int i = 0; i < nr; i++) { if (RailWeapons[i] && RailWeapons[i].gameObject.activeInHierarchy) { found = i; break; } }
                if (found != _railSig) { _railSig = found; _railP = 0f; }
            }
            int sig = _railSig;
            // 문을 열어 둘 이유: 고른 무장, 또는 아직 다 들어가지 않은 레일(지난 프레임 값)
            bool want = open || (sig >= 0 && _railP > 0f);
            _cmdInner = want;
            _cmdOuter = want;
            if (_hasBay) { BayDoorSets(want); }
            // 레일은 바깥쪽 문까지 열리기 시작한 뒤부터 센다(저속 모드에서는 바깥쪽 문이 문 묶음을 바꾼 뒤에 열린다)
            if (open && _cmdOuter) { _openFor += dt; } else if (!open) { _openFor = 0f; }
            bool extend = open && sig >= 0 && _openFor >= RailDelay;
            float step = dt / Mathf.Max(0.05f, RailTime);
            _railP = extend ? Mathf.Min(1f, _railP + step) : Mathf.Max(0f, _railP - step);
            // 애니메이터 값은 바뀔 때만(켜질 때 · 1초마다 한 번은 다시 — 애니메이터가 값을 잃는 경우 대비)
            _resendTimer -= dt;
            if (_resendTimer <= 0f) { _resendTimer = 1f; _sentInner = -1; _sentOuter = -1; _sentBay = -1; _railSent = -1f; }
            int vi = _cmdInner ? 1 : 0, vo = _cmdOuter ? 1 : 0, vb = _stovlSet ? 1 : 0;
            if (_hasAam && vi != _sentInner) { Target.SetBool(_aamHash, _cmdInner); _sentInner = vi; }
            if (_hasAgm && vo != _sentOuter) { Target.SetBool(_agmHash, _cmdOuter); _sentOuter = vo; }
            if (_hasBay && vb != _sentBay) { Target.SetBool(_bayHash, _stovlSet); _sentBay = vb; }
            if (_hasRail && _railP != _railSent) { Target.SetFloat(_railHash, _railP); _railSent = _railP; }
        }

        /// 무장 모듈이 고른 상태를 바꿨다(ACO_DFUNC_Missile.SetSelGlobal) — 다음 프레임에 다시 센다.
        public void _BayDirty() { _bayDirty = true; }

        /// 스윙 레일 위치(0 접힘 ~ 1 다 내림) — 건 포드(GPOD)는 다 내려온 뒤에만 쏜다.
        public float GetRailDeploy() { return _railP; }

        private bool _bayDirty = true;
        private bool _bayOpen;
        private float _sigTimer;
        private const float SIG_INTERVAL = 0.5f;
        private float _resendTimer;
        private int _sentInner = -1;
        private int _sentOuter = -1;
        private int _sentBay = -1;
        private float _railSent = -1f;
        private int _railHash;
        private bool _hasRail;
        private bool _cmdInner;
        private bool _cmdOuter;
        private const float LOD_DISTANCE = 1500f;
        private const int LOD_FRAMES = 3;
        private float _lodCheck;
        private bool _lodFar;
        private int _lodFrame;
        private int _textsShown = -1;   // -1 모름, 0 숨김, 1 보임

        /// 계기판 글자(FloatTexts · FlightTexts) 보이기 — 바뀔 때만. 다시 보일 때는 숫자를 바로 새로 쓰게 지난 값을 지운다.
        private void ShowCockpitTexts(bool on)
        {
            int want = on ? 1 : 0;
            if (_textsShown == want) { return; }
            _textsShown = want;
            int nf = FloatTexts != null ? FloatTexts.Length : 0;
            for (int i = 0; i < nf; i++) { if (FloatTexts[i]) { FloatTexts[i].enabled = on; } }
            int nl = FlightTexts != null ? FlightTexts.Length : 0;
            for (int i = 0; i < nl; i++) { if (FlightTexts[i]) { FlightTexts[i].enabled = on; } }
            if (on)
            {
                if (_ftLast != null) { for (int i = 0; i < _ftLast.Length; i++) { _ftLast[i] = int.MinValue; } }
                _ftTimer = 1f;
                _flTimer = 1f;
            }
        }

        /// 문 묶음 맞춰 바꾸기(F-35B — 2026-11-29 사용자 "자연스럽게"): 일반 문(무장 — 안쪽 · 바깥쪽 90°)과 STOVL 문(저속 모드 — 안쪽 45°, 바깥쪽 닫힘)은
        /// 따로 된 두 묶음이라 둘이 같은 모양일 때만 바꾼다(숨은 묶음도 애니메이터가 계속 움직인다).
        ///  - STOVL 묶음 + 무장을 고름: 숨은 일반 안쪽 문부터 열고, STOVL 안쪽 각도를 넘으면 일반 묶음으로 → 그다음 바깥쪽 문을 연다.
        ///  - STOVL 묶음 + 노즐이 올라감(일반 비행): STOVL 안쪽 문이 다 닫힌 뒤 일반 묶음으로.
        ///  - 일반 묶음 + 무장 없음 + 저속 모드: 바깥쪽 문 먼저 닫고, 안쪽 문을 STOVL 안쪽 각도까지 닫은 뒤 STOVL 묶음으로.
        /// BaySwapTimeout 안에 모양이 맞지 않으면 그냥 바꾼다. 문 뼈를 못 찾았으면 바로 바꾼다.
        private void BayDoorSets(bool want)
        {
            bool canMatch = BayNormalInner != null && BayNormalOuter != null && BayStovlInner != null;
            bool noz = _hasNoz && Source.GetFloat(_nozHash) > StovlDoorNozzle;
            float tol = DoorMatchTolerance;
            bool wantSwap = false;
            bool swap = false;
            // 문 각도는 바꿀 차례일 때만 잰다(가만히 있을 때는 노즐 값 하나만 — 6-380)
            if (_stovlSet)
            {
                if (want)
                {
                    _cmdOuter = false;   // 바깥쪽은 일반 묶음으로 바꾼 뒤에(STOVL 묶음 바깥쪽은 닫혀 있다)
                    wantSwap = true;
                    swap = !canMatch || Quaternion.Angle(BayNormalInnerClosed, BayNormalInner.localRotation) >= Quaternion.Angle(BayStovlInnerClosed, BayStovlInner.localRotation) - tol;
                }
                else if (!noz)
                {
                    wantSwap = true;
                    swap = !canMatch || Quaternion.Angle(BayStovlInnerClosed, BayStovlInner.localRotation) <= tol;
                }
            }
            else if (!want && noz)
            {
                float ni = canMatch ? Quaternion.Angle(BayNormalInnerClosed, BayNormalInner.localRotation) : 0f;
                float no = canMatch ? Quaternion.Angle(BayNormalOuterClosed, BayNormalOuter.localRotation) : 0f;
                float si = canMatch ? Quaternion.Angle(BayStovlInnerClosed, BayStovlInner.localRotation) : 0f;
                _cmdOuter = false;
                _cmdInner = canMatch && no > tol;   // 바깥쪽이 다 닫힐 때까지 안쪽은 연 채
                wantSwap = true;
                swap = !canMatch || (no <= tol && ni <= si + tol);
            }
            if (wantSwap)
            {
                if (_swapWantSince < 0f) { _swapWantSince = Time.time; }
                if (Time.time - _swapWantSince > BaySwapTimeout) { swap = true; }
            }
            else { _swapWantSince = -1f; }
            if (swap)
            {
                _stovlSet = !_stovlSet;
                _swapWantSince = -1f;
                if (!_stovlSet && want) { _cmdOuter = true; }   // 일반 묶음으로 바꾼 그 프레임부터 바깥쪽도 연다
            }
        }
    }
}
