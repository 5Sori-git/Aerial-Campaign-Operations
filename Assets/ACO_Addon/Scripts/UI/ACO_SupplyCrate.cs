using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;

namespace ACO
{
    /// 격납고 보급 상자 — 도장 가챠(6-367). 옆 단말의 [뽑기]를 누르면:
    ///  1) 내 화면에서 바로 처리: 20,000 CR을 빼고 숨기지 않은 도장 중 하나(등급 먼저 75 / 20 / 5 → 등급 안에서 균등)를 고른다.
    ///     새 도장이면 보유, 중복이면 마일리지 +1 · 2 · 3(등급) — 연출 전에 저장(ACO_PlayerProgress.DrawPaint). 단말 결과 글자 · 보유 수 · 마일리지는 룰렛이 멈출 때 바뀐다(미리 보이지 않게). 마일리지로 원하는 도장 교환 — 등급별 10 · 20 · 40(데칼 스튜디오 [도장] 탭).
    ///  2) 상자 소유권을 가져와 결과(회차 · 도장 번호 · 등급 · 중복 · 마일리지 · 뽑은 사람 · 시작 시각)를 보낸다 — 글자가 아니라 번호(각자 자기 언어로).
    ///  3) 모든 화면에서 같은 연출(약 8초, 글로벌): 걸쇠 → 압력 해제 → 뚜껑 → 흰 빛 → 미니 기체가 돌며 떠오르는 동안 도장이 빠르게 바뀌다
    ///     점점 느려져(룰렛) 3.5초에 결과에서 멈춤 — 결과음 · 등급 색 번쩍 · 이름표 → 닫힘.
    /// 연출 중엔 모두의 [뽑기]가 꺼진다. 거의 같은 순간 두 사람이 누르면 둘 다 결제 · 저장되고 연출은 서버 시각이 늦은 쪽만(소유권 경쟁에서 진 쪽은 이긴 쪽 연출로 바꾼다 — 다른 사람은 단말에 자기 결과 글자).
    /// 연출 중 들어온 사람은 남은 부분만 본다(끝난 연출은 다시 틀지 않는다). 뽑은 사람이 나가도 연출은 끝까지(이름은 시작할 때 받아 둔 것).
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_SupplyCrate : UdonSharpBehaviour
    {
        public const float DURATION = 8f;
        // 연출 시각(초)
        private const float T_LATCH = 0f;        // 걸쇠 i는 T_LATCH + 0.12i부터 0.25초
        private const float T_HISS = 0.55f;
        private const float T_LID0 = 0.75f, T_LID1 = 1.55f;
        private const float T_GLOW0 = 1.2f, T_GLOW1 = 1.8f;
        private const float T_RISE0 = 1.6f, T_RISE1 = 2.9f;
        private const float T_REVEAL = 3.5f;     // 룰렛이 결과에서 멈춤 — 결과음 · 등급 색 · 이름표
        private const float T_ROLL0 = 1.6f;      // 룰렛 시작(떠오르기 시작과 같이)
        private const float ROLL_DT0 = 0.03f;    // 첫 간격(사용자 "처음 룰렛 속도가 더 빨랐으면") — 바뀔 때마다 ROLL_GROW배씩 느려진다
        private const float ROLL_GROW = 1.22f;
        private const int ROLL_MAX = 24;
        private const float T_SINK0 = 6.2f, T_SINK1 = 6.9f;
        private const float T_CLOSE0 = 6.6f, T_CLOSE1 = 7.3f;
        private const float T_LATCHC = 7.3f;     // 걸쇠 닫힘(역순)

        [Header("연결 (Bake가 넣는다)")]
        public ACO_PlayerProgress Progress;
        public ACO_PaintCatalog Catalog;
        public ACO_Localization Loc;
        public ACO_UiSound Sound;
        [Tooltip("데칼 스튜디오 [도장] 탭 — 단말 [장착] 때 선택 · 미리보기도 그 도장으로(Bake가 넣는다)")]
        public ACO_PaintPicker Picker;

        [Header("값")]
        [Tooltip("1회 가격(2026-11-26 사용자 \"레전드 40, 2만 CR이면 어때\" → 20,000)")]
        public int Price = 20000;
        [Tooltip("등급 합계 확률(%) — 0 일반 · 1 레어 · 2 레전드. 등급을 먼저 고르고 그 안에서 균등(도장 수가 바뀌어도 합계는 그대로)")]
        public int[] TierChance = { 75, 20, 5 };
        [Tooltip("등급별 빛 색(상태등 · 안쪽 빛 · 이름표) — 일반 하늘 · 레어 보라 · 레전드 금")]
        public Color[] TierColors = { new Color(0.55f, 0.85f, 1f, 1f), new Color(0.75f, 0.35f, 1f, 1f), new Color(1f, 0.75f, 0.2f, 1f) };
        public Color LampIdle = new Color(0.15f, 0.35f, 0.2f, 1f);

        [Header("상자 (프리팹 빌더가 넣는다)")]
        public Transform Lid;
        [Tooltip("뚜껑을 다 열었을 때 기본 자세에 더하는 회전(로컬 오일러)")]
        public Vector3 LidOpenEuler = new Vector3(-100f, 0f, 0f);
        public Transform[] Latches;
        [Tooltip("걸쇠마다 다 젖혔을 때 더하는 회전(로컬 오일러)")]
        public Vector3[] LatchOpenEuler;
        public Renderer Lamp;
        public Light InnerLight;
        public float LightIntensity = 2.5f;

        [Header("미니 기체 (도장 설치가 넣는다 — 유료 모델 파생, git 제외 메시)")]
        public Transform ModelRoot;
        public Renderer[] ModelRenderers;
        public float ModelLowY = 0.15f;
        public float ModelHighY = 1.25f;
        public float SpinSpeed = 45f;

        [Header("이름표 (상자 위)")]
        public Transform Banner;
        public TextMeshProUGUI BannerName;
        public TextMeshProUGUI BannerPaint;
        public TextMeshProUGUI BannerResult;

        [Header("단말")]
        public TextMeshProUGUI PriceText;
        public TextMeshProUGUI CreditsText;
        public TextMeshProUGUI OwnedText;
        public TextMeshProUGUI MilesText;
        [Tooltip("마일리지 막대 채움(왼쪽 기준, 가로 배율 = 마일리지 / 40)")]
        public Transform MilesFill;
        public TextMeshProUGUI StatusText;
        public TextMeshProUGUI ResultText;
        public Image DrawButton;
        public GameObject EquipButton;
        [Tooltip("최근 결과 카드 — 내가 최근 뽑은 도장 이름")]
        public TextMeshProUGUI LastText;
        [Header("단말 v9 (2026-11-26 개편 — 프리팹 빌더가 넣는다)")]
        [Tooltip("확률 칩 3개(일반 · 레어 · 레전드)")]
        public TextMeshProUGUI[] OddsTexts;
        [Tooltip("보유 막대 채움(왼쪽 기준, 가로 배율 = 보유 / 전체)")]
        public Transform OwnedFill;
        [Tooltip("등급별 보유(레전드 n/15 · 레어 n/50 · 일반 n/135)")]
        public TextMeshProUGUI TierOwnedText;
        [Tooltip("마일리지 막대 눈금 글자 3개(교환 일반 · 레어 · 레전드)")]
        public TextMeshProUGUI[] MilesTickTexts;
        [Tooltip("최근 결과 카드 왼쪽 등급 색 띠")]
        public Image LastStripe;
        public Color StripeNone = new Color(0.18f, 0.48f, 0.27f, 1f);
        public Color ButtonOn = new Color(0.12f, 0.45f, 0.22f, 1f);
        public Color ButtonOff = new Color(0.12f, 0.16f, 0.13f, 1f);

        [Header("소리")]
        public AudioSource Audio;
        public AudioClip LatchClip;
        [Tooltip("뚜껑 봉인이 풀리는 소리(Audio/SFX/ACO_Crate_Unseal — 짧은 퐁)")]
        public AudioClip HissClip;
        public AudioClip LidOpenClip;
        public AudioClip LidCloseClip;
        [Tooltip("등급별 결과음(없으면 0번)")]
        public AudioClip[] RevealClips;
        [Tooltip("룰렛 틱(도장이 바뀔 때마다)")]
        public AudioClip TickClip;
        [Tooltip("소리마다 음량(사용자 \"열릴 때 소리가 너무 크다\" — 걸쇠는 열 때 · 닫을 때 한 번씩만)")]
        public float LatchVolume = 0.45f;
        public float HissVolume = 0.3f;    // 봉인 해제 소리(예전 치익 — 사용자 "HISS가 너무 크고 거슬려 다른 소리로")
        public float LidVolume = 0.4f;
        public float RevealVolume = 0.7f;
        public float TickVolume = 0.25f;

        [UdonSynced] private int _seq;
        [UdonSynced] private short _paint = -1;
        [UdonSynced] private bool _dup;
        // 동기화는 무엇을 얻었는지(도장 번호) · 중복 여부 · 누가(이름표) · 회차 · 시작 시각만(사용자 "뭐 얻었는지 그리고 중복 여부 정도만 공유").
        // 등급은 각 화면이 도장 번호로 목록에서 찾는다. 마일리지는 뽑은 사람 화면에서만 자기 저장값으로 보여 준다.
        private int _tier;
        [UdonSynced] private int _pid;
        [UdonSynced] private int _startMs;

        private int _playedSeq = -1;
        private int _playedStart;
        private bool _playing;
        private float _lastT = -1f;
        private string _name = "";
        // 지금 틀고 있는 연출의 값(동기화 값 사본 — 2026-11-26 디버깅): 거의 동시에 두 사람이 뽑아 다른 패킷이 늦게 와도 틀던 연출이 바뀌지 않게
        private int _pSeq;
        private int _pStart;
        private int _pPid;
        private short _pPaint = -1;
        private bool _pDup;
        private int _myLast = -1;        // 내가 마지막으로 뽑은 도장(단말 표시)
        private bool _myLastDup;
        // 뽑은 결과를 룰렛이 멈출 때까지 단말에 숨긴다(2026-11-26 디버깅 — 결과 글자 · 보유 수 · 마일리지가 연출보다 먼저 보이던 것)
        private bool _pending;
        private int _pendLast = -1;
        private bool _pendDup;
        private int _preOwned;
        private int _preMiles;
        private int _seenVersion = -1;
        private float _uiTimer;
        private Quaternion _lidBase;
        private Quaternion[] _latchBase;
        private bool _captured;
        private MaterialPropertyBlock _mpb;
        private MaterialPropertyBlock _lampMpb;
        private float[] _rollAt = new float[ROLL_MAX];   // 룰렛: 바뀌는 시각
        private int[] _rollPaint = new int[ROLL_MAX];    // 그때 보이는 도장(마지막 다음은 결과)
        private int _rollCount;
        private int _shownPaint = -2;
        private int[] _visible;                          // 숨기지 않은 도장 번호(룰렛 후보)

        void Start()
        {
            Capture();
            SetIdlePose();
            RefreshTerminal();
        }

        private void Capture()
        {
            if (_captured) { return; }
            _captured = true;
            if (Lid) { _lidBase = Lid.localRotation; }
            int n = Latches != null ? Latches.Length : 0;
            _latchBase = new Quaternion[n];
            for (int i = 0; i < n; i++) { if (Latches[i]) { _latchBase[i] = Latches[i].localRotation; } }
        }

        // ───────────── 버튼 ─────────────

        public void Draw()
        {
            if (NetworkCalling.InNetworkCall) { return; }   // 버튼 전용 — 네트워크 호출(개조 클라이언트의 SendCustomNetworkEvent)은 무시 (2026-11-26 업로드 전 점검)
            if (Progress == null || Catalog == null || !Progress.IsReady()) { Deny(); return; }
            if (Busy()) { Deny(); return; }
            int preOwned = Progress.CountOwnedPaints();
            int preMiles = Progress.GetPaintMiles();
            int idx = Progress.DrawPaint(Price, TierChance);
            if (idx < 0) { Deny(); return; }
            if (_pending) { CommitResult(); }
            _pending = true;
            _pendLast = idx;
            _pendDup = Progress.LastDrawDuplicate();
            _preOwned = preOwned;
            _preMiles = preMiles;
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Networking.IsOwner(gameObject)) { Networking.SetOwner(me, gameObject); }
            _seq++;
            _paint = (short)idx;
            _dup = _pendDup;   // 이번 뽑기의 중복 여부(2026-11-26 디버깅: 결과 숨기기 뒤 _myLastDup = 지난번 값을 보내 NEW/중복이 뒤바뀌었다)
            _pid = Utilities.IsValid(me) ? me.playerId : 0;
            _startMs = Networking.GetServerTimeInMilliseconds();
            RequestSerialization();
            if (Sound) { Sound.PlayAt(ACO_UiSound.KIND_CONFIRM, DrawButton ? DrawButton.transform.position : transform.position); }
            Begin();
            RefreshTerminal();
        }

        /// 단말 [장착]: 방금 뽑은 도장을 장착.
        public void EquipLast()
        {
            if (NetworkCalling.InNetworkCall) { return; }   // 버튼 전용 — 네트워크로 불려 모두의 도장을 바꾸지 않게(2026-11-29 검토)
            if (Progress == null || Catalog == null || !Catalog.Valid(_myLast)) { Deny(); return; }
            if (!Progress.EquipPaint(Catalog.GetId(_myLast))) { Deny(); return; }
            if (Picker) { Picker.ShowScheme(_myLast); }   // 데칼 스튜디오 선택 칸 · 샘플 기체도 그 도장으로
            if (Sound) { Sound.PlayAt(ACO_UiSound.KIND_CONFIRM, transform.position); }
            RefreshTerminal();
        }

        private void Deny()
        {
            if (Sound) { Sound.PlayAt(ACO_UiSound.KIND_DENY, DrawButton ? DrawButton.transform.position : transform.position); }
            RefreshTerminal();
        }

        // ───────────── 동기화 ─────────────

        public override void OnDeserialization()
        {
            if (_seq == _playedSeq && _startMs == _playedStart) { return; }
            VRCPlayerApi me = Networking.LocalPlayer;
            bool mineLost = Utilities.IsValid(me) && _pPid == me.playerId && !Networking.IsOwner(gameObject);
            if (_playing && !mineLost)
            {
                // 지연 시간 안에 두 사람이 뽑으면 패킷 도착 순서가 화면마다 달라 결과가 갈린다 — 모두 서버 시각이 늦은 쪽(같으면 번호 큰 쪽)만 튼다.
                // 내 뽑기인데 소유권 경쟁에서 졌으면(내 패킷은 아무에게도 안 갔다) 위를 건너뛰고 이긴 쪽 연출로 바꾼다.
                int d = _startMs - _pStart;
                if (d < 0 || (d == 0 && _pid <= _pPid))
                {
                    // 무시한 옛 값 대신 지금 틀고 있는 값을 동기화 칸에 되돌린다 — 나중에 이 화면이 오너가 되면 늦게 들어온 사람에게 같은 연출을 보낸다
                    _seq = _pSeq;
                    _startMs = _pStart;
                    _pid = _pPid;
                    _paint = _pPaint;
                    _dup = _pDup;
                    return;
                }
            }
            float elapsed = Elapsed();
            if (_playedSeq < 0 && !_playing && elapsed >= DURATION)
            {
                // 들어오기 전에 끝난 연출: 다시 틀지 않는다
                _playedSeq = _seq;
                _playedStart = _startMs;
                RefreshTerminal();
                return;
            }
            Begin();
        }

        private void Begin()
        {
            Capture();
            _playedSeq = _seq;
            _playedStart = _startMs;
            _pSeq = _seq;
            _pStart = _startMs;
            _pPid = _pid;
            _pPaint = _paint;
            _pDup = _dup;
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(_pPid);
            _name = Utilities.IsValid(p) ? p.displayName : "";   // 뽑은 사람이 이미 나갔으면(늦게 들어온 사람) 이름 줄을 비운다
            _tier = Catalog != null && Catalog.Valid(_pPaint) ? Catalog.GetTier(_pPaint) : 0;
            float elapsed = PlayElapsed();
            // 서버 시각 차가 int를 넘어 크게 음수(약 24일 넘은 인스턴스의 옛 값)면 끝난 것으로
            if (elapsed >= DURATION || elapsed < -1f) { _playing = false; SetIdlePose(); return; }
            _playing = true;
            _lastT = Mathf.Max(elapsed - 0.05f, -1f);
            BuildRoll();
            _shownPaint = -2;
            FillBanner();
            RefreshTerminal();
        }

        /// 동기화된 마지막 뽑기 뒤 지난 시간.
        private float Elapsed()
        {
            if (_seq <= 0) { return DURATION + 1f; }
            return (Networking.GetServerTimeInMilliseconds() - _startMs) * 0.001f;
        }

        /// 지금 틀고 있는 연출이 내 뽑기인가.
        private bool PlayingMine()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            return Utilities.IsValid(me) && _pPid == me.playerId;
        }

        /// 숨겨 둔 내 결과를 단말에 보인다(룰렛이 멈출 때 · 다른 연출로 바뀔 때).
        private void CommitResult()
        {
            if (!_pending) { return; }
            _pending = false;
            _myLast = _pendLast;
            _myLastDup = _pendDup;
            RefreshTerminal();
        }

        /// 지금 틀고 있는 연출 뒤 지난 시간.
        private float PlayElapsed()
        {
            return (Networking.GetServerTimeInMilliseconds() - _pStart) * 0.001f;
        }

        private bool Busy()
        {
            return _playing || (_seq > 0 && Elapsed() < DURATION && Elapsed() >= -1f);
        }

        // ───────────── 연출 ─────────────

        // 근처일 때만 다시 그린다(2026-11-30 — 비행 중에도 저장 버전이 오를 때마다(비행 시간 · 지원 쿨다운 · 크레딧) 격납고 패널들이 한 프레임에 한꺼번에
        // 다시 그려 끊겼다). 멀리 있는 동안 바뀐 것은 돌아와 NEAR_DISTANCE 안에 들면(1초 안에) 그린다.
        private const float NEAR_DISTANCE = 40f;
        private float _nearCheckAt = -1f;
        private bool _near = true;
        private bool Near()
        {
            if (Time.time < _nearCheckAt) { return _near; }
            _nearCheckAt = Time.time + 1f;
            VRC.SDKBase.VRCPlayerApi lp = VRC.SDKBase.Networking.LocalPlayer;
            _near = lp == null || (lp.GetPosition() - transform.position).sqrMagnitude < NEAR_DISTANCE * NEAR_DISTANCE;
            return _near;
        }

        void Update()
        {
            _uiTimer -= Time.deltaTime;
            if (_uiTimer <= 0f)
            {
                _uiTimer = 0.5f;
                if (Progress != null && Progress.GetVersion() != _seenVersion && Near()) { RefreshTerminal(); }
            }
            if (_pending && (!_playing || !PlayingMine() || PlayElapsed() >= T_REVEAL)) { CommitResult(); }
            if (!_playing) { return; }
            float t = PlayElapsed();
            if (t >= DURATION)
            {
                _playing = false;
                SetIdlePose();
                RefreshTerminal();
                return;
            }
            Pose(t);
            Sounds(_lastT, t);
            _lastT = t;
        }

        private void Pose(float t)
        {
            int n = Latches != null ? Latches.Length : 0;
            // 걸쇠: 열 때 차례로, 닫을 때 역순
            for (int i = 0; i < n; i++)
            {
                if (!Latches[i]) { continue; }
                float open = Smooth01((t - (T_LATCH + 0.12f * i)) / 0.25f);
                float close = Smooth01((t - (T_LATCHC + 0.1f * (n - 1 - i))) / 0.2f);
                Vector3 e = LatchOpenEuler != null && i < LatchOpenEuler.Length ? LatchOpenEuler[i] : Vector3.zero;
                Latches[i].localRotation = _latchBase[i] * Quaternion.Euler(e * (open * (1f - close)));
            }
            // 뚜껑
            float lid = EaseOut((t - T_LID0) / (T_LID1 - T_LID0)) * (1f - Smooth01((t - T_CLOSE0) / (T_CLOSE1 - T_CLOSE0)));
            if (Lid) { Lid.localRotation = _lidBase * Quaternion.Euler(LidOpenEuler * lid); }
            // 빛
            float glow = Smooth01((t - T_GLOW0) / (T_GLOW1 - T_GLOW0)) * (1f - Smooth01((t - T_CLOSE0) / 0.6f));
            bool landed = t >= T_REVEAL;
            Color c = landed ? TierColor() : new Color(0.9f, 0.92f, 0.95f, 1f);
            float flash = landed ? 1f + 1.5f * Mathf.Exp(-(t - T_REVEAL) * 4f) : 0.7f;
            SetLamp(Color.Lerp(LampIdle, c * 2.5f * flash, glow));
            if (InnerLight)
            {
                if (InnerLight.enabled != glow > 0.01f) { InnerLight.enabled = glow > 0.01f; }
                InnerLight.color = c;
                InnerLight.intensity = LightIntensity * glow * flash;
            }
            // 미니 기체: 떠오름 → 돌기 → 가라앉음
            if (ModelRoot)
            {
                bool vis = t >= T_RISE0 && t < T_SINK1;   // 떠오르기 전 · 가라앉은 뒤엔 숨긴다(폼 아래에서 돌다 벽을 뚫지 않게)
                if (ModelRoot.gameObject.activeSelf != vis) { ModelRoot.gameObject.SetActive(vis); }
                float up = EaseOut((t - T_RISE0) / (T_RISE1 - T_RISE0)) * (1f - Smooth01((t - T_SINK0) / (T_SINK1 - T_SINK0)));
                Vector3 lp = ModelRoot.localPosition;
                lp.y = Mathf.Lerp(ModelLowY, ModelHighY, up) + Mathf.Sin(t * 2.1f) * 0.02f * up;
                ModelRoot.localPosition = lp;
                ModelRoot.localRotation = Quaternion.Euler(0f, t * SpinSpeed, 0f);
                int want = RollPaintAt(t);
                if (want != _shownPaint) { _shownPaint = want; ApplyModelPaint(want); }
            }
            // 이름표: 결과 뒤 ~ 닫히기 전, 내 쪽을 본다(좌우만)
            if (Banner)
            {
                bool show = t >= T_REVEAL && t < T_CLOSE0;
                if (Banner.gameObject.activeSelf != show) { Banner.gameObject.SetActive(show); }
                VRCPlayerApi me = Networking.LocalPlayer;
                if (show && Utilities.IsValid(me))
                {
                    Vector3 d = me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position - Banner.position;   // 판 +Z가 나를 향하면 읽힌다(캔버스가 180° 돌아 있다)
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f) { Banner.rotation = Quaternion.LookRotation(d.normalized, Vector3.up); }
                }
            }
        }

        private void Sounds(float a, float b)
        {
            if (!Audio) { return; }
            int n = Latches != null ? Latches.Length : 0;
            // 걸쇠: 4개가 0.12초 간격이라 소리가 겹쳐 컸다 — 열 때 · 마지막이 닫힐 때 한 번씩만
            Cue(a, b, T_LATCH + 0.05f, LatchClip, LatchVolume);
            Cue(a, b, T_HISS, HissClip, HissVolume);
            Cue(a, b, T_LID0, LidOpenClip, LidVolume);
            for (int k = 1; k < _rollCount; k++) { Cue(a, b, _rollAt[k], TickClip, TickVolume); }
            AudioClip rv = null;
            if (RevealClips != null && RevealClips.Length > 0) { rv = RevealClips[Mathf.Clamp(_tier, 0, RevealClips.Length - 1)]; if (!rv) { rv = RevealClips[0]; } }
            Cue(a, b, T_REVEAL, rv, RevealVolume);
            Cue(a, b, T_CLOSE0 + 0.5f, LidCloseClip, LidVolume);
            Cue(a, b, T_LATCHC + 0.1f * Mathf.Max(n - 1, 0) + 0.18f, LatchClip, LatchVolume);
        }

        /// a < at <= b 이면 한 번 울린다(늦게 들어와 지난 지 0.3초 넘은 소리는 건너뛴다).
        private void Cue(float a, float b, float at, AudioClip clip, float volume)
        {
            if (!clip || at <= a || at > b || b - at > 0.3f) { return; }
            Audio.PlayOneShot(clip, volume);
        }

        /// 룰렛 순서: 모든 화면이 같은 순서(회차 · 시작 시각으로 섞는다 — 동기화 값 추가 없음). 간격 0.06초부터 1.2배씩 느려지고
        /// T_REVEAL에 결과. 후보는 숨기지 않은 도장, 바로 앞과 같거나 결과와 같은 도장은 건너뛴다. 후보가 2개 미만이면 룰렛 없이 결과.
        private void BuildRoll()
        {
            _rollCount = 0;
            if (Catalog == null) { return; }
            if (_visible == null)
            {
                int n = Catalog.Count();
                int c = 0;
                for (int i = 0; i < n; i++) { if (!Catalog.IsHidden(i)) { c++; } }
                _visible = new int[c];
                c = 0;
                for (int i = 0; i < n; i++) { if (!Catalog.IsHidden(i)) { _visible[c++] = i; } }
            }
            if (_visible.Length < 2) { return; }
            // 작은 곱셈 합동 난수(위치먼-힐 한 성분: × 171 mod 30269 — 32비트 안에서 넘치지 않는다. Udon은 64비트 나머지를 못 쓴다)
            int seed = Mathf.Abs((_pSeq % 1000) * 7919 + (_pStart % 100000)) % 30268 + 1;
            float at = T_ROLL0;
            float dt = ROLL_DT0;
            int prev = -1;
            while (_rollCount < ROLL_MAX && at + dt * 0.5f < T_REVEAL)
            {
                int pick = prev;
                for (int tries = 0; tries < 8 && (pick == prev || pick == _pPaint); tries++)
                {
                    seed = (seed * 171) % 30269;
                    pick = _visible[seed % _visible.Length];
                }
                _rollAt[_rollCount] = at;
                _rollPaint[_rollCount] = pick;
                _rollCount++;
                prev = pick;
                at += dt;
                dt *= ROLL_GROW;
            }
        }

        /// t에 미니 기체에 보일 도장: 룰렛 중이면 그 칸, 멈춘 뒤(또는 룰렛이 없으면) 결과.
        private int RollPaintAt(float t)
        {
            if (t >= T_REVEAL || _rollCount == 0) { return _pPaint; }
            int k = 0;
            while (k + 1 < _rollCount && _rollAt[k + 1] <= t) { k++; }
            return _rollPaint[k];
        }

        private void SetIdlePose()
        {
            Capture();
            if (Lid) { Lid.localRotation = _lidBase; }
            int n = Latches != null ? Latches.Length : 0;
            for (int i = 0; i < n; i++) { if (Latches[i]) { Latches[i].localRotation = _latchBase[i]; } }
            SetLamp(LampIdle);
            if (InnerLight && InnerLight.enabled) { InnerLight.enabled = false; }
            if (ModelRoot && ModelRoot.gameObject.activeSelf) { ModelRoot.gameObject.SetActive(false); }
            if (Banner && Banner.gameObject.activeSelf) { Banner.gameObject.SetActive(false); }
        }

        private void SetLamp(Color c)
        {
            if (!Lamp) { return; }
            if (_lampMpb == null) { _lampMpb = new MaterialPropertyBlock(); }
            Lamp.GetPropertyBlock(_lampMpb);
            _lampMpb.SetColor("_EmissionColor", c);
            Lamp.SetPropertyBlock(_lampMpb);
        }

        private Color TierColor()
        {
            if (TierColors == null || TierColors.Length == 0) { return Color.white; }
            return TierColors[Mathf.Clamp(_tier, 0, TierColors.Length - 1)];
        }

        private void ApplyModelPaint(int i)
        {
            if (ModelRenderers == null) { return; }
            if (_mpb == null) { _mpb = new MaterialPropertyBlock(); }
            bool ok = Catalog != null && Catalog.Valid(i);
            for (int k = 0; k < ModelRenderers.Length; k++)
            {
                Renderer r = ModelRenderers[k];
                if (!r) { continue; }
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat("_Mode", ok ? Catalog.GetMode(i) : 0f);
                _mpb.SetFloat("_PatScale", ok ? Catalog.GetScale(i) : 1f);
                _mpb.SetColor("_ColA", ok ? Catalog.GetColorA(i) : Color.gray);
                _mpb.SetColor("_ColB", ok ? Catalog.GetColorB(i) : Color.gray);
                _mpb.SetColor("_ColC", ok ? Catalog.GetColorC(i) : Color.gray);
                r.SetPropertyBlock(_mpb);
            }
        }

        private float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private float EaseOut(float x)
        {
            x = Mathf.Clamp01(x);
            return 1f - (1f - x) * (1f - x) * (1f - x);
        }

        // ───────────── 글자 ─────────────

        private void FillBanner()
        {
            string hex = Hex(TierColor());
            if (BannerName) { BannerName.text = _name.Length > 0 ? "<noparse>" + _name + "</noparse>" : ""; }   // 이름 속 태그를 글자 그대로
            if (BannerPaint)
            {
                string tierName = _tier > 0 ? T("gacha.tier." + _tier, _tier >= 2 ? "LEGENDARY" : "RARE") + "  " : "";
                BannerPaint.text = "<color=#" + hex + ">" + tierName + PaintName(_pPaint) + "</color>";
            }
            if (BannerResult)
            {
                VRCPlayerApi me = Networking.LocalPlayer;
                bool mine = Utilities.IsValid(me) && me.playerId == _pPid && Progress != null;
                BannerResult.text = _pDup
                    ? (mine ? T2("gacha.dup", "DUPLICATE — MILEAGE +{0} (NOW {1})", DupGain(_tier).ToString(), Progress.GetPaintMiles().ToString())
                        : T1("gacha.dupother", "DUPLICATE — MILEAGE +{0}", DupGain(_tier).ToString()))
                    : "<color=#FFD24D>" + T("gacha.new", "NEW PAINT!") + "</color>";
            }
        }

        private string Hex(Color c)
        {
            return Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f).ToString("X2") + Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f).ToString("X2")
                + Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f).ToString("X2");
        }

        private void RefreshTerminal()
        {
            if (Progress != null) { _seenVersion = Progress.GetVersion(); }
            bool ready = Progress != null && Catalog != null && Progress.IsReady();
            int credits = ready ? Progress.GetCredits() : 0;
            int miles = ready ? (_pending ? _preMiles : Progress.GetPaintMiles()) : 0;
            if (PriceText) { PriceText.text = Price.ToString("N0") + " CR"; }   // v9: [뽑기] 버튼 오른쪽
            RefreshPanelV9(ready, miles);
            if (CreditsText) { CreditsText.text = T1("gacha.credits", "MY CREDITS  {0} CR", credits.ToString("N0")); }
            if (OwnedText)
            {
                int own = ready ? (_pending ? _preOwned : Progress.CountOwnedPaints()) : 0;
                int total = 0;
                if (Catalog != null) { int n = Catalog.Count(); for (int i = 0; i < n; i++) { if (!Catalog.IsHidden(i)) { total++; } } }
                OwnedText.text = T2("paint.total", "TOTAL OWNED {0} / {1}", own.ToString(), total.ToString());
            }
            if (MilesText) { MilesText.text = T1("paint.miles", "MILEAGE {0}", miles.ToString()); }
            if (MilesFill)
            {
                float f = Mathf.Clamp01(miles / (float)ACO_PlayerProgress.PAINT_MILES_BAR);   // 40칸 — 10 · 20 눈금(일반 · 레어 교환)
                MilesFill.localScale = new Vector3(Mathf.Max(f, 0.0001f), 1f, 1f);
            }
            bool can = false;
            string status;
            if (!ready) { status = T("common.loadingsave", "LOADING SAVE DATA..."); }
            else if (Busy()) { status = T1("gacha.busy", "{0} IS OPENING THE CRATE...", _name.Length > 0 ? "<noparse>" + _name + "</noparse>" : "???"); }
            else if (Progress.OwnsAllPaints()) { status = T("gacha.allowned", "YOU OWN EVERY PAINT"); }
            else if (credits < Price) { status = "<color=#FF5544>" + T1("gacha.nocredits", "NOT ENOUGH CREDITS ({0} CR SHORT)", (Price - credits).ToString("N0")) + "</color>"; }
            else { status = T("gacha.ready", "PRESS DRAW TO OPEN THE CRATE"); can = true; }
            if (StatusText) { StatusText.text = status; }
            if (DrawButton) { DrawButton.color = can ? ButtonOn : ButtonOff; }
            if (ResultText)
            {
                if (Catalog != null && Catalog.Valid(_myLast))
                {
                    string res = _myLastDup
                        ? T2("gacha.dup", "DUPLICATE — MILEAGE +{0} (NOW {1})", DupGain(Catalog.GetTier(_myLast)).ToString(), miles.ToString())
                        : T("gacha.new", "NEW PAINT!");
                    ResultText.text = res;   // 이름은 [장착] 위 LastText
                }
                else { ResultText.text = HintText(); }
            }
            if (LastText)
            {
                bool has = Catalog != null && Catalog.Valid(_myLast);
                LastText.text = has ? PaintName(_myLast) : "—";
            }
            if (LastStripe)
            {
                bool has = Catalog != null && Catalog.Valid(_myLast);
                LastStripe.color = has ? TierColorOf(Catalog.GetTier(_myLast)) : StripeNone;
            }
            if (EquipButton)
            {
                bool show = ready && Catalog.Valid(_myLast) && Progress.HasPaintIndex(_myLast) && Catalog.IndexOf(Progress.GetPaintEquipped()) != _myLast;
                if (EquipButton.activeSelf != show) { EquipButton.SetActive(show); }
            }
        }

        /// 교환 안내(값은 진행도의 등급별 교환 마일리지).
        /// 이 등급의 중복 마일리지(진행도 값 — 모든 화면이 같은 표를 가진다).
        private int DupGain(int tier) { return Progress != null ? Progress.GetDupMiles(tier) : 1; }

        private string HintText()
        {
            string c0 = "10", c1 = "20", c2 = "40";
            if (Progress != null && Progress.PaintExchangeCosts != null && Progress.PaintExchangeCosts.Length >= 3)
            {
                c0 = Progress.PaintExchangeCosts[0].ToString();
                c1 = Progress.PaintExchangeCosts[1].ToString();
                c2 = Progress.PaintExchangeCosts[2].ToString();
            }
            return T("gacha.hint", "DUPLICATE MILEAGE +{3} · +{4} · +{5} / EXCHANGE {0} · {1} · {2} (COMMON · RARE · LEGENDARY — AIRCRAFT STUDIO > PAINT)")
                .Replace("{0}", c0).Replace("{1}", c1).Replace("{2}", c2)
                .Replace("{3}", DupGain(0).ToString()).Replace("{4}", DupGain(1).ToString()).Replace("{5}", DupGain(2).ToString());
        }

        private string PaintName(int idx)
        {
            if (Catalog == null || !Catalog.Valid(idx)) { return T("gacha.unknown", "UNKNOWN PAINT"); }
            string g = Catalog.GetGroupKey(Catalog.GetGroup(idx));
            string c = Catalog.GetColorKey(idx);
            return T("paint.g." + g, g.ToUpper()) + " · " + T("paint.c." + c, c.ToUpper());
        }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged()
        {
            if (_playing) { FillBanner(); }
            RefreshTerminal();
        }

        // ───────────── 단말 v9 ─────────────

        private string TierName(int t)
        {
            return T("gacha.tier." + t, t >= 2 ? "LEGENDARY" : (t == 1 ? "RARE" : "COMMON"));
        }

        private Color TierColorOf(int t)
        {
            if (TierColors == null || TierColors.Length == 0) { return Color.white; }
            return TierColors[Mathf.Clamp(t, 0, TierColors.Length - 1)];
        }

        /// 확률 칩 · 보유 막대 · 등급별 보유 · 마일리지 눈금 글자. 뽑기 결과를 숨기는 동안(_pending)은 뽑기 전 보유로.
        private void RefreshPanelV9(bool ready, int miles)
        {
            if (OddsTexts != null)
            {
                for (int t = 0; t < OddsTexts.Length && t < 3; t++)
                {
                    if (!OddsTexts[t]) { continue; }
                    int pct = TierChance != null && t < TierChance.Length ? TierChance[t] : 0;
                    OddsTexts[t].text = TierName(t) + "  " + pct + "%";
                }
            }
            int[] own = new int[3];
            int[] total = new int[3];
            if (Catalog != null)
            {
                int n = Catalog.Count();
                for (int i = 0; i < n; i++)
                {
                    if (Catalog.IsHidden(i)) { continue; }
                    int t = Mathf.Clamp(Catalog.GetTier(i), 0, 2);
                    total[t]++;
                    if (ready && Progress.HasPaintIndex(i)) { own[t]++; }
                }
            }
            if (_pending && !_pendDup && Catalog != null && Catalog.Valid(_pendLast))
            {
                int pt = Mathf.Clamp(Catalog.GetTier(_pendLast), 0, 2);
                own[pt] = Mathf.Max(own[pt] - 1, 0);   // 룰렛이 멈추기 전엔 새 도장을 세지 않는다
            }
            int ownAll = own[0] + own[1] + own[2];
            int totalAll = total[0] + total[1] + total[2];
            if (OwnedFill)
            {
                float f = totalAll > 0 ? Mathf.Clamp01(ownAll / (float)totalAll) : 0f;
                OwnedFill.localScale = new Vector3(Mathf.Max(f, 0.0001f), 1f, 1f);
            }
            if (TierOwnedText)
            {
                TierOwnedText.text = TierName(2) + " " + own[2] + "/" + total[2] + "   ·   " + TierName(1) + " " + own[1] + "/" + total[1]
                    + "   ·   " + TierName(0) + " " + own[0] + "/" + total[0];
            }
            if (MilesTickTexts != null)
            {
                for (int t = 0; t < MilesTickTexts.Length && t < 3; t++)
                {
                    if (!MilesTickTexts[t]) { continue; }
                    int cost = Progress != null && Progress.PaintExchangeCosts != null && t < Progress.PaintExchangeCosts.Length ? Progress.PaintExchangeCosts[t] : (t == 0 ? 10 : (t == 1 ? 20 : 40));
                    MilesTickTexts[t].text = cost + " " + TierName(t);
                }
            }
        }

        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
        private string T1(string key, string english, string a) { return T(key, english).Replace("{0}", a); }
        private string T2(string key, string english, string a, string b) { return T(key, english).Replace("{0}", a).Replace("{1}", b); }
    }
}
