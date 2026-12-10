using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 게임 진행(씬에 하나, 수동 동기화). 참가 명단 → 출격 준비 → 미션 시작과 동시에 일제 출격 → 격추되면 격납고에서 다시 출격.
    ///
    /// - 참가 명단: 칸 = 기체(Aircraft[k]). 로비 콘솔의 JOIN으로 빈 칸에 들어가고(비어 있는 기체의 칸 먼저) LEAVE로 나온다(비행 중엔 못 나간다).
    ///   명단 밖은 관전자(기체에 못 탄다). 미션 도중에도 빈 칸이 있으면 들어올 수 있다(난입). 미션이 끝나면 명단·준비를 비운다. 나간 플레이어는 지운다.
    /// - 브리핑 준비: 지형이 다 세워지고 그 위에 미리 배치가 끝나야(생성기 IsPreviewReady + 기다리던 씨앗) READY를 받는다. 그동안 READY·리롤 버튼은
    ///   PREPARING. 미리 배치가 없으면(미션 뒤 새 지형을 끈 경우, 생성기 오너가 배치 도중 나간 경우) 오너가 다시 요청한다.
    ///   월드를 연 뒤 RerollCooldown(30초) 동안은 리롤을 받지 않는다(첫 지형·배치와 겹치지 않게).
    /// - 준비: 미션 전, 무장·강화를 마치고 READY. 명단 전원이 READY면 AllReadyDelay(10초) 출격 카운트다운 — 그동안 리롤·페이즈 변경, READY 해제,
    ///   새 참가(JOIN), 무장 변경·해금 구매(격납고), 강화 구매(상점)를 잠그고, 패널에 큰 카운트다운을 덮어 띄우며, 시작 순간 AllReadySound를 튼다.
    ///   누가 READY를 풀거나 새로 들어오면(전원 준비가 깨지면) 취소된다. 절반 이상이면 ReadyCountdown(30초) 뒤 READY 안 한 사람을 명단에서 빼고(관전자)
    ///   남은 전원으로 같은 출격 카운트다운에 들어간다. 참가자 기체가 하나라도 떠 있으면(미션 직후) READY·리롤을 받지 않는다.
    /// - 시작: 오너가 미션을 요청하고 모든 클라이언트에 일제 출격을 알린다. 미션 관리자가 RUNNING이 될 때까지(최대 StartTimeout) "시작 중"으로
    ///   잠가 READY·리롤·페이즈 변경을 받지 않는다(중복 시작 방지).
    /// - 출격(LaunchLocal, 내 화면에서만): 내 칸 기체의 오너가 되어 항모 갑판의 내 칸 위치(DeckPoints[k])로 옮기고(SAV 순간이동 규약:
    ///   ShouldTeleport) 바로 조종석에 앉힌다(SaccVehicleSeat.Interact — 직접 누른 것과 같다).
    /// - 격추·탈출: 미션 중 내 기체가 터졌거나 안전지대(진행도 SafeZones) 밖에서 내렸으면 ShotDownReturnDelay 뒤 HangarPoint(비면 BriefingPoint —
    ///   대기실 하나로 쓸 때)로 옮긴다(바다에 남지 않게). 격추된 기체는 SAV가 원래 스폰 위치(= 안 보이는 보관 장소)로 되돌리고, LAUNCH로 다시 탄다.
    /// - 보관: 내려서 비어 있는 기체가 보관 장소 밖에 IdleReturnTime(30초) 있으면 그 기체의 오너가 SAV 전체 리스폰(SendRespawn)으로
    ///   되돌린다 — 탄약·연료·체력도 다시 채워진다.
    /// - 참가자 기체의 파일럿 좌석은 시작할 때 DisableInteractive — 눌러서는 못 타고 LAUNCH로만 탄다(관전자 탑승 차단).
    ///   미션 관리자를 눌러 미션을 시작하는 것도 끈다(명단을 거치지 않는 시작 방지 — 생성기는 누르는 기능이 없다).
    /// - 지형: 브리핑(미션 전)에 명단에 있는 사람이 REROLL로 지형을 새로 만든다(RerollCooldown 30초, 리롤하면 READY·카운트다운이 풀린다).
    ///   새 지형마다 생성기가 병력을 미리 배치하고(작전 테이블에 보인다), 미션은 그 지형·배치 그대로 시작한다(생성기는
    ///   미션 시작 때 지형을 다시 만들지 않는다). 미션이 끝나면 참가자 기체가 모두 내린 뒤 새 지형 + 미리 배치(NewTerrainAfterMission).
    ///   월드를 연 오너가 첫 지형에도 미리 배치한다. 쿨타임·예약은 동기화해 오너가 바뀌어도 이어진다.
    /// - 관전: 미션 중 명단 밖 사람의 격납고 버튼은 LAUNCH 대신 SPECTATE — 누르면 갑판(SpectatePoint)으로 간다.
    /// - 귀환: 미션이 끝나면(성공/실패) ReturnDelay 뒤 모든 플레이어를 브리핑실(BriefingPoint)로 옮긴다(참가자 기체에 타고 있으면 내린 뒤).
    /// 이동(대기실·필드)은 자유 — ACO_Teleporter 버튼으로 오간다. 순간이동·출격은 화면 암전(ACO_ScreenFader)을 거친다.
    /// 브리핑실과 격납고는 한 방(대기실)이어도 된다: 콘솔(명단·리롤·페이즈)·격납고 패널(무장·상점·READY/LAUNCH)·작전 테이블을 한곳에 두고 HangarPoint를 비운다.
    /// - 자유 비행(콘솔 FREE FLIGHT 버튼, 인스턴스 오너만 — 오너가 없는 인스턴스는 마스터): 미션 없이 자유 비행. 켜면 병력을 거두고 READY·미션을
    ///   막으며, LAUNCH는 바로 갑판으로 보내고 조종석을 눌러 탈 수 있다. 내려도 기체 회수·순간이동이 없고 사양이 남는다(ACO_VehicleUpgrades).
    ///   격추되면 평소처럼 격납고로 돌아가고 기체는 보관 장소로 돌아간다. 끄면 미션이 끝날 때처럼 모두 내려 브리핑실로 돌아가고(걸어서 안전지대에 있으면 그대로),
    ///   기체를 곧바로 회수하며, 모두 내린 뒤 지형을 새로 만든다. 켜고 끄는 데는 FreeFlightCooldown이 있다.
    /// - 작전 콘솔(ACO_MissionConsole): 위 = 상태 배너(큰 상태 + "내 다음 할 일" + 거절 안내 6초), 왼쪽 = 작전 카드(공용 설정 — 페이즈 −/+,
    ///   예상 시간, 지형 이름, NEW TERRAIN, 마지막으로 바꾼 사람), 오른쪽 = 명단 칸 카드(기체 이름·조종사·준비 — 빈 칸을 누르면 그 칸으로 참가,
    ///   미션 전엔 칸 바꾸기), 아래 = 내 행동 버튼 하나(JOIN → READY/CANCEL READY → LAUNCH/SPECTATE) + LEAVE.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_GameFlow : UdonSharpBehaviour
    {
        public const int ACTION_TOGGLE_JOIN = 0;
        public const int ACTION_TOGGLE_READY = 1;
        public const int ACTION_LAUNCH = 2;
        public const int ACTION_REROLL = 3;
        public const int ACTION_PHASES_DOWN = 4;
        public const int ACTION_PHASES_UP = 5;
        /// 명단 칸 카드(ACO_FlowButton.Slot): 빈 칸이면 그 칸으로 참가(이미 명단이면 칸 바꾸기).
        public const int ACTION_JOIN_SLOT = 6;
        /// 내 행동 버튼: 명단 밖 = JOIN(미션 중 빈 칸이 없으면 SPECTATE), 미션 전 = READY/CANCEL READY, 미션 중 = LAUNCH.
        public const int ACTION_PRIMARY = 7;
        public const int ACTION_LEAVE = 8;
        /// 자유 비행 켜기/끄기(인스턴스 오너).
        public const int ACTION_FREE_FLIGHT = 9;
        public const int ACTION_AIRFRAME = 10;   // 기체 형식 — 누르면 기체 선택 창(6-343 · 6-375 — 그 슬롯을 채운 사람만)
        /// 기체 선택 창 카드(ACO_FlowButton.Slot = 형식 번호) · 닫기(6-375 — 창은 로컬).
        public const int ACTION_AIRFRAME_PICK = 11;
        public const int ACTION_AIRFRAME_CLOSE = 12;
        private const int MAX_SLOTS = 8;
        private const float MESSAGE_TIME = 6f;
        private int _pickSlot = -1;   // 기체 선택 창을 연 칸(6-375, 로컬 — -1 = 닫힘)

        [Header("참조")]
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 미션 관리자를 넣는다")]
        public ACO_MissionManager Manager;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 진행도를 넣는다(안전지대 판정)")]
        public ACO_PlayerProgress Progress;
        [Tooltip("명단 카드의 특수무장 이름(목록 순서) — Bake가 넣는다(6-173)")]
        public ACO_Loadout Loadout;
        [Tooltip("참가자 기체(칸 번호 = 기체 번호, 최대 8). 기체의 원래 위치(스폰 위치)는 안 보이는 보관 장소에 둔다. 비우면 Bake가 강화 확장이 있는 기체로 채운다")]
        public SaccEntity[] Aircraft;
        [Tooltip("칸별 항모 갑판 출격 위치. 기체 루트가 이 위치·방향에 놓인다 — 갑판에 세워 둔 기체의 루트 위치를 그대로 옮겨 두면 된다")]
        public Transform[] DeckPoints;
        [Tooltip("미션이 끝나면 모두가 돌아올 브리핑실(대기실) 위치")]
        public Transform BriefingPoint;
        [Tooltip("격추·탈출한 참가자가 돌아올 위치. 비우면 BriefingPoint(브리핑실과 격납고를 한 방으로 쓸 때)")]
        public Transform HangarPoint;
        [Tooltip("관전자가 SPECTATE로 갈 갑판 위치(출격 위치와 겹치지 않게)")]
        public Transform SpectatePoint;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 화면 암전을 넣는다. 비면 바로 옮긴다")]
        public ACO_ScreenFader Fader;
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 날씨를 넣는다(작전 카드·명단 글자에 날씨 이름). 비면 표시 안 함")]
        public ACO_Weather Weather;

        [Header("진행")]
        [Tooltip("로비 콘솔에서 고르기 전의 페이즈 수")]
        [Range(1, 5)] public int DefaultPhases = 3;
        [Tooltip("페이즈당 대략 걸리는 시간(분) — 작전 카드에 'ABOUT N MIN'으로 보인다")]
        public float MinutesPerPhase = 5f;
        [Tooltip("명단 칸(기체) 표시 이름(칸 순서). 비면 기체 오브젝트 이름")]
        public string[] SlotNames;
        [Tooltip("명단의 절반 이상이 READY면 이 시간(초) 뒤 READY 안 한 사람을 명단에서 빼고 출격 카운트다운에 들어간다")]
        public float ReadyCountdown = 30f;
        [Tooltip("머리를 따라오는 안내 글자 — 자동 시작 카운트다운을 어디서든 볼 수 있게. Bake가 넣는다")]
        public ACO_ScoreHUD Hud;
        [Tooltip("명단 전원이 READY면 이 시간(초) 뒤 출격한다. 그동안 리롤·페이즈 변경을 잠근다(READY를 풀거나 새로 들어오면 취소)")]
        public float AllReadyDelay = 10f;
        [Tooltip("시작을 요청하고 미션이 RUNNING이 되기를 기다리는 최대 시간(초). 그동안 READY·리롤을 잠근다")]
        public float StartTimeout = 45f;
        [Tooltip("미션 중 격추·탈출한 뒤 격납고로 옮기기까지의 시간(초)")]
        public float ShotDownReturnDelay = 5f;
        [Tooltip("내린 기체가 보관 장소 밖에 이 시간(초) 비어 있으면 보관 장소로 되돌린다")]
        public float IdleReturnTime = 30f;
        [Tooltip("보관 장소(원래 위치)에서 이 거리(m) 안이면 보관 중으로 본다")]
        public float HomeTolerance = 50f;
        [Tooltip("미션이 끝나고 브리핑실로 옮기기까지의 시간(초) — 결과 안내를 볼 시간")]
        public float ReturnDelay = 8f;

        [Header("지형 (생성기의 육각 지형)")]
        [Tooltip("지형 리롤 사이 최소 간격(초) — 리롤마다 지형을 세우고 병력을 다시 미리 배치하므로 넉넉히")]
        public float RerollCooldown = 30f;
        [Tooltip("미션이 끝나고 참가자 기체가 모두 내리면 다음 브리핑을 위해 지형을 새로 만든다")]
        public bool NewTerrainAfterMission = true;
        [Tooltip("지형 프리셋 표시 이름(ACO_HexTerrain.PRESET_* 순서)")]
        public string[] TerrainNames = new string[] {
            "BIG ISLAND", "ARCHIPELAGO", "TWIN ISLANDS", "ATOLL", "ISLAND CHAIN", "PLATEAU", "MOUNTAIN RANGE", "CANYON",
            "COASTLINE", "VOLCANO", "REEF ISLANDS", "BASIN" };

        [Header("표시 (프리팹 빌더가 채운다)")]
        [Tooltip("명단·준비·상태(격납고, 옛 콘솔)")]
        public TextMeshProUGUI[] StatusTexts;
        [Tooltip("작전 콘솔 상태 배너: 큰 상태 + 내 다음 할 일 + 거절 안내")]
        public TextMeshProUGUI[] BannerTexts;
        [Tooltip("작전 카드: 페이즈 수(큰 숫자)")]
        public TextMeshProUGUI[] PhaseTexts;
        [Tooltip("작전 카드: 난이도 아이콘(병아리 → 왕관 쓴 독수리 — Bake가 넣는다)")]
        public UnityEngine.UI.Image[] PhaseIcons;
        [Tooltip("페이즈 수별 아이콘(1~5, Bake가 넣는다)")]
        public Sprite[] PhaseLevelSprites;
        [Tooltip("페이즈 수별 색(1~5) — 숫자·아이콘·난이도 글자")]
        public Color[] PhaseLevelColors = new Color[] {
            new Color(0.4f, 1f, 0.5f, 1f), new Color(0.8f, 1f, 0.35f, 1f), new Color(1f, 0.82f, 0.3f, 1f), new Color(1f, 0.52f, 0.2f, 1f), new Color(1f, 0.25f, 0.2f, 1f) };
        [Tooltip("페이즈 수별 난이도 이름(1~5)")]
        public string[] PhaseLevelNames = new string[] { "EASY", "NORMAL", "HARD", "VERY HARD", "ACE" };

        [Header("번역 (6-166)")]
        [Tooltip("번역 장치. Bake가 넣는다. 지형 · 난이도 · 날씨 이름도 표(flow.terrain/level/wx.<번호>)에 있으면 표의 것을 쓴다")]
        public ACO_Localization Loc;
        [Tooltip("작전 카드: 예상 시간·바꾼 사람")]
        public TextMeshProUGUI[] PhaseInfoTexts;
        [Tooltip("작전 카드: 지형 이름·바꾼 사람")]
        public TextMeshProUGUI[] TerrainTexts;

        [Header("명단 칸 카드 색")]
        public Color SlotOpenColor = new Color(0.05f, 0.1f, 0.08f, 1f);
        public Color SlotTakenColor = new Color(0.08f, 0.2f, 0.12f, 1f);
        public Color SlotMineColor = new Color(0.32f, 0.26f, 0.05f, 1f);
        public Color SlotReadyColor = new Color(0.1f, 0.42f, 0.18f, 1f);
        public Color SlotAirborneColor = new Color(0.07f, 0.24f, 0.4f, 1f);
        [Tooltip("JOIN/READY/LAUNCH/REROLL 버튼(빌드 시 Bake가 씬에서 모은다). 상태에 맞게 글자를 바꾸고, 지금 누를 수 없으면 회색으로 칠한다")]
        public ACO_FlowButton[] Buttons;
        [Tooltip("기체 형식 스위치(Aircraft와 같은 칸 — Bake가 넣는다, 6-343)")]
        public ACO_AirframeVariant[] Airframes;
        [Tooltip("콜사인(TAC 네임) — 명단 칸 카드 · 출격 명단에 보인다(Bake가 넣는다)")]
        public ACO_TacName TacNames;
        [Tooltip("페이즈 수 버튼(빌드 시 Bake가 모은다). 고른 수는 밝게, 바꿀 수 없을 때(미션 중·출격 카운트다운)는 회색")]
        public ACO_MissionStartButton[] PhaseButtons;
        [Tooltip("출격 카운트다운 때 패널 위에 덮어 띄우는 판(빌드 시 Bake가 콘솔·격납고 패널마다 만들고 모은다)")]
        public GameObject[] CountdownOverlays;
        [Tooltip("카운트다운 판의 큰 글자(CountdownOverlays와 같은 순서)")]
        public TextMeshProUGUI[] CountdownTexts;
        [Tooltip("기체 선택 창(6-375 — 콘솔마다 하나, Bake가 모은다. 로컬: 연 사람 화면에만)")]
        public GameObject[] AirframePickers;
        [Tooltip("기체 선택 창 제목(AirframePickers와 같은 순서)")]
        public TextMeshProUGUI[] AirframePickTitles;
        [Tooltip("기체 선택 창에서 지금 형식 카드 배경")]
        public Color PickCurrentColor = new Color(0.32f, 0.26f, 0.05f, 1f);
        [Tooltip("로드아웃 상점(격납고 · 브리핑실 — Bake가 넣는다). 명단 카드 기체 버튼이 기종 탭을 연다(2026-11-28)")]
        public ACO_Shop[] Shops;

        [Header("소리 (선택)")]
        [Tooltip("모두 READY해 출격 카운트다운이 시작되는 순간 한 번(모든 클라이언트 각자). 2D 권장")]
        public AudioSource AllReadySound;
        [Tooltip("출격 카운트다운 마지막 TickSeconds초 동안 초마다(선택)")]
        public AudioSource CountdownTickSound;
        public int TickSeconds = 5;

        [UdonSynced] private int[] _roster = new int[0];   // 칸별 playerId, -1 = 빈 칸
        [UdonSynced] private int _readyMask;
        [UdonSynced] private int _phases = 3;
        [UdonSynced] private int _startingMs;      // 시작을 요청한 서버 시각(0 = 시작 중 아님)
        [UdonSynced] private int _countdownEndMs;  // 준비 카운트다운이 끝나는 서버 시각(0 = 없음)
        [UdonSynced] private int _launchEndMs;     // 전원 준비 → 출격 카운트다운이 끝나는 서버 시각(0 = 없음). 그동안 리롤·페이즈 잠금
        [UdonSynced] private int _lastRerollMs;    // 마지막 리롤 서버 시각(0 = 없음)
        [UdonSynced] private bool _terrainPending; // 미션이 끝났고, 모두 내리면 지형을 새로 만든다
        [UdonSynced] private int _expectedSeed;    // 마지막으로 요청한 새 지형 씨앗(0 = 지금 지형) — 미리 배치가 이 지형에 놓여야 준비 완료
        [UdonSynced] private int _phasesBy = -1;   // 페이즈를 마지막으로 바꾼 playerId(-1 = 기본값)
        [UdonSynced] private bool _freeFlight;
        [UdonSynced] private int _freeFlightChangedMs;   // 모드를 마지막으로 바꾼 서버 시각(0 = 없음)
        [UdonSynced] private int _terrainBy = -1;  // 지형을 마지막으로 바꾼 playerId(-1 = 자동)

        private bool _wasRunning;
        private float _pollTimer;
        private ACO_HexTerrain _terrain;
        private float _returnAt = -1f;          // 미션이 끝나 브리핑실로 옮길 시각(로컬)
        private float _shotDownReturnAt = -1f;  // 격추·탈출 뒤 격납고로 옮길 시각(로컬)
        private int _pilotedSlot = -1;          // 지난 확인 때 내가 조종하던 참가자 기체(로컬)
        private float _previewRequestAt = -1000f; // 오너가 마지막으로 미리 배치를 요청한 시각(로컬, 다시 요청 간격)
        private string _message = "";      // 안내 한 줄의 번역 키("" = 없음)
        private string _messageEn = "";
        private string _messageArg = "";
        private float _messageTime;
        private int _seenLaunchEndMs;      // 출격 카운트다운 시작 감지(로컬) — 늦게 들어온 사람은 소리 없이
        private bool _launchSeenInit;
        private int _lastCountdownSec = -1;

        // 기체별(로컬)
        private Vector3[] _homePos;
        private float[] _idleTime;
        private float[] _kickAt;   // 슬롯마다 승객 강제 하차를 보낸 시각(6-343 — 한 번만)

        // 출격 진행
        private int _launchSlot = -1;
        private int _launchTries;

        void Start()
        {
            if (Aircraft == null) { Aircraft = new SaccEntity[0]; }
            int n = SlotCount();
            _homePos = new Vector3[n];
            _idleTime = new float[n];
            _kickAt = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (!Aircraft[i]) { continue; }
                _homePos[i] = Aircraft[i].transform.position;
                // 파일럿 좌석은 눌러서 탈 수 없게 한다 — LAUNCH(좌석의 Interact를 직접 부른다)로만 탄다. 관전자 탑승 차단.
                // 좌석은 SAV가 모은 목록(VehicleSeats)을 쓴다 — GetComponentsInChildren<U# 타입>은 자식에 프로그램이 빠진 UdonBehaviour가 있으면
                // 예외로 이 스크립트 전체가 멈춘다(기체 모델에 딸려 온 빈 UdonBehaviour 등). Init은 여러 번 불러도 한 번만 초기화한다.
                Aircraft[i].Init();
                SaccVehicleSeat[] seats = Aircraft[i].VehicleSeats;
                if (seats == null) { continue; }
                for (int k = 0; k < seats.Length; k++)
                {
                    if (seats[k] && seats[k].IsPilotSeat) { seats[k].DisableInteractive = true; }
                }
            }
            if (Manager)
            {
                // 명단을 거치지 않는 시작(관리자를 눌러 시작)을 끈다.
                Manager.AllowInteract = false;
                Manager.DisableInteractive = true;
                if (Manager.Generator)
                {
                    // 지형은 브리핑 리롤과 미션 뒤 갱신으로만 바꾼다(생성기는 미션 시작 때 지형을 다시 만들지 않는다 — 6-188).
                    if (Manager.Generator.HexTerrain) { _terrain = Manager.Generator.HexTerrain; }
                }
            }
            EnsureRoster();
            if (Networking.IsOwner(gameObject)) { _phases = Mathf.Clamp(DefaultPhases, 1, 5); }
            _wasRunning = IsRunning();
            // 월드를 연 사람(오너)이 첫 지형에 병력을 미리 배치한다(작전 테이블 브리핑용). 지형이 먼저 세워지도록 조금 뒤에.
            // 그동안과 그 뒤 RerollCooldown 동안은 리롤을 받지 않는다(리롤 쿨타임을 지금부터 센다).
            if (Networking.IsOwner(gameObject) && !_wasRunning)
            {
                _lastRerollMs = Now();
                if (_lastRerollMs == 0) { _lastRerollMs = 1; }
                RequestSerialization();
                _previewRequestAt = Time.time;
                SendCustomEventDelayedSeconds(nameof(_InitialPreview), 3f);
            }
            Refresh();
        }

        private int SlotCount() { return Mathf.Min(Aircraft != null ? Aircraft.Length : 0, MAX_SLOTS); }

        public bool IsFreeFlight() { return _freeFlight; }

        [Tooltip("자유 비행을 다시 바꾸기까지 기다리는 시간(초) — 병력 철수·지형 생성이 겹치지 않게")]
        public float FreeFlightCooldown = 10f;
        [Tooltip("자유 비행을 끈 뒤 이 시간(초) 동안은 내린 기체를 기다리지 않고 바로 회수한다")]
        public float FreeFlightRecallTime = 20f;
        private float _recallUntil = -1f;

        private int FreeFlightCooldownLeft()
        {
            if (_freeFlightChangedMs == 0) { return 0; }
            float left = FreeFlightCooldown - (Now() - _freeFlightChangedMs) * 0.001f;
            return left > 0f ? Mathf.CeilToInt(left) : 0;
        }

        // 그룹 인스턴스처럼 오너가 없거나 오너가 나갔으면 마스터가 맡는다
        private bool MayChangeFreeFlight(VRCPlayerApi p)
        {
            if (!Utilities.IsValid(p)) { return false; }
            VRCPlayerApi owner = Networking.InstanceOwner;
            return Utilities.IsValid(owner) ? p.playerId == owner.playerId : p.isMaster;
        }

        // 버튼에 적는 이름: 바꿀 수 있는 사람(인스턴스 오너, 없으면 마스터)
        private string FreeFlightController()
        {
            VRCPlayerApi owner = Networking.InstanceOwner;
            if (!Utilities.IsValid(owner)) { owner = Networking.Master; }
            if (!Utilities.IsValid(owner)) { return ""; }
            string name = owner.displayName;
            return name.Length > 16 ? name.Substring(0, 16) : name;
        }

        [NetworkCallable]
        public void NetToggleFreeFlight()
        {
            if (!MayChangeFreeFlight(NetworkCalling.CallingPlayer) || IsBusy() || IsLaunchCountdown() || FreeFlightCooldownLeft() > 0) { return; }
            _freeFlight = !_freeFlight;
            _freeFlightChangedMs = Now();
            if (_freeFlightChangedMs == 0) { _freeFlightChangedMs = 1; }
            _readyMask = 0;
            _countdownEndMs = 0;
            if (!_freeFlight)
            {
                // 미션이 끝날 때와 같다: 모두 내리면 새 지형 + 미리 배치(NewTerrainAfterMission과 상관없이)
                _terrainPending = _terrain != null;
                if (!_terrainPending) { _previewRequestAt = -100f; }
            }
            Publish();
            if (_freeFlight && Manager && Manager.Generator) { Manager.Generator.RequestClearAll(); }
        }

        // 켜고 끌 때 모든 클라이언트: 조종석을 눌러 탈 수 있게 하고, 내려도 사양을 남긴다
        private void ApplyFreeFlight()
        {
            if (_freeFlight == _appliedFreeFlight) { return; }
            _appliedFreeFlight = _freeFlight;
            if (!_freeFlight)
            {
                // 모든 클라이언트: 미션이 끝날 때처럼 내려서 돌아가고 기체를 바로 회수한다
                _returnAt = Time.time;
                _shotDownReturnAt = -1f;
                _recallUntil = Time.time + FreeFlightRecallTime;
            }
            if (Progress) { Progress.FreeFlight = _freeFlight; }
            for (int i = 0; i < SlotCount(); i++)
            {
                if (!Aircraft[i] || Aircraft[i].VehicleSeats == null) { continue; }
                SaccVehicleSeat[] seats = Aircraft[i].VehicleSeats;
                for (int k = 0; k < seats.Length; k++)
                {
                    if (seats[k] && seats[k].IsPilotSeat) { seats[k].DisableInteractive = !_freeFlight; }
                }
            }
        }

        private void EnsureRoster()
        {
            int n = SlotCount();
            if (_roster != null && _roster.Length == n) { return; }
            int[] old = _roster;
            _roster = new int[n];
            for (int i = 0; i < n; i++) { _roster[i] = old != null && i < old.Length ? old[i] : -1; }
        }

        private int Now() { return Networking.GetServerTimeInMilliseconds(); }

        private bool IsRunning() { return Manager != null && Manager.GetState() == ACO_MissionManager.STATE_RUNNING; }

        /// 시작을 요청했고 아직 RUNNING이 되지 않았다(StartTimeout 안).
        private bool IsStarting() { return _startingMs != 0 && Now() - _startingMs < Mathf.RoundToInt(StartTimeout * 1000f); }

        /// 미션 전 조작(READY·리롤·페이즈)을 받지 않는 상태.
        private bool IsBusy() { return IsRunning() || IsStarting(); }

        /// 전원 준비 출격 카운트다운 중(리롤·페이즈 변경 잠금).
        private bool IsLaunchCountdown() { return _launchEndMs != 0; }

        /// 격납고(무장 변경·해금 구매)와 상점(강화 구매)이 본다: 출격 카운트다운·시작 중엔 잠근다.
        public bool IsLoadoutLocked() { return IsLaunchCountdown() || IsStarting(); }

        /// 브리핑 준비 완료: 지형이 다 세워지고 그 위에 미리 배치가 끝났다(그리고 마지막으로 요청한 새 지형이다 — 리롤 직후 동기화가 늦게 와도
        /// 옛 배치를 준비 완료로 보지 않게). 생성기가 없으면 늘 준비 완료.
        private bool IsBriefingReady()
        {
            if (!Manager || !Manager.Generator) { return true; }
            if (_freeFlight) { return !_terrain || _terrain.GetBuiltPreset() >= 0; }   // 자유 비행엔 병력이 없다
            ACO_MissionGenerator gen = Manager.Generator;
            if (!gen.IsPreviewReady()) { return false; }
            if (_expectedSeed != 0 && gen.GetPreviewSeed() != _expectedSeed) { return false; }
            return !_terrain || _terrain.GetBuiltPreset() >= 0;
        }

        private bool AnyAircraftOccupied()
        {
            for (int i = 0; i < SlotCount(); i++) { if (Aircraft[i] && Aircraft[i].Occupied) { return true; } }
            return false;
        }

        // ───────────── 조회 ─────────────

        /// 출격 명단에 든 인원(동기화 값 — 잠수함 페이즈의 일제 발사 발 수).
        public int GetRosterCount()
        {
            if (_roster == null) { return 0; }
            int n = 0;
            for (int i = 0; i < _roster.Length; i++) { if (_roster[i] >= 0) { n++; } }
            return n;
        }

        public int GetSlotOf(int playerId)
        {
            if (_roster == null) { return -1; }
            for (int i = 0; i < _roster.Length; i++) { if (_roster[i] == playerId) { return i; } }
            return -1;
        }

        public int LocalSlot()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            return Utilities.IsValid(me) ? GetSlotOf(me.playerId) : -1;
        }

        public bool IsLocalParticipant() { return LocalSlot() >= 0; }

        /// 이 기체의 칸 번호, 없으면 -1.
        public int GetSlotOfAircraft(SaccEntity e)
        {
            if (e == null) { return -1; }
            for (int i = 0; i < SlotCount(); i++) { if (Aircraft[i] == e) { return i; } }
            return -1;
        }

        /// 칸 이름 + 명단의 참가자(관전 패널).
        public string GetSlotLabel(int k)
        {
            string player = _roster != null && k >= 0 && k < _roster.Length ? PlayerName(_roster[k]) : "";
            string type = AirframeLabel(k);   // 기체 형식 스위치가 있으면 지금 형식(F/A-18E · F/A-18F — 6-343)
            string name = type.Length > 0 ? type : SlotName(k);
            return player.Length > 0 ? name + "  " + player : name;
        }

        /// 슬롯 이름만(기체 형식 또는 슬롯 이름 — 명단 참가자 없이). 아래 줄에 조종사를 따로 쓰는 곳(CIC 고글 관전 탭)용.
        public string GetSlotTypeLabel(int k)
        {
            string type = AirframeLabel(k);
            return type.Length > 0 ? type : SlotName(k);
        }

        public int GetSelectedPhases() { return _phases; }

        // ───────────── 버튼 (ACO_FlowButton, ACO_MissionStartButton) ─────────────

        /// 버튼이 부른다. 받아들였으면 true(버튼이 결정음), 조건이 안 맞아 안내만 띄웠으면 false(거절음).
        public bool ButtonAction(int action) { return ButtonActionSlot(action, -1); }

        /// slot = 명단 칸 카드의 칸 번호(ACTION_JOIN_SLOT), 다른 동작은 -1.
        public bool ButtonActionSlot(int action, int slot)
        {
            // 내 행동·LEAVE는 해당 동작으로 바꿔 아래에서 처리한다(U#은 재귀 호출이 안전하지 않다)
            if (action == ACTION_PRIMARY)
            {
                if (LocalSlot() < 0) { action = IsRunning() && !HasOpenSlot() ? ACTION_LAUNCH : ACTION_TOGGLE_JOIN; }   // 빈 칸 없는 미션 중 = 관전
                else { action = IsBusy() || _freeFlight ? ACTION_LAUNCH : ACTION_TOGGLE_READY; }
            }
            else if (action == ACTION_LEAVE)
            {
                if (LocalSlot() < 0) { return Deny("flow.msg.notonroster", "YOU ARE NOT ON THE ROSTER"); }
                action = ACTION_TOGGLE_JOIN;
            }
            if (action == ACTION_FREE_FLIGHT)
            {
                if (!MayChangeFreeFlight(Networking.LocalPlayer)) { return Deny("flow.msg.ffowner", "ONLY THE INSTANCE OWNER CAN CHANGE FREE FLIGHT MODE"); }
                if (IsBusy()) { return Deny("flow.msg.inprogress", "MISSION IN PROGRESS"); }
                if (IsLaunchCountdown()) { return Deny("flow.msg.cancelreadyfirst", "ALL READY - CANCEL READY FIRST"); }
                int wait = FreeFlightCooldownLeft();
                if (wait > 0) { return Deny1("flow.msg.ffwait", "FREE FLIGHT CAN BE CHANGED IN {0}s", wait.ToString()); }
                SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetToggleFreeFlight));
                return true;
            }
            if (action == ACTION_AIRFRAME_CLOSE)
            {
                ClosePicker();
                return true;
            }
            if (action == ACTION_AIRFRAME_PICK)
            {
                // 기체 선택 창 카드(6-375): slot = 형식 번호. 창을 연 칸에 같은 조건을 다시 확인하고 바꾼 뒤 닫는다
                int k = _pickSlot;
                if (!AirframeAllowed(k)) { ClosePicker(); return false; }
                if (slot == Airframes[k].CurrentType()) { ClosePicker(); return true; }
                bool changed = Airframes[k].RequestSet(slot);
                ClosePicker();
                return changed;
            }
            if (action == ACTION_AIRFRAME)
            {
                // 기체 형식(6-343 · 6-375 → 2026-11-28): 누르면 로드아웃 패널의 기종 탭을 연다(선택 창 팝업은 없앴다 — 고르기 · 구매는 기종 탭에서). 로컬
                if (!AirframeAllowed(slot)) { return false; }
                if (Shops != null)
                {
                    for (int i = 0; i < Shops.Length; i++) { if (Shops[i]) { Shops[i].OpenAircraftTab(); } }
                }
                SetMessage1("flow.msg.pickinloadout", "PICK THE AIRCRAFT TYPE IN THE AIRCRAFT TAB ON THE LOADOUT PANEL", "");
                return true;
            }
            if (action == ACTION_PHASES_DOWN || action == ACTION_PHASES_UP)
            {
                int want = _phases + (action == ACTION_PHASES_UP ? 1 : -1);
                if (want < 1) { return Deny("flow.msg.minphase", "MINIMUM 1 PHASE"); }
                if (want > 5) { return Deny("flow.msg.maxphase", "MAXIMUM 5 PHASES"); }
                return RequestPhases(want);
            }
            if (action == ACTION_JOIN_SLOT)
            {
                if (slot < 0 || slot >= SlotCount()) { return false; }
                EnsureRoster();
                int mine = LocalSlot();
                if (mine == slot) { return Deny("flow.msg.yourslot", "THIS IS YOUR SLOT - PRESS LEAVE TO EXIT THE ROSTER"); }
                // 출격한 F형 뒷자리 탑승(6-344): 좌석에 앉아 있지 않은 사람 누구나
                if (IsSortiedTwoSeat(slot)) { return RequestBoardRear(slot); }
                if (_roster[slot] >= 0) { return Deny("flow.msg.slottaken", "SLOT TAKEN - PICK AN OPEN SLOT"); }
                if (IsLaunchCountdown()) { return Deny("flow.msg.rosterlocked", "ALL READY - LAUNCH COUNTDOWN, ROSTER LOCKED"); }
                if (Aircraft[slot] && Aircraft[slot].Occupied) { return Deny("flow.msg.thatinuse", "THAT AIRCRAFT IS STILL IN USE"); }
                if (mine >= 0)
                {
                    if (IsBusy()) { return Deny("flow.msg.slotslocked", "MISSION IN PROGRESS - SLOTS LOCKED"); }
                    if (Aircraft[mine] && Aircraft[mine].Occupied) { return Deny("flow.msg.landtochange", "LAND AND EXIT BEFORE CHANGING SLOTS"); }
                }
                if (IsLocalRearPassenger()) { return Deny("flow.msg.rearjoin", "GET OUT OF THE REAR SEAT BEFORE JOINING THE ROSTER"); }
                SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetJoinSlot), slot);
                return true;
            }
            if (action == ACTION_TOGGLE_JOIN)
            {
                int k = LocalSlot();
                if (k >= 0 && k < SlotCount() && Aircraft[k] && Aircraft[k].Piloting) { return Deny("flow.msg.landtoleave", "LAND AND EXIT BEFORE LEAVING THE ROSTER"); }
                if (k < 0 && IsLaunchCountdown()) { return Deny("flow.msg.rosterlocked", "ALL READY - LAUNCH COUNTDOWN, ROSTER LOCKED"); }
                if (k < 0 && !HasOpenSlot()) { return Deny("flow.msg.fullspectate", "ROSTER FULL - YOU CAN SPECTATE"); }
                if (k < 0 && IsLocalRearPassenger()) { return Deny("flow.msg.rearjoin", "GET OUT OF THE REAR SEAT BEFORE JOINING THE ROSTER"); }
                SendCustomNetworkEvent(NetworkEventTarget.Owner, k >= 0 ? nameof(NetLeave) : nameof(NetJoin));
                return true;
            }
            if (action == ACTION_TOGGLE_READY)
            {
                if (!IsLocalParticipant()) { return Deny("flow.msg.joinfirst", "JOIN THE ROSTER FIRST"); }
                if (_freeFlight) { return Deny("flow.msg.ffnomission", "FREE FLIGHT MODE - NO MISSIONS, PRESS LAUNCH"); }
                if (IsStarting()) { return Deny("flow.msg.starting", "MISSION STARTING..."); }
                if (IsRunning()) { return Deny("flow.msg.uselaunch", "MISSION IN PROGRESS - USE LAUNCH"); }
                if (AnyAircraftOccupied()) { return Deny("flow.msg.waitland", "WAIT UNTIL ALL AIRCRAFT HAVE LANDED"); }
                bool readyNow = (_readyMask & (1 << LocalSlot())) != 0;
                if (readyNow && IsLaunchCountdown()) { return Deny("flow.msg.readylocked", "ALL READY - LAUNCH COUNTDOWN, READY LOCKED"); }
                if (!readyNow && !IsBriefingReady()) { return Deny("flow.msg.preparingwait", "PREPARING TERRAIN AND ENEMY FORCES - PLEASE WAIT"); }
                SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetToggleReady));
                return true;
            }
            if (action == ACTION_REROLL)
            {
                if (!IsLocalParticipant()) { return Deny("flow.msg.joinfirst", "JOIN THE ROSTER FIRST"); }
                if (IsBusy()) { return Deny("flow.msg.inprogress", "MISSION IN PROGRESS"); }
                if (IsLaunchCountdown()) { return Deny("flow.msg.terrainlocked", "ALL READY - TERRAIN LOCKED (CANCEL READY TO CHANGE)"); }
                if (AnyAircraftOccupied()) { return Deny("flow.msg.waitland", "WAIT UNTIL ALL AIRCRAFT HAVE LANDED"); }
                if (!_terrain) { return false; }
                if (!IsBriefingReady()) { return Deny("flow.msg.generatingwait", "TERRAIN GENERATING - PLEASE WAIT"); }
                int left = RerollCooldownLeft();
                if (left > 0) { return Deny1("flow.msg.rerollwait", "NEW TERRAIN AVAILABLE IN {0}s", left.ToString()); }
                SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetReroll));
                return true;
            }
            if (action == ACTION_LAUNCH)
            {
                // 미션 중 명단 밖이면 관전(갑판으로)
                if (!IsLocalParticipant())
                {
                    if (IsRunning() && SpectatePoint) { TeleportLocal(SpectatePoint); return true; }
                    return Deny("flow.msg.joinfirst", "JOIN THE ROSTER FIRST");
                }
                if (IsStarting()) { return Deny("flow.msg.starting", "MISSION STARTING..."); }
                if (!IsRunning() && !_freeFlight) { return Deny("flow.msg.notstarted", "MISSION NOT STARTED - PRESS READY"); }
                return LaunchLocal();
            }
            return false;
        }

        /// 페이즈 버튼이 부른다. 받아들였으면 true.
        public bool RequestPhases(int phases)
        {
            if (IsBusy()) { return Deny("flow.msg.inprogress", "MISSION IN PROGRESS"); }
            if (IsLaunchCountdown()) { return Deny("flow.msg.phaseslocked", "ALL READY - PHASES LOCKED (CANCEL READY TO CHANGE)"); }
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetSetPhases), Mathf.Clamp(phases, 1, 5));
            return true;
        }

        /// 거절 안내(빨간 한 줄)를 띄우고 false. 문장은 번역 표 키로 들고 있다가 그릴 때 지금 언어로 만든다(6-166).
        private bool Deny(string key, string english) { return Deny1(key, english, ""); }

        private bool Deny1(string key, string english, string arg)
        {
            SetMessage1(key, english, arg);
            return false;
        }

        private bool HasOpenSlot()
        {
            if (_roster == null) { return SlotCount() > 0; }
            for (int i = 0; i < _roster.Length; i++) { if (_roster[i] < 0) { return true; } }
            return false;
        }

        private int RerollCooldownLeft()
        {
            if (_lastRerollMs == 0) { return 0; }
            int left = Mathf.RoundToInt(RerollCooldown * 1000f) - (Now() - _lastRerollMs);
            return left > 0 ? Mathf.CeilToInt(left / 1000f) : 0;
        }

        // ───────────── 오너 ─────────────

        /// 빈 칸 중 기체가 비어 있는 칸을 먼저 준다(명단에서 빠진 사람이 아직 그 기체를 타고 있을 수 있다).
        [NetworkCallable]
        public void NetJoin()
        {
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(p)) { return; }
            EnsureRoster();
            if (GetSlotOf(p.playerId) >= 0 || _launchEndMs != 0) { return; }   // 출격 카운트다운 중엔 새로 못 들어온다
            int slot = -1;
            for (int i = 0; i < _roster.Length; i++)
            {
                if (_roster[i] >= 0) { continue; }
                if (Aircraft[i] && Aircraft[i].Occupied) { if (slot < 0) { slot = i; } continue; }
                slot = i;
                break;
            }
            if (slot < 0) { return; }
            _roster[slot] = p.playerId;
            Publish();
            EvaluateReady();
        }

        /// 그 칸으로 참가한다. 이미 명단이면 칸을 바꾼다(미션 전, 기체에서 내린 뒤 — 준비는 풀린다).
        [NetworkCallable]
        public void NetJoinSlot(int slot)
        {
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(p)) { return; }
            EnsureRoster();
            if (slot < 0 || slot >= _roster.Length || _roster[slot] >= 0 || _launchEndMs != 0) { return; }
            if (Aircraft[slot] && Aircraft[slot].Occupied) { return; }
            int old = GetSlotOf(p.playerId);
            if (old >= 0)
            {
                if (IsBusy() || (Aircraft[old] && Aircraft[old].Occupied)) { return; }
                _roster[old] = -1;
                _readyMask &= ~(1 << old);
            }
            _roster[slot] = p.playerId;
            Publish();
            EvaluateReady();
        }

        [NetworkCallable]
        public void NetLeave()
        {
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            if (Utilities.IsValid(p)) { RemovePlayer(p.playerId); }
        }

        [NetworkCallable]
        public void NetToggleReady()
        {
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(p) || IsBusy() || AnyAircraftOccupied()) { return; }
            int k = GetSlotOf(p.playerId);
            if (k < 0) { return; }
            bool turningOn = (_readyMask & (1 << k)) == 0;
            if (turningOn && !IsBriefingReady()) { return; }   // 준비는 브리핑 준비가 끝난 뒤에만
            if (!turningOn && _launchEndMs != 0) { return; }    // 출격 카운트다운 중엔 해제하지 못한다
            _readyMask ^= 1 << k;
            Publish();
            EvaluateReady();
        }

        /// 명단에 있는 사람만, 미션 전에만, 참가자 기체가 모두 내린 뒤, RerollCooldown 간격으로. 리롤하면 준비·카운트다운이 풀린다.
        [NetworkCallable]
        public void NetReroll()
        {
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(p) || !_terrain || IsBusy() || IsLaunchCountdown() || AnyAircraftOccupied() || GetSlotOf(p.playerId) < 0) { return; }
            if (RerollCooldownLeft() > 0 || !IsBriefingReady()) { return; }
            _lastRerollMs = Now();
            _terrainPending = false;
            _readyMask = 0;
            _countdownEndMs = 0;
            _terrainBy = p.playerId;
            Publish();
            NewTerrainAndPreview();
        }

        /// 디버그 패널: 정한 씨앗으로 새 지형 + 미리 배치(리롤과 같은 흐름 — 명단·리롤 대기 시간은 보지 않는다). 막히면 이유, 보냈으면 "".
        public string DebugRequestTerrain(int seed)
        {
            if (!_terrain) { return "NO TERRAIN"; }
            if (IsBusy()) { return "MISSION IN PROGRESS"; }
            if (IsLaunchCountdown()) { return "ALL READY - TERRAIN LOCKED"; }
            if (AnyAircraftOccupied()) { return "WAIT UNTIL ALL AIRCRAFT HAVE LANDED"; }
            if (!IsBriefingReady()) { return "TERRAIN GENERATING - PLEASE WAIT"; }
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(NetDebugTerrain), seed);
            return "";
        }

        [NetworkCallable]
        public void NetDebugTerrain(int seed)
        {
            if (!_terrain || IsBusy() || IsLaunchCountdown() || AnyAircraftOccupied() || !IsBriefingReady()) { return; }
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            _lastRerollMs = Now();
            _terrainPending = false;
            _readyMask = 0;
            _countdownEndMs = 0;
            _terrainBy = Utilities.IsValid(p) ? p.playerId : -1;
            Publish();
            NewTerrainAndPreview(seed);
        }

        [NetworkCallable]
        public void NetSetPhases(int phases)
        {
            if (IsBusy() || IsLaunchCountdown()) { return; }
            _phases = Mathf.Clamp(phases, 1, 5);
            VRCPlayerApi p = NetworkCalling.CallingPlayer;
            _phasesBy = Utilities.IsValid(p) ? p.playerId : -1;
            Publish();
        }

        private void RemovePlayer(int playerId)
        {
            int k = GetSlotOf(playerId);
            if (k < 0) { return; }
            _roster[k] = -1;
            _readyMask &= ~(1 << k);
            Publish();
            EvaluateReady();   // 준비 안 한 사람이 나가면 나머지 전원이 준비 상태일 수 있다
        }

        /// 명단 전원이 READY면 출격 카운트다운(AllReadyDelay), 절반 이상이면 준비 카운트다운을 켠다(밑돌면 끈다).
        /// 전원 준비가 깨지면(READY 해제·새 참가자) 출격 카운트다운을 취소한다.
        private void EvaluateReady()
        {
            if (!Networking.IsOwner(gameObject) || IsBusy() || Manager == null || _freeFlight) { return; }
            int members = 0;
            int ready = 0;
            for (int i = 0; i < _roster.Length; i++)
            {
                if (_roster[i] < 0) { continue; }
                members++;
                if ((_readyMask & (1 << i)) != 0) { ready++; }
            }
            // 전원 준비여도 브리핑 준비(지형·미리 배치)가 끝나야 카운트다운을 시작한다 — 끝나면 OwnerTick이 다시 부른다.
            if (members > 0 && ready == members)
            {
                if (_launchEndMs == 0 && IsBriefingReady())
                {
                    _launchEndMs = Now() + Mathf.RoundToInt(AllReadyDelay * 1000f);
                    if (_launchEndMs == 0) { _launchEndMs = 1; }
                    _countdownEndMs = 0;
                    Publish();
                }
                return;
            }
            if (_launchEndMs != 0)
            {
                _launchEndMs = 0;
                Publish();
            }

            bool countdown = members > 0 && ready > 0 && ready * 2 >= members;
            if (countdown && _countdownEndMs == 0)
            {
                _countdownEndMs = Now() + Mathf.RoundToInt(ReadyCountdown * 1000f);
                Publish();
            }
            else if (!countdown && _countdownEndMs != 0)
            {
                _countdownEndMs = 0;
                Publish();
            }
        }

        /// 준비 카운트다운이 끝났다: READY 안 한 사람을 명단에서 빼고(관전자) 남은 전원으로 출격 카운트다운에 들어간다.
        private void FinishCountdown()
        {
            _countdownEndMs = 0;
            for (int i = 0; i < _roster.Length; i++)
            {
                if (_roster[i] >= 0 && (_readyMask & (1 << i)) == 0) { _roster[i] = -1; }
            }
            Publish();
            EvaluateReady();
        }

        /// 미션을 요청하고 일제 출격을 알린다. RUNNING이 될 때까지 "시작 중"으로 잠근다.
        private void StartMission()
        {
            _readyMask = 0;
            _countdownEndMs = 0;
            _launchEndMs = 0;
            _terrainPending = false;
            _startingMs = Now();
            if (_startingMs == 0) { _startingMs = 1; }
            Publish();
            Manager.RequestStartMissionPhases(_phases);
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLaunchAll));
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (Networking.IsOwner(gameObject) && player != null) { RemovePlayer(player.playerId); }
        }

        private void Publish()
        {
            RequestSerialization();
            Refresh();
        }

        public override void OnDeserialization()
        {
            Refresh();
        }

        // ───────────── 출격 (내 화면) ─────────────

        [NetworkCallable]
        public void NetLaunchAll()
        {
            if (IsLocalParticipant()) { LaunchLocal(); }
        }

        /// 내 칸 기체를 갑판으로 옮겨 탄다: 오너 가져오기 → (SAV가 오너를 알아챈 뒤) 순간이동 → 조종석.
        private bool LaunchLocal()
        {
            int k = LocalSlot();
            if (k < 0 || k >= SlotCount()) { return false; }
            SaccEntity e = Aircraft[k];
            if (!e) { return false; }
            if (e.Piloting) { return Deny("flow.msg.inflight", "ALREADY IN FLIGHT"); }
            if (e.dead) { return Deny("flow.msg.respawning", "AIRCRAFT RESPAWNING - TRY AGAIN SHORTLY"); }
            if (e.Occupied) { return Deny("flow.msg.inuse", "AIRCRAFT IN USE"); }
            if (DeckPoints == null || k >= DeckPoints.Length || !DeckPoints[k]) { return Deny1("flow.msg.nodeck", "NO DECK POINT FOR SLOT {0}", (k + 1).ToString()); }

            _launchSlot = k;
            _launchTries = 0;
            _shotDownReturnAt = -1f;
            SetMessage("");
            // 화면이 어두워진 뒤에 기체를 옮기고 태운다(암전 유지 시간 안에 끝난다).
            if (Fader)
            {
                Fader.Fade();
                SendCustomEventDelayedSeconds(nameof(_LaunchBegin), Fader.FadeOutTime);
            }
            else { _LaunchBegin(); }
            return true;
        }

        public void _LaunchBegin()
        {
            if (_launchSlot < 0) { return; }
            SaccEntity e = Aircraft[_launchSlot];
            if (!e) { _launchSlot = -1; return; }
            if (!Networking.IsOwner(e.gameObject)) { Networking.SetOwner(Networking.LocalPlayer, e.gameObject); }
            SendCustomEventDelayedFrames(nameof(_LaunchMove), 2);
        }

        public void _LaunchMove()
        {
            if (_launchSlot < 0) { return; }
            SaccEntity e = Aircraft[_launchSlot];
            if (!e || e.Occupied || e.dead) { _launchSlot = -1; return; }
            // SAV 동기화는 OnOwnershipTransferred로 갱신되는 EntityControl.IsOwner를 본다 — 그게 켜질 때까지 기다린다.
            if (!Networking.IsOwner(e.gameObject) || !e.IsOwner)
            {
                _launchTries++;
                if (Fader) { Fader.Fade(); }   // 기다리는 동안 화면을 계속 어둡게 둔다(어두운 시간을 다시 센다)
                if (_launchTries < 60) { SendCustomEventDelayedFrames(nameof(_LaunchMove), 2); }
                else { SetMessage1("flow.msg.launchfailed", "LAUNCH FAILED - TRY AGAIN", ""); _launchSlot = -1; }
                return;
            }

            // 옮기기 전에 그 자리에서 가득 채운다(6-479): 내리고 회수(IdleReturnTime) 전에 다시 LAUNCH하거나 자유 비행(회수 없음)이면
            // 깎인 체력 · 연료 · 쓴 무장이 그대로 나왔다. 급유 드론 완료(ACO_SupportManager.NetTankerDone)와 같은 방식 — 리스폰처럼 옮기거나 엔진을 끄지 않는다.
            RefillOwned(_launchSlot);
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLaunchRearm), _launchSlot);

            Transform p = DeckPoints[_launchSlot];
            e.ShouldTeleport = true;
            e.SetNoGsFor(1f);
            e.transform.SetPositionAndRotation(p.position, p.rotation);
            Rigidbody rb = e.VehicleRigidbody;
            if (rb)
            {
                rb.position = p.position;
                rb.rotation = p.rotation;
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            e.SendEventToExtensions("SFEXT_O_VehicleTeleported");
            SendCustomEventDelayedFrames(nameof(_LaunchSeat), 2);
        }

        private const int LAUNCH_REARM_REPEATS = 12;   // SAV · ACO 무장은 보급 한 번에 10% — 급유 드론 RearmRepeats와 같다

        /// 기체 오너(이 화면)면 체력 · 연료를 최대로(동기화 값이라 오너만).
        private void RefillOwned(int slot)
        {
            if (Airframes == null || slot < 0 || slot >= Airframes.Length || !Airframes[slot]) { return; }
            SaccAirVehicle air = Airframes[slot].AirVehicle;
            if (air == null || !Networking.IsOwner(air.gameObject)) { return; }
            air.Fuel = air.FullFuel;
            air.Health = air.FullHealth;
        }

        /// LAUNCH가 옮기기 직전(모든 화면): 무장은 각 화면이 세므로 모두가 같은 횟수만큼 보급하고, 급유 · 수리 이벤트 한 번으로
        /// 저연료 · 연료 없음 · 부서짐 상태를 풀게 한다(오너가 알린다). 조종 중인 기체는 받지 않는다(출격 전 빈 기체만).
        [NetworkCallable]
        public void NetLaunchRearm(int slot)
        {
            if (Aircraft == null || slot < 0 || slot >= Aircraft.Length) { return; }
            SaccEntity e = Aircraft[slot];
            if (!e || e.Piloting || e.dead) { return; }
            RefillOwned(slot);
            e.SendEventToExtensions("SFEXT_G_ReFuel");
            e.SendEventToExtensions("SFEXT_G_RePair");
            for (int k = 0; k < LAUNCH_REARM_REPEATS; k++) { e.SendEventToExtensions("SFEXT_G_ReArm"); }
        }

        public void _LaunchSeat()
        {
            if (_launchSlot < 0) { return; }
            SaccEntity e = Aircraft[_launchSlot];
            _launchSlot = -1;
            if (!e || e.Occupied || e.VehicleSeats == null || e.PilotSeat < 0 || e.PilotSeat >= e.VehicleSeats.Length) { return; }
            SaccVehicleSeat seat = e.VehicleSeats[e.PilotSeat];
            if (seat) { seat.Interact(); }
        }

        // ───────────── 주기 처리 ─────────────

        void Update()
        {
            UpdateCountdown();
            _pollTimer -= Time.deltaTime;
            if (_pollTimer > 0f) { return; }
            _pollTimer = 0.5f;

            bool running = IsRunning();
            if (Networking.IsOwner(gameObject)) { OwnerTick(running); }

            // 미션이 끝나면 잠시 뒤 모두 브리핑실로(내 화면에서 나만 옮긴다 — 모든 클라이언트가 각자 한다).
            if (_wasRunning && !running) { _returnAt = Time.time + ReturnDelay; }
            if (running) { _returnAt = -1f; }
            if (_returnAt >= 0f && Time.time >= _returnAt)
            {
                _returnAt = -1f;
                _shotDownReturnAt = -1f;
                ReturnToBriefing();
            }
            _wasRunning = running;

            CheckShotDown(running);
            ReportLoadoutTick();
            ReturnIdleAircraft(0.5f);
            if (_message != "" && Time.time - _messageTime > MESSAGE_TIME) { _message = ""; }
            Refresh();
        }

        private void OwnerTick(bool running)
        {
            // 시작 잠금 풀기: RUNNING이 됐거나 제한 시간이 지났다.
            if (_startingMs != 0 && (running || !IsStarting()))
            {
                if (!running) { Debug.LogWarning("[ACO] 미션 시작을 기다리다 제한 시간이 지났습니다 — 다시 READY를 받습니다"); }
                _startingMs = 0;
                Publish();
            }
            // 미션이 끝나면 명단·준비를 비우고, 모두 내린 뒤 새 지형을 만들도록 예약한다.
            if (_wasRunning && !running)
            {
                EnsureRoster();
                for (int i = 0; i < _roster.Length; i++) { _roster[i] = -1; }
                _readyMask = 0;
                _countdownEndMs = 0;
                _launchEndMs = 0;
                _terrainPending = NewTerrainAfterMission && _terrain != null;
                Publish();
            }
            if (_terrainPending && !IsBusy() && !AnyAircraftOccupied())
            {
                _terrainPending = false;
                _lastRerollMs = Now();
                _terrainBy = -1;
                Publish();
                NewTerrainAndPreview();
            }
            // 출격 카운트다운이 끝났다(그동안 리롤이 잠겨 있어 브리핑 준비는 그대로다).
            if (_launchEndMs != 0 && !IsBusy() && Now() - _launchEndMs >= 0)
            {
                if (IsBriefingReady()) { StartMission(); }
                else { _launchEndMs = 0; Publish(); }
            }
            // 준비 카운트다운(끝났어도 브리핑 준비가 안 됐으면 될 때까지 기다린다)
            if (_countdownEndMs != 0 && !IsBusy() && Now() - _countdownEndMs >= 0 && IsBriefingReady()) { FinishCountdown(); }
            // 브리핑 준비가 막 끝났을 때 전원 준비면 시작
            if (!IsBusy()) { EvaluateReady(); }
            // 페일세이프: 미리 배치가 없고 생성기가 쉬고 있으면 다시 요청한다(미션 뒤 새 지형을 끈 경우, 생성기 오너가 배치 도중 나간 경우).
            if (!_freeFlight && !IsBusy() && !_terrainPending && !AnyAircraftOccupied() && Manager && Manager.Generator
                && !Manager.Generator.IsDeploying() && !IsBriefingReady() && Time.time - _previewRequestAt > 15f)
            {
                _previewRequestAt = Time.time;
                if (_terrain && _terrain.GetSeed() == 0) { NewTerrainAndPreview(); }   // 지형이 한 번도 안 만들어졌다
                else
                {
                    if (_expectedSeed != 0 && _terrain && _terrain.GetSeed() != _expectedSeed) { _expectedSeed = 0; Publish(); }
                    Manager.Generator.RequestPreviewDeploy(0);
                }
            }
            // 나간 플레이어가 남아 있으면 지운다(OnPlayerLeft를 놓친 경우 — 오너가 바뀌는 순간 등).
            for (int i = 0; i < _roster.Length; i++)
            {
                if (_roster[i] >= 0 && !Utilities.IsValid(VRCPlayerApi.GetPlayerById(_roster[i]))) { RemovePlayer(_roster[i]); }
            }
        }

        /// 미션 중 내가 조종하던 참가자 기체에서 벗어났다: 기체가 터졌거나 안전지대 밖이면(바다·공중) 잠시 뒤 HangarPoint(비면 BriefingPoint)로.
        private void CheckShotDown(bool running)
        {
            int piloted = -1;
            for (int i = 0; i < SlotCount(); i++) { if (Aircraft[i] && Aircraft[i].Piloting) { piloted = i; break; } }
            Transform back = HangarPoint != null ? HangarPoint : BriefingPoint;
            // 자유 비행: 스스로 내리면 그 자리에 둔다. 격추됐을 때만 돌아간다(바다에 남지 않게)
            if (_pilotedSlot >= 0 && piloted < 0 && (running || _freeFlight) && back != null)
            {
                SaccEntity e = Aircraft[_pilotedSlot];
                bool crashed = e != null && e.dead;
                VRCPlayerApi me = Networking.LocalPlayer;
                bool unsafeExit = Progress != null && Progress.SafeZones != null && Progress.SafeZones.Length > 0
                    && Utilities.IsValid(me) && !Progress.IsInSafeZone(me.GetPosition());
                if (crashed || (running && unsafeExit)) { _shotDownReturnAt = Time.time + ShotDownReturnDelay; }
            }
            _pilotedSlot = piloted;

            if (_shotDownReturnAt >= 0f && Time.time >= _shotDownReturnAt)
            {
                _shotDownReturnAt = -1f;
                if (piloted < 0 && back != null) { TeleportLocal(back); }
            }
        }

        /// 미션이 끝났다: 브리핑실로 — 단 걸어서 안전지대(항모·기지) 안에 있으면 그대로 둔다. 참가자 기체에 탄 사람은 안전지대 안이어도 옮긴다
        /// (내리기·옮기기는 TeleportLocal — 화면이 다 어두워진 뒤에 내린다).
        private void ReturnToBriefing()
        {
            if (!BriefingPoint) { return; }
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me)) { return; }
            bool hasZones = Progress != null && Progress.SafeZones != null && Progress.SafeZones.Length > 0;
            if (hasZones && SeatedSlot() < 0 && Progress.IsInSafeZone(me.GetPosition())) { return; }
            TeleportLocal(BriefingPoint);
        }

        private int PilotedSlot()
        {
            for (int i = 0; i < SlotCount(); i++) { if (Aircraft[i] && Aircraft[i].Piloting) { return i; } }
            return -1;
        }

        /// 내가 앉아 있는 참가자 기체(조종석 · 뒷자리 아무 좌석) — 없으면 -1(6-343).
        private int SeatedSlot()
        {
            for (int i = 0; i < SlotCount(); i++) { if (Aircraft[i] && Aircraft[i].MySeat > -1) { return i; } }
            return -1;
        }

        // ───────────── F형 뒷자리 탑승(6-344) ─────────────
        private int _boardSlot = -1;
        private float _teleportAt = -10f;

        /// 출격한 F형(조종석에 사람)인가 — 뒷자리 탑승 대상.
        private bool IsSortiedTwoSeat(int k)
        {
            return Airframes != null && k >= 0 && k < Airframes.Length && Airframes[k] && Airframes[k].IsTwoSeat()
                && k < Aircraft.Length && Aircraft[k] && Aircraft[k].Occupied && !Aircraft[k].dead;
        }

        /// 이 화면의 내가 어느 참가자 기체의 뒷자리(승객석)에 앉아 있는가.
        private bool IsLocalRearPassenger()
        {
            if (Airframes == null) { return false; }
            for (int i = 0; i < Airframes.Length; i++) { if (Airframes[i] && Airframes[i].IsLocalPassenger()) { return true; } }
            return false;
        }

        /// 지금 뒷자리 탑승 안내를 보여도 되는가 — 명단 밖이고 좌석에 앉아 있지 않을 때만(사용자 결정: 명단에 있으면 다른 기체 뒷자리 금지).
        private bool MayBoardRear() { return LocalSlot() < 0 && SeatedSlot() < 0; }

        /// 브리핑 패널에서 뒷자리 탑승 요청: 뒷자리가 비었고 내가 좌석에 앉아 있지 않으면 암전 뒤 앉힌다.
        private bool RequestBoardRear(int slot)
        {
            if (_boardSlot >= 0 || _pendingTarget) { return false; }   // 이미 타는 중 · 옮기는 중 — 무시
            if (LocalSlot() >= 0) { return Deny("flow.msg.rearroster", "ROSTER PILOTS CAN'T RIDE IN ANOTHER AIRCRAFT"); }
            if (SeatedSlot() >= 0) { return Deny("flow.msg.seatedfirst", "GET OUT OF YOUR CURRENT SEAT FIRST"); }
            if (Airframes[slot].RearPlayerId() >= 0) { return Deny("flow.msg.rearfull", "THE REAR SEAT IS TAKEN"); }
            _boardSlot = slot;
            if (Fader)
            {
                Fader.Fade();
                SendCustomEventDelayedSeconds(nameof(_BoardRearInDark), Fader.FadeOutTime + ExitMargin);
            }
            else { _BoardRearInDark(); }
            return true;
        }

        public void _BoardRearInDark()
        {
            int k = _boardSlot;
            if (k < 0) { return; }
            // 어두워지는 동안 조건이 바뀌었을 수 있다(조종사 하차 · 다른 사람이 먼저 탐)
            if (!IsSortiedTwoSeat(k) || !Airframes[k].CanBoardRear() || !MayBoardRear())
            {
                _boardSlot = -1;
                if (IsSortiedTwoSeat(k) && Airframes[k].RearPlayerId() >= 0) { SetMessage1("flow.msg.rearfull", "THE REAR SEAT IS TAKEN", ""); }
                else { SetMessage1("flow.msg.rearunavailable", "CAN'T BOARD THE REAR SEAT RIGHT NOW", ""); }
                return;
            }
            Airframes[k].BoardRear();
            SendCustomEventDelayedSeconds(nameof(_BoardRearCheck), 1.5f);
        }

        /// 앉았는지 확인 — 동시에 누른 다른 사람이 먼저 앉았으면 안내만(좌석은 한 명만 받는다).
        public void _BoardRearCheck()
        {
            int k = _boardSlot;
            _boardSlot = -1;
            if (k < 0 || k >= SlotCount() || !Aircraft[k]) { return; }
            if (Aircraft[k].MySeat < 0) { SetMessage1("flow.msg.rearfull", "THE REAR SEAT IS TAKEN", ""); }
        }

        /// 기체 확장이 부른다: 뒷자리에서 내렸다. 공중이거나 안전 구역(항모 등) 밖이면 브리핑실로 — 조종사 격추 판정과 같은 구역 기준.
        /// 다른 이유로 이미 옮기는 중이면 그대로.
        public void PassengerLeft(bool airborne)
        {
            if (_pendingTarget || Time.time - _teleportAt < 2f || _boardSlot >= 0 || _launchSlot >= 0) { return; }
            VRCPlayerApi me = Networking.LocalPlayer;
            bool unsafeExit = Progress != null && Progress.SafeZones != null && Progress.SafeZones.Length > 0
                && Utilities.IsValid(me) && !Progress.IsInSafeZone(me.GetPosition());
            if ((airborne || unsafeExit) && BriefingPoint) { TeleportLocal(BriefingPoint); }
        }

        /// 기체 형식 스위치가 부른다: 바꾸지 못했다(대기 중 조종석이 찼다 · 파괴 · 승객이 안 내렸다).
        public void AirframeSwitchFailed()
        {
            SetMessage1("flow.msg.airframefail", "COULDN'T CHANGE THE AIRCRAFT TYPE - TRY AGAIN", "");
        }

        /// 명단 칸 카드의 뒷자리 줄(출격한 F형만): 비었으면 탑승 안내(내 슬롯이면 안내만), 앉아 있으면 이름.
        private string RearLine(int k, int mySlot)
        {
            if (!IsSortiedTwoSeat(k)) { return ""; }
            int id = Airframes[k].RearPlayerId();
            if (id < 0)
            {
                return !MayBoardRear() ? "\n<size=80%><color=#B0C4B8>" + T("flow.slot.rearempty", "REAR EMPTY") + "</color></size>"
                    : "\n<size=80%><color=#9FE0B0>" + T("flow.slot.rearopen", "REAR OPEN - TAP") + "</color></size>";
            }
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(id);
            return "\n<size=80%><color=#7FD0FF>" + T1("flow.slot.rear", "REAR: {0}", Utilities.IsValid(p) ? p.displayName : "?") + "</color></size>";
        }

        /// 기체 승객 강제 하차(6-343 — 형식 전환 · 보관 장소로 되돌리기 · 기체 폭발): 좌석에서 내려 브리핑실로(암전).
        public void ForceToBriefing()
        {
            if (BriefingPoint) { TeleportLocal(BriefingPoint); }
            else
            {
                int s = SeatedSlot();
                if (s >= 0) { Aircraft[s].ExitStation(); }
            }
        }

        // 기체에 탄 채 옮길 때: 화면이 다 어두워진 뒤(암전 FadeOutTime + ExitMargin) 내리고, 내리는 처리가 끝나면(2프레임) 옮긴다.
        // 그때 암전은 아직 어두운 채(HoldTime)라 FadeTeleport가 바로 옮기고 어두운 시간을 다시 센다 — 내리는 모습·순간이동이 보이지 않는다.
        private bool _appliedFreeFlight;
        [Tooltip("기체에 탄 채 순간이동할 때: 화면이 다 어두워진 뒤 이만큼(초) 더 기다렸다 내린다")]
        public float ExitMargin = 0.05f;
        private Transform _pendingTarget;

        public void _ExitInDark()
        {
            for (int i = 0; i < SlotCount(); i++)
            {
                if (Aircraft[i] && Aircraft[i].MySeat > -1) { Aircraft[i].ExitStation(); }   // 조종석 · 뒷자리 아무 좌석(6-343)
            }
            SendCustomEventDelayedFrames(nameof(_TeleportPending), 2);
        }

        public void _TeleportPending()
        {
            Transform t = _pendingTarget;
            _pendingTarget = null;
            if (t) { TeleportNow(t); }   // 내리기를 다시 하지 않는다(못 내렸어도 되풀이하지 않게)
        }

        /// 내 화면에서 나만 옮긴다(암전). 참가자 기체에 타고 있으면 먼저 어둡게 하고, 다 어두워진 뒤 내린 다음 옮긴다(좌석에선 순간이동이 안 된다).
        private void TeleportLocal(Transform target)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!target || !Utilities.IsValid(me)) { return; }
            _teleportAt = Time.time;
            if (SeatedSlot() >= 0)   // 뒷자리 승객도 먼저 내린다(좌석에선 순간이동이 안 된다 — 6-343)
            {
                _pendingTarget = target;
                if (Fader)
                {
                    Fader.Fade();
                    SendCustomEventDelayedSeconds(nameof(_ExitInDark), Fader.FadeOutTime + ExitMargin);
                }
                else { _ExitInDark(); }
                return;
            }
            TeleportNow(target);
        }

        /// 암전 순간이동(이미 어두우면 바로 옮기고 어두운 시간을 다시 센다). 암전이 없으면 바로.
        private void TeleportNow(Transform target)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!target || !Utilities.IsValid(me)) { return; }
            if (Fader) { Fader.FadeTeleport(target.position, target.rotation); }
            else
            {
                me.TeleportTo(target.position, target.rotation);
                me.SetVelocity(Vector3.zero);
                SendCustomEventDelayedFrames(nameof(_ZeroVelocity), 1);
            }
        }

        /// 텔레포트 직후 몸에 남은 속도(방금 내린 항공기의 속도)를 없앤다 — 다음 프레임에 한 번 더(VRChat이 속도를 늦게 적용하는 경우).
        public void _ZeroVelocity()
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (Utilities.IsValid(me)) { me.SetVelocity(Vector3.zero); }
        }

        /// 새 지형을 만들고 그 위에 병력을 미리 배치한다(브리핑 작전 테이블용). 씨앗을 직접 넘겨 생성기가 새 지형을 기다리게 한다.
        private void NewTerrainAndPreview()
        {
            NewTerrainAndPreview(Random.Range(1, int.MaxValue));
        }

        /// seed로 새 지형(0이면 무작위) + 미리 배치.
        private void NewTerrainAndPreview(int seed)
        {
            if (seed == 0) { seed = Random.Range(1, int.MaxValue); }
            _expectedSeed = _terrain != null ? seed : 0;
            _previewRequestAt = Time.time;
            RequestSerialization();
            if (_terrain) { _terrain.RequestGenerate(seed); }
            if (!_freeFlight && Manager && Manager.Generator) { Manager.Generator.RequestPreviewDeploy(_expectedSeed); }
        }

        /// 첫 미리 배치. 지형이 아직 한 번도 만들어지지 않았으면(육각 지형의 GenerateOnStart가 꺼져 있으면) 새 지형부터 만든다 —
        /// 미션 시작 때 지형을 새로 만들지 않으므로 여기서 안 만들면 지형이 없다.
        public void _InitialPreview()
        {
            if (!Networking.IsOwner(gameObject) || IsBusy() || !Manager || !Manager.Generator) { return; }
            if (_terrain && _terrain.GetSeed() == 0) { NewTerrainAndPreview(); }
            else if (!_freeFlight) { Manager.Generator.RequestPreviewDeploy(0); }
        }

        /// 내가 오너인 빈 기체가 보관 장소 밖에 오래 있으면 SAV 전체 리스폰으로 되돌린다(모든 클라이언트에서 탄약·연료·체력 재충전,
        /// 오너가 원래 위치로 옮긴다).
        private void ReturnIdleAircraft(float dt)
        {
            if (_freeFlight) { return; }
            for (int i = 0; i < SlotCount(); i++)
            {
                SaccEntity e = Aircraft[i];
                if (!e || e.Occupied || e.dead || !Networking.IsOwner(e.gameObject)
                    || Vector3.Distance(e.transform.position, _homePos[i]) < HomeTolerance)
                {
                    _idleTime[i] = 0f;
                    _kickAt[i] = 0f;
                    continue;
                }
                _idleTime[i] += dt;
                if (_idleTime[i] < (Time.time < _recallUntil ? 0f : IdleReturnTime)) { continue; }
                // 뒷자리 승객이 있으면 먼저 내려 브리핑실로 보내고, 다음 확인 때 되돌린다(6-343)
                // 한 번만 보내고, 5초 안에 안 내리면 그냥 회수한다(승객째 보관 장소로 — 안전)
                if (Airframes != null && i < Airframes.Length && Airframes[i] && Airframes[i].HasPassenger())
                {
                    if (_kickAt[i] <= 0f)
                    {
                        Airframes[i].SendCustomNetworkEvent(NetworkEventTarget.All, nameof(ACO_AirframeVariant.ForceExitPassengers));
                        _kickAt[i] = Time.time;
                        continue;
                    }
                    if (Time.time - _kickAt[i] < 5f) { continue; }
                }
                _kickAt[i] = 0f;
                _idleTime[i] = 0f;
                e.SendCustomNetworkEvent(NetworkEventTarget.All, nameof(SaccEntity.SendRespawn));
            }
        }

        // ───────────── 표시 ─────────────

        /// 매 프레임: 출격 카운트다운 시작 소리, 큰 카운트다운 판(초가 바뀔 때만 글자를 고친다), 마지막 몇 초 틱 소리.
        private int _lastReadySec = -1;

        /// 과반 READY 자동 시작: 시작할 때와 마지막 TickSeconds에 소리, 명단에 있으면 머리 앞에 남은 시간.
        private void UpdateReadyCountdown()
        {
            bool show = _countdownEndMs != 0 && _launchEndMs == 0 && !IsBusy();
            int sec = show ? Mathf.Max(Mathf.CeilToInt((_countdownEndMs - Now()) / 1000f), 0) : -1;
            if (sec == _lastReadySec) { return; }
            bool tick = show && (_lastReadySec < 0 || (sec > 0 && sec <= TickSeconds && _lastReadySec > sec));
            _lastReadySec = sec;
            if (!show) { return; }
            if (tick && CountdownTickSound) { CountdownTickSound.Play(); }
            int mine = LocalSlot();
            if (mine < 0 || !Hud) { return; }
            bool ready = (_readyMask & (1 << mine)) != 0;
            Hud.ShowNotice(T1("flow.autostart", "AUTO START IN {0}s", sec.ToString()) + (ready ? "" : "\n<size=70%>" + T("flow.notice.pressready", "PRESS READY OR BECOME A SPECTATOR") + "</size>"), 1.5f);
        }

        private void UpdateCountdown()
        {
            UpdateReadyCountdown();
            int end = _launchEndMs;
            if (!_launchSeenInit)
            {
                // 처음 본 상태(늦게 들어옴 포함)는 기준만 — 이미 진행 중인 카운트다운에 소리를 내지 않는다
                _launchSeenInit = true;
                _seenLaunchEndMs = end;
            }
            if (end != 0 && _seenLaunchEndMs == 0 && AllReadySound) { AllReadySound.Play(); }
            _seenLaunchEndMs = end;

            bool show = end != 0 && !IsBusy();
            int sec = show ? Mathf.Max(Mathf.CeilToInt((end - Now()) / 1000f), 0) : -1;
            if (sec == _lastCountdownSec) { return; }
            if (show && CountdownTickSound && sec > 0 && sec <= TickSeconds && _lastCountdownSec > sec) { CountdownTickSound.Play(); }
            _lastCountdownSec = sec;
            if (CountdownOverlays != null)
            {
                for (int i = 0; i < CountdownOverlays.Length; i++)
                {
                    if (CountdownOverlays[i] && CountdownOverlays[i].activeSelf != show) { CountdownOverlays[i].SetActive(show); }
                }
            }
            if (!show || CountdownTexts == null) { return; }
            string text = "<size=40%>" + T("flow.cd.launchin", "ALL READY - LAUNCH IN") + "</size>\n" + sec + "\n<size=30%>" + T("flow.cd.locked", "LOADOUT AND UPGRADES LOCKED") + "</size>";
            for (int i = 0; i < CountdownTexts.Length; i++) { if (CountdownTexts[i]) { CountdownTexts[i].text = text; } }
        }

        /// 안내 한 줄 지우기("")만 — 문장은 SetMessage1(키, 영어, 값).
        private void SetMessage(string s)
        {
            SetMessage1(s, s, "");
        }

        private void SetMessage1(string key, string english, string arg)
        {
            _message = key;
            _messageEn = english;
            _messageArg = arg;
            _messageTime = Time.time;
            Refresh();
        }

        private string MessageText() { return T1(_message, _messageEn, _messageArg); }

        /// 번역 표의 문장(장치가 없거나 표에 없으면 english). {0} {1}에 값을 끼운다 — 이어 붙이지 않는다(6-166)
        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
        private string T1(string key, string english, string a) { return T(key, english).Replace("{0}", a); }
        private string T2(string key, string english, string a, string b) { return T(key, english).Replace("{0}", a).Replace("{1}", b); }

        /// 번역 장치가 언어를 바꾸면 부른다. 다음 주기(0.5초 안)에 모든 글자를 다시 쓴다 — 카운트다운 판도.
        public void LocalizationChanged()
        {
            _pollTimer = 0f;
            _lastCountdownSec = -1;
        }

        private string WeatherName()
        {
            if (!Weather) { return ""; }
            return T("flow.wx." + Weather.GetWeather(), Weather.GetWeatherName());
        }

        private void Refresh()
        {
            ApplyFreeFlight();
            bool running = IsRunning();
            bool starting = IsStarting();
            int mySlot = LocalSlot();
            ApplyPreferredAircraft(mySlot);
            RevertUnownedAircraft();

            // 글자는 번역 표(flow.*)에서 — 6-166. 값은 문장 틀에 끼운다
            string mission = _phases == 1 ? T("flow.roster.mission1", "MISSION: 1 PHASE") : T1("flow.roster.mission", "MISSION: {0} PHASES", _phases.ToString());
            string s = T("flow.roster.head", "SORTIE ROSTER") + "   <size=70%>" + mission + TerrainLabel() + "</size>";
            for (int i = 0; i < SlotCount(); i++)
            {
                int id = _roster != null && i < _roster.Length ? _roster[i] : -1;
                VRCPlayerApi p = id >= 0 ? VRCPlayerApi.GetPlayerById(id) : null;
                string line = (i + 1) + ". ";
                if (!Utilities.IsValid(p)) { line += "<color=#557766>" + T("flow.roster.open", "- OPEN -") + "</color>"; }
                else
                {
                    // 콜사인 + 닉네임만(사용자 결정 — 레벨 · 칭호는 하이스코어판 · 머리 위 이름표에서)
                    string call = TacNames != null ? TacNames.GetLabel(p) : "";
                    if (call.Length > 0) { line += "<color=#9FD8FF>" + call + "</color>  "; }
                    line += (i == mySlot ? "<color=#FFD24D>" + p.displayName + "</color>" : p.displayName);
                    if (Aircraft[i] && Aircraft[i].Occupied) { line += "<pos=60%><color=#7FD0FF>" + T("flow.state.airborne", "AIRBORNE") + "</color>"; }
                    else if (!running && (_readyMask & (1 << i)) != 0) { line += "<pos=60%><color=#7FFF8A>" + T("flow.state.ready", "READY") + "</color>"; }
                    else if (!running) { line += "<pos=60%><color=#888888>" + T("flow.state.standby", "STANDBY") + "</color>"; }
                }
                s += "\n<size=80%>" + line + "</size>";
            }
            string footer;
            if (_freeFlight) { footer = "<color=#7FD0FF>" + T("flow.ffmode", "FREE FLIGHT MODE") + "</color> - " + T("flow.foot.ff", "NO ENEMIES, NO MISSIONS"); }
            else if (starting) { footer = "<color=#FFD24D>" + T("flow.msg.starting", "MISSION STARTING...") + "</color>"; }
            else if (running) { footer = T("flow.foot.running", "MISSION IN PROGRESS - JOIN AN OPEN SLOT AND PRESS LAUNCH"); }
            else if (_launchEndMs != 0)
            {
                int sec = Mathf.Max(Mathf.CeilToInt((_launchEndMs - Now()) / 1000f), 0);
                footer = "<color=#7FFF8A>" + T1("flow.foot.launchin", "ALL READY - LAUNCH IN {0}s", sec.ToString()) + "</color> - " + T("flow.lockedall", "ROSTER, READY, LOADOUT AND UPGRADES LOCKED");
            }
            else if (_countdownEndMs != 0)
            {
                int sec = Mathf.Max(Mathf.CeilToInt((_countdownEndMs - Now()) / 1000f), 0);
                footer = "<size=120%><color=#FFD24D>" + T1("flow.autostart", "AUTO START IN {0}s", sec.ToString()) + "</color></size>\n<color=#FF5544>"
                    + T("flow.notreadyspectate", "PLAYERS NOT READY WILL BECOME SPECTATORS") + "</color>";
            }
            else if (!IsBriefingReady()) { footer = "<color=#FFD24D>" + T("flow.preparing", "PREPARING TERRAIN AND ENEMY FORCES...") + "</color>"; }
            else { footer = T("flow.foot.idle", "JOIN, PICK YOUR LOADOUT (NEW TERRAIN IF YOU LIKE), THEN PRESS READY - LAUNCH 10s AFTER ALL ARE READY"); }
            s += "\n<size=60%>" + footer + "</size>";
            if (_message != "") { s += "\n<size=60%><color=#FF5544>" + MessageText() + "</color></size>"; }
            SetTexts(StatusTexts, s);

            RefreshConsole(running, starting, mySlot);
            RefreshButtons(running, starting, mySlot);
        }

        /// 버튼 글자와 누를 수 있는지(회색). 회색이어도 누를 수는 있다 — 누르면 이유를 안내하고 거절음이 난다.
        private void RefreshButtons(bool running, bool starting, int mySlot)
        {
            bool participant = mySlot >= 0;
            bool occupied = AnyAircraftOccupied();
            bool briefingReady = IsBriefingReady();
            bool locked = IsLaunchCountdown();
            bool myReady = participant && (_readyMask & (1 << mySlot)) != 0;
            SaccEntity mine = participant && mySlot < SlotCount() ? Aircraft[mySlot] : null;

            // JOIN/LEAVE
            string joinLabel = participant ? T("flow.btn.leave", "LEAVE") : T("flow.btn.join", "JOIN");
            bool joinOn = participant ? !(mine != null && mine.Piloting) : HasOpenSlot() && !locked;
            if (!participant && locked) { joinLabel = T("flow.btn.locked", "LOCKED"); }
            else if (!participant && !joinOn) { joinLabel = T("flow.btn.rosterfull", "ROSTER FULL"); }

            // READY
            string readyLabel = myReady ? T("flow.btn.cancelready", "CANCEL READY") : (!running && !starting && !briefingReady ? T("flow.btn.preparing", "PREPARING...") : T("flow.btn.ready", "READY"));
            bool readyOn = participant && !_freeFlight && !running && !starting && !occupied && (myReady ? !locked : briefingReady);
            if (myReady && locked) { readyLabel = T("flow.btn.launching", "LAUNCHING..."); }

            // LAUNCH / SPECTATE
            string launchLabel = T("flow.btn.launch", "LAUNCH");
            bool launchOn = false;
            if (!participant && running) { launchLabel = T("flow.btn.spectate", "SPECTATE"); launchOn = SpectatePoint != null; }
            else if (participant && (running || _freeFlight) && !starting && mine != null)
            {
                if (mine.Piloting) { launchLabel = T("flow.btn.inflight", "IN FLIGHT"); }
                else if (mine.dead) { launchLabel = T("flow.btn.respawning", "RESPAWNING"); }
                else if (mine.Occupied) { launchLabel = T("flow.btn.inuse", "IN USE"); }
                else { launchOn = true; }
            }

            // REROLL(쿨타임 중엔 남은 시간)
            string rerollLabel = T("flow.btn.newterrain", "NEW TERRAIN");
            bool rerollOn = false;
            if (running || starting) { }
            else if (locked) { rerollLabel = T("flow.btn.terrainlocked", "TERRAIN LOCKED"); }
            else if (_terrain != null && !briefingReady) { rerollLabel = T("flow.btn.generating", "GENERATING..."); }
            else
            {
                int left = RerollCooldownLeft();
                if (left > 0) { rerollLabel = T1("flow.btn.newterrainwait", "NEW TERRAIN ({0}s)", left.ToString()); }
                else { rerollOn = participant && !occupied && _terrain != null; }
            }

            // 내 행동 버튼(JOIN → READY → LAUNCH)
            string primaryLabel;
            bool primaryOn;
            if (!participant)
            {
                if (running && !HasOpenSlot()) { primaryLabel = T("flow.btn.spectate", "SPECTATE"); primaryOn = SpectatePoint != null; }
                else { primaryLabel = joinLabel; primaryOn = joinOn; }
            }
            else if (running || starting || _freeFlight) { primaryLabel = starting ? T("flow.btn.starting", "STARTING...") : launchLabel; primaryOn = !starting && launchOn; }
            else { primaryLabel = readyLabel; primaryOn = readyOn; }
            bool leaveOn = participant && !(mine != null && mine.Piloting);
            bool phaseOn = !running && !starting && !locked;

            if (Buttons != null)
            {
                for (int i = 0; i < Buttons.Length; i++)
                {
                    ACO_FlowButton b = Buttons[i];
                    if (!b) { continue; }
                    if (b.Action == ACTION_TOGGLE_JOIN) { b.SetState(joinLabel, joinOn); }
                    else if (b.Action == ACTION_TOGGLE_READY) { b.SetState(readyLabel, readyOn); }
                    else if (b.Action == ACTION_LAUNCH) { b.SetState(launchLabel, launchOn); }
                    else if (b.Action == ACTION_REROLL) { b.SetState(rerollLabel, rerollOn); }
                    else if (b.Action == ACTION_PRIMARY) { b.SetState(primaryLabel, primaryOn); }
                    else if (b.Action == ACTION_LEAVE) { b.SetState(T("flow.btn.leave", "LEAVE"), leaveOn); }
                    else if (b.Action == ACTION_FREE_FLIGHT)
                    {
                        string title = _freeFlight ? T("flow.btn.ffon", "FREE FLIGHT: ON") : T("flow.btn.ffoff", "FREE FLIGHT: OFF");
                        int wait = FreeFlightCooldownLeft();
                        if (wait > 0) { title = T2("flow.btn.ffwait", "{0} ({1}s)", title, wait.ToString()); }
                        b.SetState(title + "\n<size=60%>" + FreeFlightController() + "</size>", MayChangeFreeFlight(Networking.LocalPlayer) && !running && !starting && !locked && wait == 0);
                    }
                    else if (b.Action == ACTION_PHASES_DOWN) { b.SetState("-", phaseOn && _phases > 1); }
                    else if (b.Action == ACTION_PHASES_UP) { b.SetState("+", phaseOn && _phases < 5); }
                    else if (b.Action == ACTION_JOIN_SLOT) { RefreshSlotCard(b, running, mySlot, locked); }
                    else if (b.Action == ACTION_AIRFRAME) { RefreshAirframeButton(b, mySlot); }
                }
            }
            RefreshPicker(mySlot);
            if (PhaseButtons != null)
            {
                for (int i = 0; i < PhaseButtons.Length; i++)
                {
                    if (PhaseButtons[i]) { PhaseButtons[i].SetState(phaseOn, PhaseButtons[i].PhaseCount == _phases); }
                }
            }
        }

        /// 지형 이름(표 flow.terrain.<프리셋>에 있으면 지금 언어, 없으면 TerrainNames).
        private string TerrainName()
        {
            if (!_terrain) { return "-"; }
            int preset = _terrain.GetBuiltPreset();
            if (preset < 0) { return T("flow.btn.generating", "GENERATING..."); }
            string en = TerrainNames != null && preset < TerrainNames.Length ? TerrainNames[preset] : "#" + preset;
            return T("flow.terrain." + preset, en);
        }

        private string PlayerName(int playerId)
        {
            if (playerId < 0) { return ""; }
            VRCPlayerApi p = VRCPlayerApi.GetPlayerById(playerId);
            return Utilities.IsValid(p) ? p.displayName : "";
        }

        /// 기체 형식 버튼(6-343): 지금 형식 글자, 그 슬롯 주인이고 조종석이 비었을 때만 누를 수 있다(고를 형식이 하나뿐이면 회색).
        private void RefreshAirframeButton(ACO_FlowButton b, int mySlot)
        {
            int k = b.Slot;
            bool exists = k >= 0 && k < SlotCount() && Airframes != null && k < Airframes.Length && Airframes[k] != null;
            if (b.gameObject.activeSelf != exists) { b.gameObject.SetActive(exists); }
            if (!exists) { return; }
            string seats = T(Airframes[k].SeatKey(), Airframes[k].SeatFallback());   // 형식 프로필의 좌석 수(6-373)
            bool busy = Aircraft[k] && (Aircraft[k].Occupied || Aircraft[k].dead);
            b.SetState(AirframeLabel(k) + "\n<size=70%>" + seats + "</size>", k == mySlot && !busy && !IsLoadoutLocked() && Airframes[k].AvailableCount() > 1);
        }

        /// 기체 형식을 바꿀 수 있는가(버튼 · 선택 창 카드 공통 — 안 되면 이유 안내).
        private bool AirframeAllowed(int slot)
        {
            if (slot < 0 || slot >= SlotCount() || Airframes == null || slot >= Airframes.Length || Airframes[slot] == null) { return false; }
            if (LocalSlot() != slot) { return Deny("flow.msg.airframeowner", "ONLY THIS SLOT'S PILOT CAN CHANGE THE AIRCRAFT TYPE"); }
            if (IsLoadoutLocked()) { return Deny("flow.msg.airframelocked", "ALL READY - AIRCRAFT TYPE LOCKED"); }
            if (Aircraft[slot] && Aircraft[slot].dead) { return Deny("flow.msg.respawning", "AIRCRAFT RESPAWNING - TRY AGAIN SHORTLY"); }
            if (Aircraft[slot] && Aircraft[slot].Occupied) { return Deny("flow.msg.thatinuse", "THAT AIRCRAFT IS STILL IN USE"); }
            return true;
        }

        // ───────────── 로드아웃 기종 탭(2026-11-28) ─────────────

        /// 기종 탭이 묻는다: 내 명단 칸의 기체를 지금 바꿀 수 있나. 0 = 바꿀 수 있음, 1 = 명단 칸 없음, 2 = 모두 준비 완료, 3 = 탑승 중 · 재출현 중. (안내는 하지 않는다)
        public int AircraftChangeBlock()
        {
            int slot = LocalSlot();
            if (slot < 0 || slot >= SlotCount() || Airframes == null || slot >= Airframes.Length || Airframes[slot] == null) { return 1; }
            if (IsLoadoutLocked()) { return 2; }
            if (Aircraft[slot] && (Aircraft[slot].dead || Aircraft[slot].Occupied)) { return 3; }
            // 주기장(홈 자리) 밖에 있는 빈 기체는 바꾸지 않는다 — 바퀴 · 콜라이더가 바뀌어 그 자리에서 튀거나 묻힌다(2026-11-29 검토). 회수돼 돌아오면 바꾼다
            if (!AircraftAtHome(slot)) { return 3; }
            return 0;
        }

        /// 그 칸 기체가 주기장(홈 자리 HomeTolerance 안)에 있나.
        private bool AircraftAtHome(int k)
        {
            if (k < 0 || k >= SlotCount() || !Aircraft[k] || _homePos == null || k >= _homePos.Length) { return true; }
            return Vector3.Distance(Aircraft[k].transform.position, _homePos[k]) < HomeTolerance;
        }

        /// 내 명단 칸의 지금 기종 번호(-1 = 명단 칸 없음).
        public int MyAircraftType()
        {
            int slot = LocalSlot();
            if (slot < 0 || Airframes == null || slot >= Airframes.Length || Airframes[slot] == null) { return -1; }
            return Airframes[slot].CurrentType();
        }

        /// 기종 카드 · 그래프용 스위치(칸마다 같은 프로필 — 첫 칸).
        public ACO_AirframeVariant AnyAirframe()
        {
            if (Airframes == null) { return null; }
            for (int i = 0; i < Airframes.Length; i++) { if (Airframes[i]) { return Airframes[i]; } }
            return null;
        }

        /// 기종을 보유했나(가격 없는 형식은 늘 보유). 진행도를 아직 못 읽었으면 false.
        public bool AircraftOwned(int t)
        {
            ACO_AirframeVariant v = AnyAirframe();
            ACO_AirframeProfile p = v != null ? v.ProfileAt(t) : null;
            if (p == null || p.Price <= 0) { return true; }
            return Progress != null && Progress.IsAircraftOwned(p.UnlockId, p.Price);
        }

        /// 기종 탭 카드의 선택: 내 칸 기체를 t로. 1 = 바꿈, 0 = 이미 그 기종, 2 = 명단 칸이 없어 선호 기종으로 저장, -2 = 모두 준비 완료, -3 = 탑승 · 재출현 중,
        /// -4 = 쓸 수 없는 기종 · 미보유, -5 = 실패. 바꾸거나 이미 그 기종이면 선호 기종도 t로(2026-11-28 — 명단 칸에 들어가면 선호 기종으로 바뀐다).
        /// 인자가 있어 네트워크로 부를 수 없다. 후방석 승객이 있으면 지금처럼 강제 하차 뒤 전환(RequestSet).
        public int PickAircraftType(int t)
        {
            ACO_AirframeVariant any = AnyAirframe();
            if (any == null || t < 0 || t >= any.TypeCount() || !any.ProfileAvailable(t) || !AircraftOwned(t)) { return -4; }
            int block = AircraftChangeBlock();
            if (block == 1)
            {
                if (Progress == null || !Progress.IsReady()) { return -5; }
                Progress.SetPreferredAircraft(t);
                return 2;
            }
            if (block != 0) { return -block; }
            int slot = LocalSlot();
            ACO_AirframeVariant v = Airframes[slot];
            if (t == v.CurrentType()) { if (Progress) { Progress.SetPreferredAircraft(t); } _prefSlot = slot; return 0; }
            if (!v.RequestSet(t)) { return -5; }
            if (Progress) { Progress.SetPreferredAircraft(t); }
            _prefSlot = slot;
            return 1;
        }

        /// 선호 기종(로컬 — 명단 칸이 없을 때 기종 탭에서 고른 것). 진행도를 못 읽었으면 -1.
        public int PreferredAircraft() { return Progress != null && Progress.IsReady() ? Progress.GetPreferredAircraft() : -1; }

        private int _prefSlot = -1;     // 선호 기종을 이미 맞춘 내 칸(-1 = 아직 — 칸에 들어가면 한 번 맞춘다)
        private float _prefRetryAt;     // 바꿀 수 없을 때(누가 탐 · 재출현 · 잠김) 다시 볼 시각
        private int _prefAskSlot = -1;  // 전환을 요청한 칸(후방석 승객이 내리기를 기다리는 중일 수 있다 — 한 칸에 한 번만 요청)

        /// 명단 칸에 들어가면(옮기면) 그 칸 기체를 선호 기종으로 한 번 맞춘다. 바꿀 수 없으면 그 칸에 있는 동안 1초마다 다시 본다.
        /// 선호가 없으면(-1 — 고른 적 없음) 칸 기체를 그대로 둔다. 선호 기종을 더 보유하지 않으면(디버그 잠금 등) 선호를 지우고 맞추지 않는다(미보유 칸 기체는 RevertUnownedAircraft가 E로).
        private void ApplyPreferredAircraft(int mySlot)
        {
            if (mySlot < 0) { _prefSlot = -1; _prefAskSlot = -1; return; }
            if (mySlot == _prefSlot || Progress == null || !Progress.IsReady() || Time.time < _prefRetryAt) { return; }
            if (Airframes == null || mySlot >= Airframes.Length || Airframes[mySlot] == null) { _prefSlot = mySlot; return; }
            ACO_AirframeVariant v = Airframes[mySlot];
            int t = Progress.GetPreferredAircraft();
            if (t < 0) { _prefSlot = mySlot; return; }
            if (t >= v.TypeCount() || !v.ProfileAvailable(t) || !AircraftOwned(t))
            {
                Progress.SetPreferredAircraft(-1);
                _prefSlot = mySlot;
                return;
            }
            if (v.IsSwitching()) { _prefRetryAt = Time.time + 0.5f; return; }   // 후방석 승객이 내리기를 기다리는 중(2026-11-28 검토 — 그동안 다시 요청하지 않는다)
            if (t == v.CurrentType())
            {
                _prefSlot = mySlot;
                if (_prefAskSlot == mySlot)
                {
                    // 요청한 전환이 실제로 됐을 때만 알린다(승객 대기 중에 '바꿨다'가 먼저 뜨지 않게)
                    _prefAskSlot = -1;
                    ACO_AirframeProfile p = v.ProfileAt(t);
                    SetMessage1("flow.msg.prefapplied", "SWITCHED TO YOUR PREFERRED AIRCRAFT: {0}", p != null ? T(p.NameKey, p.NameFallback) : "");
                }
                return;
            }
            if (_prefAskSlot == mySlot) { _prefSlot = mySlot; _prefAskSlot = -1; return; }   // 한 번 요청했는데 안 바뀜(승객이 안 내림 · 실패) — 이 칸에서는 그만
            if (AircraftChangeBlock() != 0) { _prefRetryAt = Time.time + 1f; return; }
            _prefRetryAt = Time.time + 0.5f;
            if (v.RequestSet(t)) { _prefAskSlot = mySlot; }
        }

        private float _revertAt;   // 미보유 기종 되돌리기 — 다시 시도할 시각(로컬)

        /// 내 칸이 보유하지 않은 기종이면(다른 사람이 바꿔 두고 나간 칸을 맡음 등) 바꿀 수 있을 때 E(0번)로 되돌린다.
        private void RevertUnownedAircraft()
        {
            if (Progress == null || !Progress.IsReady() || Time.time < _revertAt) { return; }
            int t = MyAircraftType();
            if (t <= 0 || AircraftOwned(t) || AircraftChangeBlock() != 0) { return; }
            _revertAt = Time.time + 3f;
            if (Airframes[LocalSlot()].IsSwitching()) { return; }   // 승객 대기 중 — 강제 하차 이벤트를 3초마다 다시 보내지 않는다(2026-11-28 검토)
            if (Airframes[LocalSlot()].RequestSet(0)) { SetMessage1("flow.msg.aircraftreverted", "THIS AIRCRAFT TYPE ISN'T OWNED - SWITCHED TO F/A-18E", ""); }
        }

        private void ClosePicker()
        {
            if (_pickSlot < 0) { return; }
            _pickSlot = -1;
            Refresh();
        }

        /// 기체 선택 창(6-375, 로컬): 연 칸을 더 바꿀 수 없게 되면(슬롯을 나감 · 출격 고정 · 누가 탐 · 파괴) 조용히 닫는다.
        private void RefreshPicker(int mySlot)
        {
            int k = _pickSlot;
            if (k >= 0)
            {
                bool ok = k == mySlot && k < SlotCount() && Airframes != null && k < Airframes.Length && Airframes[k] != null && !IsLoadoutLocked()
                    && !(Aircraft[k] && (Aircraft[k].Occupied || Aircraft[k].dead));
                if (!ok) { _pickSlot = -1; k = -1; }
            }
            bool open = k >= 0;
            if (AirframePickers != null)
            {
                for (int i = 0; i < AirframePickers.Length; i++)
                {
                    if (AirframePickers[i] && AirframePickers[i].activeSelf != open) { AirframePickers[i].SetActive(open); }
                }
            }
            if (!open) { return; }
            if (AirframePickTitles != null)
            {
                string title = T1("flow.pick.title", "AIRCRAFT {0} - SELECT TYPE", (k + 1).ToString());
                for (int i = 0; i < AirframePickTitles.Length; i++)
                {
                    if (AirframePickTitles[i] && AirframePickTitles[i].text != title) { AirframePickTitles[i].text = title; }
                }
            }
            if (Buttons == null) { return; }
            ACO_AirframeVariant v = Airframes[k];
            int cur = v.CurrentType();
            for (int i = 0; i < Buttons.Length; i++)
            {
                ACO_FlowButton b = Buttons[i];
                if (!b) { continue; }
                if (b.Action == ACTION_AIRFRAME_CLOSE) { b.SetState(T("flow.btn.close", "CLOSE"), true); continue; }
                if (b.Action != ACTION_AIRFRAME_PICK) { continue; }
                int t = b.Slot;
                bool show = t >= 0 && t < v.TypeCount() && v.ProfileAvailable(t);
                if (b.gameObject.activeSelf != show) { b.gameObject.SetActive(show); }
                if (!show) { continue; }
                ACO_AirframeProfile p = v.ProfileAt(t);
                string name = p != null ? T(p.NameKey, p.NameFallback) : (t == 1 ? "F/A-18F" : "F/A-18E");
                string seats = p != null ? T(p.SeatKey, p.SeatFallback) : (t == 1 ? T("flow.btn.airframe.f", "2-SEAT") : T("flow.btn.airframe.e", "1-SEAT"));
                string trait = p != null ? T(p.TraitKey, p.TraitFallback) : "";
                string label = "<b>" + name + "</b>\n<size=70%>" + seats + "</size>\n<size=60%><color=#BFE8C8>" + trait + "</color></size>";
                if (t == cur) { b.SetStyle(label + "\n<size=55%><color=#FFD24D>" + T("flow.pick.current", "CURRENT") + "</color></size>", PickCurrentColor); }
                else { b.SetState(label, true); }
            }
        }

        /// 슬롯의 기체 형식 이름(F/A-18E · F/A-18F … — 프로필).
        private string AirframeLabel(int k)
        {
            if (Airframes == null || k < 0 || k >= Airframes.Length || Airframes[k] == null) { return ""; }
            return T(Airframes[k].NameKey(), Airframes[k].NameFallback());   // 형식 프로필의 이름(6-373)
        }

        private string SlotName(int k)
        {
            if (SlotNames != null && k < SlotNames.Length && SlotNames[k] != null && SlotNames[k] != "") { return SlotNames[k]; }
            return k < SlotCount() && Aircraft[k] ? Aircraft[k].gameObject.name : T1("flow.slot.fallback", "SLOT {0}", (k + 1).ToString());
        }

        private Color PhaseLevelColor()
        {
            int k = _phases - 1;
            return PhaseLevelColors != null && k >= 0 && k < PhaseLevelColors.Length ? PhaseLevelColors[k] : Color.white;
        }

        /// 페이즈 숫자·난이도 아이콘을 페이즈 수에 맞춘다(새가 자라고 초록 → 빨강).
        private void ApplyPhaseLevel()
        {
            Color c = PhaseLevelColor();
            if (PhaseTexts != null)
            {
                for (int i = 0; i < PhaseTexts.Length; i++) { if (PhaseTexts[i]) { PhaseTexts[i].color = c; } }
            }
            if (PhaseIcons == null) { return; }
            int k = _phases - 1;
            Sprite sprite = PhaseLevelSprites != null && k >= 0 && k < PhaseLevelSprites.Length ? PhaseLevelSprites[k] : null;
            for (int i = 0; i < PhaseIcons.Length; i++)
            {
                if (!PhaseIcons[i]) { continue; }
                PhaseIcons[i].sprite = sprite;
                PhaseIcons[i].color = c;
            }
        }

        /// "난이도 이름 - "(색 입힘). 이름이 없으면 "".
        private string PhaseLevelLabel()
        {
            int k = _phases - 1;
            if (PhaseLevelNames == null || k < 0 || k >= PhaseLevelNames.Length) { return ""; }
            Color c = PhaseLevelColor();
            string hex = Mathf.RoundToInt(c.r * 255f).ToString("X2") + Mathf.RoundToInt(c.g * 255f).ToString("X2") + Mathf.RoundToInt(c.b * 255f).ToString("X2");
            return "<color=#" + hex + ">" + T("flow.level." + k, PhaseLevelNames[k]) + "</color> - ";
        }

        /// 작전 콘솔: 상태 배너, 작전 카드(페이즈·지형).
        private void RefreshConsole(bool running, bool starting, int mySlot)
        {
            bool hasBanner = BannerTexts != null && BannerTexts.Length > 0;
            bool hasCards = (PhaseTexts != null && PhaseTexts.Length > 0) || (TerrainTexts != null && TerrainTexts.Length > 0);
            if (!hasBanner && !hasCards) { return; }

            int members = 0;
            int ready = 0;
            for (int i = 0; i < SlotCount(); i++)
            {
                if (_roster == null || i >= _roster.Length || _roster[i] < 0) { continue; }
                members++;
                if ((_readyMask & (1 << i)) != 0) { ready++; }
            }
            bool participant = mySlot >= 0;
            SaccEntity mine = participant && mySlot < SlotCount() ? Aircraft[mySlot] : null;
            bool myReady = participant && (_readyMask & (1 << mySlot)) != 0;

            if (hasBanner)
            {
                string head;
                string next;
                if (_freeFlight)
                {
                    head = "<color=#7FD0FF>" + T("flow.ffmode", "FREE FLIGHT MODE") + "</color>";
                    next = participant ? T("flow.ban.ff.pilot", "NO ENEMIES - PRESS LAUNCH OR BOARD ANY AIRCRAFT") : T("flow.ban.ff.guest", "NO ENEMIES - TAP AN OPEN SLOT, OR BOARD ANY AIRCRAFT");
                }
                else if (starting) { head = T("flow.ban.starting", "MISSION STARTING"); next = T("flow.ban.standby", "STAND BY - LAUNCHING ALL PILOTS"); }
                else if (running)
                {
                    head = T("flow.msg.inprogress", "MISSION IN PROGRESS");
                    if (participant)
                    {
                        if (mine != null && mine.Piloting) { next = T("flow.ban.goodhunting", "GOOD HUNTING - YOU ARE IN FLIGHT"); }
                        else if (mine != null && mine.dead) { next = T("flow.ban.myrespawn", "YOUR AIRCRAFT IS RESPAWNING..."); }
                        else { next = T("flow.ban.presslaunch", "NEXT: PRESS LAUNCH TO SORTIE"); }
                    }
                    else { next = HasOpenSlot() ? T("flow.ban.tapjoinlaunch", "NEXT: TAP AN OPEN SLOT TO JOIN, THEN LAUNCH") : T("flow.ban.fullspectate", "ROSTER FULL - PRESS SPECTATE TO WATCH FROM THE DECK"); }
                }
                else if (_launchEndMs != 0)
                {
                    int sec = Mathf.Max(Mathf.CeilToInt((_launchEndMs - Now()) / 1000f), 0);
                    head = "<color=#7FFF8A>" + T1("flow.ban.launchin", "ALL READY - LAUNCH IN {0}", sec.ToString()) + "</color>";
                    next = T("flow.lockedall", "ROSTER, READY, LOADOUT AND UPGRADES LOCKED");
                }
                else
                {
                    string count = T2("flow.ban.readycount", "{0} / {1} READY", ready.ToString(), members.ToString());
                    head = T("flow.ban.briefing", "BRIEFING") + "   " + (members > 0 ? "<color=#7FFF8A>" + count + "</color>" : "<color=#8FA89A>" + T("flow.ban.nopilots", "NO PILOTS YET") + "</color>");
                    if (!IsBriefingReady()) { next = "<color=#FFD24D>" + T("flow.preparing", "PREPARING TERRAIN AND ENEMY FORCES...") + "</color>"; }
                    else if (!participant) { next = HasOpenSlot() ? T("flow.ban.tapsignup", "NEXT: TAP AN OPEN SLOT (OR JOIN) TO SIGN UP") : T("flow.ban.waitslot", "ROSTER FULL - WAIT FOR AN OPEN SLOT"); }
                    else if (AnyAircraftOccupied()) { next = T("flow.msg.waitland", "WAIT UNTIL ALL AIRCRAFT HAVE LANDED"); }
                    else if (!myReady) { next = T("flow.ban.pickloadout", "NEXT: PICK A LOADOUT (RIGHT WALL), THEN PRESS READY"); }
                    else
                    {
                        int left = members - ready;
                        next = left == 1 ? T("flow.ban.waiting1", "READY - WAITING FOR 1 MORE PILOT") : T1("flow.ban.waiting", "READY - WAITING FOR {0} MORE PILOTS", left.ToString());
                    }
                    if (_countdownEndMs != 0)
                    {
                        // 상태 대신 남은 시간을 맨 위에 크게
                        int sec = Mathf.Max(Mathf.CeilToInt((_countdownEndMs - Now()) / 1000f), 0);
                        head = "<color=#FFD24D>" + T1("flow.ban.autostart", "AUTO START IN {0}", sec.ToString()) + "</color>   <size=60%>" + count + "</size>";
                        next = participant && !myReady ? "<color=#FF5544>" + T("flow.ban.pressreadynow", "PRESS READY NOW - OR YOU BECOME A SPECTATOR") + "</color>" : T("flow.ban.notreadyspectate", "PILOTS NOT READY BECOME SPECTATORS");
                    }
                }
                string b = head + "\n<size=55%>" + next + "</size>";
                if (_message != "") { b += "\n<size=50%><color=#FF5544>" + MessageText() + "</color></size>"; }
                SetTexts(BannerTexts, b);
            }

            if (hasCards)
            {
                bool locked = running || starting || IsLaunchCountdown();
                SetTexts(PhaseTexts, _phases.ToString());
                ApplyPhaseLevel();
                string by = PlayerName(_phasesBy);
                string info = PhaseLevelLabel() + T1("flow.card.about", "ABOUT {0} MIN - LATER PHASES SCORE HIGHER", Mathf.RoundToInt(_phases * MinutesPerPhase).ToString());
                info += "\n<size=80%>" + (locked ? "<color=#FFD24D>" + T("flow.btn.locked", "LOCKED") + "</color>" : (by != "" ? T1("flow.card.setby", "SET BY {0}", by) : T("flow.card.tapchange", "TAP - / + TO CHANGE"))) + "</size>";
                SetTexts(PhaseInfoTexts, info);
                string tby = PlayerName(_terrainBy);
                // 지형 이름 아래: 날씨(크게), 리롤한 사람이 있으면 그 아래 작게
                string terrain = TerrainName();
                if (Weather) { terrain += "\n<size=60%>" + T1("flow.roster.weather", "WEATHER: {0}", WeatherName()) + "</size>"; }   // 예전 45% → 60%(카드 높이 150에 세 줄이 들어가는 최대)
                if (tby != "") { terrain += "\n<size=38%>" + T1("flow.card.terrainby", "NEW TERRAIN BY {0}", tby) + "</size>"; }
                SetTexts(TerrainTexts, terrain);
            }
        }

        // ───────────── 명단 칸 로드아웃(6-173) ─────────────
        // 각자 자기 특수무장(로드아웃 목록 번호) · 서포트(번호 · 남은 수)를 NetLoadout으로 모두에게 알린다.
        // 동기화 변수가 아니라 화면마다 칸별로 둔다. 새 사람이 들어오면 명단의 각자가 다시 보낸다.
        private int[] _ldPlayer;
        private int[] _ldSpecial;
        private int[] _ldSupport;
        private int[] _ldCount;
        private int _ldSentSlot = -2;
        private int _ldSentSp = -9;
        private int _ldSentSup = -9;
        private int _ldSentCnt = -9;
        private float _ldForceAt = -1f;

        private void EnsureLd()
        {
            if (_ldPlayer != null) { return; }
            _ldPlayer = new int[MAX_SLOTS];
            _ldSpecial = new int[MAX_SLOTS];
            _ldSupport = new int[MAX_SLOTS];
            _ldCount = new int[MAX_SLOTS];
            for (int i = 0; i < MAX_SLOTS; i++) { _ldPlayer[i] = -1; }
        }

        /// 내 칸 · 고른 무장 · 서포트가 바뀌었으면(또는 새 사람이 들어왔으면) 모두에게 알린다. 0.5초마다.
        private void ReportLoadoutTick()
        {
            int slot = LocalSlot();
            if (slot < 0) { _ldSentSlot = -2; return; }
            if (Progress == null || !Progress.IsReady()) { return; }
            string id = Progress.GetSavedSpecialId();
            int sp = -1;
            if (Loadout != null && Loadout.SpecialIds != null && id != "")
            {
                for (int i = 0; i < Loadout.SpecialIds.Length; i++) { if (Loadout.SpecialIds[i] == id) { sp = i; break; } }
            }
            int sup = Progress.GetCallPick();
            int cnt = sup >= 0 ? Progress.GetCallCount(sup) : 0;
            bool force = _ldForceAt > 0f && Time.time >= _ldForceAt;
            if (!force && slot == _ldSentSlot && sp == _ldSentSp && sup == _ldSentSup && cnt == _ldSentCnt) { return; }
            _ldForceAt = -1f;
            _ldSentSlot = slot;
            _ldSentSp = sp;
            _ldSentSup = sup;
            _ldSentCnt = cnt;
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetLoadout), slot, sp, sup, cnt);
        }

        /// 모든 화면: 그 사람의 칸 로드아웃(무장 목록 번호 −1 = 없음, 서포트 번호 −1 = 없음, 남은 수).
        [NetworkCallable]
        public void NetLoadout(int slot, int special, int support, int count)
        {
            EnsureLd();
            if (slot < 0 || slot >= MAX_SLOTS) { return; }
            VRCPlayerApi from = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(from)) { return; }
            for (int i = 0; i < MAX_SLOTS; i++) { if (_ldPlayer[i] == from.playerId) { _ldPlayer[i] = -1; } }
            _ldPlayer[slot] = from.playerId;
            _ldSpecial[slot] = special;
            _ldSupport[slot] = support;
            _ldCount[slot] = count;
            _pollTimer = 0f;
        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            // 늦게 들어온 사람에게 내 로드아웃을 다시 알린다(명단에 든 사람만 — 겹치지 않게 조금씩 늦춘다)
            if (Utilities.IsValid(player) && !player.isLocal) { _ldForceAt = Time.time + Random.Range(0.5f, 2.5f); }
        }

        /// 카드 아래 두 줄: 특수무장 · 서포트(아직 못 받았으면 ...).
        /// 슬롯 k(그 조종사 playerId)의 특수무장 · 지원 두 줄(앞에 줄바꿈) — F형 뒷좌석 조종사 화면(6-346).
        public string GetSlotLoadoutText(int k, int playerId) { return LoadoutLines(k, playerId); }

        private string LoadoutLines(int k, int playerId)
        {
            EnsureLd();
            bool has = k >= 0 && k < MAX_SLOTS && _ldPlayer[k] == playerId;
            string none = T("load.none", "NONE");
            string sp = "...";
            string sup = "...";
            if (has)
            {
                int s = _ldSpecial[k];
                bool okSp = Loadout != null && Loadout.SpecialIds != null && s >= 0 && s < Loadout.SpecialIds.Length;
                if (okSp)
                {
                    bool named = Loadout.SpecialNames != null && s < Loadout.SpecialNames.Length && Loadout.SpecialNames[s] != "";
                    sp = named ? Loadout.SpecialNames[s] : Loadout.SpecialIds[s];
                }
                else { sp = none; }
                int c = _ldSupport[k];
                if (c >= 0 && Progress != null) { sup = Progress.GetCallName(c) + " x" + _ldCount[k]; }
                else { sup = none; }
            }
            string a = T1("flow.slot.special", "SP  {0}", sp);
            string b = T1("flow.slot.support", "SUPPORT  {0}", sup);
            return "\n<size=95%><color=#9FE0B0>" + a + "\n" + b + "</color></size>";
        }

        /// 명단 칸 카드: 기체 이름 + 조종사 + 상태(빈 칸은 "OPEN - TAP TO JOIN"). 칸 수보다 많은 카드는 숨긴다.
        private void RefreshSlotCard(ACO_FlowButton b, bool running, int mySlot, bool locked)
        {
            int k = b.Slot;
            bool exists = k >= 0 && k < SlotCount();
            if (b.gameObject.activeSelf != exists) { b.gameObject.SetActive(exists); }
            if (!exists) { return; }
            int id = _roster != null && k < _roster.Length ? _roster[k] : -1;
            VRCPlayerApi p = id >= 0 ? VRCPlayerApi.GetPlayerById(id) : null;
            // 기체 형식 스위치가 있으면 기체 이름은 왼쪽 버튼에 — 머리줄은 번기만(6-343)
            bool hasType = AirframeLabel(k).Length > 0;
            string head = "<size=65%>" + (hasType ? T1("flow.slot.num", "NO. {0}", (k + 1).ToString()) : (k + 1) + ". " + SlotName(k)) + "</size>";
            if (!Utilities.IsValid(p))
            {
                bool inUse = Aircraft[k] && Aircraft[k].Occupied;
                string open = locked ? "<color=#8FA89A>" + T("flow.slot.openlocked", "OPEN - LOCKED") + "</color>"
                    : (inUse ? "<color=#8FA89A>" + T("flow.slot.openinuse", "OPEN - AIRCRAFT IN USE") + "</color>" : "<color=#9FE0B0>" + T("flow.slot.opentap", "+ OPEN - TAP TO JOIN") + "</color>");
                b.SetStyle(head + "\n" + open + RearLine(k, mySlot), SlotOpenColor);
                return;
            }
            string name = k == mySlot ? "<color=#FFD24D>" + T1("flow.slot.you", "{0} (YOU)", p.displayName) + "</color>" : p.displayName;
            // 머리줄 번기 옆에 콜사인(사용자 결정 — 레벨 · 칭호는 카드에 넣지 않는다)
            string call = TacNames != null ? TacNames.GetLabel(p) : "";
            if (call.Length > 0) { head = head.Replace("</size>", "  <color=#9FD8FF>" + call + "</color></size>"); }
            string state;
            Color bg = k == mySlot ? SlotMineColor : SlotTakenColor;
            if (Aircraft[k] && Aircraft[k].Occupied) { state = "<color=#7FD0FF>" + T("flow.state.airborne", "AIRBORNE") + "</color>"; bg = SlotAirborneColor; }
            else if (running || _freeFlight) { state = "<color=#B0C4B8>" + T("flow.state.ondeck", "ON DECK") + "</color>"; }
            else if ((_readyMask & (1 << k)) != 0) { state = "<color=#7FFF8A>" + T("flow.state.ready", "READY") + "</color>"; bg = k == mySlot ? SlotMineColor : SlotReadyColor; }
            else { state = "<color=#B0C4B8>" + T("flow.state.arming", "ARMING") + "</color>"; }
            b.SetStyle(head + "\n" + name + "\n<size=80%>" + state + "</size>" + RearLine(k, mySlot) + LoadoutLines(k, id), bg);
        }

        private string TerrainLabel()
        {
            if (!_terrain) { return ""; }
            string s = "   " + T1("flow.roster.terrain", "TERRAIN: {0}", TerrainName());
            if (_terrain.GetBuiltPreset() >= 0 && Weather) { s += "   " + T1("flow.roster.weather", "WEATHER: {0}", WeatherName()); }
            return s;
        }

        private void SetTexts(TextMeshProUGUI[] texts, string s)
        {
            if (texts == null) { return; }
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] && texts[i].text != s) { texts[i].text = s; }
            }
        }
    }
}
