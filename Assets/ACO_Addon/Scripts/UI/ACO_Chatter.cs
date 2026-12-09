using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 무전 채터(로컬 전용, 씬에 하나, 동기화 없음) — 예전 무전 자막(ACO_Radio)과 페이즈 음성을 합친 것.
    /// 상황이 생기면 대사(자막 + 선택 음성)를 대기열 하나로 차례로 낸다: PTT 누름 → 음성 → PTT 놓음, 자막은 음성이 끝날 때까지.
    /// PTT 소리는 채널마다 다르다: 화자마다 채널(SpeakerChannels — 0 관제기, 1 아군, 2 적군)이 있고 채널별 PTT 누름/놓음 소리를 쓴다
    /// (아군·적군 칸이 비면 관제기 소리).
    ///
    /// 대사 두 종류:
    ///  - 페이즈 대사(페이즈 유형 1~10별 시작/성공/실패 + 미션 완료 + 실패 사유별 미션 실패): *Texts / *Clips 칸. 확률 없이 늘 나온다.
    ///    배치가 안 돼 같은 페이즈가 다른 유형으로 바뀌면 새 유형의 시작 대사만. 처음 본 상태(늦게 들어옴)는 기준만 잡는다.
    ///  - 상황 대사(미션 시작, 증원, 격추, 미사일, 플레어, 피격, 호위 대상 등 — EV_*): 대사 표(LineEvent/LineSpeaker/LineText/LineClip, 같은 순서)에서
    ///    그 상황의 줄 중 하나를 확률(EventChance)·쿨타임(EventCooldown)에 따라 고른다(직전 줄은 피한다). "{name}"은 넘긴 이름으로 바뀐다.
    /// 상황은 각 클라이언트가 스스로 안다(네트워크 없음):
    ///  - 미션/페이즈/웨이브: 미션 관리자 상태를 PollInterval마다 읽는다. 호위 대상 피격·격추: 생성기의 호위 유닛 체력을 본다.
    ///  - 격추(내 것/아군): 작전판 / 미사일 빗나감·플레어: 쏜 사람 화면의 미사일 / 미사일 경보: 나를 노린 미사일 / 적 플레어: 플레어 장치(가까울 때만)
    ///  - 내·아군 피격 격추: 기체 강화 확장. 유닛 고유 대사(슈퍼에이스 등)는 Say로 바로.
    /// 잡담(EV_KILL 이후)은 미션 중에만. 밀린 대사는 MaxQueueDelay(페이즈 대사는 PhaseQueueDelay)보다 오래되면 버린다.
    /// 우선순위: 잡담(EV_KILL 이후 상황 대사 — 격추·미사일·플레어·피격 등)보다 나머지(페이즈 대사, 보스·에이스 대사, 미션 흐름 대사)를 먼저 낸다 —
    /// 대기열에 둘 다 있으면 우선 대사부터(같은 급끼리는 넣은 차례). 지금 나오는 대사는 끊지 않는다. 대기열이 차면 오래된 잡담부터 버린다.
    /// 화면은 기본 TMP 폰트라 영어 대사가 기본값이다 — 한국어는 한글 TMP 폰트 에셋을 자막 글자에 넣어야 한다.
    /// 자막 위치·크기는 HUD 설정 패널이 바꾼다(HeadOffset, Panel 크기).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Chatter : UdonSharpBehaviour
    {
        // 상황(번호는 예전 ACO_Radio와 같다)
        public const int EV_MISSION_START = 0;
        public const int EV_PHASE_START = 1;       // 페이즈 대사 칸이 맡는다(대사 표에 넣지 않아도 된다)
        public const int EV_PHASE_CLEAR = 2;
        public const int EV_PHASE_FAIL = 3;
        public const int EV_WAVE = 4;
        public const int EV_MISSION_COMPLETE = 5;
        public const int EV_MISSION_FAIL = 6;
        public const int EV_KILL = 7;              // 내가 격추
        public const int EV_ALLY_KILL = 8;         // 아군이 격추({name} = 아군)
        public const int EV_MISSILE_MISS = 9;      // 내 미사일이 빗나감
        public const int EV_MISSILE_DECOYED = 10;  // 내 미사일이 플레어에 속음
        public const int EV_ENEMY_FLARE = 11;      // 가까운 적기가 플레어
        public const int EV_MISSILE_INCOMING = 12; // 나를 노린 미사일 발사
        public const int EV_SELF_DOWN = 13;        // 내가 격추됨
        public const int EV_ALLY_DOWN = 14;        // 아군이 격추됨({name} = 아군)
        public const int EV_ESCORT_HIT = 15;       // 호위 대상이 공격받음
        public const int EV_ESCORT_LOST = 16;      // 호위 대상(수송기) 격추
        public const int EV_ALLY_FLARE = 17;       // 아군(호위 수송기 등)이 플레어
        public const int EV_CONVOY_HIT = 18;       // 콘보이(지상·해상 호위 대상)가 공격받음
        public const int EV_CONVOY_LOST = 19;      // 콘보이 차량 파괴
        public const int EV_ALLY_SMOKE = 20;       // 아군 지상·해상 유닛이 연막
        public const int EV_MISSILE_INTERCEPTED = 21; // 내 미사일이 적 CIWS에 요격됨
        public const int EV_CIWS_SAVE = 22;        // 나를 노린 미사일을 아군 CIWS가 요격
        public const int EV_COUNT = 23;

        // 무전 채널(PTT 소리를 고른다)
        public const int CH_CONTROL = 0;   // 관제기(AWACS)
        public const int CH_ALLY = 1;      // 아군(윙맨·수송기)
        public const int CH_ENEMY = 2;     // 적군(적 조종사·슈퍼에이스)

        private const int QUEUE_SIZE = 8;
        private const int PHASE_TYPES = 10;

        [Header("참조 (빌드 시 ACO_SceneBaker가 넣는다)")]
        public ACO_MissionManager Manager;
        public ACO_MissionGenerator Generator;

        [Header("화면 (프리팹 빌더가 만든다 — 위치·크기는 HUD 설정 패널이 바꾼다)")]
        [Tooltip("머리를 따라 움직일 자막 패널")]
        public Transform Panel;
        [Tooltip("자막 글자. 한국어 대사를 쓰려면 한글 TMP 폰트 에셋을 넣는다")]
        public TextMeshPro SubtitleText;
        [Tooltip("번역 장치(Bake) — 무전 자막 본문만 번역한다(6-175). 비면 영어 그대로")]
        public ACO_Localization Loc;
        [Tooltip("머리 기준 위치(m): 오른쪽(+X), 위(+Y), 앞(+Z) — 기본은 시야 아래쪽 가운데")]
        public Vector3 HeadOffset = new Vector3(0f, 0.2f, 0.9f);   // 6-239 기본값: 시야 위쪽 가운데
        [Tooltip("머리 회전을 따라가는 빠르기")]
        public float FollowSharpness = 1000f;

        [Header("소리")]
        [Tooltip("음성·PTT 소리를 낼 AudioSource(2D 권장 — Spatial Blend 0)")]
        public AudioSource Voice;
        [Range(0f, 1f)] public float Volume = 1f;
        [Header("PTT 소리 (채널별 — 음성이 있는 대사만, 아군·적군이 비면 관제기 소리)")]
        [Tooltip("관제기: 음성 앞 무전 송신 소리(PTT 누름). 비우면 없음")]
        [UnityEngine.Serialization.FormerlySerializedAs("PttStart")]
        public AudioClip ControlPttStart;
        [Tooltip("관제기: 음성 뒤 무전 끝 소리(PTT 놓음)")]
        [UnityEngine.Serialization.FormerlySerializedAs("PttEnd")]
        public AudioClip ControlPttEnd;
        [Tooltip("아군(윙맨·수송기) PTT 누름")]
        public AudioClip AllyPttStart;
        [Tooltip("아군 PTT 놓음")]
        public AudioClip AllyPttEnd;
        [Tooltip("적군(적 조종사·슈퍼에이스) PTT 누름 — 감청하는 느낌으로 잡음 섞인 소리 등")]
        public AudioClip EnemyPttStart;
        [Tooltip("적군 PTT 놓음")]
        public AudioClip EnemyPttEnd;
        [Range(0f, 1f)] public float PttVolume = 0.8f;
        [Tooltip("PTT 소리 시작에서 음성 시작까지(초). 음수면 PTT 소리 길이만큼")]
        public float PttLead = -1f;

        [Header("화자 (번호 순)")]
        public string[] SpeakerNames = new string[] { "AWACS", "ENEMY", "TRANSPORT", "WINGMAN" };
        public Color[] SpeakerColors = new Color[] { new Color(0.45f, 1f, 0.55f), new Color(1f, 0.4f, 0.35f), new Color(0.5f, 0.8f, 1f), new Color(0.95f, 0.9f, 0.5f) };
        [Tooltip("화자별 무전 채널(PTT 소리): 0 관제기, 1 아군, 2 적군")]
        public int[] SpeakerChannels = new int[] { CH_CONTROL, CH_ENEMY, CH_ALLY, CH_ALLY };
        [Tooltip("페이즈 대사를 말하는 화자 번호")]
        public int PhaseSpeaker = 0;
        [Tooltip("AWACS 통신 두절(6-382 — 8294SQ 페이즈, Bake가 넣는다): 두절 중엔 관제(CH_CONTROL) 대사를 넣지 않고 버린다")]
        public ACO_Phase8294 Blackout;

        // ───────────── 페이즈 대사 ─────────────

        [Header("페이즈 대사 — 공통 기본(페이즈 대사는 페이즈 모듈 인스펙터에서 정한다 — 모듈 칸이 비었을 때 이것)")]
        public string DefaultStartText = "New objective. Check your HUD.";
        public string DefaultSuccessText = "Objective complete.";
        public string DefaultFailText = "Objective failed.";
        public AudioClip DefaultStartClip;
        public AudioClip DefaultSuccessClip;
        public AudioClip DefaultFailClip;
        [Header("미션 결과")]
        public string MissionCompleteText = "Mission accomplished. All aircraft, return to base.";
        public AudioClip MissionCompleteClip;
        [Tooltip("미션 실패 대사: 0 = 시간 초과(모듈 실패 대사가 비었을 때도 0번). 1~4는 예전 기본 페이즈 칸 — 쓰이지 않는다(모듈 실패 대사로 옮겼다)")]
        [TextArea] public string[] MissionFailedTexts = new string[] {
            "Time's up. Mission failed. All units, withdraw.",
            "The city has been bombed... Mission failed. All units, withdraw.",
            "We lost the transport. Mission failed. Return to base.",
            "The convoy is gone. Mission failed. Return to base.",
            "The target escaped. Mission failed. All aircraft, return to base." };
        public AudioClip[] MissionFailedClips = new AudioClip[5];
        [Tooltip("페이즈 대사가 이보다 오래(초) 밀리면 버린다")]
        public float PhaseQueueDelay = 10f;

        // ───────────── 상황 대사 ─────────────

        [Header("상황별 확률 / 쿨타임 (EV_* 순서)")]
        [Tooltip("상황이 생겼을 때 대사가 나올 확률(0~1)")]
        public float[] EventChance = new float[] {
            1f, 1f, 1f, 1f, 1f, 1f, 1f,
            0.5f, 0.3f, 0.5f, 0.7f, 0.35f, 0.6f, 1f, 0.9f, 0.5f, 1f,
            0.5f, 0.5f, 1f, 0.6f,
            0.6f, 0.8f };
        [Tooltip("같은 상황의 대사가 다시 나오기까지 최소 간격(초)")]
        public float[] EventCooldown = new float[] {
            0f, 0f, 0f, 0f, 10f, 0f, 0f,
            6f, 10f, 8f, 8f, 12f, 6f, 0f, 3f, 15f, 0f,
            12f, 15f, 0f, 12f,
            8f, 8f };
        [Tooltip("적 플레어 대사는 이 거리(m) 안의 적기만")]
        public float FlareCalloutRange = 3000f;

        [Header("상황 대사 표 (같은 순서의 배열 — 한 줄 = 대사 하나)")]
        [Tooltip("이 대사가 나오는 상황(EV_*)")]
        public int[] LineEvent = new int[] {
            EV_MISSION_START, EV_MISSION_START, EV_MISSION_START,
            EV_WAVE, EV_WAVE, EV_WAVE,
            EV_KILL, EV_KILL, EV_KILL, EV_KILL, EV_KILL,
            EV_ALLY_KILL, EV_ALLY_KILL, EV_ALLY_KILL,
            EV_MISSILE_MISS, EV_MISSILE_MISS, EV_MISSILE_MISS,
            EV_MISSILE_DECOYED, EV_MISSILE_DECOYED, EV_MISSILE_DECOYED,
            EV_ENEMY_FLARE, EV_ENEMY_FLARE, EV_ENEMY_FLARE,
            EV_MISSILE_INCOMING, EV_MISSILE_INCOMING, EV_MISSILE_INCOMING, EV_MISSILE_INCOMING,
            EV_SELF_DOWN, EV_SELF_DOWN,
            EV_ALLY_DOWN, EV_ALLY_DOWN, EV_ALLY_DOWN,
            EV_ESCORT_HIT, EV_ESCORT_HIT, EV_ESCORT_HIT, EV_ESCORT_HIT,
            EV_ESCORT_LOST,
            EV_ALLY_FLARE, EV_ALLY_FLARE,
            EV_CONVOY_HIT, EV_CONVOY_HIT,
            EV_CONVOY_LOST,
            EV_ALLY_SMOKE, EV_ALLY_SMOKE,
            EV_MISSILE_INTERCEPTED, EV_MISSILE_INTERCEPTED, EV_MISSILE_INTERCEPTED,
            EV_CIWS_SAVE, EV_CIWS_SAVE };
        [Tooltip("화자 번호(SpeakerNames)")]
        public int[] LineSpeaker = new int[] {
            0, 0, 0,
            0, 0, 0,
            0, 0, 3, 0, 3,
            0, 3, 0,
            0, 3, 0,
            0, 3, 0,
            1, 1, 3,
            0, 0, 3, 0,
            0, 0,
            0, 3, 0,
            2, 2, 2, 0,
            2,
            2, 2,
            0, 0,
            0,
            0, 0,
            0, 3, 0,
            0, 0 };
        [TextArea] public string[] LineText = new string[] {
            "All aircraft, the operation has begun. Good hunting.",
            "All units, you are cleared to engage. Make it count.",
            "All aircraft, weapons free. Let's get this done.",
            "Enemy reinforcements inbound!",
            "Radar contact - multiple bogeys approaching.",
            "More hostiles on the scope. They're not giving up.",
            "Splash one! Good kill, {name}.",
            "Target destroyed.",
            "Nice shot! Scratch one.",
            "Enemy down. Keep it up.",
            "Got him! That's one less to worry about.",
            "{name} got one!",
            "Nice shooting, {name}!",
            "Good kill, {name}.",
            "Missile missed. Re-engage.",
            "No hit! Try again.",
            "That one went wide. Get closer.",
            "Flares! Your missile was decoyed.",
            "He dropped flares - missile lost track!",
            "Countermeasures. Wait for the flares to burn out.",
            "Flares, flares!",
            "Deploying countermeasures!",
            "Bandit's popping flares!",
            "Missile alert! Break, break!",
            "Missile inbound, evade!",
            "You've got a missile on your six!",
            "Incoming missile! Pull hard!",
            "You're hit! Return to the hangar and relaunch.",
            "You've been shot down. Head back and get another plane.",
            "{name} is down!",
            "We lost {name}!",
            "{name} has been shot down. Cover the gap!",
            "We're taking fire! Requesting assistance!",
            "Transport under attack! Get them off us!",
            "We've been hit! Hurry!",
            "The transport is under fire. Clear the area!",
            "Mayday, mayday... we're going down!",
            "Transport deploying flares!",
            "Countermeasures away - we're evading!",
            "The convoy is taking fire! Cover them!",
            "Convoy under attack - clear those hostiles!",
            "We lost a convoy vehicle!",
            "The convoy is laying smoke!",
            "Smoke screen deployed - they've lost their lock!",
            "Missile intercepted! Their CIWS shot it down.",
            "CIWS got your missile - take out the guns or saturate them.",
            "Interception! That ship's close-in defense is good.",
            "Friendly CIWS splashed that missile. You're covered.",
            "Missile down - the fleet's guns have you covered!" };
        [Tooltip("대사별 음성(선택, 같은 순서 — 비워도 된다)")]
        public AudioClip[] LineClip;

        [Header("발사 무전 (쏜 사람 화면만 — 무장 모듈 LaunchCall 번호 순서)")]
        [Tooltip("코드별 자막 글자(ACO_LaunchCall 순서: 0 없음, 1 Fox Two, 2 Fox Three, 3 Rifle, 4 Magnum, 5 Greyhound, 6 Bruiser, 7 Pickle, 8 Rockets, 9 Spear, 10 Music, 11 Drive). "
            + "자막은 [AWACS] 내 콜사인, 글자(LaunchFormat — 6-158)")]
        public string[] LaunchTexts = new string[] {
            "", "Fox two.", "Fox three.", "Rifle.", "Magnum.", "Greyhound.", "Bruiser.", "Pickle.", "Rockets away.", "Spear!", "Music on.", "Drive! Drive!" };
        [Tooltip("코드별 음성(관제기가 코드만 말한다 — 같은 순서, 비워도 된다)")]
        public AudioClip[] LaunchClips = new AudioClip[12];
        [Tooltip("발사 무전 자막 틀 — {name} = 내 콜사인, {call} = 코드 글자. 화자는 관제기(SpeakerNames 0번 — AWACS)")]
        public string LaunchFormat = "{name}, {call}";
        [Tooltip("같은 코드가 다시 나오기까지(초)")]
        public float LaunchCooldown = 3f;
        public Color LaunchColor = new Color(0.5f, 0.8f, 1f);
        [Tooltip("Bake가 넣는다 — 자막의 내 콜사인(없으면 VRChat 이름)")]
        public ACO_TacName TacNames;

        [Header("표시 시간")]
        [Tooltip("자막 최소 표시 시간(초). 음성이 있으면 음성 길이 + 0.3초")]
        public float MinDisplayTime = 2.5f;
        [Tooltip("글자당 추가 시간(초)")]
        public float SecondsPerChar = 0.05f;
        [Tooltip("대사 사이 간격(초)")]
        public float Gap = 0.3f;
        [Tooltip("이보다 오래 밀린 상황 대사는 버린다(초)")]
        public float MaxQueueDelay = 6f;
        [Tooltip("우선 대사(페이즈 대사·미션 진행)는 밀려도 이 시간(초)까지는 버리지 않는다 — 단계가 바뀔 때 한꺼번에 들어오는 긴 대사가 잘리지 않게")]
        public float HighPriorityKeep = 60f;
        [Tooltip("에이스 고유 대사(등장·기술 — SayAce)는 잡담 급이고 이보다(초) 밀리면 버린다 — 기술을 쓴 지 한참 뒤에 그 대사가 나오지 않게")]
        public float AceLineKeep = 3f;
        [Tooltip("격추 대사(SayAceNow)는 나오던 대사를 끊고 바로 나온다. 다른 격추 대사가 나오는 중이면 그 뒤에 — 이보다(초) 밀리면 버린다")]
        public float InterruptQueueKeep = 8f;
        [Tooltip("미션 상태·호위 체력을 확인하는 주기(초)")]
        public float PollInterval = 0.25f;

        private float[] _lastEventTime;
        private int[] _lastLine;
        private float[] _lastLaunch;

        // 대기열(원형): 말하는 이·색·글자·음성·넣은 시각·버릴 나이
        private string[] _qWho = new string[QUEUE_SIZE];
        private Color[] _qColor = new Color[QUEUE_SIZE];
        private string[] _qText = new string[QUEUE_SIZE];
        private AudioClip[] _qClip = new AudioClip[QUEUE_SIZE];
        private int[] _qChannel = new int[QUEUE_SIZE];
        private float[] _qTime = new float[QUEUE_SIZE];
        private float[] _qKeep = new float[QUEUE_SIZE];
        private bool[] _qHigh = new bool[QUEUE_SIZE];   // 우선 대사(잡담이 아님)
        private int _qStart;
        private int _qCount;
        private float _showUntil;
        private float _nextAt;
        // 재생 중인 음성: PTT 누름 뒤에 틀 음성, 음성이 끝나면 PTT 놓음
        private AudioClip _pendingClip;
        private float _pendingAt;
        private float _interruptUntil;   // 끊고 나온 격추 대사가 끝나는 시각 — 그동안은 다른 격추 대사가 끊지 않는다
        private float _pttEndAt;
        private AudioClip _pttEndClip;   // 지금 음성의 채널 PTT 놓음 소리

        // 미션 상태(마지막으로 본 값)
        private bool _seenAny;
        private int _seenStartMs;
        private int _seenState;
        private int _seenPhase;
        private int _seenPhaseType;
        private int _seenCleared;
        private int _seenWaves;
        private float _pollTimer;
        private float[] _escortHealth;

        private Quaternion _smoothRot = Quaternion.identity;
        private bool _hasRot;

        void Start()
        {
            if (_lastEventTime != null) { return; }
            _lastEventTime = new float[EV_COUNT];
            _lastLine = new int[EV_COUNT];
            for (int i = 0; i < EV_COUNT; i++) { _lastEventTime[i] = -1000f; _lastLine[i] = -1; }
            if (SubtitleText) { SubtitleText.text = ""; }
        }

        // ───────────── 다른 스크립트가 부른다 ─────────────

        /// 상황 ev가 생겼다. name은 대사의 {name} 자리에 들어간다. 확률·쿨타임을 통과하면 대사 하나를 대기열에 넣는다.
        public void Report(int ev, string name)
        {
            Start();
            if (ev < 0 || ev >= EV_COUNT) { return; }
            // 잡담은 미션 중에만
            if (ev >= EV_KILL && (Manager == null || Manager.GetState() != ACO_MissionManager.STATE_RUNNING)) { return; }
            if (Time.time - _lastEventTime[ev] < Cooldown(ev)) { return; }
            if (Random.value > Chance(ev)) { return; }
            int line = PickLine(ev);
            if (line < 0) { return; }
            _lastEventTime[ev] = Time.time;
            _lastLine[ev] = line;
            int speaker = LineSpeaker != null && line < LineSpeaker.Length ? LineSpeaker[line] : 0;
            AudioClip clip = LineClip != null && line < LineClip.Length ? LineClip[line] : null;
            Enqueue(SpeakerName(speaker), SpeakerColor(speaker), Tr(LineText[line]).Replace("{name}", name != null ? name : ""), clip, MaxQueueDelay, SpeakerChannel(speaker), ev < EV_KILL);
        }

        /// 발사 무전(쏜 사람 화면 — ACO_DFUNC_Missile이 발사 입력 한 번에 한 번 부른다): [AWACS] 내 콜사인, 코드(6-158 — 말하는 쪽이 관제기), 음성은 관제기 채널.
        /// 같은 코드는 LaunchCooldown 안에 다시 내지 않고, 다른 대사가 나오고 있거나 밀려 있으면 버린다(늦게 나오면 쏜 때와 어긋난다).
        public void CallLaunch(int code)
        {
            Start();
            if (IsControlBlocked()) { return; }   // AWACS 통신 두절(6-382) — 관제기 발사 무전도 없다(검토 2026-12-02)
            if (LaunchTexts == null || code <= 0 || code >= LaunchTexts.Length) { return; }
            if (_lastLaunch == null || _lastLaunch.Length != LaunchTexts.Length)
            {
                _lastLaunch = new float[LaunchTexts.Length];
                for (int i = 0; i < _lastLaunch.Length; i++) { _lastLaunch[i] = -1000f; }
            }
            if (Time.time - _lastLaunch[code] < LaunchCooldown) { return; }
            if (IsBusy()) { return; }
            string text = LaunchTexts[code] != null ? LaunchTexts[code] : "";
            AudioClip clip = LaunchClips != null && code < LaunchClips.Length ? LaunchClips[code] : null;
            if (text.Length == 0 && clip == null) { return; }
            _lastLaunch[code] = Time.time;
            string format = LaunchFormat != null && LaunchFormat.Length > 0 ? LaunchFormat : "{name}, {call}";
            string line = text.Length > 0 ? format.Replace("{name}", MyCallsign()).Replace("{call}", text) : "";
            Show(SpeakerName(0), SpeakerColor(0), line, clip, CH_CONTROL);
        }

        /// 대사가 나오는 중이거나(자막·음성·간격) 밀려 있는가.
        private bool IsBusy()
        {
            return _qCount > 0 || Time.time < _nextAt || _pendingClip != null || _pttEndAt > 0f;
        }

        private string MyCallsign()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            string s = TacNames != null ? TacNames.GetLabel(me) : "";
            if ((s == null || s.Length == 0) && Utilities.IsValid(me)) { s = me.displayName; }
            return s != null ? s : "";
        }

        /// 위치가 있는 상황: 내 머리에서 FlareCalloutRange 안일 때만.
        public void ReportNear(int ev, Vector3 position, string name)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            if (Vector3.Distance(me.GetPosition(), position) > FlareCalloutRange) { return; }
            Report(ev, name);
        }

        /// 대사 표 밖의 대사를 바로 넣는다(확률·쿨타임·미션 상태와 상관없이). 슈퍼에이스 등 유닛이 자기 대사를 띄울 때.
        /// channel = 무전 채널(CH_CONTROL / CH_ALLY / CH_ENEMY) — 음성이 붙을 때 PTT 소리를 고른다.
        public void Say(string who, Color color, string text, int channel)
        {
            Start();
            if (string.IsNullOrEmpty(text)) { return; }
            Enqueue(who, color, text, null, MaxQueueDelay, channel, true);
        }

        /// 관제(PhaseSpeaker) 이름·색·채널로 바로 넣는다 — 페이즈 모듈의 상황별 대사.
        public void SayControl(string text, AudioClip clip, float maxDelay)
        {
            SayVoice(SpeakerName(PhaseSpeaker), SpeakerColor(PhaseSpeaker), text, clip, maxDelay, SpeakerChannel(PhaseSpeaker));
        }

        /// 음성 + 자막을 바로 넣는다(clip이 없으면 자막만). maxDelay보다 오래 밀리면 버린다.
        public void SayVoice(string who, Color color, string text, AudioClip clip, float maxDelay, int channel)
        {
            Start();
            if (string.IsNullOrEmpty(text) && clip == null) { return; }
            Enqueue(who, color, text, clip, maxDelay, channel, true);
        }

        /// 잡담 급으로 바로 넣는다(페이즈 · 보스 대사 뒤에 나오고, maxDelay보다 밀리면 버린다) — CIC 도구 무전(6-282).
        public void SayLow(string who, Color color, string text, AudioClip clip, float maxDelay, int channel)
        {
            Start();
            if (string.IsNullOrEmpty(text) && clip == null) { return; }
            Enqueue(who, color, text, clip, maxDelay, channel, false);
        }

        /// 관제(PhaseSpeaker) 이름 · 색 · 채널로 잡담 급 대사를 넣는다(6-282).
        public void SayControlLow(string text, AudioClip clip, float maxDelay)
        {
            SayLow(SpeakerName(PhaseSpeaker), SpeakerColor(PhaseSpeaker), text, clip, maxDelay, SpeakerChannel(PhaseSpeaker));
        }

        /// 에이스 고유 대사(등장·기술·격추 — clip이 없으면 자막만). 잡담 급: 페이즈 대사 뒤에 나오고, AceLineKeep초(또는 maxDelay — 짧은 쪽)보다 밀리면 버린다.
        public void SayAce(string who, Color color, string text, AudioClip clip, float maxDelay, int channel)
        {
            Start();
            if (string.IsNullOrEmpty(text) && clip == null) { return; }
            Enqueue(who, color, text, clip, Mathf.Min(maxDelay, AceLineKeep), channel, false);
        }

        /// 지금 나오는 대사를 끊고 바로 낸다 — 에이스 격추 대사. 끊긴 대사는 다시 나오지 않고, 밀려 있던 대사는 그 뒤에 차례로.
        /// 다른 격추 대사가 나오는 중이면 끊지 않고 그 바로 뒤에 낸다(우선 대사로 줄 맨 앞 쪽에).
        public void SayAceNow(string who, Color color, string text, AudioClip clip, int channel)
        {
            Start();
            if (string.IsNullOrEmpty(text) && clip == null) { return; }
            if (Time.time < _interruptUntil)
            {
                Enqueue(who, color, text, clip, InterruptQueueKeep, channel, true);
                return;
            }
            if (Voice) { Voice.Stop(); }   // 음성·PTT 소리를 끊는다
            _pendingClip = null;
            _pttEndAt = 0f;
            Show(who, color, text, clip, channel);
            _interruptUntil = _showUntil;
        }

        /// 그 화자의 밀린 잡담 급 대사를 버린다 — 에이스가 격추되면 밀려 있던 기술 대사가 격추 뒤에 나오지 않게.
        public void DropQueued(string who)
        {
            for (int i = _qCount - 1; i >= 0; i--)
            {
                int k = (_qStart + i) % QUEUE_SIZE;
                if (!_qHigh[k] && _qWho[k] == who) { RemoveQueued(i); }
            }
        }

        /// 그 화자의 밀린 대사를 우선 대사까지 모두 버린다(지금 나오는 대사는 그대로) — 스칼렛1 발악 · 격추(우선 대사로 올린 시간 대사가 그 뒤에 나오지 않게).
        public void DropQueuedAll(string who)
        {
            for (int i = _qCount - 1; i >= 0; i--)
            {
                int k = (_qStart + i) % QUEUE_SIZE;
                if (_qWho[k] == who) { RemoveQueued(i); }
            }
        }

        /// 밀려 있는 대사를 버린다(지금 나오는 대사는 그대로) — 급한 대사를 바로 넣을 때.
        public void ClearQueue() { _qCount = 0; }

        /// AWACS 통신이 두절됐는가(6-382 8294SQ — 편대가 정체를 드러낸 뒤 하나라도 살아 있는 동안). 관제 채널 대사는 이 동안 버린다.
        public bool IsControlBlocked() { return Blackout != null && Blackout.IsBlackout(); }

        /// AWACS 통신 두절 순간(6-382 — 모든 화면): 밀린 관제 대사를 버리고, 나오던 대사를 끊고, 관제 이름 · 색으로 잡음 섞인 끊김 자막(clip = 잡음)을 바로 낸다.
        public void SayControlLost(string text, AudioClip clip)
        {
            Start();
            for (int i = _qCount - 1; i >= 0; i--)
            {
                int k = (_qStart + i) % QUEUE_SIZE;
                if (_qChannel[k] == CH_CONTROL) { RemoveQueued(i); }
            }
            if (string.IsNullOrEmpty(text) && clip == null) { return; }
            if (Voice) { Voice.Stop(); }   // 나오던 음성 · PTT 소리를 끊는다
            _pendingClip = null;
            _pttEndAt = 0f;
            Show(SpeakerName(PhaseSpeaker), SpeakerColor(PhaseSpeaker), text, clip, SpeakerChannel(PhaseSpeaker));
            _interruptUntil = _showUntil;
        }

        // ───────────── 대기열 ─────────────

        private void Enqueue(string who, Color color, string text, AudioClip clip, float keep, int channel, bool high)
        {
            if (channel == CH_CONTROL && IsControlBlocked()) { return; }   // AWACS 통신 두절(6-382) — 밀어 두지 않고 버린다
            if (_qCount >= QUEUE_SIZE)
            {
                // 가득 차면 가장 오래된 잡담을 버린다(잡담이 없으면 가장 오래된 대사). 잡담을 넣을 자리가 없으면 넣지 않는다.
                int drop = FindQueued(false);
                if (drop < 0)
                {
                    if (!high) { return; }
                    drop = 0;
                }
                RemoveQueued(drop);
            }
            int k = (_qStart + _qCount) % QUEUE_SIZE;
            _qHigh[k] = high;
            _qWho[k] = who != null ? who : "";
            _qColor[k] = color;
            _qText[k] = text != null ? text : "";
            _qClip[k] = clip;
            _qChannel[k] = channel;
            _qTime[k] = Time.time;
            _qKeep[k] = keep;
            _qCount++;
        }

        void Update()
        {
            _pollTimer -= Time.deltaTime;
            if (_pollTimer <= 0f)
            {
                _pollTimer = PollInterval;
                PollMission();
                PollEscorts();
            }

            // 음성: PTT 누름 소리가 끝나면 음성, 음성이 끝나면 PTT 놓음 소리
            if (_pendingClip != null && Time.time >= _pendingAt)
            {
                if (Voice) { Voice.PlayOneShot(_pendingClip, Volume); }
                _pttEndAt = Time.time + _pendingClip.length;
                _pendingClip = null;
            }
            if (_pttEndAt > 0f && Time.time >= _pttEndAt)
            {
                _pttEndAt = 0f;
                if (Voice && _pttEndClip) { Voice.PlayOneShot(_pttEndClip, PttVolume * Volume); }
            }

            if (Time.time >= _showUntil && SubtitleText && SubtitleText.text != "") { SubtitleText.text = ""; }
            if (Time.time < _nextAt) { return; }
            // 오래 밀린 대사는 버리고 다음 대사를 띄운다 — 우선 대사가 있으면 그것부터.
            while (_qCount > 0)
            {
                int pos = FindQueued(true);
                if (pos < 0) { pos = 0; }
                int k = (_qStart + pos) % QUEUE_SIZE;
                string who = _qWho[k];
                Color color = _qColor[k];
                string text = _qText[k];
                AudioClip clip = _qClip[k];
                int channel = _qChannel[k];
                float keep = _qHigh[k] ? Mathf.Max(_qKeep[k], HighPriorityKeep) : _qKeep[k];   // 우선 대사는 오래 밀려도 차례로 다 나온다
                bool expired = Time.time - _qTime[k] > keep;
                RemoveQueued(pos);
                if (expired) { continue; }
                Show(who, color, text, clip, channel);
                break;
            }
        }

        /// 대기열에서 high 급인 가장 오래된 대사의 차례(0 = 맨 앞). 없으면 -1.
        private int FindQueued(bool high)
        {
            for (int i = 0; i < _qCount; i++) { if (_qHigh[(_qStart + i) % QUEUE_SIZE] == high) { return i; } }
            return -1;
        }

        /// 대기열의 pos번째 대사를 뺀다(뒤 대사를 한 칸씩 당긴다).
        private void RemoveQueued(int pos)
        {
            if (pos < 0 || pos >= _qCount) { return; }
            if (pos == 0)
            {
                _qStart = (_qStart + 1) % QUEUE_SIZE;
                _qCount--;
                return;
            }
            for (int i = pos; i < _qCount - 1; i++)
            {
                int a = (_qStart + i) % QUEUE_SIZE;
                int b = (_qStart + i + 1) % QUEUE_SIZE;
                _qWho[a] = _qWho[b];
                _qColor[a] = _qColor[b];
                _qText[a] = _qText[b];
                _qClip[a] = _qClip[b];
                _qChannel[a] = _qChannel[b];
                _qTime[a] = _qTime[b];
                _qKeep[a] = _qKeep[b];
                _qHigh[a] = _qHigh[b];
            }
            _qCount--;
        }

        /// 대사 한 줄이 다음 줄을 띄울 수 있게 될 때까지 걸리는 시간(초) — Show와 같은 계산(PTT는 관제기 채널 기준).
        public float GetLineTime(string text, AudioClip clip)
        {
            float duration = Mathf.Max(MinDisplayTime, (text != null ? text.Length : 0) * SecondsPerChar);
            float tail = 0f;
            if (clip)
            {
                AudioClip pttStart = PttStartOf(CH_CONTROL);
                AudioClip pttEnd = PttEndOf(CH_CONTROL);
                float lead = PttLead >= 0f ? PttLead : (pttStart ? pttStart.length : 0f);
                duration = Mathf.Max(duration, lead + clip.length + 0.3f);
                tail = pttEnd ? pttEnd.length : 0f;
            }
            return duration + tail + Gap;
        }

        private void Show(string who, Color color, string text, AudioClip clip, int channel)
        {
            Start();
            // 본문만 지금 언어로(6-175) — 화자 이름 · 음성은 그대로. 표시 시간은 영어 기준: 한글 · 일본어는 글자 수가 영어의 절반쯤이라 2배로 센다
            string shown = Tr(text);
            int chars = shown != text ? text.Length : (HasWide(text) ? text.Length * 2 : text.Length);   // 이미 번역돼 온 줄({name} 등)은 넓은 글자로 판단
            if (SubtitleText)
            {
                SubtitleText.text = shown.Length > 0 ? "<color=#" + Hex(color) + ">[" + who + "]</color> " + shown : "";
            }
            float duration = Mathf.Max(MinDisplayTime, chars * SecondsPerChar);
            float tail = 0f;
            if (clip && Voice)
            {
                // PTT 누름 → (PttLead 뒤) 음성 → PTT 놓음. 자막은 음성이 끝날 때까지
                float lead = 0f;
                AudioClip pttStart = PttStartOf(channel);
                _pttEndClip = PttEndOf(channel);
                if (pttStart)
                {
                    Voice.PlayOneShot(pttStart, PttVolume * Volume);
                    lead = PttLead >= 0f ? PttLead : pttStart.length;
                }
                _pendingClip = clip;
                _pendingAt = Time.time + lead;
                duration = Mathf.Max(duration, lead + clip.length + 0.3f);
                tail = _pttEndClip ? _pttEndClip.length : 0f;
            }
            _showUntil = Time.time + duration;
            _nextAt = _showUntil + tail + Gap;
        }

        /// 무전 자막 본문 번역(6-175): 영어 원문 → 지금 언어(표에 없으면 그대로). 이름 · 숫자가 들어가는 줄은 넣기 전에 이걸로 문장 틀을 바꾼다.
        public string Tr(string text)
        {
            return Loc != null && text != null ? Loc.Radio(text) : text;
        }

        /// 한글 · 가나 · 한자가 있는가(표시 시간 계산용).
        private bool HasWide(string text)
        {
            for (int i = 0; i < text.Length; i++) { if (text[i] >= '⺀') { return true; } }
            return false;
        }

        /// 번역 장치가 언어를 바꾸면 부른다 — 자막은 띄울 때마다 번역하므로 할 일이 없다.
        public void LocalizationChanged() { }

        private float Chance(int ev) { return EventChance != null && ev < EventChance.Length ? EventChance[ev] : 1f; }
        private float Cooldown(int ev) { return EventCooldown != null && ev < EventCooldown.Length ? EventCooldown[ev] : 0f; }

        private int SpeakerChannel(int s) { return SpeakerChannels != null && s >= 0 && s < SpeakerChannels.Length ? SpeakerChannels[s] : CH_CONTROL; }

        /// 채널의 PTT 누름/놓음 소리(아군·적군 칸이 비면 관제기 소리).
        private AudioClip PttStartOf(int channel)
        {
            if (channel == CH_ALLY && AllyPttStart) { return AllyPttStart; }
            if (channel == CH_ENEMY && EnemyPttStart) { return EnemyPttStart; }
            return ControlPttStart;
        }

        private AudioClip PttEndOf(int channel)
        {
            if (channel == CH_ALLY && AllyPttEnd) { return AllyPttEnd; }
            if (channel == CH_ENEMY && EnemyPttEnd) { return EnemyPttEnd; }
            return ControlPttEnd;
        }

        private string SpeakerName(int s) { return SpeakerNames != null && s >= 0 && s < SpeakerNames.Length ? SpeakerNames[s] : ""; }
        private Color SpeakerColor(int s) { return SpeakerColors != null && s >= 0 && s < SpeakerColors.Length ? SpeakerColors[s] : Color.white; }

        /// 그 상황의 대사 중 하나(직전 대사는 다른 게 있으면 피한다). 없으면 -1.
        private int PickLine(int ev)
        {
            if (LineEvent == null || LineText == null) { return -1; }
            int n = Mathf.Min(LineEvent.Length, LineText.Length);
            int count = 0;
            for (int i = 0; i < n; i++) { if (LineEvent[i] == ev && i != _lastLine[ev]) { count++; } }
            bool allowRepeat = count == 0;
            if (allowRepeat) { for (int i = 0; i < n; i++) { if (LineEvent[i] == ev) { count++; } } }
            if (count == 0) { return -1; }
            int pick = Random.Range(0, count);
            for (int i = 0; i < n; i++)
            {
                if (LineEvent[i] != ev || (!allowRepeat && i == _lastLine[ev])) { continue; }
                if (pick == 0) { return i; }
                pick--;
            }
            return -1;
        }

        private string Hex(Color c)
        {
            return Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f).ToString("X2")
                + Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f).ToString("X2")
                + Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f).ToString("X2");
        }

        /// 머리를 따라간다(머리 위치가 확정된 뒤).
        public override void PostLateUpdate()
        {
            if (!Panel) { return; }
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            VRCPlayerApi.TrackingData head = me.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            if (!_hasRot) { _smoothRot = head.rotation; _hasRot = true; }
            _smoothRot = Quaternion.Slerp(_smoothRot, head.rotation, 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime));
            Panel.SetPositionAndRotation(head.position + _smoothRot * HeadOffset, _smoothRot);
        }

        /// HUD 설정 패널이 부른다: seconds 동안 예시 자막을 띄운다(위치·크기 확인용).
        public void Preview(float seconds)
        {
            if (!SubtitleText) { return; }
            SubtitleText.text = "<color=#" + Hex(SpeakerColor(PhaseSpeaker)) + ">[" + SpeakerName(PhaseSpeaker) + "]</color> Chatter subtitle preview.";
            _showUntil = Mathf.Max(_showUntil, Time.time + seconds);
        }

        // ───────────── 페이즈 대사 ─────────────

        /// which: 0 = 시작, 1 = 성공, 2 = 실패. 대사는 페이즈 모듈 인스펙터(비면 공통 기본 대사), 화자는 모듈이 정했으면 그 화자.
        private void SayPhase(int type, string fallbackText, AudioClip fallbackClip, int which)
        {
            string text = fallbackText;
            AudioClip clip = fallbackClip;
            int speaker = PhaseSpeaker;
            ACO_PhaseModule module = Manager.GetModule(type);
            if (module != null)
            {
                string own = module.GetChatterText(which);
                if (which == 0 && string.IsNullOrEmpty(own) && module.GetChatterClip(0) == null && module.NoDefaultStartLine()) { return; }
                text = string.IsNullOrEmpty(own) ? fallbackText : own;
                AudioClip ownClip = module.GetChatterClip(which);
                clip = ownClip != null ? ownClip : fallbackClip;
                speaker = ModuleSpeaker(module, which);
            }
            SayVoice(SpeakerName(speaker), SpeakerColor(speaker), text, clip, PhaseQueueDelay, SpeakerChannel(speaker));
        }

        /// 모듈 대사의 화자: 모듈이 정했으면(0 이상, 화자 수 안) 그 화자, 아니면 PhaseSpeaker.
        private int ModuleSpeaker(ACO_PhaseModule module, int which)
        {
            int s = module.GetChatterSpeaker(which);
            int n = SpeakerNames != null ? SpeakerNames.Length : 0;
            return s >= 0 && s < n ? s : PhaseSpeaker;
        }

        private void SayMissionFailed()
        {
            int r = Manager.GetFailReason();
            if (r == ACO_MissionManager.FAIL_MODULE)
            {
                // 모듈 페이즈 실패: 그 모듈의 실패 대사(비면 아래 기본 실패 대사)
                ACO_PhaseModule module = Manager.GetModule(Manager.GetCurrentPhaseType());
                string own = module != null ? module.GetChatterText(2) : "";
                if (!string.IsNullOrEmpty(own))
                {
                    int speaker = ModuleSpeaker(module, 2);
                    SayVoice(SpeakerName(speaker), SpeakerColor(speaker), own, module.GetChatterClip(2), PhaseQueueDelay, SpeakerChannel(speaker));
                    return;
                }
            }
            string text = MissionFailedTexts != null && r >= 0 && r < MissionFailedTexts.Length ? MissionFailedTexts[r] : "";
            if (string.IsNullOrEmpty(text) && MissionFailedTexts != null && MissionFailedTexts.Length > 0) { text = MissionFailedTexts[0]; }
            AudioClip clip = MissionFailedClips != null && r >= 0 && r < MissionFailedClips.Length ? MissionFailedClips[r] : null;
            if (clip == null && MissionFailedClips != null && MissionFailedClips.Length > 0) { clip = MissionFailedClips[0]; }
            SayVoice(SpeakerName(PhaseSpeaker), SpeakerColor(PhaseSpeaker), text, clip, PhaseQueueDelay, SpeakerChannel(PhaseSpeaker));
        }

        // ───────────── 미션 상태 / 호위 대상 ─────────────

        /// 관리자의 동기화 상태가 바뀐 만큼 대사를 낸다. 처음 본 상태(늦게 들어옴)는 기준만 잡는다.
        private void PollMission()
        {
            if (Manager == null) { return; }
            int state = Manager.GetState();
            int startMs = Manager.GetMissionStartMs();
            int phase = Manager.GetPhaseIndex();
            int cleared = Manager.GetPhasesCleared();
            int waves = Manager.GetWavesSent();
            int type = Manager.GetCurrentPhaseType();
            if (!_seenAny)
            {
                _seenAny = true;
                Remember(state, startMs, phase, type, cleared, waves);
                return;
            }

            bool running = state == ACO_MissionManager.STATE_RUNNING;
            bool finished = state == ACO_MissionManager.STATE_COMPLETE || state == ACO_MissionManager.STATE_FAILED;
            if (running && (_seenState != ACO_MissionManager.STATE_RUNNING || startMs != _seenStartMs))
            {
                // 새 미션: "아직 페이즈 없음"을 기준으로(첫 페이즈가 이미 시작됐어도 시작 대사를 낸다)
                Report(EV_MISSION_START, "");
                _seenPhase = -1;
                _seenPhaseType = 0;
                _seenCleared = 0;
                _seenWaves = 0;
            }
            if (running || finished)
            {
                // 페이즈 끝: 시작할 때 본 유형으로 성공/실패
                if (cleared > _seenCleared)
                {
                    if (Manager.GetLastPhaseFailed()) { SayPhase(_seenPhaseType, DefaultFailText, DefaultFailClip, 2); }
                    else { SayPhase(_seenPhaseType, DefaultSuccessText, DefaultSuccessClip, 1); }
                }
                // 페이즈 시작, 또는 배치가 안 돼 같은 페이즈가 다른 유형으로 바뀜
                bool changed = running && phase == _seenPhase && phase >= 0 && Manager.IsPhaseActive() && type != _seenPhaseType;
                if (running && phase >= 0 && (phase > _seenPhase || changed))
                {
                    SayPhase(type, DefaultStartText, DefaultStartClip, 0);
                    _seenPhaseType = type;
                }
                if (running && waves > _seenWaves) { Report(EV_WAVE, ""); }
            }
            if (finished && _seenState == ACO_MissionManager.STATE_RUNNING)
            {
                if (state == ACO_MissionManager.STATE_COMPLETE) { SayVoice(SpeakerName(PhaseSpeaker), SpeakerColor(PhaseSpeaker), MissionCompleteText, MissionCompleteClip, PhaseQueueDelay, SpeakerChannel(PhaseSpeaker)); }
                else { SayMissionFailed(); }
            }
            Remember(state, startMs, phase, running && phase >= 0 ? _seenPhaseType : type, cleared, waves);
        }

        private void Remember(int state, int startMs, int phase, int type, int cleared, int waves)
        {
            _seenState = state;
            _seenStartMs = startMs;
            _seenPhase = phase;
            _seenPhaseType = type;
            _seenCleared = cleared;
            _seenWaves = waves;
        }

        /// 배치된 호위 대상의 체력이 줄면 피격, 0이 되면 격추.
        private void PollEscorts()
        {
            if (Generator == null || Generator.EscortUnits == null) { return; }
            int n = Generator.EscortUnits.Length;
            if (_escortHealth == null || _escortHealth.Length != n)
            {
                _escortHealth = new float[n];
                for (int i = 0; i < n; i++) { _escortHealth[i] = -1f; }
            }
            for (int i = 0; i < n; i++)
            {
                ACO_EscortUnit unit = Generator.EscortUnits[i];
                // 적 폭격기·상륙전 호위함/공격헬기/모선은 호위 대사 대상이 아니다
                if (unit != null && (unit.Hostile || unit.Role != ACO_EscortUnit.ROLE_VIP)) { _escortHealth[i] = -1f; continue; }
                SaccTarget health = unit ? unit.GetComponent<SaccTarget>() : null;
                if (!health || !Generator.IsUnitUsed(ACO_MissionGenerator.CAT_ESCORT, i))
                {
                    _escortHealth[i] = -1f;
                    continue;
                }
                float h = health.Health;
                float before = _escortHealth[i];
                _escortHealth[i] = h;
                if (before < 0f) { continue; }   // 처음 본 값은 기준만
                // 수송기(공중)와 콘보이(지상·해상)는 대사가 다르다
                bool convoy = unit.MoveMode != ACO_EscortUnit.MOVE_AIR;
                if (h <= 0f && before > 0f) { Report(convoy ? EV_CONVOY_LOST : EV_ESCORT_LOST, ""); }
                else if (h < before - 0.01f) { Report(convoy ? EV_CONVOY_HIT : EV_ESCORT_HIT, ""); }
            }
        }
    }
}
