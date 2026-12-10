using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ACO
{
    /// 격납고(로컬 전용, 동기화 없음). 내 특수무장을 고른다 — 고른 값은 이 클라이언트에만 있고, 내가 조종석에 앉을 때
    /// 그 기체의 특수무장 슬롯(ACO_DFUNC_Special)이 읽어서 장착하고 다른 플레이어에게 알린다(플레이어별 무장).
    /// 무장 목록(SpecialIds/Names/Descriptions/Prices/Icons/Categories)은 같은 순서의 배열이다. 화면은 목록형 — 줄마다 왼쪽 아이콘, 오른쪽 무장 이름과
    /// 상태(EQUIPPED / OWNED / 가격). 분류(CAT_*: 공대공 → 공대지 → 폭탄 → 기타)마다 한 화면이고 좌우 버튼(ACO_HangarButton 페이지 넘김)으로 돌아가며 넘긴다
    /// (한 분류가 줄 수보다 많으면 그 분류의 다음 쪽 → 다음 분류). 버튼(ACO_HangarButton)은 화면 안의 줄 번호로 고른다.
    /// 목록은 Bake가 무장 정의 프리팹(ACO_SpecialWeaponDef, Assets/ACO_Addon/SpecialWeapons)에 맞춘다.
    /// 패널은 UI(월드 공간 Canvas + UI 버튼) — 프리팹 빌더가 만든다.
    ///
    /// 해금: 가격(SpecialPrices)이 0보다 큰 무장은 진행도(ACO_PlayerProgress)에서 사야 쓸 수 있다. 잠긴 무장을 누르면 설명과 가격만 보여 주고
    /// (장착은 그대로), BUY 버튼으로 사면 바로 장착한다. 고른 무장은 영구 저장돼 다음 접속 때도 이어진다. 진행도가 없으면 모두 해금.
    /// 해금한 무장이 하나도 없으면 특수무장 없이 출격한다(슬롯이 비고, GetSpecialId = "").
    /// 미리보기: PreviewVisuals[목록 번호] 중 지금 보고 있는 무장(잠긴 무장 포함)의 오브젝트만 켠다 — 격납고 전시 기체의 무장 모델(로컬).
    /// 같은 오브젝트를 여러 무장 칸에 넣어도 된다(보고 있는 무장의 오브젝트와 같으면 켜 둔다).
    /// 지원(6-142): 아래 SUPPORT 줄의 < >로 이번 출격에 가져갈 지원 호출(없음 / 벙커버스터 / 급유 드론)을 고른다 — 진행도에 저장, 조종석 SUPPORT 다이얼이 읽는다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_Loadout : UdonSharpBehaviour
    {
        public const int CAT_AAM = 0;
        public const int CAT_AGM = 1;
        public const int CAT_BOMB = 2;
        public const int CAT_OTHER = 3;
        public const int CATEGORY_COUNT = 4;

        [Header("특수무장 목록 (같은 순서)")]
        [Tooltip("무장 ID. 기체의 특수무장 슬롯(ACO_DFUNC_Special.ModuleIds)과 같은 값을 쓴다. 기체에 없는 무장을 고르면 그 기체의 0번 모듈을 쓴다")]
        public string[] SpecialIds = new string[] { "4AAM", "UGB", "RKT" };
        [Tooltip("표시 이름")]
        public string[] SpecialNames = new string[] { "4AAM", "UGB", "RKT" };
        [Tooltip("설명(격납고 패널에 표시) — 영어(번역 장치가 없을 때). 번역 키 wpn.<무장 ID>(첫 줄 = 부제)")]
        [TextArea] public string[] SpecialDescriptions = new string[] {
            "MULTI-TARGET AAM\nLOCKS UP TO 4 AIR TARGETS - ONE MISSILE EACH",
            "UNGUIDED BOMB\nFREE-FALL BOMBS FOR GROUND TARGETS",
            "ROCKET LAUNCHER\nUNGUIDED ROCKETS FOR GROUND TARGETS" };
        [Tooltip("해금 가격(크레딧). 0 = 처음부터 해금")]
        public int[] SpecialPrices = new int[] { 6000, 8000, 8000 };
        [Tooltip("프레스티지 무장: 필요한 프레스티지 횟수(0 = 일반 — 가격으로 산다). Bake가 정의에서 채운다")]
        public int[] SpecialPrestige;
        [Tooltip("버튼 아이콘. 비운 칸은 아이콘 없이 이름만")]
        public Sprite[] SpecialIcons;
        [Tooltip("분류(CAT_*: 0 공대공, 1 공대지, 2 폭탄, 3 기타). Bake가 무장 정의(분류 또는 모듈의 강화 계열)로 채운다")]
        public int[] SpecialCategories = new int[] { 0, 2, 2 };
        [Tooltip("분류 이름(CAT_* 순서) — 영어(번역 장치가 없을 때). 번역 키 load.cat.0~3")]
        public string[] CategoryNames = new string[] { "AIR-TO-AIR", "AIR-TO-GROUND", "BOMBS / ROCKETS", "OTHER" };
        [Tooltip("처음 보여 줄 무장(목록 번호). 해금돼 있으면 장착한다")]
        public int DefaultSpecial = 0;

        [Header("무장 상세 수치 (6-353 — Bake가 무장 정의 모듈에서 넣는다, SpecialIds 순서)")]
        public float[] StatDamage;
        [Tooltip("한 번에 나가는 발수(다중 락온) — 1이면 표시하지 않는다")]
        public int[] StatSalvo;
        public float[] StatSplash;
        public int[] StatAmmo;
        public float[] StatReload;
        [Tooltip("락온 거리(m). 0 = 락온 없음")]
        public float[] StatLockRange;
        [Tooltip("무유도 최대 거리 안내(m — 폭탄 · 로켓). 0 = 표시 안 함")]
        public float[] StatMaxRange;
        public float[] StatTurn;
        [Tooltip("탄 최고 속도(m/s). 0 = 표시 안 함(추진 없는 폭탄)")]
        public float[] StatSpeed;
        [Tooltip("탄 가속도(m/s²). 0 = 표시 안 함")]
        public float[] StatAccel;
        [Tooltip("강화 계열(ACO_PlayerProgress.FAMILY_*, 강화 없음 = -1)")]
        public int[] StatFamily;
        [Tooltip("STAT_F_* 비트")]
        public int[] StatFlags;

        public const int STAT_F_LOCK = 1;          // 락온해 유도
        public const int STAT_F_UNGUIDED = 2;      // 락온 없이도 쏜다
        public const int STAT_F_CIWS = 4;          // 함선 CIWS에 요격된다(공대지 미사일)
        public const int STAT_F_CIWS_IMMUNE = 8;   // 함선을 노리면 요격되지 않는다(LASM)
        public const int STAT_F_NO_CIWS = 16;      // 폭탄 · 로켓 — 요격 대상이 아니다
        public const int STAT_F_AIR = 32;          // 공대공(폭발 반경 · CIWS 줄 없음, 선회 표시)
        public const int STAT_F_NOSTATS = 64;      // ECM 등 — 수치 줄 없음
        public const int STAT_F_DECOY = 128;       // 플레어 · 연막에 속는다(유도 미사일)
        public const int STAT_F_DECOY_IMMUNE = 256; // 플레어 · 연막을 무시한다(CCAA · RGP)
        public const int STAT_F_DROP = 512;        // 폭탄 — 최고 속도 = 투하 때 물려받는 속도 상한
        public const int STAT_F_ECM = 1024;        // 재밍 포드 — 범위(StatMaxRange) · 가동(StatDamage 자리 = 초) · 재충전(StatReload) 한 줄
        public const int STAT_F_GUNPOD = 4096;     // 건 포드 — 포드 수(StatSalvo) · 기총과 같다는 두 줄
        public const int STAT_F_ESM = 8192;        // 전자 지원 포드(6-472) — STAT_F_ECM 줄의 '재밍 범위'를 '지원 범위'로
        public const int STAT_F_LASER = 2048;      // 레이저 포드(6-357) — 초당 피해(StatDamage) · 조사 초(StatSplash 자리) · 탄수 · 재충전 / 사거리 · 조준 보정 / CIWS · 기만체

        [Header("게임 진행")]
        [Tooltip("빌드 시 ACO_SceneBaker가 넣는다. 모두 READY해 출격 카운트다운이 시작되면 무장 변경·해금 구매를 막는다")]
        public ACO_GameFlow Flow;

        [Header("진행도")]
        [Tooltip("빌드 시 ACO_SceneBaker가 씬의 진행도를 넣는다. 비면 모든 무장이 해금된 것으로 본다")]
        public ACO_PlayerProgress Progress;

        [Header("패널 표시 (프리팹 빌더가 채운다)")]
        [Tooltip("지금 보고 있는 무장의 이름과 설명(잠겼으면 가격)")]
        public TextMeshProUGUI SelectionText;
        [Tooltip("무장 상세 칸(프리팹 빌더가 만든다 — 부제·설명, 정확한 수치는 없다). 비우면 예전처럼 설명을 SelectionText에 쓴다")]
        public TextMeshProUGUI DetailText;
        [Tooltip("페이지 칸별 버튼 배경(장착한 무장만 SelectedColor, 잠긴 무장은 LockedColor). 칸 수 = 한 페이지의 무장 수, 남는 칸은 숨긴다")]
        public Image[] ButtonImages;
        [Tooltip("칸별 이름 글자(페이지에 따라 바뀐다)")]
        public TextMeshProUGUI[] ButtonLabels;
        [Tooltip("칸별 아이콘(SpecialIcons에서)")]
        public Image[] ButtonIcons;
        [Tooltip("칸 구석의 자물쇠 표시. 잠긴 무장만 켠다")]
        public GameObject[] LockIcons;
        [Tooltip("분류 표시(< AIR-TO-AIR > 1/4)")]
        public TextMeshProUGUI PageText;
        [Tooltip("분류 아이콘(PageText 옆)")]
        public Image PageIcon;
        [Tooltip("분류별 아이콘(CAT_* 순서)")]
        public Sprite[] PageIcons;
        [Tooltip("분류 넘김 좌우 버튼(늘 보인다 — 분류 4개를 돌아가며 넘긴다)")]
        public GameObject[] PagerObjects;
        [Tooltip("이 분류에 무장이 없을 때 켜는 글자")]
        public GameObject EmptyText;
        [Tooltip("잠긴 무장을 보고 있을 때만 켜지는 구매 버튼")]
        public GameObject BuyButton;
        [Tooltip("구매 버튼 글자")]
        public TextMeshProUGUI BuyText;
        public Color NormalColor = new Color(0.08f, 0.3f, 0.14f, 1f);
        public Color SelectedColor = new Color(0.25f, 0.75f, 0.35f, 1f);
        public Color LockedColor = new Color(0.12f, 0.14f, 0.13f, 1f);
        public Color PreviewColor = new Color(0.45f, 0.4f, 0.12f, 1f);
        [Tooltip("구매 버튼 색: 살 수 있을 때 / 크레딧이 모자랄 때(회색)")]
        public Color BuyColor = new Color(0.45f, 0.4f, 0.12f, 1f);
        public Color BuyDisabledColor = new Color(0.16f, 0.17f, 0.17f, 1f);

        [Header("지원 (지원 구획 — 프리팹 빌더가 채운다, 6-180)")]
        [Tooltip("고른 지원: 이름(금색) / 남은 횟수 두 줄")]
        public TextMeshProUGUI SupportText;
        [Tooltip("고른 지원 아이콘(CALL_* 순서는 SupportIcons, 없음이면 숨김)")]
        public Image SupportIcon;
        public Sprite[] SupportIcons;
        [Tooltip("고르지 않았을 때 칸 가운데 안내(호출권이 있으면 노랑 '화살표로 고르세요', 없으면 흐리게 '지원 탭에서 구매'). 비면 SupportText에 쓴다")]
        public TextMeshProUGUI SupportHint;
        [Tooltip("선택 칸 테두리 — 호출권이 있는데 고르지 않았으면 SupportFrameColor ↔ SupportAlertColor로 천천히 깜빡인다")]
        public Image SupportFrame;
        public Color SupportFrameColor = new Color(0.22f, 0.36f, 0.3f, 1f);
        public Color SupportAlertColor = new Color(1f, 0.82f, 0.3f, 1f);
        public Color SupportEmptyColor = new Color(0.12f, 0.16f, 0.14f, 1f);
        [Tooltip("깜빡임 빠르기(라디안/초)")]
        public float SupportPulseSpeed = 3f;
        private bool _supportAlert;

        [Header("번역 (6-166)")]
        [Tooltip("번역 장치. Bake가 넣는다")]
        public ACO_Localization Loc;

        [Header("미리보기 (선택)")]
        [Tooltip("목록 번호별 미리보기 오브젝트(격납고 전시 기체에 달린 무장 모델 등). 보고 있는 무장 것만 켜고 나머지는 끈다. 비운 칸은 건너뛴다")]
        public GameObject[] PreviewVisuals;
        [Tooltip("F-35B 미리보기 무장(6-376 4e — PreviewVisuals와 같은 순서, 무장창 문이 열린 자세로 구운 것). 여러 칸이 같은 묶음을 가리킬 수 있다. 데칼 스튜디오가 F-35B를 고르면 보인다(부모가 켜짐)")]
        public GameObject[] PreviewVisualsF35;
        [Tooltip("F-14 미리보기 무장(6-413 — PreviewVisuals와 같은 순서). 여러 칸이 같은 묶음을 가리킬 수 있다. F-14 모형이 없는 무장은 빈 칸. 데칼 스튜디오가 F-14를 고르면 보인다(부모가 켜짐)")]
        public GameObject[] PreviewVisualsF14;
        [Tooltip("F-35B 미리보기: 무장을 보고 있을 때 켜는 것(열린 무장창 문)")]
        public GameObject[] PreviewBayOpen;
        [Tooltip("F-35B 미리보기: 무장을 보고 있을 때 끄는 것(닫힌 무장창 문)")]
        public GameObject[] PreviewBayClosed;

        private int _special = -1;   // 장착한 무장(-1 = 없음)
        private int _preview = -1;   // 보고 있는 무장(잠긴 무장일 수 있다)
        private int _category;      // 보고 있는 분류
        private int _page;          // 그 분류 안의 쪽
        private int[] _rows;        // 줄 → 목록 번호(-1 = 빈 줄)
        private Image _buyImage;
        private bool _started;
        private bool _restoredSeen;
        private int _seenVersion = -1;
        private string _seenSpecial = "";
        private string _message = "";     // 안내 한 줄의 번역 키("" = 없음) — 언어가 바뀌어도 맞게 다시 그린다
        private string _messageEn = "";

        void Start()
        {
            if (_started) { return; }
            _started = true;
            if (IsUnlocked(DefaultSpecial)) { Equip(DefaultSpecial); }
            else
            {
                _preview = Mathf.Clamp(DefaultSpecial, 0, Mathf.Max((SpecialIds != null ? SpecialIds.Length : 0) - 1, 0));
                ShowWeapon(_preview);
                Refresh();
            }
        }

        /// 번역 장치가 언어를 바꾸면 부른다.
        public void LocalizationChanged()
        {
            if (_started) { Refresh(); }
        }

        /// 무장 상세 수치 두 줄(6-353): 내 강화가 반영된 값(오른 값은 금색). 잠긴 무장은 기본 값. 수치가 없으면 "".
        private string StatsText(int i, bool locked)
        {
            if (i < 0 || StatDamage == null || i >= StatDamage.Length || StatFlags == null || i >= StatFlags.Length) { return ""; }
            int f = StatFlags[i];
            if ((f & STAT_F_NOSTATS) != 0) { return ""; }
            if ((f & STAT_F_ECM) != 0)
            {
                float er = StatMaxRange != null && i < StatMaxRange.Length ? StatMaxRange[i] : 0f;
                float ed = StatDamage[i];
                float ec = StatReload != null && i < StatReload.Length ? StatReload[i] : 0f;
                string e = ((f & STAT_F_ESM) != 0 ? T1("load.st.esm.range", "SUPPORT RANGE {0} km", (er * 0.001f).ToString("0.#"))
                        : T1("load.st.ecm.range", "JAM RANGE {0} km", (er * 0.001f).ToString("0.#")))
                    + "  ·  " + T1("load.st.ecm.time", "ACTIVE {0} s", ed.ToString("0.#"))
                    + "  ·  " + T1("load.st.ecm.recharge", "RECHARGE {0} s", ec.ToString("0.#"));
                return "\n<size=78%><color=#9FD8FF>" + e + "</color></size>";
            }
            if ((f & STAT_F_GUNPOD) != 0)
            {
                int pods = StatSalvo != null && i < StatSalvo.Length ? StatSalvo[i] : 2;
                return "\n<size=78%><color=#9FD8FF>" + T1("load.st.gpod.1", "FIRES WITH THE NOSE GUN · {0} PODS", pods.ToString())
                    + "\n" + T("load.st.gpod.2", "SAME ROUNDS, DAMAGE AND AMMO AS THE GUN (GUN UPGRADES APPLY)") + "</color></size>";
            }
            if ((f & STAT_F_LASER) != 0)
            {
                string ls = "  ·  ";
                float lt = StatSplash != null && i < StatSplash.Length ? StatSplash[i] : 0f;
                int la = StatAmmo != null && i < StatAmmo.Length ? StatAmmo[i] : 0;
                float lr = StatReload != null && i < StatReload.Length ? StatReload[i] : 0f;
                float lm = StatMaxRange != null && i < StatMaxRange.Length ? StatMaxRange[i] : 0f;
                int beams = StatSalvo != null && i < StatSalvo.Length ? StatSalvo[i] : 1;   // 빔 수(TLP-D 2 — 6-469)
                string dps = Mathf.RoundToInt(StatDamage[i]).ToString();
                string l1 = (beams > 1 ? T1("load.st.laser.dps2", "DAMAGE {0}/s x {1} BEAMS", dps).Replace("{1}", beams.ToString()) : T1("load.st.laser.dps", "DAMAGE {0}/s", dps))
                    + ls + T1("load.st.laser.time", "BEAM {0} s", lt.ToString("0.#"))
                    + ls + T1("load.st.ammo", "AMMO {0}", la.ToString())
                    + ls + T1("load.st.ecm.recharge", "RECHARGE {0} s", lr.ToString("0.#"));
                float lk = StatLockRange != null && i < StatLockRange.Length ? StatLockRange[i] : 0f;
                string l2 = T1("load.st.laser.range", "RANGE {0} km", (lm * 0.001f).ToString("0.#")) + ls
                    + (lk > 0f && lk < lm - 1f ? T1("load.st.laser.assistr", "AIM ASSIST {0} km", (lk * 0.001f).ToString("0.#")) : T("load.st.laser.assist", "AIM ASSIST"));   // 빔이 더 멀리 가면 보정 거리도
                string l3 = T("load.st.ciws.no", "CIWS: NOT INTERCEPTED") + ls + T("load.st.decoy.immune", "DECOYS: IGNORES FLARES / SMOKE");
                return "\n<size=78%><color=#9FD8FF>" + l1 + "\n" + l2 + "\n" + l3 + "</color></size>";
            }
            bool air = (f & STAT_F_AIR) != 0;
            int fam = StatFamily != null && i < StatFamily.Length ? StatFamily[i] : -1;
            float kd = Factor(fam, ACO_PlayerProgress.STAT_DAMAGE, locked);
            float ka = Factor(fam, ACO_PlayerProgress.STAT_AMMO, locked);
            float kr = Factor(fam, ACO_PlayerProgress.STAT_RELOAD, locked);
            float kb = Factor(fam, ACO_PlayerProgress.STAT_BLAST, locked);
            float kl = Factor(fam, ACO_PlayerProgress.STAT_LOCK_RANGE, locked);
            float kt = Factor(fam, ACO_PlayerProgress.STAT_TURN, locked);
            string sep = "  ·  ";
            // 1줄: 피해(×발수) · 폭발 반경 · 탄수 · 재장전
            string a = T1("load.st.damage", "DAMAGE {0}", Up(Mathf.RoundToInt(StatDamage[i] * kd).ToString(), kd));
            int salvo = StatSalvo != null && i < StatSalvo.Length ? StatSalvo[i] : 1;
            if (salvo > 1) { a += " x" + salvo; }
            float splash = StatSplash != null && i < StatSplash.Length ? StatSplash[i] : 0f;
            if (!air && splash > 0f) { a += sep + T1("load.st.blast", "BLAST {0} m", Up(Mathf.RoundToInt(splash * kb).ToString(), kb)); }
            int ammo = StatAmmo != null && i < StatAmmo.Length ? StatAmmo[i] : 0;
            if (ammo > 0) { a += sep + T1("load.st.ammo", "AMMO {0}", Up(Mathf.RoundToInt(ammo * ka).ToString(), ka)); }
            float reload = StatReload != null && i < StatReload.Length ? StatReload[i] : 0f;
            if (reload > 0f) { a += sep + T1("load.st.reload", "RELOAD {0} s", Up((reload / Mathf.Max(kr, 0.01f)).ToString("0.#"), kr)); }
            // 2줄: 사거리 · 유도 · (공대공) 선회 · (공대지) CIWS
            string b = "";
            float lockR = StatLockRange != null && i < StatLockRange.Length ? StatLockRange[i] : 0f;
            float maxR = StatMaxRange != null && i < StatMaxRange.Length ? StatMaxRange[i] : 0f;
            if ((f & STAT_F_LOCK) != 0 && lockR > 0f) { b = T1("load.st.lock", "LOCK {0} km", Up((lockR * kl * 0.001f).ToString("0.#"), kl)); }
            else if (maxR > 0f) { b = T1("load.st.range", "RANGE ~{0} km", (maxR * 0.001f).ToString("0.#")); }
            string guide = (f & STAT_F_LOCK) == 0 ? T("load.st.unguided", "UNGUIDED")
                : ((f & STAT_F_UNGUIDED) != 0 ? T("load.st.guided.opt", "GUIDED (CAN DROP UNLOCKED)") : T("load.st.guided", "GUIDED"));
            b += (b != "" ? sep : "") + guide;
            float turn = StatTurn != null && i < StatTurn.Length ? StatTurn[i] : 0f;
            if (air && turn > 0f) { b += sep + T1("load.st.turn", "TURN {0}°/s", Up(Mathf.RoundToInt(turn * kt).ToString(), kt)); }
            // 3줄: 탄 최고 속도(폭탄 = 투하 속도 상한) · 가속도
            string c = "";
            float spd = StatSpeed != null && i < StatSpeed.Length ? StatSpeed[i] : 0f;
            float acc = StatAccel != null && i < StatAccel.Length ? StatAccel[i] : 0f;
            if (spd > 0f)
            {
                string v = Mathf.RoundToInt(spd).ToString();
                c = (f & STAT_F_DROP) != 0 ? T1("load.st.speed.drop", "DROP SPEED MAX {0} m/s", v) : T1("load.st.speed", "TOP SPEED {0} m/s", v);
            }
            if (acc > 0f) { c += (c != "" ? sep : "") + T1("load.st.accel", "ACCEL {0} m/s²", Mathf.RoundToInt(acc).ToString()); }
            // 4줄: CIWS 요격 여부 · 기만체(플레어 · 연막)
            string d = "";
            if ((f & STAT_F_CIWS_IMMUNE) != 0) { d = T("load.st.ciws.immune", "CIWS: NOT INTERCEPTED VS SHIPS"); }
            else if ((f & STAT_F_CIWS) != 0) { d = T("load.st.ciws.yes", "CIWS: CAN BE INTERCEPTED"); }
            else if ((f & STAT_F_NO_CIWS) != 0) { d = T("load.st.ciws.no", "CIWS: NOT INTERCEPTED"); }
            string decoy = (f & STAT_F_DECOY_IMMUNE) != 0 ? T("load.st.decoy.immune", "DECOYS: IGNORES FLARES / SMOKE")
                : ((f & STAT_F_DECOY) != 0 ? T("load.st.decoy.yes", "DECOYS: FOOLED BY FLARES / SMOKE") : T("load.st.decoy.no", "DECOYS: NO EFFECT"));
            d += (d != "" ? sep : "") + decoy;
            return "\n<size=78%><color=#9FD8FF>" + a + "\n" + b + (c != "" ? "\n" + c : "") + "\n" + d + "</color></size>";
        }

        /// 강화 배수(계열 · 능력치). 잠긴 무장 · 강화 없음 · 진행도 없음 = 1.
        private float Factor(int family, int stat, bool locked)
        {
            if (locked || Progress == null || family < 0) { return 1f; }
            return Progress.GetFamilyFactor(family, stat);
        }

        /// 강화로 오른 값은 금색.
        private string Up(string v, float factor) { return factor > 1.001f ? "<color=#FFD24D>" + v + "</color>" : v; }

        private void SetPreviewObjects(GameObject[] list, bool on)
        {
            if (list == null) { return; }
            for (int i = 0; i < list.Length; i++) { if (list[i] && list[i].activeSelf != on) { list[i].SetActive(on); } }
        }

        /// 번역 표의 문장(장치가 없거나 표에 없으면 english).
        private string T(string key, string english)
        {
            if (Loc == null) { return english; }
            string s = Loc.Get(key);
            return s == key ? english : s;
        }
        private string T1(string key, string english, string a) { return T(key, english).Replace("{0}", a); }

        private void SetMessage(string key, string english)
        {
            _message = key;
            _messageEn = english;
        }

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
            if (!Progress) { return; }
            // 지원: 호출권이 있는데 고르지 않았으면 테두리를 천천히 깜빡인다(6-180)
            if (_supportAlert && SupportFrame && Near())
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.time * SupportPulseSpeed);
                SupportFrame.color = Color.Lerp(SupportFrameColor, SupportAlertColor, k);
            }
            // 저장 값을 불러오면 지난번에 고른 무장으로 돌아간다.
            if (!_restoredSeen && Progress.IsReady())
            {
                _restoredSeen = true;
                int saved = IndexOfId(Progress.GetSavedSpecialId());
                if (saved >= 0 && IsUnlocked(saved)) { Equip(saved); }
            }
            if (Progress.GetVersion() != _seenVersion && Near())
            {
                _seenVersion = Progress.GetVersion();
                Refresh();
            }
            // 복제 패널에서 고른 무장을 따라간다. 기체는 어느 패널이든 하나만 보므로 패널끼리 맞아야 한다
            string saved2 = Progress.GetSavedSpecialId();
            if (_restoredSeen && saved2 != _seenSpecial)
            {
                _seenSpecial = saved2;
                int index = IndexOfId(saved2);
                if (index >= 0 && index != _special && IsUnlocked(index)) { Equip(index); }
            }
        }

        /// 격납고 버튼이 부른다(slot = 지금 화면 안의 줄 번호). 해금된 무장은 장착하고, 잠긴 무장은 보기만 한다.
        /// 버튼 효과음 종류(ACO_UiSound.KIND_*)를 돌려준다: 장착 = 결정, 잠긴 무장 보기 = 클릭.
        public int Select(int slot)
        {
            int n = SpecialIds != null ? SpecialIds.Length : 0;
            int index = _rows != null && slot >= 0 && slot < _rows.Length ? _rows[slot] : -1;
            if (n == 0 || index < 0 || index >= n) { return ACO_UiSound.KIND_DENY; }
            SetMessage("", "");
            if (IsUnlocked(index))
            {
                if (IsLocked()) { return ACO_UiSound.KIND_DENY; }
                Equip(index);
                return ACO_UiSound.KIND_CONFIRM;
            }
            _preview = index;
            Refresh();
            return ACO_UiSound.KIND_CLICK;
        }

        /// 좌우 버튼(dir = −1 이전, +1 다음): 분류 안의 다음 쪽, 끝이면 다음 분류(공대공 → 공대지 → 폭탄 → 기타 → 공대공). 효과음 종류를 돌려준다.
        public int ChangePage(int dir)
        {
            if (dir > 0)
            {
                if (_page + 1 < PagesIn(_category)) { _page++; }
                else { _category = (_category + 1) % CATEGORY_COUNT; _page = 0; }
            }
            else
            {
                if (_page > 0) { _page--; }
                else { _category = (_category + CATEGORY_COUNT - 1) % CATEGORY_COUNT; _page = PagesIn(_category) - 1; }
            }
            Refresh();
            return ACO_UiSound.KIND_CLICK;
        }

        private int PageSize()
        {
            int n = ButtonImages != null ? ButtonImages.Length : 0;
            return n > 0 ? n : Mathf.Max(SpecialIds != null ? SpecialIds.Length : 0, 1);
        }

        public int CategoryOf(int index)
        {
            int c = SpecialCategories != null && index >= 0 && index < SpecialCategories.Length ? SpecialCategories[index] : CAT_OTHER;
            return c >= 0 && c < CATEGORY_COUNT ? c : CAT_OTHER;
        }

        private int CountIn(int category)
        {
            int n = SpecialIds != null ? SpecialIds.Length : 0;
            int count = 0;
            for (int i = 0; i < n; i++) { if (CategoryOf(i) == category) { count++; } }
            return count;
        }

        private int PagesIn(int category)
        {
            int size = PageSize();
            return Mathf.Max((CountIn(category) + size - 1) / size, 1);
        }

        /// 그 무장이 보이는 분류·쪽으로 옮긴다.
        private void ShowWeapon(int index)
        {
            _category = CategoryOf(index);
            int order = 0;
            for (int i = 0; i < index; i++) { if (CategoryOf(i) == _category) { order++; } }
            _page = order / PageSize();
        }

        /// 구매 버튼: 보고 있는 잠긴 무장을 사고 장착한다. 효과음 종류를 돌려준다(산 경우만 결정음).
        /// 출격 카운트다운 중이면 안내를 띄우고 true(무장 변경·구매 거절).
        /// SUPPORT 줄 < >: 없음 → 벙커버스터 → 급유 드론 → 없음. 장수 0인 지원도 고를 수 있다(조종석에서 부르면 NO CALLS LEFT).
        public int ChangeSupport(int dir)
        {
            if (!Progress) { return ACO_UiSound.KIND_DENY; }
            if (IsLocked()) { return ACO_UiSound.KIND_DENY; }
            if (!Progress.IsReady()) { SetMessage("common.loadingsave", "LOADING SAVE DATA..."); Refresh(); return ACO_UiSound.KIND_DENY; }
            int n = ACO_PlayerProgress.CALL_COUNT + 1;
            int cur = Progress.GetCallPick() + 1;
            int next = (cur + (dir < 0 ? n - 1 : 1)) % n;
            Progress.SetCallPick(next - 1);
            SetMessage("", "");
            Refresh();
            return ACO_UiSound.KIND_CLICK;
        }

        /// 지원 구획(6-180): 골랐으면 아이콘 + 이름(금색) / 남은 횟수, 안 골랐으면 칸 가운데 안내 — 호출권이 있으면 노랑 + 테두리 깜빡임, 없으면 흐리게.
        private void RefreshSupport()
        {
            if (!SupportText && !SupportIcon) { return; }
            int pick = Progress ? Progress.GetCallPick() : ACO_PlayerProgress.CALL_NONE;
            string main = "";
            string hint = "";
            _supportAlert = false;
            Color frame = SupportFrameColor;
            if (pick >= 0)
            {
                int count = Progress.GetCallCount(pick);
                string sub = count > 0
                    ? "<color=#8FA89A>" + T1("load.support.left", "{0} LEFT", count.ToString()) + "</color>"
                    : "<color=#FF5544>" + T("load.support.out", "NONE LEFT - BUY IN THE SUPPORT TAB") + "</color>";
                main = "<color=#FFD24D>" + Progress.GetCallName(pick) + "</color>\n<size=68%>" + sub + "</size>";
            }
            else
            {
                int owned = 0;
                if (Progress) { for (int c = 0; c < ACO_PlayerProgress.CALL_COUNT; c++) { owned += Progress.GetCallCount(c); } }
                if (owned > 0)
                {
                    hint = "<color=#FFD24D>" + T1("load.support.pick", "{0} CALLS OWNED - PICK ONE WITH THE ARROWS", owned.ToString()) + "</color>";
                    _supportAlert = true;
                }
                else
                {
                    hint = "<color=#6F857A>" + T("load.support.empty", "NO CALLS - BUY THEM IN THE SUPPORT TAB (RIGHT)") + "</color>";
                    frame = SupportEmptyColor;
                }
            }
            if (SupportHint)
            {
                if (SupportText) { if (SupportText.text != main) { SupportText.text = main; } SetActive(SupportText.gameObject, main.Length > 0); }
                if (SupportHint.text != hint) { SupportHint.text = hint; }
                SetActive(SupportHint.gameObject, hint.Length > 0);
            }
            else if (SupportText)
            {
                string s = main.Length > 0 ? main : hint;   // 예전 패널(안내 칸 없음)
                if (SupportText.text != s) { SupportText.text = s; }
            }
            if (SupportFrame && !_supportAlert && SupportFrame.color != frame) { SupportFrame.color = frame; }
            if (SupportIcon)
            {
                Sprite icon = pick >= 0 && SupportIcons != null && pick < SupportIcons.Length ? SupportIcons[pick] : null;
                if (SupportIcon.sprite != icon) { SupportIcon.sprite = icon; }
                if (SupportIcon.enabled != (icon != null)) { SupportIcon.enabled = icon != null; }
            }
        }

        private void SetActive(GameObject g, bool on) { if (g.activeSelf != on) { g.SetActive(on); } }

        private bool IsLocked()
        {
            if (Flow == null || !Flow.IsLoadoutLocked()) { return false; }
            SetMessage("load.msg.locked", "ALL READY - LOADOUT LOCKED");
            Refresh();
            return true;
        }

        public int BuyPreview()
        {
            if (_preview < 0 || IsUnlocked(_preview) || !Progress) { return ACO_UiSound.KIND_DENY; }
            if (GetPrestigeReq(_preview) > 0) { SetMessage("load.msg.prestige", "PRESTIGE WEAPON - UNLOCKS WITH PRESTIGE (NOT FOR SALE)"); Refresh(); return ACO_UiSound.KIND_DENY; }
            if (IsLocked()) { return ACO_UiSound.KIND_DENY; }
            if (!Progress.IsReady()) { SetMessage("common.loadingsave", "LOADING SAVE DATA..."); Refresh(); return ACO_UiSound.KIND_DENY; }
            if (Progress.BuySpecial(IdOf(_preview), GetPrice(_preview))) { SetMessage("", ""); Equip(_preview); return ACO_UiSound.KIND_CONFIRM; }
            SetMessage("common.nocredits", "NOT ENOUGH CREDITS");
            Refresh();
            return ACO_UiSound.KIND_DENY;
        }

        /// 기체의 특수무장 슬롯이 조종석에 앉을 때 읽는다. 장착한 무장이 없으면 "".
        public string GetSpecialId()
        {
            Start();
            if (SpecialIds == null || _special < 0 || _special >= SpecialIds.Length) { return ""; }
            return SpecialIds[_special];
        }

        /// 무장 ID로 해금 여부(목록에 없는 ID는 false). 기체에 고른 무장이 없을 때 대신 쓸 모듈을 고를 때 쓴다.
        public bool IsIdUnlocked(string id)
        {
            if (SpecialIds == null) { return false; }
            for (int i = 0; i < SpecialIds.Length; i++)
            {
                if (SpecialIds[i] == id) { return IsUnlocked(i); }
            }
            return false;
        }

        public bool IsUnlocked(int index)
        {
            if (!Progress) { return true; }
            int req = GetPrestigeReq(index);
            if (req > 0) { return Progress.IsPrestigeUnlocked(req); }   // 프레스티지 무장은 사지 않고 횟수로 열린다
            return Progress.IsSpecialUnlocked(IdOf(index), GetPrice(index));
        }

        /// 그 무장에 필요한 프레스티지 횟수(0 = 일반 무장).
        public int GetPrestigeReq(int index)
        {
            return SpecialPrestige != null && index >= 0 && index < SpecialPrestige.Length ? SpecialPrestige[index] : 0;
        }

        /// 잠긴 무장의 값 글자: 프레스티지 무장은 "★n 필요", 일반 무장은 가격.
        private string LockedCostText(int index)
        {
            int req = GetPrestigeReq(index);
            if (req > 0) { return T1("load.prestige.req", "PRESTIGE ★{0}", Progress != null ? Progress.Roman(req) : req.ToString()); }   // ★I(로마 숫자, 2026-11-27)
            return GetPrice(index).ToString("N0") + " CR";
        }

        /// 목록 번호의 무장 ID(해금·선택은 ID로 저장한다 — 목록 순서를 바꿔도 기록이 틀어지지 않게).
        private string IdOf(int index)
        {
            return SpecialIds != null && index >= 0 && index < SpecialIds.Length ? SpecialIds[index] : "";
        }

        private int IndexOfId(string id)
        {
            if (string.IsNullOrEmpty(id) || SpecialIds == null) { return -1; }
            for (int i = 0; i < SpecialIds.Length; i++) { if (SpecialIds[i] == id) { return i; } }
            return -1;
        }

        public int GetPrice(int index)
        {
            return SpecialPrices != null && index >= 0 && index < SpecialPrices.Length ? SpecialPrices[index] : 0;
        }

        private void Equip(int index)
        {
            int n = SpecialIds != null ? SpecialIds.Length : 0;
            if (n == 0) { return; }
            _special = Mathf.Clamp(index, 0, n - 1);
            _preview = _special;
            ShowWeapon(_special);
            if (Progress) { Progress.SaveSelectedSpecial(IdOf(_special)); }
            Refresh();
        }

        private void Refresh()
        {
            RefreshSupport();
            int n = SpecialIds != null ? SpecialIds.Length : 0;
            bool locked = _preview >= 0 && !IsUnlocked(_preview);
            if (SelectionText && _preview >= 0 && _preview < n)
            {
                string label = SpecialNames != null && _preview < SpecialNames.Length ? SpecialNames[_preview] : SpecialIds[_preview];
                string desc = T("wpn." + SpecialIds[_preview], SpecialDescriptions != null && _preview < SpecialDescriptions.Length ? SpecialDescriptions[_preview] : "");
                string head = locked ? "<color=#BBBBBB>" + T1("load.locked", "LOCKED: {0}", label) + "</color>" : T1("load.special", "SPECIAL WEAPON: {0}", label);
                string s = DetailText ? head : head + "\n<size=60%>" + desc + "</size>";
                if (DetailText)
                {
                    // 상세 칸: 부제(설명 첫 줄, 굵게) / 설명
                    string sub = desc;
                    string body = "";
                    int nl = desc.IndexOf('\n');
                    if (nl >= 0) { sub = desc.Substring(0, nl); body = desc.Substring(nl + 1); }
                    string d = "<b>" + sub + "</b>" + (body != "" ? "\n<size=85%>" + body + "</size>" : "") + StatsText(_preview, locked);
                    if (DetailText.text != d) { DetailText.text = d; }
                }
                if (locked) { s += "\n<size=60%><color=#FFD24D>" + (GetPrestigeReq(_preview) > 0 ? LockedCostText(_preview) : T1("load.price", "PRICE {0} CR", GetPrice(_preview).ToString("N0"))) + "</color></size>"; }
                if (_special < 0) { s += "\n<size=55%><color=#FF5544>" + T("load.noequip", "NO SPECIAL WEAPON EQUIPPED") + "</color></size>"; }
                if (_message != "") { s += "\n<size=55%><color=#FF5544>" + T(_message, _messageEn) + "</color></size>"; }
                SelectionText.text = s;
            }
            if (BuyButton) { BuyButton.SetActive(locked); }
            if (PreviewVisuals != null)
            {
                GameObject shown = _preview >= 0 && _preview < PreviewVisuals.Length ? PreviewVisuals[_preview] : null;
                for (int i = 0; i < PreviewVisuals.Length; i++)
                {
                    GameObject g = PreviewVisuals[i];
                    if (!g) { continue; }
                    bool on = g == shown;
                    if (g.activeSelf != on) { g.SetActive(on); }
                }
            }
            if (PreviewVisualsF35 != null)
            {
                // 같은 묶음을 여러 칸이 쓴다(4AAM · HVAA · HPAA 등) — 켤 묶음을 먼저 정하고 묶음마다 같은 값으로
                GameObject shownF = _preview >= 0 && _preview < PreviewVisualsF35.Length ? PreviewVisualsF35[_preview] : null;
                for (int i = 0; i < PreviewVisualsF35.Length; i++)
                {
                    GameObject g = PreviewVisualsF35[i];
                    if (!g) { continue; }
                    bool on = g == shownF;
                    if (g.activeSelf != on) { g.SetActive(on); }
                }
                bool bay = shownF != null;   // 무장창에 넣는 무장을 보고 있으면 문을 연다(ECM 같은 내장 장비는 묶음이 없어 닫힌 채)
                SetPreviewObjects(PreviewBayOpen, bay);
                SetPreviewObjects(PreviewBayClosed, !bay);
            }
            if (PreviewVisualsF14 != null)
            {
                GameObject shown14 = _preview >= 0 && _preview < PreviewVisualsF14.Length ? PreviewVisualsF14[_preview] : null;
                for (int i = 0; i < PreviewVisualsF14.Length; i++)
                {
                    GameObject g = PreviewVisualsF14[i];
                    if (!g) { continue; }
                    bool on = g == shown14;
                    if (g.activeSelf != on) { g.SetActive(on); }
                }
            }
            if (BuyText && locked) { BuyText.text = GetPrestigeReq(_preview) > 0 ? LockedCostText(_preview) : T1("load.buy", "BUY {0} CR", GetPrice(_preview).ToString("N0")); }
            // 크레딧이 모자라면 구매 버튼을 회색으로(그래도 누르면 안내 + 거절음).
            if (BuyButton && locked)
            {
                if (_buyImage == null) { _buyImage = BuyButton.GetComponent<Image>(); }
                bool afford = GetPrestigeReq(_preview) <= 0 && (Progress == null || (Progress.IsReady() && Progress.GetCredits() >= GetPrice(_preview)));
                if (_buyImage != null) { _buyImage.color = afford ? BuyColor : BuyDisabledColor; }
            }

            int pages = PagesIn(_category);
            if (_page >= pages) { _page = pages - 1; }
            if (PageText)
            {
                string cat = T("load.cat." + _category, CategoryNames != null && _category < CategoryNames.Length ? CategoryNames[_category] : "");
                PageText.text = cat + "<size=70%>   " + (_category + 1) + " / " + CATEGORY_COUNT + (pages > 1 ? "   (" + (_page + 1) + "/" + pages + ")" : "") + "</size>";
            }
            if (PageIcon && PageIcons != null && _category < PageIcons.Length) { PageIcon.sprite = PageIcons[_category]; }
            if (ButtonImages == null) { return; }
            // 이 분류·쪽의 줄 → 목록 번호
            int size = ButtonImages.Length;
            if (_rows == null || _rows.Length != size) { _rows = new int[size]; }
            for (int k = 0; k < size; k++) { _rows[k] = -1; }
            int skip = _page * size;
            int filled = 0;
            for (int i = 0; i < n && filled < size; i++)
            {
                if (CategoryOf(i) != _category) { continue; }
                if (skip > 0) { skip--; continue; }
                _rows[filled] = i;
                filled++;
            }
            if (EmptyText && EmptyText.activeSelf != (filled == 0)) { EmptyText.SetActive(filled == 0); }
            for (int k = 0; k < size; k++)
            {
                if (!ButtonImages[k]) { continue; }
                int i = _rows[k];
                bool used = i >= 0;
                if (ButtonImages[k].gameObject.activeSelf != used) { ButtonImages[k].gameObject.SetActive(used); }
                if (!used) { continue; }
                Color c = NormalColor;
                if (i == _special) { c = SelectedColor; }
                else if (!IsUnlocked(i)) { c = i == _preview ? PreviewColor : LockedColor; }
                else if (i == _preview) { c = PreviewColor; }
                ButtonImages[k].color = c;
                if (ButtonLabels != null && k < ButtonLabels.Length && ButtonLabels[k] != null)
                {
                    string name = SpecialNames != null && i < SpecialNames.Length ? SpecialNames[i] : SpecialIds[i];
                    string state = i == _special ? "<color=#BFFFC8>" + T("shop.row.equipped", "EQUIPPED") + "</color>"
                        : (IsUnlocked(i) ? "<color=#8FA89A>" + T("load.owned", "OWNED") + "</color>" : "<color=#FFD24D>" + LockedCostText(i) + "</color>");
                    string label = name + "<pos=62%><size=75%>" + state + "</size>";
                    if (ButtonLabels[k].text != label) { ButtonLabels[k].text = label; }
                }
                if (ButtonIcons != null && k < ButtonIcons.Length && ButtonIcons[k] != null)
                {
                    Sprite icon = SpecialIcons != null && i < SpecialIcons.Length ? SpecialIcons[i] : null;
                    if (ButtonIcons[k].sprite != icon) { ButtonIcons[k].sprite = icon; }
                    if (ButtonIcons[k].enabled != (icon != null)) { ButtonIcons[k].enabled = icon != null; }
                }
                if (LockIcons != null && k < LockIcons.Length && LockIcons[k] != null)
                {
                    bool show = !IsUnlocked(i);
                    if (LockIcons[k].activeSelf != show) { LockIcons[k].SetActive(show); }
                }
            }
        }
    }
}
