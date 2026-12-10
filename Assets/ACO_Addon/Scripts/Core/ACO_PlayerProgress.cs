using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

namespace ACO
{
    /// 무장 모듈(ACO_DFUNC_Missile.UpgradeFamily)이 받을 강화 계열 — 인스펙터에서 드롭다운으로 고른다.
    /// 값은 ACO_PlayerProgress.FAMILY_*와 같다. None = 강화를 받지 않는다.
    public enum ACO_UpgradeFamily
    {
        Missile = 0,        // 일반 미사일 탭(피해/탄수/선회/락온 속도·거리·범위)
        SpecialAAM = 1,     // 특수 대공 탭(위와 같은 6개)
        SpecialAGM = 2,     // 특수 대지 탭(피해/탄수/폭발 반경/락온 속도·거리/재장전)
        SpecialBomb = 3,    // 특수 폭탄 탭(피해/탄수/폭발 반경)
        None = 4
    }

    /// 플레이어 진행도(로컬 전용 — 동기화 없음, 씬에 하나). 재화(크레딧)·단계식 강화·특수무장 해금을 VRChat 플레이어 영구 저장(PlayerData)에
    /// 둔다 — 월드를 나갔다 와도 남는다. 각 클라이언트는 자기 값만 읽고 쓴다. 저장 값을 다 불러오기 전(OnPlayerRestored 전)에는
    /// 아무것도 쓰지 않는다(빈 값으로 덮어쓰지 않게). 그 사이에 받은 보상은 불러온 뒤 더한다.
    ///
    /// 보상: 미션이 끝나면(성공/실패) 한 번 — (팀 점수 × TeamShare + 개인 점수 × PersonalShare) × 보정.
    ///  - 개인 점수 = 내가 격추한 표적의 점수. 작전판(ACO_MissionLog)이 SAV LastHitByPlayer로 판정해 AddPersonalScore로 넘긴다.
    ///  - 보정: 격추당할 때마다 DeathPenalty(45%)씩 깎는다. 미션 실패 또는 MinimumRewardDeaths(2)번 이상 격추당하면 최소 보상 MinimumRewardFraction(10%).
    ///    안전지대(SafeZones — 항모 갑판·기지) 밖에서 조종석을 내려도 격추로 센다(추락 직전 탈출로 페널티를 피하지 못하게).
    ///  - 이번 미션에 한 번도 출격(조종석 탑승)하지 않았으면 보상 없음(RequireSortie). F형 뒷자리에 탔으면 RearSeatShare(50%), CIC만 썼으면 CicOnlyShare(20%) — 둘 다면 큰 쪽(6-365).
    ///    뒷자리는 격추 패널티가 없다(격추 · 위험 하차는 조종사 화면만 센다).
    /// 출격·격추는 기체의 ACO_VehicleUpgrades가 알린다. 늦게 들어와도 끝나기 전에 출격했으면 보상을 받는다(팀 점수는 전체, 개인 점수는 들어온 뒤 것).
    ///
    /// 강화: 항목마다 0 ~ MaxLevel(10) 단계. 효과 배수 = 1 + UpgradeSteps × 단계. 다음 탑승부터 적용된다(ACO_VehicleUpgrades가 탑승할 때 읽는다).
    /// 최대(10단계) 배수: 피해·락온 거리·폭발 반경·기총·연료 효율 ×2.5, 탄수·재장전 ×2, 성능에 민감한 선회·락온 속도·시커 범위 ×1.5,
    /// 체력 ×4, 추력 ×2, 기동성 ×1.3, 안정성 ×1.5. 가격은 단계마다 LevelCostScale배로 오르고(10단계 = 1단계의 13배), 민감한 항목은 1단계 가격부터 비싸다.
    /// 항목 번호 = 분류(CAT_*) 순서로 이어 붙인 것: 기체 5개(체력/기동/추력/연료 효율/안정성) → 계열(FAMILY_*)별 무장 강화.
    ///  - 대공 계열(일반 미사일, 특수 대공): 피해/탄수/선회/락온 속도/락온 거리/시커 범위/재장전 7개. 락온 각도(무장 LockAngle)는 강화하지 않는다.
    ///  - 특수 대지 미사일: 피해/탄수/폭발 반경/락온 속도/락온 거리/재장전 6개(선회·시커 범위는 강화하지 않는다).
    ///  - 특수 폭탄·로켓: 피해/탄수/폭발 반경/재장전 4개(유도 성능은 강화하지 않는다).
    /// 무장이 어느 계열인지는 무장 모듈 인스펙터의 ACO_DFUNC_Missile.UpgradeFamily(드롭다운). GetFamilyUpgradeId(계열, STAT_*)로 항목 번호를 얻는다.
    /// 특수무장 해금: 무장 ID별(aco_unlock_ + ID). 가격이 0인 무장은 처음부터 해금.
    /// 저장은 항목 번호가 아니라 고정 ID로 한다(강화: aco_up_ + _upgradeKeys) — 항목을 더하거나 순서를 바꿔도 기존 기록이 틀어지지 않는다.
    /// 소모품(상점 ITEMS 탭): 장갑판/대응탄 포드/탄약 증량/연료탱크 — 종류마다 1개까지 사 둔다(aco_cons_ + _consumableKeys, 보유 1/0).
    /// 산 소모품은 탑승할 때마다 적용되고(ACO_VehicleUpgrades), 출격한 미션이 끝나 보상을 받을 때 모두 쓴 것으로 사라진다(재출격해도 그 미션 동안은 유지).
    /// 지원 호출권(6-142 · 6-143 · 6-273, 상점 SUPPORT 탭): 벙커버스터 폭격/급유 드론/가디언 드론/아군 편대 — 산 만큼 쌓이고(종류마다 CallMaxCount장) 미션이 끝나도 남는다(aco_call_ + _callKeys, 장수 int).
    /// 격납고에서 이번 출격에 가져갈 지원을 하나 고르고(aco_call_pick: 0 없음 / 1 + CALL_*) 조종석 SUPPORT 다이얼(ACO_DFUNC_Support)로 부른다.
    /// 쿨타임은 플레이어마다(CallCooldowns초 — 기체를 바꿔 타도 이어진다, 저장하지 않는다). 작전이 시작되면 모두 지운다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_PlayerProgress : UdonSharpBehaviour
    {
        // 기체
        public const int UP_HULL = 0;          // 체력
        public const int UP_MOBILITY = 1;      // 기동성(피치/요/롤)
        public const int UP_ENGINE = 2;        // 추력
        public const int UP_FUEL = 3;          // 연료 효율(소모량 ÷ 배수 — 오래 난다)
        public const int UP_COUNTERMEASURE = 4; // 대응탄 수(플레어 최대 수 — 단계마다 CountermeasurePerLevel발. 예전 안정성 자리, 새 저장 키 "countermeasure")
        public const int UP_GUN = 5;           // 기총 피해(SAV 기총 탄에 덤 피해 — ACO_GunDamageBonus)
        public const int UP_GUN_AMMO = 6;      // 기총 탄약(SAV 기총 사격 가능 시간 × 배수 — 6-257)

        // 무장 계열(ACO_UpgradeFamily와 같은 값). 이 밖의 값(None 등)은 강화 없음.
        public const int FAMILY_MISSILE = 0;   // 일반 미사일
        public const int FAMILY_SP_AAM = 1;    // 특수 대공 미사일(4AAM 등)
        public const int FAMILY_SP_AGM = 2;    // 특수 대지 미사일
        public const int FAMILY_SP_BOMB = 3;   // 특수 폭탄/로켓(무유도)

        // 계열 안의 능력치
        public const int STAT_DAMAGE = 0;      // 피해
        public const int STAT_AMMO = 1;        // 총 탄수
        public const int STAT_TURN = 2;        // 선회 속도(대공 계열)
        public const int STAT_LOCK_SPEED = 3;  // 락온 속도(락온 시간 ÷ 배수, 대공 계열 + 특수 대지)
        public const int STAT_LOCK_RANGE = 4;  // 락온 거리(대공 계열 + 특수 대지)
        public const int STAT_SEEKER = 5;      // 시커 범위 — 미사일 추적 각도(ACO_Missile.MaxTrackingAngle, 대공 계열). 락온 각도(LockAngle)가 아니다.
        public const int STAT_BLAST = 6;       // 폭발 반경(대지 계열)
        public const int STAT_RELOAD = 7;      // 재장전 속도(슬롯 장전 시간 ÷ 배수, 모든 계열)

        // 분류(상점 탭) — 항목 번호는 이 순서로 이어진다
        public const int CAT_AIRFRAME = 0;     // 0~6(기총 피해 · 탄약 포함 — 예전 OTHER 탭에서 돌아왔다, 6-142 · 6-257)
        public const int CAT_MISSILE = 1;      // 7~13
        public const int CAT_SP_AAM = 2;       // 14~20
        public const int CAT_SP_AGM = 3;       // 21~26
        public const int CAT_SP_BOMB = 4;      // 27~30
        public const int CAT_SUPPORT = 5;      // 지원 호출권 탭(강화 항목 없음 — 상점이 호출권 줄을 그린다. 예전 OTHER 탭 자리)
        public const int CATEGORY_COUNT = 6;
        public const int UPGRADE_COUNT = 31;
        public const int MAX_CATEGORY_LENGTH = 7;   // 상점 줄 수(가장 긴 탭)

        // 저장 키(PlayerData). 강화·해금은 항목 번호가 아니라 고정 ID로 저장한다 — 항목을 더하거나 순서·탭을 바꿔도 기존 기록이 틀어지지 않는다.
        private const string KEY_VERSION = "aco_ver";       // 저장 형식 버전(나중에 형식을 바꿀 때 한 번만 옮기는 데 쓴다)
        private const int DATA_VERSION = 1;
        private const string KEY_CREDITS = "aco_credits";
        /// 한 미션 최고 격추수(int) — 다른 사람 화면의 킬마크도 읽는다. 절대 바꾸지 않는다.
        public const string KEY_BEST_KILLS = "aco_best_kills";
        /// 한 미션 최고 획득 크레딧(int) — 작전판의 순위가 같은 인스턴스 사람들 것을 읽는다. 절대 바꾸지 않는다.
        public const string KEY_BEST_REWARD = "aco_best_reward";
        private const string KEY_UPGRADE = "aco_up_";        // + 강화 ID → 산 단계(int)
        private const string KEY_UNLOCK = "aco_unlock_";     // + 무장 ID(격납고 SpecialIds) → 해금(bool)
        private const string KEY_AIRCRAFT = "aco_aircraft_"; // + 기종 UnlockId(프로필) → 보유(bool) — 로드아웃 기종 탭(2026-11-28, F-35B "f35b")
        private const string KEY_SPECIAL = "aco_special_id"; // 마지막으로 고른 무장 ID(string)
        private const string KEY_CONSUMABLE = "aco_cons_";   // + 소모품 ID → 보유(int 1/0)
        private const string KEY_CONSUMABLE_AUTO = "aco_cons_auto_";   // + 소모품 ID → 자동 구매(int 1/0, 6-476)
        private const string KEY_CALL = "aco_call_";         // + 호출권 ID → 장수(int)
        private const string KEY_CALL_PICK = "aco_call_pick"; // 격납고에서 고른 지원(int: 0 없음, 1 + CALL_*)
        private const string KEY_PREF_AIRCRAFT = "aco_pref_aircraft"; // 선호 기종(int — 기종 번호 = 프로필 순서, 0 E · 1 F · 2 F-35B). 명단 칸에 들어가면 이 기종으로(2026-11-28)
        private const string KEY_SET_MOBILITY = "aco_set_mobility"; // 기동성 적용 단계(int: -1 = 최대(구매 따라감), 0~ = 고정 — 6-345)
        private const string KEY_SET_ENGINE = "aco_set_engine";     // 출력 적용 단계(같은 규칙)
        // 조종사 기록(6-341) — 절대 바꾸지 않는다
        private const string KEY_STAT_CLEARS = "aco_stat_clears";
        private const string KEY_STAT_CLEARS5 = "aco_stat_clears5";
        private const string KEY_STAT_KILLS = "aco_stat_kills";
        private const string KEY_STAT_FLIGHT = "aco_stat_flight";      // 초
        private const string KEY_STAT_CIC_BEST = "aco_stat_cic_best";
        private const string KEY_STAT_CIC_KILLS = "aco_stat_cic_kills";
        private const string KEY_STAT_WSO_KILLS = "aco_stat_wso_kills";     // F형 뒷자리에 앉아 있는 동안의 격추(6-365)
        private const string KEY_STAT_WSO_BEST = "aco_stat_wso_best";       // 후방석 한 미션 최고 격추(6-365). 옛 "aco_stat_wso_clears"(후방석 성공 — 일반 성공과 겹쳐 뺐다)는 다시 쓰지 않는다
        private const string KEY_BOSS = "aco_boss_";                   // + 보스 ID + "_kills"(int) / "_flags"(int, BOSS_FLAG_*)
        // 기체 도장(6-367) — 도장 ID는 ACO_PaintCatalog(표 이름). 절대 바꾸지 않는다
        // 보유는 키 하나에 비트로(2026-11-25 사용자 "비트로 하자" — 도장마다 키를 만들면 PlayerData 100KB를 빨리 먹는다):
        // 비트 i = 도장 목록 번호 i. 목록은 끝에 붙이기만(생성기가 Tools/aco_paint_ids.lock으로 앞 순서를 검사) — 번호가 안 바뀐다
        private const string KEY_PAINT_BITS = "aco_paint_bits";
        private const string KEY_PAINT_EQ = "aco_paint_eq";      // 장착한 도장 ID(string, "" = 원래 도장)
        private const string KEY_PAINT_MILES = "aco_paint_miles"; // 가챠 마일리지(int — 중복마다 +1, 교환에 등급별 10 · 20 · 40)

        // 기록 분류(ACO_PilotRecord와 같은 번호)
        public const int STAT_LEVEL = 0;
        public const int STAT_CLEARS = 1;
        public const int STAT_CLEARS5 = 2;
        public const int STAT_KILLS = 3;
        public const int STAT_FLIGHT = 4;
        public const int STAT_CIC_BEST = 5;
        public const int STAT_CIC_KILLS = 6;
        public const int STAT_WSO_KILLS = 7;
        public const int STAT_WSO_BEST = 8;
        public const int BOSS_FLAG_S = 1;       // 보스 페이즈를 클리어한 미션이 S랭크
        public const int BOSS_FLAG_SOLO = 2;    // 위 + 출격 1명(나) + 미션 시작부터 있었음
        public const int BOSS_FLAG_PARTY = 4;   // 위 + 출격 4명 이상 + 미션 시작부터 있었음
        // 보스 기록 ID(페이즈 모듈 GetAchievementId와 같은 값) — 순서 = 기록판 순서. 절대 바꾸지 않는다(새 보스는 끝에)
        private string[] _bossIds = new string[] { "borderless", "luna", "twins", "shade", "mrs", "fortress", "landship", "lance", "submarine", "caliburn", "hydra", "8294sq", "scarlet", "ckw" };

        // 소모품(CONS_* 순서). 저장 ID는 절대 바꾸거나 재사용하지 않는다(인스펙터에 두지 않는다).
        public const int CONS_ARMOR = 0;      // 장갑판: 체력 배수
        public const int CONS_CM = 1;         // 대응탄 포드: 플레어 수 배수
        public const int CONS_AMMO = 2;       // 탄약 증량: 특수무장(대공·대지·폭탄 계열) 탄수 배수
        public const int CONS_FUEL = 3;       // 연료탱크: 연료 용량 배수
        public const int CONSUMABLE_COUNT = 4;
        private string[] _consumableKeys = new string[] { "armor", "countermeasure", "ammo", "fuel_tank" };

        // 지원 호출권(CALL_* 순서). 저장 ID는 절대 바꾸거나 재사용하지 않는다.
        public const int CALL_NONE = -1;
        public const int CALL_STRIKE = 0;     // 벙커버스터 폭격(타게팅 포드 레이저로 지역 지정)
        public const int CALL_TANKER = 1;     // 급유 드론(연결 3초 뒤 연료·체력·무장 가득)
        public const int CALL_GUARDIAN = 2;   // 가디언 드론(옆에 붙어 나를 노린 미사일 요격 — 6-143)
        public const int CALL_WINGMEN = 3;    // 아군 편대(AI 전투기 2기가 180초 동안 공중 → 지상 순으로 싸운다 — 6-273)
        public const int CALL_COUNT = 4;
        private string[] _callKeys = new string[] { "strike", "tanker", "guardian", "wingmen" };

        // 강화 저장 ID(항목 번호 순 — UpgradeNames/Steps/BaseCosts와 같은 자리). 인스펙터에 두지 않는다(실수로 바뀌지 않게).
        // 규칙: 한 번 쓴 ID는 절대 바꾸거나 다른 항목에 재사용하지 않는다. 새 항목은 아무 자리에나 넣고 새 ID를 준다.
        // 항목을 빼면 ID도 빼면 된다(저장된 값은 쓰이지 않고 남을 뿐). 효과 수치·가격·표시 이름은 언제든 바꿔도 된다.
        private string[] _upgradeKeyFull = new string[0];
        private bool _upgradeKeysReady;
        private string[] _upgradeKeys = new string[] {
            "hull", "mobility", "engine", "fuel", "countermeasure", "gun_damage", "gun_ammo",   // 4: 예전 "stability"(기동성에 합쳤다 — 그 키는 다시 쓰지 않는다). gun_ammo 6-257
            "msl_damage", "msl_ammo", "msl_turn", "msl_lock_speed", "msl_lock_range", "msl_seeker", "msl_reload",
            "aam_damage", "aam_ammo", "aam_turn", "aam_lock_speed", "aam_lock_range", "aam_seeker", "aam_reload",
            "agm_damage", "agm_ammo", "agm_blast", "agm_lock_speed", "agm_lock_range", "agm_reload",
            "bomb_damage", "bomb_ammo", "bomb_blast", "bomb_reload" };

        [Header("참조")]
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 미션 관리자를 넣는다")]
        public ACO_MissionManager Manager;
        [Tooltip("플레이어 기체(Bake) — 미션에 출격한 사람 수(보스 칭호 솔로 · 4인, 6-341)를 조종석에서 센다")]
        public SaccEntity[] Vehicles;
        [Tooltip("조종사 기록판(Bake) — 칭호 글자 앞 아이콘(등급 색)을 받는다")]
        public ACO_PilotRecord Record;
        [Tooltip("후원 자판기(Bake, 6-451) — 다른 사람의 후원 칭호는 그 사람이 상품을 가졌을 때만 보인다")]
        public ACO_SupporterBoard Supporter;
        [Tooltip("번역 장치(6-166). Bake가 넣는다. 이름 · 효과 · 보상 요약을 지금 언어로 돌려준다(비면 영어 — 아래 이름 배열)")]
        public ACO_Localization Loc;

        [Header("보상")]
        [Tooltip("팀 점수 중 받는 비율")]
        public float TeamShare = 0.5f;
        [Tooltip("개인 점수(내 격추 점수) 중 받는 비율")]
        public float PersonalShare = 1f;
        [Tooltip("격추당할 때마다 깎는 비율(총보상 기준)")]
        [Range(0f, 1f)] public float DeathPenalty = 0.45f;
        [Tooltip("S 랭크(팀 무격추)로 클리어하면 보상에 더하는 비율(6-297)")]
        public float RankSBonus = 0.2f;
        [Tooltip("이만큼 격추당하면 최소 보상만 받는다")]
        public int MinimumRewardDeaths = 2;
        [Tooltip("최소 보상 비율(미션 실패 또는 MinimumRewardDeaths번 이상 격추)")]
        [Range(0f, 1f)] public float MinimumRewardFraction = 0.1f;
        [Tooltip("켜면 이번 미션에 출격(조종석 탑승)한 적이 없으면 보상이 없다")]
        public bool RequireSortie = true;
        [Tooltip("CIC 도구(6-275)만 쓰고 출격하지 않았으면 보상의 이 비율만 받는다")]
        [Range(0f, 1f)] public float CicOnlyShare = 0.2f;
        [Tooltip("조종석에 앉지 않고 F형 뒷자리(WSO)에만 탔으면 보상의 이 비율만 받는다(6-365)")]
        [Range(0f, 1f)] public float RearSeatShare = 0.5f;
        [Tooltip("미션이 끝나고 보상을 계산하기까지 기다리는 시간(초) — 작전판이 마지막 격추를 넘길 시간")]
        public float RewardDelay = 2f;
        [Tooltip("처음 들어온 플레이어의 크레딧")]
        public int StartingCredits = 0;
        [Tooltip("테스트용: 플레이 모드에서 0 이상을 넣으면 내 크레딧을 그 값으로 바꾸고(저장 포함) -1로 돌아간다. 평소엔 -1로 둔다")]
        public int DebugSetCredits = -1;

        [Header("안전지대")]
        [Tooltip("이 콜라이더들의 영역(바운딩 박스 — 축에 맞춘 상자) 안에서 내리면 격추로 치지 않는다(항모 갑판, 기지 등). "
            + "밖에서 미션 중에 내리면 격추로 센다. 비우면 어디서 내려도 페널티 없음")]
        public Collider[] SafeZones;
        [Tooltip("함내 구역. Bake가 넣는다. 격실 안도 안전지대다")]
        public ACO_InteriorZone Interior;

        [Header("강화 (항목 번호 순: 기체 7(기총 피해 · 탄약 포함) / 일반 미사일 7 / 특수 대공 7 / 특수 대지 6 / 특수 폭탄 4)")]
        public string[] UpgradeNames = new string[] {
            "HULL ARMOR", "MOBILITY", "ENGINE", "FUEL EFFICIENCY", "COUNTERMEASURES", "GUN DAMAGE", "GUN AMMO",
            "DAMAGE", "CAPACITY", "TURN RATE", "LOCK SPEED", "LOCK RANGE", "SEEKER CONE", "RELOAD SPEED",
            "DAMAGE", "CAPACITY", "TURN RATE", "LOCK SPEED", "LOCK RANGE", "SEEKER CONE", "RELOAD SPEED",
            "DAMAGE", "CAPACITY", "BLAST RADIUS", "LOCK SPEED", "LOCK RANGE", "RELOAD SPEED",
            "DAMAGE", "CAPACITY", "BLAST RADIUS", "RELOAD SPEED" };
        [Tooltip("단계마다 늘어나는 배수(0.1 = 단계당 +10%, 10단계 ×2). 락온 속도·재장전 속도는 시간이 그만큼 짧아진다(1 + 배수로 나눔). "
            + "SEEKER CONE = 미사일 시커 범위(추적 각도) — 락온 각도가 아니다")]
        public float[] UpgradeSteps = new float[] {
            // 체력 ×4, 기동 ×1.3, 추력 ×2, 연료 효율 ×2.5, 대응탄 수(배수 아님 — CountermeasurePerLevel발씩), 기총 ×2.5, 기총 탄약 ×5
            0.30f, 0.03f, 0.10f, 0.15f, 0f, 0.15f, 0.40f,
            // 피해 ×2.5, 탄수 ×2, 선회 ×1.5, 락온 속도 ×1.5, 락온 거리 ×2.5, 시커 범위 ×1.5, 재장전 ×2
            0.15f, 0.10f, 0.05f, 0.05f, 0.15f, 0.05f, 0.10f,
            0.15f, 0.10f, 0.05f, 0.05f, 0.15f, 0.05f, 0.10f,
            // 특수 대지: 피해 ×2.5, 탄수 ×2, 폭발 반경 ×2.5, 락온 속도 ×1.5, 락온 거리 ×2.5, 재장전 ×2
            0.15f, 0.10f, 0.15f, 0.05f, 0.15f, 0.10f,
            // 특수 폭탄: 피해 ×2.5, 탄수 ×2, 폭발 반경 ×2.5, 재장전 ×2
            0.15f, 0.10f, 0.15f, 0.10f };
        [Tooltip("1단계 가격. n단계 가격 = 이 값 × LevelCostScale[n-1]. 성능에 민감한 항목(기동·선회·락온 속도·시커 범위)은 1단계부터 비싸다")]
        public int[] UpgradeBaseCosts = new int[] {
            1500, 2500, 2000, 1000, 1500, 1500, 1200,
            1500, 1500, 2500, 2000, 1200, 2500, 2000,
            2000, 2000, 3000, 2500, 1500, 3000, 2500,
            2000, 2000, 2000, 2500, 1500, 2500,
            2000, 2000, 2000, 2500 };
        [Tooltip("단계별 가격 배수. 길이 = 최대 단계(10). 뒤로 갈수록 가파르게 오른다")]
        public float[] LevelCostScale = new float[] { 1f, 1.4f, 1.9f, 2.6f, 3.5f, 4.6f, 6f, 7.8f, 10f, 13f };

        [Header("소모품 장비 (상점 EQUIPMENT 탭 — CONS_* 순서: 장갑판, 대응탄 포드, 탄약 증량, 연료탱크)")]
        public string[] ConsumableNames = new string[] { "ARMOR PLATE", "CM POD", "EXTRA AMMO", "FUEL TANK" };
        [Tooltip("상점에 보일 효과 한 줄")]
        public string[] ConsumableEffects = new string[] { "HULL +25%", "FLARES +50%", "SP. AMMO +50%", "FUEL +50%" };
        [Tooltip("효과 배수(체력·플레어 수·특수무장 탄수·연료 용량)")]
        public float[] ConsumableFactors = new float[] { 1.25f, 1.5f, 1.5f, 1.5f };
        public int[] ConsumablePrices = new int[] { 1500, 800, 1200, 600 };

        [Header("지원 호출권 (상점 SUPPORT 탭 — CALL_* 순서: 벙커버스터, 급유 드론, 가디언 드론, 아군 편대)")]
        public string[] CallNames = new string[] { "BUNKER BUSTER", "TANKER DRONE", "GUARDIAN DRONE", "WINGMEN" };
        public int[] CallPrices = new int[] { 10000, 4800, 8000, 5000 };
        [Tooltip("다시 부를 수 있기까지(초). 급유 드론은 돌아가기만 해도(호출권은 그대로), 가디언 · 아군 편대는 돌아간 뒤부터 쿨타임이 돈다")]
        public float[] CallCooldowns = new float[] { 120f, 180f, 150f, 30f };
        [Tooltip("종류마다 가질 수 있는 최대 장수")]
        public int CallMaxCount = 9;

        private bool _restored;
        private bool[] _consumables = new bool[CONSUMABLE_COUNT];
        // 장비 자동 구매(6-476): 켠 장비는 미션이 끝날 때 · 불러오기 직후 없으면 다시 산다. 마지막 결과(비트 = CONS_*)는 상점 메시지 줄이 보여 준다.
        private bool[] _consAuto = new bool[CONSUMABLE_COUNT];
        private int _autoSerial;
        private int _autoBought;
        private int _autoSkipped;
        private int _autoCost;
        private int[] _calls = new int[CALL_COUNT];
        private float[] _callReadyAt = new float[CALL_COUNT];
        private int _callPick = CALL_NONE;
        private int _setMobility = -1;   // 적용 단계 설정(-1 = 최대 — 구매를 따라간다, 6-345)
        private int _setEngine = -1;
        private int _credits;
        private int _pendingCredits;   // 불러오기 전에 받은 보상
        private int[] _levels = new int[UPGRADE_COUNT];
        private string _unlocked = "|";   // 해금한 무장 ID 캐시("|4AAM|UGB|") — 없으면 저장 값을 읽어 채운다
        private string _savedSpecial = "";
        private byte[] _paintBits = new byte[0];   // 가진 도장 비트(불러올 때 읽고, 얻을 때만 저장)
        private string _paintEq = "";       // 장착한 도장 ID
        private ACO_VehiclePaint _paintVehicle;   // 지금 조종 중인 기체의 도장(장착을 바꾸면 다시 보낸다)
        private int _version;          // 값이 바뀔 때마다 +1(UI가 다시 그릴지 판단)

        // 이번 미션
        private bool _inMission;
        private int _missionStart;
        private bool _sortied;
        private bool _cicUsed;      // 이번 미션에 CIC 도구를 썼다(6-275)
        private bool _lastCicOnly;
        private bool _lastRearOnly;
        private bool _piloting;
        private bool _rearSeated;   // 지금 F형 뒷자리(ACO_WsoWeapon이 알린다)
        private int _rearSeatCount; // 켜짐을 알린 ACO_WsoWeapon 수
        private bool _rearSortied;  // 이번 미션에 뒷자리에 탔다(6-365)
        private int _missionWsoKills;
        private int _deaths;
        /// 자유 비행 모드(게임 진행이 넣는다): 내려도 기체 사양을 되돌리지 않는다.
        [System.NonSerialized] public bool FreeFlight;
        private int _personalScore;
        private int _missionKills;
        private int _bestKills;
        private int _bestReward;
        private bool _rewarded;
        private float _rewardAt = -1f;
        private float _pollTimer;

        // 지난 보상(표시용)
        private bool _hasLastReward;
        private int _lastReward;
        private int _lastTeamPart;
        private int _lastPersonalPart;
        private float _lastFraction;
        private bool _lastRankS;
        private int _lastDeaths;
        private bool _lastSortied;
        private int _lastMission;

        // ───────────── 저장 ─────────────

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal) { return; }

            if (_upgradeKeys.Length != UPGRADE_COUNT)
            {
                Debug.LogError("[ACO] 진행도: 강화 저장 ID 수(" + _upgradeKeys.Length + ")가 강화 항목 수(" + UPGRADE_COUNT + ")와 다릅니다 — 강화를 저장하지 않습니다.");
            }
            int v;
            _credits = PlayerData.TryGetInt(player, KEY_CREDITS, out v) ? v : StartingCredits;
            int savedKills = PlayerData.TryGetInt(player, KEY_BEST_KILLS, out v) ? v : 0;
            // 불러오기 전에 끝난 미션의 기록이 더 크면 지금 저장한다
            if (_bestKills > savedKills) { PlayerData.SetInt(KEY_BEST_KILLS, _bestKills); }
            else { _bestKills = savedKills; }
            int savedReward = PlayerData.TryGetInt(player, KEY_BEST_REWARD, out v) ? v : 0;
            if (_bestReward > savedReward) { PlayerData.SetInt(KEY_BEST_REWARD, _bestReward); }
            else { _bestReward = savedReward; }
            for (int i = 0; i < UPGRADE_COUNT; i++)
            {
                string key = UpgradeKey(i);
                _levels[i] = key != "" && PlayerData.TryGetInt(player, key, out v) ? Mathf.Clamp(v, 0, GetMaxLevel()) : 0;
            }
            for (int c = 0; c < CONSUMABLE_COUNT; c++)
            {
                _consumables[c] = c < _consumableKeys.Length && PlayerData.TryGetInt(player, KEY_CONSUMABLE + _consumableKeys[c], out v) && v > 0;
                _consAuto[c] = c < _consumableKeys.Length && PlayerData.TryGetInt(player, KEY_CONSUMABLE_AUTO + _consumableKeys[c], out v) && v > 0;
            }
            for (int c = 0; c < CALL_COUNT; c++)
            {
                _calls[c] = c < _callKeys.Length && PlayerData.TryGetInt(player, KEY_CALL + _callKeys[c], out v) ? Mathf.Clamp(v, 0, 99) : 0;
            }
            _callPick = PlayerData.TryGetInt(player, KEY_CALL_PICK, out v) && v >= 1 && v <= CALL_COUNT ? v - 1 : CALL_NONE;
            _setMobility = PlayerData.TryGetInt(player, KEY_SET_MOBILITY, out v) && v >= 0 ? v : -1;
            _prefAircraft = PlayerData.TryGetInt(player, KEY_PREF_AIRCRAFT, out v) && v >= 0 ? v : -1;
            _setEngine = PlayerData.TryGetInt(player, KEY_SET_ENGINE, out v) && v >= 0 ? v : -1;
            string s;
            _savedSpecial = PlayerData.TryGetString(player, KEY_SPECIAL, out s) ? s : "";
            _paintEq = PlayerData.TryGetString(player, KEY_PAINT_EQ, out s) && s != null ? s : "";
            byte[] bits;
            _paintBits = PlayerData.TryGetBytes(player, KEY_PAINT_BITS, out bits) && bits != null ? bits : new byte[0];
            _paintMiles = PlayerData.TryGetInt(player, KEY_PAINT_MILES, out v) && v > 0 ? v : 0;
            _prestige = PlayerData.TryGetInt(player, KEY_PRESTIGE, out v) && v > 0 ? v : 0;
            if (!PlayerData.TryGetInt(player, KEY_VERSION, out v)) { PlayerData.SetInt(KEY_VERSION, DATA_VERSION); }
            RestoreRecords(player);
            _restored = true;
            if (_recordDirty || _flightUnsaved > 0) { _recordDirty = false; SaveRecords(); }

            if (_pendingCredits != 0)
            {
                _credits += _pendingCredits;
                _pendingCredits = 0;
            }
            PlayerData.SetInt(KEY_CREDITS, _credits);
            AutoBuyConsumables();   // 6-476: 자동 구매를 켰는데 없는 장비(지난번 크레딧 부족 · 불러오기 전에 끝난 미션)
            _version++;
            // 저장을 불러오기 전에 탔으면 원래 도장(-1)을 보냈다 — 불러온 장착 도장을 다시 보낸다(2026-11-26 디버깅)
            if (_paintVehicle) { _paintVehicle.LocalPilotEnter(); }
        }

        private void SaveCredits()
        {
            if (_restored) { PlayerData.SetInt(KEY_CREDITS, _credits); }
        }

        // ───────────── 조회 ─────────────

        /// 저장 값을 다 불러왔는가(그 전에는 구매할 수 없다).
        public bool IsReady() { return _restored; }
        public int GetVersion() { return _version; }
        public bool IsRestored() { return _restored; }
        public int GetCredits() { return _restored ? _credits : _pendingCredits; }

        public int GetMaxLevel() { return LevelCostScale != null ? LevelCostScale.Length : 0; }

        // ───────────── 조종사 기록 (6-341 — 내 PlayerData, 칭호 판정은 ACO_PilotRecord) ─────────────

        private int _statClears;
        private int _statClears5;
        private int _statKills;
        private int _statFlight;      // 초
        private int _statCicBest;
        private int _statCicKills;
        private int _statWsoKills;
        private int _statWsoBest;
        private int[] _bossKills = new int[16];
        private int[] _bossFlags = new int[16];
        private string _titleId = "";
        private float _flightFrac;
        private float _flightSaveTimer;
        private int _flightUnsaved;
        private SaccAirVehicle _flightVehicle;
        private bool _recordDirty;    // 불러오기 전에 쌓인 기록이 있다
        private int _joinMs;
        private bool _fromStart;      // 이번 미션을 시작부터 봤다(솔로 · 4인 칭호 조건)
        private int _seenCleared;     // 이번 미션에서 본 페이즈 종료 수
        private int _pendingBoss;     // 이번 미션에 참가 중 클리어한 보스(비트 = 보스 번호)
        private int[] _sortieIds = new int[32];
        private int _sortieCount;
        private bool _rearRode;       // 이번 미션에 참가자 기체 후방석에 누가 탄 적이 있다(처형인 조건)

        public int GetBossCount() { return _bossIds.Length; }
        public string GetBossId(int b) { return b >= 0 && b < _bossIds.Length ? _bossIds[b] : ""; }
        public int GetBossKills(int b) { return b >= 0 && b < _bossIds.Length ? _bossKills[b] : 0; }
        public int GetBossFlags(int b) { return b >= 0 && b < _bossIds.Length ? _bossFlags[b] : 0; }
        public string GetTitleId() { return _titleId; }

        /// 기록 값(STAT_*). 레벨은 내 강화 단계 합.
        public int GetStat(int stat)
        {
            // 레벨 칭호는 프레스티지로 되돌린 단계까지 친다(프레스티지해도 레벨 칭호를 잃지 않게)
            if (stat == STAT_LEVEL) { return Mathf.Max(GetPlayerLevel(Networking.LocalPlayer), 0) + GetPrestige() * GetPlayerLevelMax(); }
            if (stat == STAT_CLEARS) { return _statClears; }
            if (stat == STAT_CLEARS5) { return _statClears5; }
            if (stat == STAT_KILLS) { return _statKills; }
            if (stat == STAT_FLIGHT) { return _statFlight; }
            if (stat == STAT_CIC_BEST) { return _statCicBest; }
            if (stat == STAT_CIC_KILLS) { return _statCicKills; }
            if (stat == STAT_WSO_KILLS) { return _statWsoKills; }
            if (stat == STAT_WSO_BEST) { return _statWsoBest; }
            return 0;
        }

        /// 칭호 장착(""= 없음). 다른 사람 화면은 PlayerData로 읽는다.
        public void SetTitle(string id)
        {
            if (!_restored) { return; }
            if (id == null) { id = ""; }
            if (id == _titleId) { return; }
            _titleId = id;
            PlayerData.SetString(KEY_TITLE, id);
            _version++;
        }

        // ───────────── 기체 도장 (6-367 — 내 PlayerData, 기체에 칠하는 건 ACO_VehiclePaint) ─────────────

        [Tooltip("도장 목록(Bake가 넣는다 — 같은 오브젝트)")]
        public ACO_PaintCatalog PaintCatalog;

        /// 그 도장을 가졌는가(""= 원래 도장은 늘 가짐). 불러오기 전에는 없음.
        public bool HasPaint(string id)
        {
            if (string.IsNullOrEmpty(id)) { return true; }
            if (!_restored || !PaintCatalog) { return false; }
            return HasPaintIndex(PaintCatalog.IndexOf(id));
        }

        /// 도장 목록 번호로 — 고르기 화면이 카드마다 부른다(ID 찾기 없이).
        public bool HasPaintIndex(int idx)
        {
            if (!_restored || idx < 0) { return false; }
            int b = idx >> 3;
            if (b >= _paintBits.Length) { return false; }
            return (_paintBits[b] & (1 << (idx & 7))) != 0;
        }

        /// 비트 하나를 켠다(저장은 부른 쪽이). 배열이 짧으면 늘린다. 켰으면 true.
        private bool SetPaintBit(int idx)
        {
            if (idx < 0 || HasPaintIndex(idx)) { return false; }
            int b = idx >> 3;
            if (b >= _paintBits.Length)
            {
                byte[] grown = new byte[b + 1];
                for (int i = 0; i < _paintBits.Length; i++) { grown[i] = _paintBits[i]; }
                _paintBits = grown;
            }
            _paintBits[b] = (byte)(_paintBits[b] | (1 << (idx & 7)));
            return true;
        }

        /// 도장을 갖게 한다(가챠 · 디버그). 저장까지.
        public void UnlockPaint(string id)
        {
            if (!_restored || string.IsNullOrEmpty(id) || !PaintCatalog) { return; }
            if (!SetPaintBit(PaintCatalog.IndexOf(id))) { return; }
            PlayerData.SetBytes(KEY_PAINT_BITS, _paintBits);
            _version++;
        }

        /// 장착한 도장 ID(""= 원래 도장). 못 가진 도장이 저장돼 있으면(디버그로 장착 후 등) 원래 도장.
        public string GetPaintEquipped()
        {
            if (!_restored || !HasPaint(_paintEq)) { return ""; }
            return _paintEq;
        }

        /// 도장 장착(""= 원래 도장). 가진 도장만. 조종 중이면 기체에 바로 다시 보낸다.
        public bool EquipPaint(string id)
        {
            if (!_restored) { return false; }
            if (id == null) { id = ""; }
            if (!HasPaint(id)) { return false; }
            if (id != _paintEq)
            {
                _paintEq = id;
                PlayerData.SetString(KEY_PAINT_EQ, id);
                _version++;
            }
            if (_paintVehicle) { _paintVehicle.LocalPilotEnter(); }
            return true;
        }

        /// 기체 도장이 알린다: 내가 이 기체 조종석에 앉았다 / 내렸다.
        public void SetPaintVehicle(ACO_VehiclePaint v) { _paintVehicle = v; }
        public void ClearPaintVehicle(ACO_VehiclePaint v) { if (_paintVehicle == v) { _paintVehicle = null; } }

        /// 디버그 패널: 가진 도장 중 다음/이전(원래 도장 포함)으로 장착. 장착한 ID를 돌려준다.
        public string DebugPaintStep(int dir)
        {
            if (!_restored || !PaintCatalog) { return GetPaintEquipped(); }
            int n = PaintCatalog.Count();
            int cur = PaintCatalog.IndexOf(GetPaintEquipped());   // -1 = 원래
            for (int k = 0; k < n + 1; k++)
            {
                cur += dir >= 0 ? 1 : -1;
                if (cur >= n) { cur = -1; }
                if (cur < -1) { cur = n - 1; }
                if (cur < 0) { break; }
                if (!PaintCatalog.IsHidden(cur) && HasPaintIndex(cur)) { break; }
            }
            EquipPaint(cur < 0 ? "" : PaintCatalog.GetId(cur));
            return GetPaintEquipped();
        }

        /// 디버그 패널: 숨기지 않은 도장을 모두 갖게 한다(저장까지 — 테스트 계정용).
        public void DebugUnlockAllPaints()
        {
            if (!_restored || !PaintCatalog) { return; }
            int n = PaintCatalog.Count();
            bool any = false;
            for (int i = 0; i < n; i++) { if (!PaintCatalog.IsHidden(i) && SetPaintBit(i)) { any = true; } }
            if (!any) { return; }
            PlayerData.SetBytes(KEY_PAINT_BITS, _paintBits);   // 한 번만 저장
            _version++;
        }

        // ───────────── 도장 가챠 (6-367 — 격납고 보급 상자 ACO_SupplyCrate가 부른다) ─────────────

        public const int PAINT_MILES_BAR = 40;    // 마일리지 막대 한 칸 끝(가장 비싼 교환 — 레전드)
        public const int DRAW_NOT_READY = -1;     // 저장 값을 아직 못 불러옴
        public const int DRAW_NO_CREDITS = -2;
        public const int DRAW_ALL_OWNED = -3;     // 숨기지 않은 도장을 다 가짐(뽑아도 중복뿐이라 막는다)
        public const int DRAW_EMPTY = -4;         // 목록이 없다
        private int _paintMiles;
        private bool _lastDrawDup;

        [Tooltip("등급별 교환 마일리지(0 일반 · 1 레어 · 2 레전드 — 2026-11-26 사용자 \"80은 가혹\" → 10 · 20 · 40)")]
        public int[] PaintExchangeCosts = { 10, 20, 40 };
        [Tooltip("중복 때 얻는 마일리지(등급별 — 2026-11-26 사용자 \"일반 1 · 레어 2 · 레전드 3\")")]
        public int[] PaintDupMiles = { 1, 2, 3 };

        /// 이 등급의 도장이 중복으로 나왔을 때 얻는 마일리지.
        public int GetDupMiles(int tier)
        {
            if (PaintDupMiles == null || PaintDupMiles.Length == 0) { return 1; }
            return Mathf.Max(0, PaintDupMiles[Mathf.Clamp(tier, 0, PaintDupMiles.Length - 1)]);
        }

        /// 이 도장을 마일리지로 바꾸는 값(등급별).
        public int GetExchangeCost(int idx)
        {
            int tier = PaintCatalog ? PaintCatalog.GetTier(idx) : 0;
            if (PaintExchangeCosts == null || PaintExchangeCosts.Length == 0) { return 20; }
            return Mathf.Max(1, PaintExchangeCosts[Mathf.Clamp(tier, 0, PaintExchangeCosts.Length - 1)]);
        }

        /// 마일리지(중복으로 쌓인 수).
        public int GetPaintMiles() { return _restored ? _paintMiles : 0; }

        /// 마지막 DrawPaint 결과가 중복이었나.
        public bool LastDrawDuplicate() { return _lastDrawDup; }

        /// 숨기지 않은 도장을 다 가졌나.
        public bool OwnsAllPaints()
        {
            if (!_restored || !PaintCatalog) { return false; }
            int n = PaintCatalog.Count();
            for (int i = 0; i < n; i++) { if (!PaintCatalog.IsHidden(i) && !HasPaintIndex(i)) { return false; } }
            return true;
        }

        /// 뽑기 한 번: 크레딧을 빼고 등급을 먼저 고른 뒤(tierChance[등급] — 등급 합계 확률, 도장이 없는 등급은 빼고 나머지로 나눈다)
        /// 그 등급의 숨기지 않은 도장 중 하나를 균등하게 고른다. 등급이 하나도 없으면(chance 없음) 전체 균등.
        /// 새 도장이면 보유 비트를, 중복이면 마일리지(등급별 GetDupMiles)를 바로 저장한다(연출 전에 — 중간에 나가도 남는다).
        /// 반환 = 도장 번호(0 이상) 또는 DRAW_*. 중복 여부는 LastDrawDuplicate().
        public int DrawPaint(int price, int[] tierChance)
        {
            if (!_restored) { return DRAW_NOT_READY; }
            if (!PaintCatalog || PaintCatalog.Count() == 0) { return DRAW_EMPTY; }
            if (OwnsAllPaints()) { return DRAW_ALL_OWNED; }
            if (_credits < price) { return DRAW_NO_CREDITS; }
            int n = PaintCatalog.Count();
            int tiers = tierChance != null && tierChance.Length > 0 ? tierChance.Length : 1;
            int[] count = new int[tiers];
            for (int i = 0; i < n; i++)
            {
                if (PaintCatalog.IsHidden(i)) { continue; }
                count[Mathf.Clamp(PaintCatalog.GetTier(i), 0, tiers - 1)]++;
            }
            int sum = 0;
            for (int t = 0; t < tiers; t++) { if (count[t] > 0) { sum += TierChance(tierChance, t); } }
            if (sum <= 0) { return DRAW_EMPTY; }
            int roll = Random.Range(0, sum);
            int tier = 0;
            for (int t = 0; t < tiers; t++)
            {
                if (count[t] <= 0) { continue; }
                roll -= TierChance(tierChance, t);
                if (roll < 0) { tier = t; break; }
            }
            int pick = Random.Range(0, count[tier]);
            int idx = -1;
            for (int i = 0; i < n; i++)
            {
                if (PaintCatalog.IsHidden(i) || Mathf.Clamp(PaintCatalog.GetTier(i), 0, tiers - 1) != tier) { continue; }
                if (pick == 0) { idx = i; break; }
                pick--;
            }
            if (idx < 0) { return DRAW_EMPTY; }
            _credits -= price;
            SaveCredits();
            _lastDrawDup = HasPaintIndex(idx);
            if (_lastDrawDup)
            {
                _paintMiles += GetDupMiles(PaintCatalog.GetTier(idx));
                PlayerData.SetInt(KEY_PAINT_MILES, _paintMiles);
            }
            else
            {
                SetPaintBit(idx);
                PlayerData.SetBytes(KEY_PAINT_BITS, _paintBits);
            }
            _version++;
            return idx;
        }

        private int TierChance(int[] c, int tier)
        {
            if (c == null || tier < 0 || tier >= c.Length) { return 1; }
            return Mathf.Max(0, c[tier]);
        }

        /// 마일리지로 못 가진 도장 하나와 교환(값 = 등급별 GetExchangeCost — 숨긴 도장 · 이미 가진 도장은 안 됨). 저장까지.
        public bool ExchangePaint(int idx)
        {
            if (!_restored || !PaintCatalog || !PaintCatalog.Valid(idx) || PaintCatalog.IsHidden(idx)) { return false; }
            int cost = GetExchangeCost(idx);
            if (HasPaintIndex(idx) || _paintMiles < cost) { return false; }
            _paintMiles -= cost;
            SetPaintBit(idx);
            PlayerData.SetBytes(KEY_PAINT_BITS, _paintBits);
            PlayerData.SetInt(KEY_PAINT_MILES, _paintMiles);
            _version++;
            return true;
        }

        /// 크레딧 쓰기(자판기 음료 6-452 등 — 저장까지). 불러오기 전이거나 모자라면 false(그대로 둔다).
        public bool SpendCredits(int n)
        {
            if (!_restored || n < 0 || _credits < n) { return false; }
            _credits -= n;
            SaveCredits();
            _version++;
            return true;
        }

        /// 디버그 패널 지급(관리자 → 이 플레이어, 2026-11-26): 크레딧 더하기. 0 = 넣고 저장, 1 = 저장 로딩 전이라 로딩 뒤 넣기로 미룸, -1 = 잘못된 값.
        public int GiftCredits(int n)
        {
            if (n <= 0) { return -1; }
            if (!_restored) { _pendingCredits += n; return 1; }
            _credits = _credits > int.MaxValue - n ? int.MaxValue : _credits + n;
            SaveCredits();
            _version++;
            return 0;
        }

        /// 디버그 패널: 마일리지 더하기(교환 시험용 — 저장까지).
        public void DebugAddPaintMiles(int n)
        {
            if (!_restored) { return; }
            _paintMiles = Mathf.Max(0, _paintMiles + n);
            PlayerData.SetInt(KEY_PAINT_MILES, _paintMiles);
            _version++;
        }

        /// 가진 도장 수(숨긴 것 빼고) — 디버그 표시용.
        public int CountOwnedPaints()
        {
            if (!_restored || !PaintCatalog) { return 0; }
            int c = 0;
            int n = PaintCatalog.Count();
            for (int i = 0; i < n; i++) { if (!PaintCatalog.IsHidden(i) && HasPaintIndex(i)) { c++; } }
            return c;
        }

        /// 불러오기: 저장값 + 불러오기 전에 쌓인 값(보상이 먼저 난 경우).
        private void RestoreRecords(VRCPlayerApi player)
        {
            int v;
            _statClears += PlayerData.TryGetInt(player, KEY_STAT_CLEARS, out v) ? v : 0;
            _statClears5 += PlayerData.TryGetInt(player, KEY_STAT_CLEARS5, out v) ? v : 0;
            _statKills += PlayerData.TryGetInt(player, KEY_STAT_KILLS, out v) ? v : 0;
            _statFlight += PlayerData.TryGetInt(player, KEY_STAT_FLIGHT, out v) ? v : 0;
            int best = PlayerData.TryGetInt(player, KEY_STAT_CIC_BEST, out v) ? v : 0;
            _statCicBest = Mathf.Max(_statCicBest, best);
            _statCicKills += PlayerData.TryGetInt(player, KEY_STAT_CIC_KILLS, out v) ? v : 0;
            _statWsoKills += PlayerData.TryGetInt(player, KEY_STAT_WSO_KILLS, out v) ? v : 0;
            int wsoBest = PlayerData.TryGetInt(player, KEY_STAT_WSO_BEST, out v) ? v : 0;
            _statWsoBest = Mathf.Max(_statWsoBest, wsoBest);
            for (int b = 0; b < _bossIds.Length; b++)
            {
                _bossKills[b] += PlayerData.TryGetInt(player, KEY_BOSS + _bossIds[b] + "_kills", out v) ? v : 0;
                _bossFlags[b] |= PlayerData.TryGetInt(player, KEY_BOSS + _bossIds[b] + "_flags", out v) ? v : 0;
            }
            string s;
            _titleId = PlayerData.TryGetString(player, KEY_TITLE, out s) && s != null ? s : "";
        }

        private void SaveRecords()
        {
            if (!_restored) { _recordDirty = true; return; }   // 불러온 뒤 RestoreRecords 다음에 저장
            PlayerData.SetInt(KEY_STAT_CLEARS, _statClears);
            PlayerData.SetInt(KEY_STAT_CLEARS5, _statClears5);
            PlayerData.SetInt(KEY_STAT_KILLS, _statKills);
            PlayerData.SetInt(KEY_STAT_FLIGHT, _statFlight);
            PlayerData.SetInt(KEY_STAT_CIC_BEST, _statCicBest);
            PlayerData.SetInt(KEY_STAT_CIC_KILLS, _statCicKills);
            PlayerData.SetInt(KEY_STAT_WSO_KILLS, _statWsoKills);
            PlayerData.SetInt(KEY_STAT_WSO_BEST, _statWsoBest);
            for (int b = 0; b < _bossIds.Length; b++)
            {
                PlayerData.SetInt(KEY_BOSS + _bossIds[b] + "_kills", _bossKills[b]);
                PlayerData.SetInt(KEY_BOSS + _bossIds[b] + "_flags", _bossFlags[b]);
            }
            _flightUnsaved = 0;
        }

        /// 조종 중인 비행기(ACO_VehicleUpgrades — 비행 시간). null = 내림.
        public void ReportFlightVehicle(SaccAirVehicle v) { _flightVehicle = v; }

        /// 비행 시간: 조종석에서 떠 있는 동안(지상 활주 제외, 자유 비행 포함). 1분마다 저장.
        private void TickFlightTime()
        {
            if (_joinMs == 0) { _joinMs = Networking.GetServerTimeInMilliseconds(); if (_joinMs == 0) { _joinMs = 1; } }   // 들어온 시각(시작부터 봤는지)
            if (_piloting && _flightVehicle != null && !_flightVehicle.Taxiing)
            {
                _flightFrac += Time.deltaTime;
                if (_flightFrac >= 1f)
                {
                    int whole = Mathf.FloorToInt(_flightFrac);
                    _flightFrac -= whole;
                    _statFlight += whole;
                    _flightUnsaved += whole;
                }
            }
            _flightSaveTimer -= Time.deltaTime;
            if (_flightSaveTimer <= 0f)
            {
                _flightSaveTimer = 60f;
                if (_flightUnsaved > 0 && _restored) { PlayerData.SetInt(KEY_STAT_FLIGHT, _statFlight); _flightUnsaved = 0; _version++; }
            }
            if (!_piloting && _flightUnsaved > 0 && _restored) { PlayerData.SetInt(KEY_STAT_FLIGHT, _statFlight); _flightUnsaved = 0; _version++; }   // 내릴 때
        }

        /// 새 미션: 시작부터 봤는지, 이미 끝난 페이즈 수, 출격 인원을 처음부터.
        private void BeginMissionRecord(int start)
        {
            int now = Networking.GetServerTimeInMilliseconds();
            if (_joinMs == 0) { _joinMs = now; }
            _fromStart = start - _joinMs >= 0;
            _seenCleared = Manager != null ? Manager.GetPhasesCleared() : 0;
            _pendingBoss = 0;
            _sortieCount = 0;
            // 후방석 탑승(처형인 조건 — 6-365, 사용자 "주지말자"): 시작할 때 이미 앉아 있는 사람만 한 번 보고, 그 뒤는 탑승 이벤트(NoteRearRider)로
            _rearRode = false;
            if (Vehicles == null) { return; }
            for (int i = 0; i < Vehicles.Length; i++)
            {
                SaccEntity e = Vehicles[i];
                if (e == null || e.SeatedPlayers == null) { continue; }
                for (int s = 0; s < e.SeatedPlayers.Length; s++) { if (s != e.PilotSeat && e.SeatedPlayers[s] >= 0) { _rearRode = true; } }
            }
        }

        /// 참가자 기체 후방석(승객석)에 누가 앉았다(ACO_VehicleUpgrades — SAV SFEXT_G_PassengerEnter, 모든 화면). 이번 미션은 처형인(혼자 출격)을 주지 않는다.
        public void NoteRearRider()
        {
            if (_inMission && !_rewarded) { _rearRode = true; }
        }

        /// 미션 중(보상 전): 보스 페이즈 클리어(그때 참가 중이었으면)와 출격한 사람(로스터 기체 조종석)을 센다.
        private void WatchMissionRecord(int state)
        {
            int cleared = Manager.GetPhasesCleared();
            while (_seenCleared < cleared)
            {
                int k = _seenCleared;
                _seenCleared++;
                if (_seenCleared != cleared || !Manager.WasLastPhaseCleared()) { continue; }   // 한 번에 여러 개가 왔으면 마지막만 판정할 수 있다(드묾)
                if (!(_sortied || _rearSortied || _cicUsed || !RequireSortie)) { continue; }
                ACO_PhaseModule m = Manager.GetModule(Manager.GetPhaseType(k));
                if (m == null) { continue; }
                int b = BossIndex(m.GetAchievementId());
                if (b >= 0) { _pendingBoss |= 1 << b; Debug.Log("[ACO] 기록: 보스 페이즈 클리어 " + _bossIds[b]); }
            }
            if (state != ACO_MissionManager.STATE_RUNNING || Vehicles == null) { return; }
            for (int i = 0; i < Vehicles.Length; i++)
            {
                SaccEntity e = Vehicles[i];
                if (e == null || e.SeatedPlayers == null || e.PilotSeat < 0 || e.PilotSeat >= e.SeatedPlayers.Length) { continue; }
                int id = e.SeatedPlayers[e.PilotSeat];
                if (id < 0) { continue; }
                bool known = false;
                for (int j = 0; j < _sortieCount; j++) { if (_sortieIds[j] == id) { known = true; break; } }
                if (!known && _sortieCount < _sortieIds.Length) { _sortieIds[_sortieCount++] = id; }
            }
        }

        private int BossIndex(string id)
        {
            if (string.IsNullOrEmpty(id)) { return -1; }
            for (int b = 0; b < _bossIds.Length; b++) { if (_bossIds[b] == id) { return b; } }
            return -1;
        }

        /// 보상 때 한 번(참가한 미션만): 성공 · 5페이즈 · 격추 · CIC · 뒷자리 · 보스.
        private void RecordMission(bool success, bool rankS, bool cicOnly)
        {
            if (success)
            {
                _statClears++;
                if (Manager != null && Manager.GetMainPhaseCount() >= 5) { _statClears5++; }
            }
            _statKills += _missionKills;   // 뒷자리 격추도 누적 격추에(6-365)
            _statWsoKills += _missionWsoKills;
            _statWsoBest = Mathf.Max(_statWsoBest, _missionWsoKills);   // 실패한 미션도(CIC 최고와 같다) — 후방석에 앉아 있던 동안의 격추만
            if (cicOnly)
            {
                // 뒷자리에 앉아 있는 동안의 격추는 빼고(뒷자리 미사일) — 나머지가 CIC로 낸 격추(6-365)
                int cicKills = Mathf.Max(_missionKills - _missionWsoKills, 0);
                _statCicBest = Mathf.Max(_statCicBest, cicKills);
                _statCicKills += cicKills;
            }
            int me = Utilities.IsValid(Networking.LocalPlayer) ? Networking.LocalPlayer.playerId : -1;
            bool meSortied = _sortied;
            for (int j = 0; j < _sortieCount; j++) { if (_sortieIds[j] == me) { meSortied = true; } }
            for (int b = 0; b < _bossIds.Length; b++)
            {
                if ((_pendingBoss & (1 << b)) == 0) { continue; }
                _bossKills[b]++;
                if (rankS)
                {
                    _bossFlags[b] |= BOSS_FLAG_S;
                    if (_fromStart && meSortied && _sortieCount == 1 && !_rearRode && !_rearSortied) { _bossFlags[b] |= BOSS_FLAG_SOLO; }   // 2인 탑승(후방석)이면 혼자가 아니다
                    if (_fromStart && (meSortied || _rearSortied) && _sortieCount >= 4) { _bossFlags[b] |= BOSS_FLAG_PARTY; }   // 공략대는 뒷자리도(처형인은 조종석만)
                }
            }
            Debug.Log("[ACO] 기록: 성공 " + success + ", S " + rankS + ", 격추 +" + _missionKills + (cicOnly ? " (CIC)" : "") + (_rearSortied ? " (뒷자리 +" + _missionWsoKills + ")" : "") + ", 출격 " + _sortieCount + "명, 시작부터 " + _fromStart + ", 보스 비트 " + _pendingBoss);
            _pendingBoss = 0;
            SaveRecords();
            _version++;
        }

        // ───────────── 조종사 레벨 · 칭호 (6-340 — 다른 사람 화면도 그 사람의 PlayerData를 읽는다, 동기화 코드 없음) ─────────────

        /// 고른 칭호 ID(string, 빈 값 = 없음). 표시 글자는 번역 표 "title." + ID. 절대 바꾸지 않는다.
        public const string KEY_TITLE = "aco_title";
        /// 프레스티지 횟수(int — 2026-11-26). 모든 강화 10단계에서 강화를 0으로 되돌릴 때마다 +1. 절대 바꾸지 않는다.
        public const string KEY_PRESTIGE = "aco_prestige";

        /// 그 플레이어의 레벨 = 강화 단계 합(0 ~ 항목 수 × 최대 단계). 그 사람의 저장값이 아직 오지 않았으면 -1.
        public int GetPlayerLevel(VRCPlayerApi p)
        {
            if (!Utilities.IsValid(p)) { return -1; }
            int v;
            if (!PlayerData.TryGetInt(p, KEY_VERSION, out v)) { return -1; }   // 처음 불러올 때 저장하는 키 — 없으면 아직 안 왔다
            int max = GetMaxLevel();
            int sum = 0;
            for (int i = 0; i < UPGRADE_COUNT; i++)
            {
                string key = UpgradeKey(i);
                if (key != "" && PlayerData.TryGetInt(p, key, out v)) { sum += Mathf.Clamp(v, 0, max); }
            }
            return sum;
        }

        /// 가장 높은 레벨(모든 강화 최대).
        public int GetPlayerLevelMax() { return UPGRADE_COUNT * GetMaxLevel(); }

        // ───────────── 프레스티지 (2026-11-26 — 강화만 0으로, 크레딧 · 무기 · 도장 · 칭호는 그대로) ─────────────

        private int _prestige;

        /// 지금 미션이 진행 중인가(프레스티지가 막는다). _inMission은 "이번 미션을 봤다" 표시라 미션이 끝나도 안 꺼진다 — 관리자 상태로 본다(2026-11-26 디버깅).
        public bool IsInMission()
        {
            return Manager != null && Manager.GetState() == ACO_MissionManager.STATE_RUNNING;
        }

        /// 기체 조종석에 앉아 있는가(강화 값은 탑승할 때 기체에 들어가므로 앉은 채 프레스티지하면 내릴 때까지 옛 값).
        public bool IsPiloting() { return _piloting; }

        /// 후방석(WSO)에 앉아 있는가 — 후방석 미사일은 저장이 바뀌면 바로 강화를 다시 넣으므로 앉은 채 프레스티지하면 비행 중에 탄이 줄어든다.
        public bool IsRearSeated() { return _rearSeated; }

        /// 내 프레스티지 횟수.
        public int GetPrestige() { return _restored ? _prestige : 0; }

        /// 그 플레이어의 프레스티지(이름표 — 그 사람의 PlayerData). 저장값이 없으면 0.
        public int GetPlayerPrestige(VRCPlayerApi p)
        {
            if (!Utilities.IsValid(p)) { return 0; }
            if (p.isLocal) { return GetPrestige(); }
            int v;
            return PlayerData.TryGetInt(p, KEY_PRESTIGE, out v) && v > 0 ? v : 0;
        }

        /// 저장 ID가 있는 강화 항목 수(프레스티지 조건의 분모).
        public int CountUpgradeSlots()
        {
            int n = 0;
            for (int i = 0; i < UPGRADE_COUNT; i++) { if (UpgradeKey(i) != "") { n++; } }
            return n;
        }

        /// 최대 단계인 강화 항목 수.
        public int CountMaxedUpgrades()
        {
            int n = 0;
            int max = GetMaxLevel();
            for (int i = 0; i < UPGRADE_COUNT; i++) { if (UpgradeKey(i) != "" && _levels[i] >= max) { n++; } }
            return n;
        }

        /// 강화 단계 합(최대를 넘는 값은 최대로) — 프레스티지 버튼 "합 / 최대 합".
        public int SumUpgradeLevels()
        {
            int n = 0;
            int max = GetMaxLevel();
            for (int i = 0; i < UPGRADE_COUNT; i++) { if (UpgradeKey(i) != "") { n += Mathf.Min(_levels[i], max); } }
            return n;
        }

        /// 프레스티지할 수 있나(저장값을 불러왔고 모든 강화가 최대 단계).
        public bool CanPrestige()
        {
            if (!_restored) { return false; }
            int slots = CountUpgradeSlots();
            return slots > 0 && CountMaxedUpgrades() >= slots;
        }

        /// 프레스티지: 강화를 모두 0단계로(저장까지) · 횟수 +1. 크레딧 · 무기 · 도장 · 칭호 · 기록은 그대로. 미션 중인지는 부르는 쪽(격납고)이 본다.
        public bool DoPrestige()
        {
            if (!CanPrestige()) { return false; }
            // 프레스티지 +1을 먼저 저장한다 — 저장 도중 끊겨도 "강화만 0이 되고 ★는 그대로"가 아니라 "★는 올랐는데 강화가 남음"(손해 없는 쪽)이 되게(2026-11-26)
            _prestige++;
            PlayerData.SetInt(KEY_PRESTIGE, _prestige);
            for (int i = 0; i < UPGRADE_COUNT; i++)
            {
                _levels[i] = 0;
                string key = UpgradeKey(i);
                if (key != "") { PlayerData.SetInt(key, 0); }
            }
            // 기동성 · 엔진 적용 단계 설정도 "최대(구매를 따라감)"로 — 다시 사 올라가는 대로 적용된다(2026-11-26 사용자)
            _setMobility = -1;
            _setEngine = -1;
            PlayerData.SetInt(KEY_SET_MOBILITY, -1);
            PlayerData.SetInt(KEY_SET_ENGINE, -1);
            _version++;
            return true;
        }

        /// 디버그 패널: 모든 강화를 최대 단계로(저장까지 — 프레스티지 시험용).
        public void DebugMaxAllUpgrades()
        {
            if (!_restored) { return; }
            int max = GetMaxLevel();
            for (int i = 0; i < UPGRADE_COUNT; i++)
            {
                string key = UpgradeKey(i);
                if (key == "") { continue; }
                _levels[i] = max;
                PlayerData.SetInt(key, max);
            }
            _version++;
        }

        /// 디버그 패널: 프레스티지 횟수 더하기(0 아래로는 안 내려간다 — 강화는 그대로).
        public void DebugAddPrestige(int n)
        {
            if (!_restored) { return; }
            _prestige = Mathf.Max(0, _prestige + n);
            PlayerData.SetInt(KEY_PRESTIGE, _prestige);
            _version++;
        }

        /// 그 플레이어가 고른 칭호 ID("" = 없음).
        public string GetPlayerTitleId(VRCPlayerApi p)
        {
            string s;
            if (!Utilities.IsValid(p) || !PlayerData.TryGetString(p, KEY_TITLE, out s) || s == null) { return ""; }
            return s;
        }

        /// 그 플레이어의 칭호 글자(지금 언어). 없거나 번역 표에 없는 ID(옛 칭호 등)면 "".
        public string GetPlayerTitleText(VRCPlayerApi p)
        {
            string id = GetPlayerTitleId(p);
            if (id.Length == 0 || Loc == null) { return ""; }
            // 후원 칭호(6-451)는 이 화면에서도 그 사람의 상품 보유를 확인할 때만(저장값만 고쳐 다는 것을 막는다)
            if (id == ACO_PilotRecord.SUPPORTER_TITLE && (Supporter == null || !Supporter.IsSupporter(p))) { return ""; }
            string key = "title." + id;
            string s = Loc.Get(key);
            if (s == key) { return ""; }
            return Record != null ? Record.GetIconTag(id) + s : s;   // 아이콘(TMP 스프라이트 — 글자에 aco_rec_icons가 있어야 보인다)
        }

        /// "Lv 87"(번역 표 pilot.lv 문장 틀). lv < 0이면 "".
        /// 프레스티지 횟수를 로마 숫자로(2026-11-27 사용자 "별 + 로마 숫자 + 하이픈 + 레벨" — ★II-148). 0 이하는 "", 4000 이상은 아라비아 숫자.
        public string Roman(int n)
        {
            if (n <= 0) { return ""; }
            if (n >= 4000) { return n.ToString(); }
            string s = "";
            while (n >= 1000) { s += "M"; n -= 1000; }
            if (n >= 900) { s += "CM"; n -= 900; }
            if (n >= 500) { s += "D"; n -= 500; }
            if (n >= 400) { s += "CD"; n -= 400; }
            while (n >= 100) { s += "C"; n -= 100; }
            if (n >= 90) { s += "XC"; n -= 90; }
            if (n >= 50) { s += "L"; n -= 50; }
            if (n >= 40) { s += "XL"; n -= 40; }
            while (n >= 10) { s += "X"; n -= 10; }
            if (n >= 9) { s += "IX"; n -= 9; }
            if (n >= 5) { s += "V"; n -= 5; }
            if (n >= 4) { s += "IV"; n -= 4; }
            while (n >= 1) { s += "I"; n -= 1; }
            return s;
        }

        /// 레벨 앞에 붙는 프레스티지 표시 "★II-"(금색). 프레스티지 0이면 "" — 레벨만.
        public string PrestigePrefix(int prestige) { return prestige > 0 ? "<color=#FFD24D>★" + Roman(prestige) + "-</color>" : ""; }

        public string FormatLevel(int lv)
        {
            if (lv < 0) { return ""; }
            return Loc != null ? Loc.Get1("pilot.lv", lv.ToString()) : "Lv " + lv;
        }

        /// 강화 항목의 저장 키("" = ID 없음 — 저장하지 않는다).
        private string UpgradeKey(int id)
        {
            if (_upgradeKeys.Length != UPGRADE_COUNT || id < 0 || id >= _upgradeKeys.Length) { return ""; }
            // 키 문자열을 처음 한 번만 만든다 — GetPlayerLevel이 이름표 · 기록판에서 사람마다 31번씩 불러 매번 이어 붙였다(2026-12-01)
            if (!_upgradeKeysReady)
            {
                _upgradeKeysReady = true;
                _upgradeKeyFull = new string[_upgradeKeys.Length];
                for (int i = 0; i < _upgradeKeys.Length; i++) { _upgradeKeyFull[i] = KEY_UPGRADE + _upgradeKeys[i]; }
            }
            return _upgradeKeyFull[id];
        }
        public int GetLevel(int id) { return id >= 0 && id < UPGRADE_COUNT ? _levels[id] : 0; }
        public string GetUpgradeName(int id)
        {
            string en = UpgradeNames != null && id >= 0 && id < UpgradeNames.Length ? UpgradeNames[id] : "";
            string sid = GetUpgradeSaveId(id);
            return sid != "" ? T("prog.up." + sid, en) : en;
        }

        /// 강화 항목의 저장 ID("hull" 등 — 번역 키 끝에도 쓴다). 없으면 "".
        public string GetUpgradeSaveId(int id) { return _upgradeKeys.Length == UPGRADE_COUNT && id >= 0 && id < _upgradeKeys.Length ? _upgradeKeys[id] : ""; }
        public string GetConsumableSaveId(int c) { return c >= 0 && c < _consumableKeys.Length ? _consumableKeys[c] : ""; }
        public string GetCallSaveId(int c) { return c >= 0 && c < _callKeys.Length ? _callKeys[c] : ""; }

        /// 번역 표의 문장(장치가 없거나 표에 없으면 english). 6-166
        public string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }

        /// 번역 장치가 언어를 바꾸면 부른다 — 이 스크립트는 그릴 글자가 없다(상점 · 로드아웃이 다시 그린다).
        public void LocalizationChanged() { }
        public float GetUpgradeStep(int id) { return UpgradeSteps != null && id >= 0 && id < UpgradeSteps.Length ? UpgradeSteps[id] : 0f; }

        // ───────────── 적용 단계(6-345 — 출력 · 기동성만) ─────────────
        // 산 단계(조종사 레벨 · 칭호 · 상점 · 가격)는 그대로 두고, 기체에 실제로 넣는 단계만 낮출 수 있다. 설정 -1 = 최대(새로 산 단계도 따라간다).

        /// 적용 단계를 고를 수 있는 강화인가(출력 · 기동성).
        public bool IsLevelSelectable(int id) { return id == UP_MOBILITY || id == UP_ENGINE; }

        /// 적용 단계 설정값(-1 = 최대).
        public int GetLevelSetting(int id) { return id == UP_MOBILITY ? _setMobility : (id == UP_ENGINE ? _setEngine : -1); }

        /// 기체에 실제로 넣는 단계 = 설정값(보유 단계까지) — 고를 수 없는 강화는 보유 단계.
        public int GetAppliedLevel(int id)
        {
            int lv = GetLevel(id);
            int s = GetLevelSetting(id);
            return s < 0 ? lv : Mathf.Min(s, lv);
        }

        /// 기체에 넣는 효과 배수(적용 단계 기준).
        public float GetAppliedFactor(int id) { return id < 0 ? 1f : 1f + GetUpgradeStep(id) * GetAppliedLevel(id); }

        /// 적용 단계를 한 단계 내리거나(-1) 올리거나(+1) 최대로(toMax). 보유 단계에 닿으면 '최대(구매 따라감)'로 저장한다.
        /// 돌려주는 값: 새 적용 단계, 바꿀 수 없으면 -1(불러오기 전 · 고를 수 없는 강화 · 이미 끝).
        public int ChangeAppliedLevel(int id, int delta, bool toMax)
        {
            if (!_restored || !IsLevelSelectable(id)) { return -1; }
            int lv = GetLevel(id);
            int cur = GetAppliedLevel(id);
            int next = toMax ? lv : Mathf.Clamp(cur + delta, 0, lv);
            int setting = next >= lv ? -1 : next;
            if (next == cur && setting == GetLevelSetting(id)) { return -1; }
            if (id == UP_MOBILITY) { _setMobility = setting; PlayerData.SetInt(KEY_SET_MOBILITY, setting); }
            else { _setEngine = setting; PlayerData.SetInt(KEY_SET_ENGINE, setting); }
            _version++;
            return next;
        }

        /// 효과 배수 = 1 + 단계당 배수 × 단계. 항목 번호가 -1이면 1.
        public float GetUpgradeFactor(int id) { return id < 0 ? 1f : 1f + GetUpgradeStep(id) * GetLevel(id); }

        [Tooltip("대응탄 수 강화: 단계마다 늘어나는 플레어 수(발) — 배수가 아니라 더한다")]
        public int CountermeasurePerLevel = 1;

        /// 대응탄 수 강화로 더하는 플레어 수(발).
        public int GetCountermeasureBonus() { return GetLevel(UP_COUNTERMEASURE) * Mathf.Max(CountermeasurePerLevel, 0); }

        /// level 단계일 때의 효과 글자(상세 칸의 NOW/NEXT): 대응탄 수는 "+3"(발), 나머지는 "+20%".
        public string GetUpgradeEffectAt(int id, int level)
        {
            if (id == UP_COUNTERMEASURE) { return "+" + (level * Mathf.Max(CountermeasurePerLevel, 0)); }
            return "+" + Mathf.RoundToInt(GetUpgradeStep(id) * level * 100f) + "%";
        }

        /// 호출권의 쿨타임(초, 다시 부를 수 있기까지 — 남은 시간이 아니라 정해진 값).
        /// 상점 효과 글자: 대응탄 수는 "+3"(발), 나머지는 "+20%".
        public string GetUpgradeEffectText(int id)
        {
            if (id == UP_COUNTERMEASURE) { return "+" + GetCountermeasureBonus(); }
            return "+" + Mathf.RoundToInt(GetUpgradeStep(id) * GetLevel(id) * 100f) + "%";
        }

        /// 계열(FAMILY_*)의 능력치(STAT_*) 강화 항목 번호. 그 계열에 없는 능력치면 -1(대공 계열엔 폭발 반경, 대지 계열엔 선회·락온이 없다).
        /// 탭 안 순서: 대공 계열 = 피해·탄수·선회·락온 속도·거리·범위·재장전, 특수 대지 = 피해·탄수·폭발 반경·락온 속도·거리·재장전, 특수 폭탄 = 피해·탄수·폭발 반경·재장전.
        public int GetFamilyUpgradeId(int family, int stat)
        {
            if (family == FAMILY_SP_AGM)
            {
                int start = GetCategoryStart(CAT_SP_AGM);
                if (stat == STAT_DAMAGE) { return start; }
                if (stat == STAT_AMMO) { return start + 1; }
                if (stat == STAT_BLAST) { return start + 2; }
                if (stat == STAT_LOCK_SPEED) { return start + 3; }
                if (stat == STAT_LOCK_RANGE) { return start + 4; }
                if (stat == STAT_RELOAD) { return start + 5; }
                return -1;
            }
            if (family == FAMILY_SP_BOMB)
            {
                int start = GetCategoryStart(CAT_SP_BOMB);
                if (stat == STAT_DAMAGE) { return start; }
                if (stat == STAT_AMMO) { return start + 1; }
                if (stat == STAT_BLAST) { return start + 2; }
                if (stat == STAT_RELOAD) { return start + 3; }
                return -1;
            }
            if (family < FAMILY_MISSILE || family > FAMILY_SP_AAM) { return -1; }
            int s = GetCategoryStart(CAT_MISSILE + family);
            if (stat >= STAT_DAMAGE && stat <= STAT_SEEKER) { return s + stat; }
            if (stat == STAT_RELOAD) { return s + 6; }
            return -1;
        }

        /// 계열의 능력치 배수(그 계열에 없으면 1).
        public float GetFamilyFactor(int family, int stat) { return GetUpgradeFactor(GetFamilyUpgradeId(family, stat)); }

        // 상점 탭(CAT_* 순서): 첫 항목 번호, 항목 수
        private int[] _categoryStarts = new int[] { 0, 7, 14, 21, 27, UPGRADE_COUNT };
        // 기체 탭 0~6: 체력·기동성·추력·연료 효율·대응탄 수(4 — 예전 안정성 자리)·기총 피해(5 — OTHER 탭에서 돌아왔다)·기총 탄약(6 — 6-257). SUPPORT 탭은 강화 항목이 없다(호출권)
        private int[] _categoryLengths = new int[] { 7, 7, 7, 6, 4, 0 };

        /// 분류(CAT_*)의 첫 항목 번호와 항목 수(상점 탭).
        public int GetCategoryStart(int cat) { return cat >= 0 && cat < CATEGORY_COUNT ? _categoryStarts[cat] : 0; }
        public int GetCategoryLength(int cat) { return cat >= 0 && cat < CATEGORY_COUNT ? _categoryLengths[cat] : 0; }

        /// 강화 분류의 단계 합 / 최대(전문 분야 칭호 — 6-341).
        public int GetCategoryLevelSum(int cat)
        {
            int start = GetCategoryStart(cat);
            int len = GetCategoryLength(cat);
            int sum = 0;
            for (int i = 0; i < len; i++) { sum += GetLevel(start + i); }
            return sum;
        }
        public int GetCategoryLevelMax(int cat) { return GetCategoryLength(cat) * GetMaxLevel(); }

        /// 다음 단계 가격. 이미 최대 단계면 -1.
        public int GetUpgradeCost(int id)
        {
            int lv = GetLevel(id);
            if (lv >= GetMaxLevel() || UpgradeBaseCosts == null || id < 0 || id >= UpgradeBaseCosts.Length) { return -1; }
            return Mathf.RoundToInt(UpgradeBaseCosts[id] * LevelCostScale[lv]);
        }

        /// 무장 ID(격납고 SpecialIds)의 특수무장이 해금됐는가. 가격이 0 이하면 처음부터 해금. 불러오기 전에는 잠김.
        public bool IsSpecialUnlocked(string id, int price)
        {
            if (price <= 0) { return true; }
            if (string.IsNullOrEmpty(id) || !_restored) { return false; }
            if (_unlocked.Contains("|" + id + "|")) { return true; }
            bool b;
            if (PlayerData.TryGetBool(Networking.LocalPlayer, KEY_UNLOCK + id, out b) && b)
            {
                _unlocked += id + "|";
                return true;
            }
            return false;
        }

        /// 마지막으로 고른 특수무장의 ID. 없으면 "".
        public string GetSavedSpecialId() { return _restored ? _savedSpecial : ""; }

        // ───────────── 구매 ─────────────

        public bool BuyUpgrade(int id)
        {
            if (!_restored || id < 0 || id >= UPGRADE_COUNT) { return false; }
            int cost = GetUpgradeCost(id);
            if (cost < 0 || _credits < cost) { return false; }
            _credits -= cost;
            _levels[id]++;
            string key = UpgradeKey(id);
            if (key != "") { PlayerData.SetInt(key, _levels[id]); }
            SaveCredits();
            _version++;
            return true;
        }

        // ───────────── 소모품 ─────────────

        public bool HasConsumable(int c) { return _restored && c >= 0 && c < CONSUMABLE_COUNT && _consumables[c]; }
        public string GetConsumableName(int c) { return ConsumableNames != null && c >= 0 && c < ConsumableNames.Length ? T("prog.eq." + GetConsumableSaveId(c), ConsumableNames[c]) : ""; }
        public string GetConsumableEffect(int c) { return ConsumableEffects != null && c >= 0 && c < ConsumableEffects.Length ? T("prog.eqfx." + GetConsumableSaveId(c), ConsumableEffects[c]) : ""; }
        public int GetConsumablePrice(int c) { return ConsumablePrices != null && c >= 0 && c < ConsumablePrices.Length ? ConsumablePrices[c] : 0; }

        /// 지금 적용할 배수: 사 둔 소모품이면 효과 배수, 아니면 1.
        public float GetConsumableFactor(int c)
        {
            if (!HasConsumable(c)) { return 1f; }
            return ConsumableFactors != null && c < ConsumableFactors.Length ? Mathf.Max(ConsumableFactors[c], 0f) : 1f;
        }

        /// 소모품을 산다. 1 = 샀다, 0 = 크레딧 부족, -1 = 이미 있다, -2 = 불러오는 중.
        public int BuyConsumable(int c)
        {
            if (!_restored) { return -2; }
            if (c < 0 || c >= CONSUMABLE_COUNT) { return 0; }
            if (_consumables[c]) { return -1; }
            int price = GetConsumablePrice(c);
            if (_credits < price) { return 0; }
            _credits -= price;
            _consumables[c] = true;
            PlayerData.SetInt(KEY_CONSUMABLE + _consumableKeys[c], 1);
            SaveCredits();
            _version++;
            return 1;
        }

        public bool IsConsumableAuto(int c) { return _restored && c >= 0 && c < CONSUMABLE_COUNT && _consAuto[c]; }

        /// 장비 자동 구매를 켜고 끈다(6-476). 1 = 켰다, 0 = 껐다, -2 = 불러오는 중. 켜도 여기서는 사지 않는다(상점이 잠금을 보고 산다).
        public int ToggleConsumableAuto(int c)
        {
            if (!_restored) { return -2; }
            if (c < 0 || c >= CONSUMABLE_COUNT || c >= _consumableKeys.Length) { return 0; }
            _consAuto[c] = !_consAuto[c];
            PlayerData.SetInt(KEY_CONSUMABLE_AUTO + _consumableKeys[c], _consAuto[c] ? 1 : 0);
            _version++;
            return _consAuto[c] ? 1 : 0;
        }

        /// 자동 구매(6-476): 켠 장비 중 없는 것을 CONS_* 순서로 산다 — 크레딧이 모자란 것은 건너뛴다(다음 미션 종료 · 다음 접속 때 다시).
        private void AutoBuyConsumables()
        {
            if (!_restored) { return; }
            int bought = 0;
            int skipped = 0;
            int cost = 0;
            for (int c = 0; c < CONSUMABLE_COUNT && c < _consumableKeys.Length; c++)
            {
                if (!_consAuto[c] || _consumables[c]) { continue; }
                int price = GetConsumablePrice(c);
                if (_credits < price) { skipped |= 1 << c; continue; }
                _credits -= price;
                cost += price;
                _consumables[c] = true;
                PlayerData.SetInt(KEY_CONSUMABLE + _consumableKeys[c], 1);
                bought |= 1 << c;
            }
            if (bought == 0 && skipped == 0) { return; }
            if (bought != 0) { SaveCredits(); }
            _autoBought = bought;
            _autoSkipped = skipped;
            _autoCost = cost;
            _autoSerial++;
            _version++;
        }

        /// 마지막 자동 구매 결과: 번호(바뀌면 새 결과), 산 장비 비트, 못 산 장비 비트, 쓴 크레딧.
        public int GetAutoBuySerial() { return _autoSerial; }
        public int GetAutoBought() { return _autoBought; }
        public int GetAutoSkipped() { return _autoSkipped; }
        public int GetAutoCost() { return _autoCost; }

        /// 출격한 미션이 끝났다: 사 둔 소모품을 모두 쓴다.
        private void UseConsumables()
        {
            bool any = false;
            for (int c = 0; c < CONSUMABLE_COUNT; c++)
            {
                if (!_consumables[c]) { continue; }
                _consumables[c] = false;
                any = true;
                if (_restored) { PlayerData.SetInt(KEY_CONSUMABLE + _consumableKeys[c], 0); }
            }
            if (any) { _version++; }
        }

        // ───────────── 지원 호출권 ─────────────

        public int GetCallCount(int c) { return _restored && c >= 0 && c < CALL_COUNT ? _calls[c] : 0; }
        // 씬 · 프리팹에 저장된 배열이 새 종류보다 짧을 수 있다(튜닝 항목이 늘리기 전) — 그때는 기본값(DefaultCall*)을 쓴다. 가격이 0이 되어 공짜로 사지 않게.
        public string GetCallName(int c)
        {
            if (c < 0 || c >= CALL_COUNT) { return ""; }
            return T("prog.call." + GetCallSaveId(c), CallNames != null && c < CallNames.Length ? CallNames[c] : DefaultCallName(c));
        }
        public int GetCallPrice(int c)
        {
            if (c < 0 || c >= CALL_COUNT) { return 0; }
            return CallPrices != null && c < CallPrices.Length ? CallPrices[c] : DefaultCallPrice(c);
        }
        private string DefaultCallName(int c) { return c == CALL_WINGMEN ? "WINGMEN" : "SUPPORT"; }
        private int DefaultCallPrice(int c) { return c == CALL_WINGMEN ? 5000 : 10000; }
        private float DefaultCallCooldown(int c) { return c == CALL_WINGMEN ? 30f : 120f; }
        public int GetCallMax() { return Mathf.Max(CallMaxCount, 1); }

        /// 호출권을 한 장 산다. 1 = 샀다, 0 = 크레딧 부족, -1 = 최대 장수, -2 = 불러오는 중.
        public int BuyCall(int c)
        {
            if (!_restored) { return -2; }
            if (c < 0 || c >= CALL_COUNT) { return 0; }
            if (_calls[c] >= GetCallMax()) { return -1; }
            int price = GetCallPrice(c);
            if (_credits < price) { return 0; }
            _credits -= price;
            _calls[c]++;
            if (c < _callKeys.Length) { PlayerData.SetInt(KEY_CALL + _callKeys[c], _calls[c]); }
            SaveCredits();
            _version++;
            return 1;
        }

        /// 호출권 한 장을 쓴다(폭격 = 투하할 때, 급유 = 보급이 끝났을 때). 없으면 false.
        public bool UseCall(int c)
        {
            if (!_restored || c < 0 || c >= CALL_COUNT || _calls[c] <= 0) { return false; }
            _calls[c]--;
            if (c < _callKeys.Length) { PlayerData.SetInt(KEY_CALL + _callKeys[c], _calls[c]); }
            _version++;
            return true;
        }

        /// 호출권을 한 장 돌려준다(아군 편대가 동시 호출 경합에서 빈 편대를 못 찾았을 때 — 6-273).
        public void RefundCall(int c)
        {
            if (!_restored || c < 0 || c >= CALL_COUNT) { return; }
            _calls[c] = Mathf.Min(_calls[c] + 1, 99);
            if (c < _callKeys.Length) { PlayerData.SetInt(KEY_CALL + _callKeys[c], _calls[c]); }
            _version++;
        }

        /// 격납고에서 고른 지원(CALL_* 또는 CALL_NONE).
        public int GetCallPick() { return _restored ? _callPick : CALL_NONE; }

        public void SetCallPick(int c)
        {
            if (!_restored) { return; }
            if (c < 0 || c >= CALL_COUNT) { c = CALL_NONE; }
            if (c == _callPick) { return; }
            _callPick = c;
            PlayerData.SetInt(KEY_CALL_PICK, c + 1);
            _version++;
        }

        /// 남은 쿨타임(초, 0 = 부를 수 있음).
        public float GetCallCooldown(int c) { return c >= 0 && c < CALL_COUNT ? Mathf.Max(_callReadyAt[c] - Time.time, 0f) : 0f; }

        public void StartCallCooldown(int c)
        {
            if (c < 0 || c >= CALL_COUNT) { return; }
            float cd = CallCooldowns != null && c < CallCooldowns.Length ? CallCooldowns[c] : DefaultCallCooldown(c);
            _callReadyAt[c] = Time.time + Mathf.Max(cd, 0f);
            _version++;
        }

        /// 정한 시간(초)만큼 쿨타임(급유 실패 등 — 정해진 쿨타임 대신 짧게).
        public void StartCallCooldownSeconds(int c, float seconds)
        {
            if (c < 0 || c >= CALL_COUNT) { return; }
            _callReadyAt[c] = Time.time + Mathf.Max(seconds, 0f);
            _version++;
        }

        /// 모든 지원 호출 쿨타임을 지운다(작전 시작).
        private void ClearCallCooldowns()
        {
            for (int c = 0; c < CALL_COUNT; c++) { _callReadyAt[c] = 0f; }
        }

        /// 프레스티지 무장(필요 횟수 > 0)을 쓸 수 있나 — 사지 않고 프레스티지로 열린다.
        public bool IsPrestigeUnlocked(int required) { return required <= 0 || GetPrestige() >= required; }

        public bool BuySpecial(string id, int price)
        {
            if (!_restored || string.IsNullOrEmpty(id)) { return false; }
            if (IsSpecialUnlocked(id, price)) { return true; }
            if (_credits < price) { return false; }
            _credits -= price;
            _unlocked += id + "|";
            PlayerData.SetBool(KEY_UNLOCK + id, true);
            SaveCredits();
            _version++;
            return true;
        }

        // ───────────── 기종(로드아웃 기종 탭 — 2026-11-28) ─────────────

        private string _ownedAircraft = "|";   // 읽어 둔 보유 기종 ID(|id|id|)

        /// 기종을 보유했는가. 가격이 0 이하면 처음부터 보유. 불러오기 전에는 미보유.
        public bool IsAircraftOwned(string id, int price)
        {
            if (price <= 0) { return true; }
            if (string.IsNullOrEmpty(id) || !_restored) { return false; }
            if (_ownedAircraft.Contains("|" + id + "|")) { return true; }
            bool b;
            if (PlayerData.TryGetBool(Networking.LocalPlayer, KEY_AIRCRAFT + id, out b) && b)
            {
                _ownedAircraft += id + "|";
                return true;
            }
            return false;
        }

        /// 기종을 산다. 1 = 샀다, 0 = 크레딧 부족, -1 = 이미 보유, -2 = 불러오는 중.
        public int BuyAircraft(string id, int price)
        {
            if (!_restored) { return -2; }
            if (string.IsNullOrEmpty(id) || IsAircraftOwned(id, price)) { return -1; }
            if (_credits < price) { return 0; }
            _credits -= price;
            _ownedAircraft += id + "|";
            PlayerData.SetBool(KEY_AIRCRAFT + id, true);
            SaveCredits();
            _version++;
            return 1;
        }

        private int _prefAircraft = -1;   // 선호 기종 번호(-1 = 고른 적 없음 — 칸 기체를 바꾸지 않는다. 로컬 · 저장 — 프레스티지에도 남는다)

        /// 선호 기종 번호(-1 = 없음 · 불러오기 전).
        public int GetPreferredAircraft() { return _restored ? _prefAircraft : -1; }

        /// 선호 기종을 저장한다(-1 = 지움 · 보유 확인은 부르는 쪽 — ACO_GameFlow).
        public void SetPreferredAircraft(int t)
        {
            if (!_restored || t < -1 || t == _prefAircraft) { return; }
            _prefAircraft = t;
            PlayerData.SetInt(KEY_PREF_AIRCRAFT, t);
            _version++;
        }

        /// 디버그 패널(시험용): 기종 보유를 켜고 끈다.
        public void DebugSetAircraftOwned(string id, bool owned)
        {
            if (!_restored || string.IsNullOrEmpty(id)) { return; }
            if (owned) { if (!_ownedAircraft.Contains("|" + id + "|")) { _ownedAircraft += id + "|"; } }
            else { _ownedAircraft = _ownedAircraft.Replace("|" + id + "|", "|"); }
            PlayerData.SetBool(KEY_AIRCRAFT + id, owned);
            _version++;
        }

        public void SaveSelectedSpecial(string id)
        {
            if (!_restored || id == null || id == _savedSpecial) { return; }
            _savedSpecial = id;
            PlayerData.SetString(KEY_SPECIAL, id);
        }

        // ───────────── 미션 (기체 확장·작전판이 부른다) ─────────────

        /// 조종석에 앉았다/내렸다(ACO_VehicleUpgrades).
        public void ReportPiloting(bool on)
        {
            _piloting = on;
            if (on && _inMission && !_rewarded) { _sortied = true; }
        }

        /// F형 뒷자리에 앉았다/내렸다(ACO_WsoWeapon, 6-365). 미션 중 한 번이라도 앉으면 뒷자리 출격.
        public void ReportRearSeat(bool on)
        {
            // 기체마다 ACO_WsoWeapon이 따로 알린다 — 켠 수를 센다(다른 F형으로 바로 옮겨 탈 때 앞 기체의 '내림'이 늦게 와도 꺼지지 않게)
            _rearSeatCount = Mathf.Max(_rearSeatCount + (on ? 1 : -1), 0);
            _rearSeated = _rearSeatCount > 0;
            if (on && _inMission && !_rewarded) { _rearSortied = true; }
        }

        /// CIC 도구(웨이포인트 · 지역 편대 · 드론)를 썼다(ACO_CicConsole). 출격하지 않았어도 보상 일부를 받는다.
        public void NoteCicUse()
        {
            if (_inMission && !_rewarded) { _cicUsed = true; }
        }

        /// 조종 중인 기체가 폭발했다(격추·추락, ACO_VehicleUpgrades).
        public void ReportShotDown()
        {
            if (!CanCountLoss()) { return; }
            _deaths++;
            _version++;
            Manager.ReportPilotDown();   // 팀 격추 수 · 작전 기록판 손실 칸(6-297)
        }

        /// 지금 격추를 셀 수 있는가(보상 전, 미션 진행 중).
        private bool CanCountLoss()
        {
            return _inMission && !_rewarded && Manager != null && Manager.GetState() == ACO_MissionManager.STATE_RUNNING;
        }

        /// 지금 미션 표시(버린 기체가 어느 미션에서 버려졌는지 — 다른 미션에서 사라지면 세지 않는다).
        public int GetMissionToken() { return _missionStart; }

        /// 조종석에서 내렸다(폭발로 내려진 경우는 빼고, ACO_VehicleUpgrades — 6-377). 바로 세지 않는다:
        /// 미션 중 안전지대 밖이면 true(= 버린 기체로 표시 — 땅에 착륙해 멈춘 채 내려도 같다, 2026-11-29 사용자) — 그 기체가 폭발 · 회수(빈 기체 30초) · 순간이동되면
        /// ReportAbandonedLost가 한 번 센다.
        public bool ReportPilotExit(Vector3 vehiclePosition)
        {
            if (IsInSafeZone(vehiclePosition) || !CanCountLoss()) { return false; }
            Debug.Log("[ACO] 안전지대 밖에서 내림 — 버린 기체로 표시합니다(기체를 잃으면 격추로 셉니다)");
            return true;
        }

        /// 버린 기체를 잃었다(폭발 · 회수 · 순간이동). 버린 미션이 아직 진행 중일 때만 격추로 센다.
        public void ReportAbandonedLost(int missionToken, string reason)
        {
            if (missionToken != _missionStart || !CanCountLoss())
            {
                Debug.Log("[ACO] 버린 기체 " + reason + " — 그 미션이 끝나 격추로 세지 않습니다");
                return;
            }
            int before = _deaths;
            ReportShotDown();
            if (_deaths != before) { Debug.Log("[ACO] 버린 기체 " + reason + " — 격추로 셉니다(" + _deaths + "회)"); }
        }

        /// 안전지대 안인가. 안전지대를 하나도 정하지 않았으면 어디든 안전.
        public bool IsInSafeZone(Vector3 position)
        {
            if (SafeZones == null || SafeZones.Length == 0) { return true; }
            if (Interior != null && Interior.Contains(position)) { return true; }
            for (int i = 0; i < SafeZones.Length; i++)
            {
                if (SafeZones[i] && SafeZones[i].bounds.Contains(position)) { return true; }
            }
            return false;
        }

        /// 내가 격추한 표적의 점수(ACO_MissionLog).
        public void AddPersonalScore(int points)
        {
            if (!_inMission || _rewarded) { return; }
            _personalScore += points;
        }

        /// 내가 쓰러뜨린 표적 하나(ACO_MissionLog). 기록은 미션이 끝날 때 GrantReward에서 집계한다.
        public void AddMissionKill()
        {
            if (!_inMission || _rewarded) { return; }
            _missionKills++;
            if (_rearSeated) { _missionWsoKills++; }   // 뒷자리 미사일(뒷자리에서는 다른 무장을 쓸 수 없다)
        }

        // 성공·실패 모두 끝난 미션이면 센다. 도중에 나가면 기록되지 않는다
        private void SaveBestKills()
        {
            if (_missionKills <= _bestKills) { return; }
            _bestKills = _missionKills;
            if (_restored) { PlayerData.SetInt(KEY_BEST_KILLS, _bestKills); }
        }

        public int GetMissionKills() { return _missionKills; }

        /// 지금 미션이 성공으로 끝나면 받을 크레딧(표시용). 실제 보상은 GrantReward가 정한다.
        public int GetMissionRewardPreview()
        {
            if (!_inMission || Manager == null) { return 0; }
            float share = SortieShare();
            if (share <= 0f) { return 0; }
            int team = Mathf.RoundToInt(Mathf.Max(Manager.GetTeamScore(), 0) * TeamShare);
            int personal = Mathf.RoundToInt(Mathf.Max(_personalScore, 0) * PersonalShare);
            return Mathf.RoundToInt((team + personal) * RewardFraction(true, _deaths) * share);
        }

        void Update()
        {
            TickFlightTime();
            if (DebugSetCredits >= 0 && _restored)
            {
                _credits = DebugSetCredits;
                DebugSetCredits = -1;
                SaveCredits();
                _version++;
                Debug.Log("[ACO] 테스트: 크레딧을 " + _credits + "로 바꿨습니다");
            }

            if (_rewardAt >= 0f && Time.time >= _rewardAt)
            {
                _rewardAt = -1f;
                GrantReward();
            }

            _pollTimer -= Time.deltaTime;
            if (_pollTimer > 0f) { return; }
            _pollTimer = 0.5f;
            if (Manager == null) { return; }

            int state = Manager.GetState();
            if (state == ACO_MissionManager.STATE_IDLE) { return; }
            int start = Manager.GetMissionStartMs();
            if (_inMission && start == _missionStart && !_rewarded) { WatchMissionRecord(state); }   // 6-341: 보스 페이즈 클리어 · 출격 인원

            if (state == ACO_MissionManager.STATE_RUNNING)
            {
                if (!_inMission || start != _missionStart)
                {
                    _inMission = true;
                    _missionStart = start;
                    _sortied = _piloting;   // 미션 시작 때 이미 타고 있었으면 출격으로 친다
                    _rearSortied = _rearSeated;   // 뒷자리도 같다(6-365)
                    _cicUsed = false;
                    BeginMissionRecord(start);
                    _deaths = 0;
                    _personalScore = 0;
                    _missionKills = 0;
                    _missionWsoKills = 0;
                    _rewarded = false;
                    _rewardAt = -1f;
                    ClearCallCooldowns();   // 지원 호출 쿨타임은 작전마다 처음부터
                    _version++;
                }
                return;
            }

            // 끝남(성공/실패): 진행을 본 미션이면 한 번 보상한다.
            if (_inMission && start == _missionStart && !_rewarded && _rewardAt < 0f)
            {
                _rewardAt = Time.time + RewardDelay;
            }
        }

        private void GrantReward()
        {
            if (_rewarded || Manager == null) { return; }
            _rewarded = true;
            SaveBestKills();

            bool success = Manager.GetState() == ACO_MissionManager.STATE_COMPLETE;
            int team = Mathf.RoundToInt(Mathf.Max(Manager.GetTeamScore(), 0) * TeamShare);
            int personal = Mathf.RoundToInt(Mathf.Max(_personalScore, 0) * PersonalShare);
            float fraction = RewardFraction(success, _deaths);
            // 조종석에 앉지 않았으면: 뒷자리 50%(6-365) · CIC만 20%(6-275) 중 큰 쪽, 둘 다 아니면 0
            bool pilotLess = RequireSortie && !_sortied;
            bool rearOnly = pilotLess && _rearSortied && RearSeatShare >= (_cicUsed ? CicOnlyShare : 0f);
            bool cicOnly = pilotLess && _cicUsed && !rearOnly;
            float share = SortieShare();
            fraction *= share;
            int reward = Mathf.RoundToInt((team + personal) * fraction);
            if (share <= 0f) { reward = 0; }
            // S 랭크(팀 무격추) 보너스(6-297)
            bool rankS = success && Manager.GetRank() == ACO_MissionManager.RANK_S;
            if (rankS) { reward = Mathf.RoundToInt(reward * (1f + RankSBonus)); }
            _lastRankS = rankS && reward > 0;
            if (share > 0f) { RecordMission(success, rankS, pilotLess && _cicUsed); }   // 6-341: 참가한 미션만(CIC 기록은 조종석에 앉지 않고 CIC를 쓴 미션 — 뒷자리 격추는 뺀다)

            _hasLastReward = true;
            _lastMission = _missionStart;
            _lastReward = reward;
            _lastTeamPart = team;
            _lastPersonalPart = personal;
            _lastFraction = fraction;
            _lastDeaths = _deaths;
            _lastSortied = share > 0f;
            _lastCicOnly = cicOnly;
            _lastRearOnly = rearOnly;

            if (reward > _bestReward)
            {
                _bestReward = reward;
                if (_restored) { PlayerData.SetInt(KEY_BEST_REWARD, _bestReward); }
            }
            if (reward > 0)
            {
                if (_restored) { _credits += reward; SaveCredits(); }
                else { _pendingCredits += reward; }
            }
            // 이 미션에 출격했으면 소모품은 다 썼다(재출격해도 미션 동안은 유지됐다)
            if (_sortied) { UseConsumables(); }
            AutoBuyConsumables();   // 6-476: 보상이 들어온 뒤 — 출격 안 한 미션이면 지난번에 못 산 것만
            _version++;
            Debug.Log("[ACO] 미션 보상 " + reward + " CR (팀 " + team + " + 개인 " + personal + ") x" + fraction.ToString("0.00")
                + ", 격추당함 " + _deaths + (success ? "" : ", 실패") + (_lastSortied ? "" : ", 출격 안 함") + (cicOnly ? ", CIC만" : "") + (rearOnly ? ", 뒷자리" : ""));
        }

        /// 이번 미션 보상 비율: 조종석 출격(또는 RequireSortie 끔) 1, 아니면 뒷자리 · CIC 중 큰 쪽, 둘 다 아니면 0.
        private float SortieShare()
        {
            if (!RequireSortie || _sortied) { return 1f; }
            float share = 0f;
            if (_rearSortied) { share = RearSeatShare; }
            if (_cicUsed) { share = Mathf.Max(share, CicOnlyShare); }
            return share;
        }

        /// 보정 비율: 실패 또는 MinimumRewardDeaths번 이상 격추 = 최소, 아니면 1 − DeathPenalty × 격추 횟수(최소 아래로는 안 내려감).
        public float RewardFraction(bool success, int deaths)
        {
            if (!success || deaths >= Mathf.Max(MinimumRewardDeaths, 1)) { return MinimumRewardFraction; }
            return Mathf.Max(1f - DeathPenalty * deaths, MinimumRewardFraction);
        }

        // ───────────── 지난 보상(표시용) ─────────────

        /// 지금 미션 관리자가 보여 주는 미션의 보상이 나왔는가(새 미션이 시작되면 false).
        public bool HasRewardFor(int missionStartMs) { return _hasLastReward && _lastMission == missionStartMs; }
        public int GetLastReward() { return _lastReward; }

        /// 한 줄 요약: "REWARD +1,234 CR  (TEAM 800 + YOU 900) x55%  SHOT DOWN 1"
        public string GetLastRewardSummary()
        {
            if (!_hasLastReward) { return ""; }
            if (!_lastSortied) { return T("prog.reward.nosortie", "REWARD 0 CR  (NO SORTIE)"); }
            // 문장 틀에 값을 끼운다(6-166 — 언어마다 어순이 다르다). 배수 " x55%"는 어느 언어나 같다
            string s = T("prog.reward.base", "REWARD +{0} CR  (TEAM {1} + YOU {2})").Replace("{0}", _lastReward.ToString("N0"))
                .Replace("{1}", _lastTeamPart.ToString("N0")).Replace("{2}", _lastPersonalPart.ToString("N0"));
            if (_lastFraction < 0.999f) { s += " x" + Mathf.RoundToInt(_lastFraction * 100f) + "%"; }
            if (_lastDeaths > 0) { s += "  " + T("prog.reward.shotdown", "SHOT DOWN {0}").Replace("{0}", _lastDeaths.ToString()); }
            if (_lastCicOnly) { s += "  " + T("prog.reward.ciconly", "CIC ONLY"); }
            if (_lastRearOnly) { s += "  " + T("prog.reward.rearseat", "REAR SEAT"); }
            if (_lastRankS) { s += "  " + T("prog.reward.ranks", "RANK S +{0}%").Replace("{0}", Mathf.RoundToInt(RankSBonus * 100f).ToString()); }
            return s;
        }
    }
}
