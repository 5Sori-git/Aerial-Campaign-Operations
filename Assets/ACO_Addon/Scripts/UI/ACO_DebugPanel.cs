using UdonSharp;
using UnityEngine;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.UdonNetworkCalling;
using VRC.Udon.Common.Interfaces;

namespace ACO
{
    /// 디버그 패널(테스트용). AllowedPlayers에 표시 이름이 있는 사람에게만 보인다 — 나머지는 들어올 때 화면(자식)을 모두 끈다(6-223). 비우면 아무에게도 안 보인다.
    /// AllowEveryone을 켜면 목록과 관계없이 모두에게 보이고 누를 수 있다(사용자 "인스펙터 토글로 전원 사용") — 공개 업로드 전에는 끌 것(Bake가 경고).
    ///  - 1페이즈 강제: 페이즈 모듈(미션 관리자 Modules)마다 P1 버튼 — 다음 미션부터 첫 페이즈가 그 모듈이다(가중치 무시, 다시 누르면 해제). 가중치는 에디터 표(ACO → Missions → Phase Weights)에서 정한다.
    ///  - 출현 확률: 전투기 에이스(생성기 AceChance)·베테랑(VeteranChance), 보너스 페이즈(슈퍼에이스 등 — 관리자 BonusPhaseChance).
    ///    페이즈를 고르고 적기를 놓는 건 관리자·생성기 오너라서 값은 네트워크 이벤트로 모든 클라이언트에 넣는다(늦게 들어온 사람은 인스펙터 값 — 디버그용).
    ///  - 날씨: AUTO(씨앗으로) / 맑음 / 구름 / 안개 / 비 / 폭풍 / 눈 / 붉은 폭풍 — 날씨 ForcedWeather를 모든 클라이언트에(늦게 들어온 사람은 AUTO — 화면 연출뿐).
    ///  - 지형: 프리셋(RANDOM / 큰 섬 … 분지)을 고르고 GENERATE — 그 프리셋이 나오는 씨앗을 찾아(씨앗만 동기화되므로 늦게 들어와도 같은 지형)
    ///    게임 진행(ACO_GameFlow.DebugRequestTerrain)의 리롤과 같은 흐름으로 새 지형 + 브리핑 미리 배치. 미션 중·카운트다운·기체 탑승 중이면 막힌다.
    ///  - 소유 자금: 내 크레딧을 ± (로컬, 진행도 DebugSetCredits로 저장까지).
    ///  - 기체 도장(6-367 — 로컬, 저장까지): < > 가진 도장 중 장착(원래 도장 포함, 조종 중이면 바로 칠한다), UNLOCK ALL = 모든 도장을 갖게 한다(테스트 계정용).
    ///  - 지급(2026-11-26): < > 방 안의 플레이어(나 포함)를 고르고 크레딧 · 마일리지 버튼 → 네트워크 이벤트 NetGift를 받는 사람 화면이 자기 저장에 더한다(알림 없음).
    ///    받는 쪽이 보낸 사람(NetworkCalling.CallingPlayer)이 AllowedPlayers(또는 AllowEveryone)인지 확인 — 위조 이벤트는 무시. 한 번에 최대 100,000 CR · 마일리지 40.
    ///    결과는 NetGiftResult로 보낸 사람 패널 메시지 줄에(3초 안에 없으면 NO RESPONSE).
    /// 표시는 0.5초마다 다시 쓴다. 버튼은 ACO_DebugButton(프리팹 빌더가 만든다).
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class ACO_DebugPanel : UdonSharpBehaviour
    {
        public const int ACT_FIRST_PHASE = 0;
        public const int ACT_ACE = 1;
        public const int ACT_VETERAN = 2;
        public const int ACT_BONUS = 3;
        public const int ACT_CREDITS = 4;
        public const int ACT_WEATHER = 5;
        public const int ACT_TERRAIN_PICK = 6;
        public const int ACT_TERRAIN_GENERATE = 7;
        public const int ACT_PAINT = 8;
        public const int ACT_PAINT_UNLOCK = 9;
        public const int ACT_PAINT_MILES = 10;   // 가챠 마일리지 + amount(6-367)
        public const int ACT_MAX_UPGRADES = 11;  // 모든 강화 최대(프레스티지 시험)
        public const int ACT_PRESTIGE = 12;      // 프레스티지 횟수 + amount
        public const int ACT_GIFT_PICK = 13;     // 지급 대상 고르기 ±1
        public const int ACT_GIFT_CREDITS = 14;  // 대상에게 크레딧 + amount
        public const int ACT_GIFT_MILES = 15;    // 대상에게 마일리지 + amount
        public const int ACT_AIRCRAFT = 16;      // F-35B · F-14 보유 켜기(amount 1) / 끄기(0) — 기종 탭 시험(2026-11-28, 로컬 · 저장)
        public const int GIFT_MAX_CREDITS = 100000;   // 한 번에 최대 10만(2026-11-26 사용자)
        public const int GIFT_MAX_MILES = 40;
        public const int GIFT_CREDITS = 0;
        public const int GIFT_MILES = 1;

        [Header("연결 (Bake가 채운다)")]
        public ACO_MissionManager Manager;
        public ACO_MissionGenerator Generator;
        public ACO_PlayerProgress Progress;
        public ACO_Weather Weather;
        public ACO_HexTerrain Terrain;
        public ACO_GameFlow Flow;

        [Header("지형 이름 (ACO_HexTerrain.PRESET_* 순서 — 패널 글꼴이 영문이라 따로 둔다)")]
        public string[] TerrainNames = new string[] { "BIG ISLAND", "ARCHIPELAGO", "TWIN ISLANDS", "ATOLL", "ISLAND CHAIN", "PLATEAU",
            "MOUNTAIN RANGE", "CANYON", "COAST", "VOLCANO", "REEF", "BASIN" };

        [Header("권한")]
        [Tooltip("패널이 보이고 누를 수 있는 플레이어 표시 이름(VRChat 표시 이름 그대로, ClientSim은 \"[1] Local Player\"). 나머지에겐 패널이 아예 안 보인다. 비우면 아무에게도 안 보인다")]
        public string[] AllowedPlayers;
        [Tooltip("켜면 AllowedPlayers와 관계없이 모든 플레이어에게 보이고 누를 수 있다(테스트 인스턴스용 — 공개 업로드 전에는 끌 것, Bake가 경고)")]
        public bool AllowEveryone;

        [Header("표시 (프리팹 빌더가 채운다)")]
        [Tooltip("모듈 줄(남는 줄은 숨긴다)")]
        public GameObject[] ModuleRows;
        public TextMeshProUGUI[] ModuleTexts;
        public TextMeshProUGUI AceText;
        public TextMeshProUGUI VeteranText;
        public TextMeshProUGUI BonusText;
        public TextMeshProUGUI CreditsText;
        public TextMeshProUGUI PaintText;
        public TextMeshProUGUI WeatherText;
        public TextMeshProUGUI TerrainText;
        public TextMeshProUGUI MessageText;
        public TextMeshProUGUI GiftText;

        private float _timer;
        private int _giftTarget = -1;       // 고른 플레이어 번호(-1 = 아직 — 나로 시작)
        private float _giftWaitUntil;       // 응답을 기다리는 끝 시각(0 = 기다리지 않음)
        private string _giftWaitName = "";
        private int _terrainPick = -1;   // 고른 지형 프리셋(-1 = RANDOM) — GENERATE를 누르기 전까진 이 화면에만
        private bool _shown;             // 등록된 사람으로 확인됐다 — 그 전엔 화면(자식)을 모두 꺼 둔다(6-223)
        private bool _checked;           // 내 이름을 확인했다(로컬 플레이어가 준비된 뒤 한 번)

        void Start()
        {
            // 처음엔 아무에게도 안 보인다 — 로컬 플레이어가 준비되면(Update) 등록된 사람에게만 켠다.
            // 루트와 이 컴포넌트는 켜 둔다 — 다른 사람이 누른 값(Net* 네트워크 이벤트)은 안 보이는 사람에게도 들어가야 한다
            SetScreen(false);
        }

        private void SetScreen(bool on)
        {
            _shown = on;
            for (int i = 0; i < transform.childCount; i++) { transform.GetChild(i).gameObject.SetActive(on); }
        }

        void Update()
        {
            if (!_checked)
            {
                if (!Utilities.IsValid(Networking.LocalPlayer)) { return; }
                _checked = true;
                if (Allowed()) { SetScreen(true); }
            }
            if (!_shown) { return; }
            _timer -= Time.deltaTime;
            if (_timer > 0f) { return; }
            _timer = 0.5f;
            Refresh();
        }

        /// 버튼(ACO_DebugButton)이 부른다. 효과음 종류(ACO_UiSound.KIND_*)를 돌려준다.
        public int Press(int action, int index, float amount)
        {
            if (!Allowed()) { SetMessage("<color=#FF5544>NOT ALLOWED</color>"); return ACO_UiSound.KIND_DENY; }
            if (action == ACT_FIRST_PHASE)
            {
                ACO_PhaseModule m = ModuleAt(index);
                if (m == null) { return ACO_UiSound.KIND_DENY; }
                int next = Manager.DebugFirstModule == index ? -1 : index;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSetFirstModule), next);
                SetMessage(next >= 0 ? "PHASE 1 FORCED: " + m.PhaseName : "PHASE 1: RANDOM");
            }
            else if (action == ACT_ACE || action == ACT_VETERAN)
            {
                if (!Generator) { return ACO_UiSound.KIND_DENY; }
                // 표(페이즈별)를 쓰는 동안 지금 값은 AceChance·VeteranChance가 아니지만, 누르면 이 값에서 시작해 고정한다
                float now = action == ACT_ACE ? Generator.AceChance : Generator.VeteranChance;
                float v = Mathf.Clamp01(Mathf.Round((now + amount) * 100f) / 100f);
                SendCustomNetworkEvent(NetworkEventTarget.All, action == ACT_ACE ? nameof(NetSetAce) : nameof(NetSetVeteran), v);
                SetMessage((action == ACT_ACE ? "ACE" : "VETERAN") + " CHANCE " + Mathf.RoundToInt(v * 100f) + "%");
            }
            else if (action == ACT_BONUS)
            {
                if (!Manager) { return ACO_UiSound.KIND_DENY; }
                float v = Mathf.Clamp01(Mathf.Round((Manager.GetBonusChance(5) + amount) * 100f) / 100f);
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSetBonus), v);
                SetMessage("BONUS PHASE CHANCE " + Mathf.RoundToInt(v * 100f) + "%");
            }
            else if (action == ACT_WEATHER)
            {
                if (!Weather) { return ACO_UiSound.KIND_DENY; }
                // AUTO(-1) → 맑음 → 구름 → 안개 → 비 → 폭풍 → 눈 → AUTO 순환
                int n = ACO_Weather.WEATHER_COUNT + 1;
                int next = ((Weather.ForcedWeather + 1 + (amount >= 0f ? 1 : -1)) % n + n) % n - 1;
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetSetWeather), next);
                SetMessage("WEATHER -> " + WeatherLabel(next));
            }
            else if (action == ACT_TERRAIN_PICK)
            {
                int n = ACO_HexTerrain.PRESET_COUNT + 1;
                _terrainPick = ((_terrainPick + 1 + (amount >= 0f ? 1 : -1)) % n + n) % n - 1;
                SetMessage("TERRAIN SELECTED: " + TerrainLabel(_terrainPick) + " - PRESS GENERATE");
            }
            else if (action == ACT_TERRAIN_GENERATE)
            {
                if (!Terrain) { return ACO_UiSound.KIND_DENY; }
                int seed = FindSeed(_terrainPick);
                if (seed == 0 && _terrainPick >= 0)
                {
                    SetMessage("<color=#FF5544>" + TerrainLabel(_terrainPick) + " NEVER COMES UP (PRESET WEIGHT 0?)</color>");
                    return ACO_UiSound.KIND_DENY;
                }
                string why = Flow ? Flow.DebugRequestTerrain(seed) : "";
                if (!Flow) { Terrain.RequestGenerate(seed); }
                if (why.Length > 0) { SetMessage("<color=#FF5544>" + why + "</color>"); return ACO_UiSound.KIND_DENY; }
                SetMessage("GENERATING " + TerrainLabel(_terrainPick) + "...");
            }
            else if (action == ACT_CREDITS)
            {
                if (!Progress || !Progress.IsReady()) { SetMessage("<color=#FF5544>LOADING SAVE DATA...</color>"); return ACO_UiSound.KIND_DENY; }
                int target = Mathf.Max(Progress.GetCredits() + Mathf.RoundToInt(amount), 0);
                Progress.DebugSetCredits = target;   // 진행도가 다음 프레임에 넣고 저장한다
                SetMessage("CREDITS -> " + target.ToString("N0"));
            }
            else if (action == ACT_MAX_UPGRADES || action == ACT_PRESTIGE)
            {
                if (!Progress || !Progress.IsReady()) { SetMessage("<color=#FF5544>LOADING SAVE DATA...</color>"); return ACO_UiSound.KIND_DENY; }
                if (action == ACT_MAX_UPGRADES)
                {
                    Progress.DebugMaxAllUpgrades();
                    SetMessage("UPGRADES: ALL MAX (" + Progress.CountMaxedUpgrades() + " / " + Progress.CountUpgradeSlots() + ")");
                }
                else
                {
                    Progress.DebugAddPrestige(Mathf.RoundToInt(amount));
                    SetMessage("PRESTIGE -> " + Progress.GetPrestige());
                }
            }
            else if (action == ACT_GIFT_PICK)
            {
                VRCPlayerApi[] list = PlayerList();
                if (list.Length == 0) { return ACO_UiSound.KIND_DENY; }
                int k = IndexInList(list, _giftTarget);
                k = k < 0 ? 0 : ((k + (amount >= 0f ? 1 : -1)) % list.Length + list.Length) % list.Length;
                _giftTarget = list[k].playerId;
                SetMessage("GIFT TO: <noparse>" + list[k].displayName + "</noparse>");
            }
            else if (action == ACT_GIFT_CREDITS || action == ACT_GIFT_MILES)
            {
                VRCPlayerApi target = GiftTargetPlayer();
                if (!Utilities.IsValid(target)) { SetMessage("<color=#FF5544>PICK A PLAYER</color>"); return ACO_UiSound.KIND_DENY; }
                bool miles = action == ACT_GIFT_MILES;
                int n = Mathf.Clamp(Mathf.RoundToInt(amount), 1, miles ? GIFT_MAX_MILES : GIFT_MAX_CREDITS);
                SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetGift), target.playerId, miles ? GIFT_MILES : GIFT_CREDITS, n);
                _giftWaitUntil = Time.time + 3f;
                _giftWaitName = target.displayName;
                SetMessage("SENDING " + GiftAmountText(miles ? GIFT_MILES : GIFT_CREDITS, n) + " TO <noparse>" + target.displayName + "</noparse>...");
            }
            else if (action == ACT_PAINT || action == ACT_PAINT_UNLOCK || action == ACT_PAINT_MILES)
            {
                if (!Progress || !Progress.IsReady()) { SetMessage("<color=#FF5544>LOADING SAVE DATA...</color>"); return ACO_UiSound.KIND_DENY; }
                if (!Progress.PaintCatalog) { SetMessage("<color=#FF5544>NO PAINT CATALOG (BAKE)</color>"); return ACO_UiSound.KIND_DENY; }
                if (action == ACT_PAINT_MILES)
                {
                    Progress.DebugAddPaintMiles(Mathf.RoundToInt(amount));
                    SetMessage("PAINT MILEAGE -> " + Progress.GetPaintMiles());
                }
                else if (action == ACT_PAINT_UNLOCK)
                {
                    Progress.DebugUnlockAllPaints();
                    SetMessage("PAINT: ALL UNLOCKED (" + Progress.CountOwnedPaints() + ")");
                }
                else
                {
                    string id = Progress.DebugPaintStep(amount >= 0f ? 1 : -1);
                    SetMessage("PAINT -> " + (id.Length > 0 ? id : "ORIGINAL"));
                }
            }
            else if (action == ACT_AIRCRAFT)
            {
                if (!Progress || !Progress.IsReady()) { SetMessage("<color=#FF5544>LOADING SAVE DATA...</color>"); return ACO_UiSound.KIND_DENY; }
                bool own = amount > 0.5f;
                Progress.DebugSetAircraftOwned("f35b", own);
                Progress.DebugSetAircraftOwned("f14", own);   // F-14(6-411)도 같이
                SetMessage("F-35B / F-14 -> " + (own ? "OWNED" : "LOCKED"));
            }
            _timer = 0.05f;   // 곧 다시 그린다(네트워크 이벤트가 돌아온 뒤)
            return ACO_UiSound.KIND_CLICK;
        }

        // ───────────── 지급 (2026-11-26) ─────────────

        /// 받는 사람 화면만: 보낸 사람이 등록된 관리자인지 보고 내 저장에 더한 뒤 결과를 돌려준다(알림 없음).
        [NetworkCallable]
        public void NetGift(int targetId, int kind, int amount)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me) || me.playerId != targetId) { return; }
            VRCPlayerApi from = NetworkCalling.CallingPlayer;
            if (!Utilities.IsValid(from) || !IsAllowedName(from.displayName)) { return; }   // 패널이 없는 사람이 보낸 위조 이벤트
            int result = 2;   // 0 넣음 · 1 로딩 뒤 넣기로 미룸 · 2 못 넣음
            if (Progress != null)
            {
                if (kind == GIFT_CREDITS)
                {
                    amount = Mathf.Clamp(amount, 1, GIFT_MAX_CREDITS);
                    int r = Progress.GiftCredits(amount);
                    result = r == 0 ? 0 : (r == 1 ? 1 : 2);
                }
                else if (kind == GIFT_MILES)
                {
                    amount = Mathf.Clamp(amount, 1, GIFT_MAX_MILES);
                    if (Progress.IsReady()) { Progress.DebugAddPaintMiles(amount); result = 0; }
                }
            }
            SendCustomNetworkEvent(NetworkEventTarget.All, nameof(NetGiftResult), from.playerId, targetId, kind, amount, result);
        }

        /// 보낸 사람 화면만: 결과를 메시지 줄에.
        [NetworkCallable]
        public void NetGiftResult(int senderId, int targetId, int kind, int amount, int result)
        {
            VRCPlayerApi me = Networking.LocalPlayer;
            if (!Utilities.IsValid(me) || me.playerId != senderId) { return; }
            _giftWaitUntil = 0f;
            VRCPlayerApi t = VRCPlayerApi.GetPlayerById(targetId);
            string name = "<noparse>" + (Utilities.IsValid(t) ? t.displayName : _giftWaitName) + "</noparse>";
            if (result == 0) { SetMessage("<color=#7CFF8A>" + name + ": " + GiftAmountText(kind, amount) + " GIVEN</color>"); }
            else if (result == 1) { SetMessage("<color=#FFD24D>" + name + ": " + GiftAmountText(kind, amount) + " QUEUED (THEIR SAVE IS LOADING)</color>"); }
            else { SetMessage("<color=#FF5544>" + name + ": NOT GIVEN (THEIR SAVE IS LOADING)</color>"); }
        }

        private string GiftAmountText(int kind, int amount)
        {
            return kind == GIFT_MILES ? "+" + amount + " MILES" : "+" + amount.ToString("N0") + " CR";
        }

        private VRCPlayerApi[] PlayerList()
        {
            int n = VRCPlayerApi.GetPlayerCount();
            VRCPlayerApi[] list = new VRCPlayerApi[n];
            VRCPlayerApi.GetPlayers(list);
            int valid = 0;
            for (int i = 0; i < list.Length; i++) { if (Utilities.IsValid(list[i])) { valid++; } }
            if (valid == list.Length) { return list; }
            VRCPlayerApi[] clean = new VRCPlayerApi[valid];
            int c = 0;
            for (int i = 0; i < list.Length; i++) { if (Utilities.IsValid(list[i])) { clean[c++] = list[i]; } }
            return clean;
        }

        private int IndexInList(VRCPlayerApi[] list, int playerId)
        {
            for (int i = 0; i < list.Length; i++) { if (list[i].playerId == playerId) { return i; } }
            return -1;
        }

        /// 고른 대상(없거나 나갔으면 나).
        private VRCPlayerApi GiftTargetPlayer()
        {
            VRCPlayerApi p = _giftTarget >= 0 ? VRCPlayerApi.GetPlayerById(_giftTarget) : null;
            if (Utilities.IsValid(p)) { return p; }
            VRCPlayerApi me = Networking.LocalPlayer;
            _giftTarget = Utilities.IsValid(me) ? me.playerId : -1;
            return me;
        }

        [NetworkCallable]
        public void NetSetFirstModule(int index)
        {
            if (Manager) { Manager.DebugFirstModule = index; }
            _timer = 0f;
        }

        /// 패널에서 고정한 값은 %, 아니면 페이즈별 표를 쓴다.
        private string ChanceText(bool fixedValue, float chance)
        {
            return fixedValue ? Mathf.RoundToInt(chance * 100f) + "%" : "BY PHASE";
        }

        [NetworkCallable]
        public void NetSetAce(float chance)
        {
            if (Generator)
            {
                Generator.AceChance = chance;
                Generator.DebugFixedChance = true;
            }
            _timer = 0f;
        }

        [NetworkCallable]
        public void NetSetVeteran(float chance)
        {
            if (Generator)
            {
                Generator.VeteranChance = chance;
                Generator.DebugFixedChance = true;
            }
            _timer = 0f;
        }

        [NetworkCallable]
        public void NetSetBonus(float chance)
        {
            if (Manager) { Manager.DebugBonusChance = chance; }
            _timer = 0f;
        }

        [NetworkCallable]
        public void NetSetWeather(int weather)
        {
            if (Weather) { Weather.ForcedWeather = Mathf.Clamp(weather, -1, ACO_Weather.WEATHER_COUNT - 1); }   // 날씨가 1초 안에 알아채고 바꾼다
            _timer = 0f;
        }

        /// 그 프리셋이 나오는 씨앗(지형과 같은 고르기 — 씨앗만 동기화). pick < 0이면 0(무작위). 못 찾으면 0.
        private int FindSeed(int pick)
        {
            if (pick < 0) { return 0; }
            for (int i = 0; i < 4000; i++)
            {
                int seed = Random.Range(1, int.MaxValue);
                if (Terrain.PresetForSeed(seed) == pick) { return seed; }
            }
            return 0;
        }

        private string WeatherLabel(int w)
        {
            if (w < 0) { return "AUTO"; }
            return Weather && Weather.WeatherNames != null && w < Weather.WeatherNames.Length ? Weather.WeatherNames[w] : "WX " + w;
        }

        private string TerrainLabel(int preset)
        {
            if (preset < 0) { return "RANDOM"; }
            return TerrainNames != null && preset < TerrainNames.Length ? TerrainNames[preset] : "PRESET " + preset;
        }

        private ACO_PhaseModule ModuleAt(int index)
        {
            if (!Manager || Manager.Modules == null || index < 0 || index >= Manager.Modules.Length) { return null; }
            return Manager.Modules[index];
        }

        private bool Allowed()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (AllowEveryone) { return true; }
            if (!Utilities.IsValid(local)) { return false; }
            return IsAllowedName(local.displayName);
        }

        /// 그 표시 이름이 패널을 쓸 수 있는가(AllowEveryone이면 누구나). 비어 있으면 아무도.
        private bool IsAllowedName(string name)
        {
            if (AllowEveryone) { return true; }
            if (AllowedPlayers == null || AllowedPlayers.Length == 0) { return false; }
            for (int i = 0; i < AllowedPlayers.Length; i++) { if (AllowedPlayers[i] == name) { return true; } }
            return false;
        }

        private void SetMessage(string s)
        {
            if (MessageText) { MessageText.text = s; }
        }

        /// 모듈 줄: "이름 [BONUS] [OFF]   PHASE 1"(지금 첫 페이즈로 강제한 모듈).
        private void Refresh()
        {
            int n = Manager != null && Manager.Modules != null ? Manager.Modules.Length : 0;
            int rows = ModuleRows != null ? ModuleRows.Length : 0;
            for (int r = 0; r < rows; r++)
            {
                bool used = r < n && Manager.Modules[r] != null;
                if (ModuleRows[r] && ModuleRows[r].activeSelf != used) { ModuleRows[r].SetActive(used); }
                if (!used || ModuleTexts == null || r >= ModuleTexts.Length || !ModuleTexts[r]) { continue; }
                ACO_PhaseModule m = Manager.Modules[r];
                string name = m.PhaseName + (m.BonusOnly ? " <color=#FFD24D>[BONUS]</color>" : "") + (m.Enabled ? "" : " <color=#FF5544>[OFF]</color>");
                ModuleTexts[r].text = name + (Manager.DebugFirstModule == r ? "<pos=62%><color=#FFD24D>PHASE 1</color>" : "");
            }
            if (AceText) { AceText.text = "ACE CHANCE<pos=62%>" + ChanceText(Generator != null && Generator.DebugFixedChance, Generator ? Generator.AceChance : 0f); }
            if (VeteranText) { VeteranText.text = "VETERAN CHANCE<pos=62%>" + ChanceText(Generator != null && Generator.DebugFixedChance, Generator ? Generator.VeteranChance : 0f); }
            if (BonusText) { BonusText.text = "BONUS PHASE CHANCE<pos=62%>" + ChanceText(Manager != null && Manager.DebugBonusChance >= 0f, Manager ? Manager.DebugBonusChance : 0f); }
            if (WeatherText)
            {
                string now = Weather ? Weather.GetWeatherName() : "-";
                WeatherText.text = "WEATHER<pos=40%>" + (Weather ? WeatherLabel(Weather.ForcedWeather) : "-") + "<pos=62%><size=80%>NOW " + now + "</size>";
            }
            if (TerrainText)
            {
                int built = Terrain ? Terrain.GetBuiltPreset() : -1;
                string now = Terrain ? (built < 0 ? "BUILDING..." : TerrainLabel(built)) : "-";
                TerrainText.text = "TERRAIN<pos=40%>" + TerrainLabel(_terrainPick) + "<pos=62%><size=80%>NOW " + now + "</size>";
            }
            if (CreditsText) { CreditsText.text = "MY CREDITS<pos=62%>" + (Progress && Progress.IsReady() ? Progress.GetCredits().ToString("N0") + " CR" : "(LOADING)"); }
            if (PaintText)
            {
                if (!Progress || !Progress.IsReady()) { PaintText.text = "PAINT<pos=40%>(LOADING)"; }
                else
                {
                    string eq = Progress.GetPaintEquipped();
                    int total = Progress.PaintCatalog ? Progress.PaintCatalog.Count() : 0;
                    PaintText.text = "PAINT<pos=25%>" + (eq.Length > 0 ? eq.ToUpperInvariant() : "ORIGINAL") + "<pos=62%><size=80%>OWNED " + Progress.CountOwnedPaints() + "/" + total + "  MILES " + Progress.GetPaintMiles() + "</size>";
                }
            }
            if (GiftText)
            {
                VRCPlayerApi[] list = PlayerList();
                VRCPlayerApi t = GiftTargetPlayer();
                int k = Utilities.IsValid(t) ? IndexInList(list, t.playerId) : -1;
                GiftText.text = "GIFT TO<pos=25%>" + (Utilities.IsValid(t) ? "<noparse>" + t.displayName + "</noparse>" : "-") + "<pos=62%><size=80%>" + (k + 1) + " / " + list.Length + "</size>";
            }
            if (_giftWaitUntil > 0f && Time.time > _giftWaitUntil)
            {
                _giftWaitUntil = 0f;
                SetMessage("<color=#FF5544><noparse>" + _giftWaitName + "</noparse>: NO RESPONSE (LEFT, OR AN OLD BUILD)</color>");
            }
        }
    }
}
