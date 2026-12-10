using UdonSharp;
using UnityEngine;

namespace ACO
{
    /// 지형 장식: 육각 지형(ACO_HexTerrain)이 다 세워지면 칸 높이로 도시/마을/비행장/항구/등대/레이더·통신탑/유적 자리를 골라 프리팹을 놓는다.
    /// 자리는 지형 씨앗(정수 해시)과 끊긴 칸 높이로만 정하므로 모든 클라이언트가 같은 자리에 같은 장식을 놓는다(동기화 없음, 늦게 들어와도 같다).
    ///  - 도시: 낮고 평평한 칸 + 같은 높이 이웃(최대 CityMaxBlocks칸)을 블록으로 덮는다. 바다에 닿으면 그 해안에 항구.
    ///  - 비행장: 같은 높이 칸 4개가 일렬(약 2.8km 평지)인 곳에 활주로.
    ///  - 마을: 평평한 칸 하나. 등대: 바다로 튀어나온 곶. 레이더/통신탑: 이웃보다 높은 봉우리. 유적: 높은 평지.
    /// 이웃 칸이 더 높으면 그 기둥의 경사 치마가 이 칸 위를 덮으므로(MaxOverhang) 그런 칸은 피한다.
    /// 건물은 충돌이 있다. 생성기는 건물 자리(IsBlocked)에 유닛을 놓지 않고, SettlementPreference 확률로 마을/도시/비행장/레이더
    /// 둘레(주둔지, PickSitePoint)에 지상 그룹/페이즈 목표를 놓는다. 자리마다 이름이 붙어 페이즈 배너에 작전 지역으로 나온다.
    /// 만들기는 프레임에 나눈다: 칸 분석(CellsPerFrame) → 자리 고르기(한 프레임에 하나) → 프리팹 놓기(ObjectsPerFrame).
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_TerrainFeatures : UdonSharpBehaviour
    {
        public const int SITE_CITY = 0;
        public const int SITE_VILLAGE = 1;
        public const int SITE_AIRFIELD = 2;
        public const int SITE_PORT = 3;
        public const int SITE_LIGHTHOUSE = 4;
        public const int SITE_RADAR = 5;
        public const int SITE_TOWER = 6;
        public const int SITE_RUINS = 7;
        public const int SITE_TUNNEL = 8;   // 터널 랜드마크(6-266)

        [Header("지형")]
        [Tooltip("이 지형이 다 세워지면 장식을 놓는다(지형의 Features에도 이 오브젝트를 넣는다 — Bake가 서로 연결)")]
        public ACO_HexTerrain Terrain;

        [Header("프리팹 (ACO → Create Prefabs...의 지형 장식 — 직접 만든 모델로 바꿔 끼워도 된다)")]
        [Tooltip("도시 칸 하나를 덮는 블록(원점 = 칸 윗면 중심, 육각 윗면 전체 + 비탈 큰길). 칸마다 무작위 변형. 0도와 180도로만 돌려 놓는다")]
        public GameObject[] CityBlockPrefabs;
        [Tooltip("CityBlockPrefabs와 같은 순서 — 블록에서 가장 높은 건물 꼭대기(칸 윗면 기준, m). Bake가 프리팹 크기로 잰다. 시가지 정밀 타격의 식별 고도에 쓴다(6-270)")]
        public float[] CityBlockTopHeights;
        [Tooltip("마을(원점 = 칸 윗면 중심, 반경 약 250m 안)")]
        public GameObject[] VillagePrefabs;
        [Tooltip("항구(원점 = 해수면 높이의 해안선, +Z가 바다 쪽)")]
        public GameObject PortPrefab;
        [Tooltip("비행장(원점 = 활주로 가운데, 활주로가 Z축 2.4km, 시설은 +X 쪽)")]
        public GameObject AirfieldPrefab;
        [Tooltip("등대(원점 = 바닥, +Z가 바다 쪽)")]
        public GameObject LighthousePrefab;
        public GameObject RadarPrefab;
        public GameObject CommTowerPrefab;
        public GameObject RuinsPrefab;
        [Tooltip("터널 랜드마크(6-266) 1칸짜리(터널 약 0.65km — 원점 = 덮는 칸들의 가운데 윗면, 터널 축 = +Z). 같은 높이 일렬 [진입로 + 능선 칸 + 진입로]에 일렬 방향으로 놓고, "
            + "놓을 수 있는 가장 긴 것(3 → 2 → 1칸)을 고른다. Setup Check가 Prefabs/ACO_Tunnel · ACO_Tunnel2 · ACO_Tunnel3을 넣는다")]
        public GameObject TunnelPrefab;
        [Tooltip("터널 2칸짜리(약 1.35km, 원점 = 두 칸 사이 변의 가운데)")]
        public GameObject TunnelPrefab2;
        [Tooltip("터널 3칸짜리(약 2.0km)")]
        public GameObject TunnelPrefab3;
        [Tooltip("곡선형 2칸(한쪽 활, 가운데 휨 50m — 입구 가운데서 반대편 출구가 안 보인다). 비면 직선만")]
        public GameObject TunnelPrefab2C;
        [Tooltip("곡선형 3칸(가운데 휨 130m — 입구 가운데서 터널 한가운데 물체가 안 보인다). 비면 직선만")]
        public GameObject TunnelPrefab3C;
        [Tooltip("2 · 3칸 터널이 곡선형일 확률(지형 씨앗). 휘는 방향(좌우)도 씨앗으로")]
        [Range(0f, 1f)] public float TunnelCurveChance = 0.5f;
        [Tooltip("터널 능선 · 진입로 칸의 이웃이 이보다(m) 높으면 그 자리를 쓰지 않는다 — 높은 이웃의 경사 치마가 터널 안으로 흘러든다(30m면 치마가 칸 가장자리에서 약 110m만 들어온다)")]
        public float TunnelMaxOverhang = 30f;
        [Tooltip("곡선형은 이웃이 이보다(m) 높으면 직선형으로 — 휜 터널(최대 130m 옆으로)은 칸 경계에 가까워 높은 이웃의 치마가 벽 아래로 들어온다")]
        public float TunnelCurveMaxOverhang = 10f;
        [Tooltip("곡선 터널 휨 폭(m) — 모델 aco_tunnel_model.py VARIANTS와 같아야 한다(TEL 길 · 막힘 검사가 중심선을 따라간다)")]
        public float TunnelCurve2C = 50f;
        public float TunnelCurve3C = 130f;
        [Tooltip("막힘 검사: 입구 밖으로 이만큼(m)까지 함께 본다(터널 은신 발사대가 나와 서는 자리)")]
        public float TunnelApproachCheck = 180f;

        [Header("수")]
        public int CityCount = 2;
        [Tooltip("도시 하나가 덮는 최대 칸 수(가운데 + 같은 높이 이웃)")]
        [Range(1, 7)] public int CityMaxBlocks = 5;
        public int VillageCount = 8;
        public int AirfieldCount = 1;
        public int LighthouseCount = 3;
        [Tooltip("봉우리 위 레이더/통신탑 수")]
        public int HighlandCount = 3;
        public int RuinsCount = 1;
        [Tooltip("지형마다 터널이 생길 확률(지형 씨앗으로 정한다 — 모든 화면이 같다). 최대 1개, 놓을 자리가 없으면 없다")]
        [Range(0f, 1f)] public float TunnelChance = 0.9f;

        [Header("자리 조건")]
        [Tooltip("도시/마을/비행장 사이 최소 거리(m)")]
        public float SettlementSpacing = 5000f;
        [Tooltip("같은 종류 랜드마크 사이 최소 거리(m)")]
        public float LandmarkSpacing = 4000f;
        [Tooltip("그 밖의 자리 사이 최소 거리(m)")]
        public float MinSiteGap = 1500f;
        [Tooltip("도시/비행장을 놓을 최대 높이(해수면 위, m)")]
        public float LowlandMaxHeight = 300f;
        public float VillageMaxHeight = 500f;
        [Tooltip("레이더/통신탑 봉우리 최소 높이(해수면 위, m)")]
        public float HighlandMinHeight = 350f;
        public float RuinsMinHeight = 250f;
        [Tooltip("이웃과 높이 차가 이 이하면 같은 높이로 친다(m)")]
        public float FlatTolerance = 20f;
        [Tooltip("이웃 칸이 이보다 더 높으면 그 경사가 칸 위를 덮어 도시/비행장을 놓지 않는다(m)")]
        public float MaxOverhang = 20f;
        [Tooltip("도시 블록 칸 가장자리(꼭짓점 · 변 가운데)의 지형이 윗면보다 이만큼 넘게 높으면 묻힌 것으로 보고 블록을 놓지 않는다(m, 6-269)")]
        public float CityBuryTolerance = 0.5f;
        [Tooltip("묻힘 검사 레이캐스트가 맞히는 층 — 지형 기둥(Default)만. 도시 블록(11)은 넣지 않는다")]
        public LayerMask BuryCheckLayers = 1;
        [Tooltip("마을/유적 칸의 같은 조건(m) — 건물이 가운데에 모여 있어 더 너그럽다")]
        public float VillageMaxOverhang = 40f;

        [Header("주둔지 (생성기가 적을 놓는 자리)")]
        [Tooltip("자리 가장자리에서 이 거리(m) 범위 안에 지상 유닛/목표를 놓는다")]
        public float GarrisonDistanceMin = 300f;
        public float GarrisonDistanceMax = 1500f;

        [Header("지명 (페이즈 배너의 작전 지역 'AO: 이름')")]
        [Tooltip("이름 앞 음절. 자리마다 앞 + 뒤 음절을 지형 씨앗으로 골라 붙인다(예: KEL + DALE = KELDALE). 기본 TMP 폰트라 영문 대문자·숫자·공백만 쓴다. "
            + "모든 클라이언트가 같은 목록을 써야 같은 이름이 나온다(씬 값이라 그대로 맞는다)")]
        public string[] NamePrefixes = new string[] {
            "AR", "BEL", "COR", "DUN", "EL", "FAL", "GOR", "HAL", "IR", "KEL", "LUN", "MAR",
            "NOR", "OS", "PRA", "RAV", "SEL", "TOR", "UL", "VER", "WIN", "YOR", "ZAN", "KAS",
            "ALD", "AVEN", "BRAN", "CAL", "CRES", "DRAV", "EST", "FEN", "GAL", "GRAN", "HES", "ISEN",
            "JAR", "KOR", "LAN", "LIS", "MOR", "NAV", "OST", "PEL", "QUAR", "ROS", "SAL", "SOL",
            "STRA", "TAL", "THAR", "VAL", "VEL", "VOR", "WES", "ZEL", "ASH", "BRIG", "DER", "MIR" };
        [Tooltip("이름 뒤 음절")]
        public string[] NameSuffixes = new string[] {
            "DALE", "GRAD", "MOUTH", "HOLM", "FORD", "TON", "VIK", "BURG", "STEAD", "HAVEN",
            "IA", "ORA", "EK", "UM", "ANE", "OSA", "RIN", "VAL", "MERE", "ICA",
            "BERG", "LAND", "OV", "NIA", "PORT", "WICK", "GARD", "MOOR", "ENA", "ARA",
            "ETH", "IUM", "OLA", "KIRK", "WATER", "CLIFF", "NESS", "STAD", "HEIM", "ISK",
            "OVA", "ANT", "ERA", "BRIDGE", "FELL", "WOOD", "MARK", "ODAR" };
        [Tooltip("종류별 이름 꼬리말(이름 뒤에 붙는다). 비행장, 등대, 레이더, 통신탑, 항구(가까운 도시 이름 뒤)")]
        public string AirfieldLabel = " AIRBASE";
        public string LighthouseLabel = " LIGHTHOUSE";
        public string RadarLabel = " RADAR STATION";
        public string TowerLabel = " RELAY TOWER";
        public string PortLabel = " HARBOR";
        [Tooltip("터널 이름 꼬리말(가장 가까운 도시 이름 뒤 — 도시가 없으면 새 이름 뒤)")]
        public string TunnelLabel = " TUNNEL";
        [Tooltip("폐허 이름 앞말(이름 앞에 붙는다)")]
        public string RuinsLabel = "RUINS OF ";

        [Header("생성")]
        [Tooltip("프레임당 분석할 칸 수")]
        public int CellsPerFrame = 300;
        [Tooltip("프레임당 놓을 장식 수")]
        public int ObjectsPerFrame = 8;

        // 단계
        private const int STAGE_IDLE = 0;
        private const int STAGE_ANALYZE = 1;
        private const int STAGE_SELECT = 2;
        private const int STAGE_SPAWN = 3;
        private const int STAGE_DONE = 4;
        // 자리 고르기 순서(종류 = 고르기 번호)
        private const int PICK_CITY = 0;
        private const int PICK_AIRFIELD = 1;
        private const int PICK_VILLAGE = 2;
        private const int PICK_LIGHTHOUSE = 3;
        private const int PICK_HIGHLAND = 4;
        private const int PICK_RUINS = 5;
        private const int PICK_TUNNEL = 6;
        private const int PICK_COUNT = 7;

        private int _stage;
        private bool _running;
        private int _jobSeed;
        private int _index;
        private int _pickKind;
        private int _pickDone;
        private bool _placed;
        private int _placedSeed;

        // 지형 배열(지형 스크립트의 배열 참조) + 칸 분석 결과
        private float[] _cx;
        private float[] _cz;
        private float[] _ch;
        private int[] _nb;
        private int _cellCount;
        private float _sea;
        private float _hexR;
        private Vector3 _origin;
        private int[] _flat;      // 높이가 같은 육지 이웃 수
        private int[] _seaN;      // 바다(또는 범위 밖) 이웃 수
        private float[] _over;    // 가장 높은 이웃 - 이 칸(음수면 이 칸이 제일 높다)
        private bool[] _peak;     // 모든 이웃보다 높다
        private bool[] _taken;

        // 자리
        private const int MAX_SITES = 48;
        private int[] _siteKind = new int[MAX_SITES];
        private float[] _siteX = new float[MAX_SITES];
        private float[] _siteY = new float[MAX_SITES];
        private float[] _siteZ = new float[MAX_SITES];
        private float[] _siteR = new float[MAX_SITES];
        private float[] _siteYaw = new float[MAX_SITES];   // 비행장: 활주로 방향(Y 회전, 활주로 = +Z)
        private string[] _siteName = new string[MAX_SITES];
        private int _siteCount;

        // 막힌 곳(건물 자리, 월드 X/Z + 반지름)
        private const int MAX_BLOCKS = 128;
        // 도시 블록 칸(6-270 — 시가지 정밀 타격이 도로 위에 차를 놓는다): 칸 윗면 중심(월드), 속한 자리, 블록 변형 번호
        private const int MAX_CITY_CELLS = 64;
        private Vector3[] _cityCell = new Vector3[MAX_CITY_CELLS];
        private int[] _cityCellSite = new int[MAX_CITY_CELLS];
        private int[] _cityCellVariant = new int[MAX_CITY_CELLS];
        private int _cityCellCount;
        // 놓은 터널(6-271): 가운데(y = 바닥), 방위(도 — 곡선 휨 쪽 포함), 반길이, 휨 폭, 자리
        private const int MAX_TUNNELS = 4;
        private Vector3[] _tunCenter = new Vector3[MAX_TUNNELS];
        private float[] _tunYaw = new float[MAX_TUNNELS];
        private float[] _tunHalf = new float[MAX_TUNNELS];
        private float[] _tunCurve = new float[MAX_TUNNELS];
        private int[] _tunSite = new int[MAX_TUNNELS];
        private int _tunCount;
        private float[] _blockX = new float[MAX_BLOCKS];
        private float[] _blockZ = new float[MAX_BLOCKS];
        private float[] _blockR = new float[MAX_BLOCKS];
        private int _blockCount;

        // 놓을 목록 → 인스턴스(프리팹별로 다시 쓴다)
        private const int MAX_PLACE = 128;
        private GameObject[] _plPrefab = new GameObject[MAX_PLACE];
        private Vector3[] _plPos = new Vector3[MAX_PLACE];
        private float[] _plYaw = new float[MAX_PLACE];
        private int _plCount;
        private const int MAX_INST = 192;
        private GameObject[] _inst = new GameObject[MAX_INST];
        private GameObject[] _instSrc = new GameObject[MAX_INST];
        private bool[] _instUsed = new bool[MAX_INST];
        private int _instCount;

        // PickSitePoint 결과
        private float _pickX;
        private float _pickZ;
        private int[] _pickList = new int[MAX_SITES];


        // ───────────── 지형에서 부른다 ─────────────

        /// 지형을 다시 만들기 시작할 때: 장식을 숨기고 자리를 비운다(생성기가 옛 자리를 쓰지 않게).
        public void OnTerrainChanging()
        {
            _stage = STAGE_IDLE;
            _placed = false;
            _siteCount = 0;
            _blockCount = 0;
            _cityCellCount = 0;
            _tunCount = 0;
            _plCount = 0;
            for (int i = 0; i < _instCount; i++)
            {
                _instUsed[i] = false;
                if (_inst[i] != null && _inst[i].activeSelf) { _inst[i].SetActive(false); }
            }
        }

        /// 지형이 다 세워졌을 때: 이 씨앗으로 자리를 고르고 놓기 시작한다.
        public void OnTerrainBuilt(int seed)
        {
            OnTerrainChanging();
            if (Terrain == null) { return; }
            _jobSeed = seed;
            _cx = Terrain.GetCellXs();
            _cz = Terrain.GetCellZs();
            _ch = Terrain.GetCellHeights();
            _nb = Terrain.GetNeighborTable();
            _cellCount = Terrain.GetCellCount();
            _sea = Terrain.SeaLevel;
            _hexR = Terrain.HexRadius;
            _origin = Terrain.transform.position;
            if (_flat == null || _flat.Length != _cellCount)
            {
                _flat = new int[_cellCount];
                _seaN = new int[_cellCount];
                _over = new float[_cellCount];
                _peak = new bool[_cellCount];
                _taken = new bool[_cellCount];
            }
            _index = 0;
            _stage = STAGE_ANALYZE;
            if (_running) { return; } // 진행 중인 루프가 새 씨앗으로 이어 간다
            _running = true;
            SendCustomEventDelayedFrames(nameof(PlaceStep), 1);
        }

        public bool IsPlaced(int seed) { return _placed && _placedSeed == seed; }

        public void PlaceStep()
        {
            if (_stage == STAGE_ANALYZE) { AnalyzeStep(); }
            else if (_stage == STAGE_SELECT) { SelectStep(); }
            else if (_stage == STAGE_SPAWN) { SpawnStep(); }
            if (_stage == STAGE_IDLE || _stage == STAGE_DONE)
            {
                _running = false;
                return;
            }
            SendCustomEventDelayedFrames(nameof(PlaceStep), 1);
        }

        // ───────────── 1. 칸 분석 ─────────────

        private void AnalyzeStep()
        {
            int end = Mathf.Min(_index + Mathf.Max(CellsPerFrame, 1), _cellCount);
            for (int i = _index; i < end; i++)
            {
                float h = _ch[i];
                int flat = 0;
                int sea = 0;
                float maxNb = -100000f;
                bool peak = h >= _sea;
                for (int dir = 0; dir < 6; dir++)
                {
                    int n = _nb[i * 6 + dir];
                    if (n < 0 || _ch[n] < _sea) { sea++; continue; }
                    float nh = _ch[n];
                    if (Mathf.Abs(nh - h) <= FlatTolerance) { flat++; }
                    if (nh > maxNb) { maxNb = nh; }
                    if (nh >= h) { peak = false; }
                }
                _flat[i] = flat;
                _seaN[i] = sea;
                _over[i] = maxNb - h;
                _peak[i] = peak && sea == 0;
                _taken[i] = false;
            }
            _index = end;
            if (end >= _cellCount)
            {
                _stage = STAGE_SELECT;
                _pickKind = 0;
                _pickDone = 0;
            }
        }

        // ───────────── 2. 자리 고르기 (프레임마다 하나) ─────────────

        private void SelectStep()
        {
            if (_pickKind >= PICK_COUNT)
            {
                _stage = STAGE_SPAWN;
                _index = 0;
                return;
            }
            if (_pickDone >= PickTarget(_pickKind) || !PickOne(_pickKind))
            {
                _pickKind++;
                _pickDone = 0;
                return;
            }
            _pickDone++;
        }

        private int PickTarget(int kind)
        {
            if (kind == PICK_CITY) { return CityCount; }
            if (kind == PICK_AIRFIELD) { return AirfieldCount; }
            if (kind == PICK_VILLAGE) { return VillageCount; }
            if (kind == PICK_LIGHTHOUSE) { return LighthouseCount; }
            if (kind == PICK_HIGHLAND) { return HighlandCount; }
            if (kind == PICK_TUNNEL)
            {
                bool any = TunnelPrefab != null || TunnelPrefab2 != null || TunnelPrefab3 != null;
                return any && Hash(0, 467, _jobSeed) < TunnelChance ? 1 : 0;
            }
            return RuinsCount;
        }

        /// 이 종류의 가장 좋은 칸을 골라 자리를 만든다. 없으면 false.
        private bool PickOne(int kind)
        {
            if (_siteCount >= MAX_SITES - 1) { return false; }
            int best = -1;
            float bestScore = 0f;
            for (int i = 0; i < _cellCount; i++)
            {
                if (_taken[i]) { continue; }
                float s = Score(kind, i);
                if (s <= bestScore) { continue; }
                if (!FarFromSites(kind, _origin.x + _cx[i], _origin.z + _cz[i])) { continue; }
                // 높은 이웃의 비탈이 칸 가장자리를 덮으면 블록이 묻힌다(6-269). 레이 12발이라 새 최고점이 될 칸만 본다(고르는 칸은 같다)
                if (kind == PICK_CITY && !CityCellClear(i)) { continue; }
                // 비행장 · 마을 · 등대 · 고지 시설 · 유적도 자기 자리가 이웃 기둥 비탈에 덮이지 않는지 본다(6-483)
                if (kind != PICK_CITY && !SiteClear(kind, i)) { continue; }
                best = i;
                bestScore = s;
            }
            if (best < 0) { return false; }
            if (kind == PICK_CITY) { AddCity(best); }
            else if (kind == PICK_AIRFIELD) { AddAirfield(best); }
            else if (kind == PICK_VILLAGE) { AddSimple(best, SITE_VILLAGE, PickVariant(VillagePrefabs, best), _hexR * 0.6f, true); }
            else if (kind == PICK_LIGHTHOUSE) { AddLighthouse(best); }
            else if (kind == PICK_HIGHLAND)
            {
                bool radar = Hash(best, 401, _jobSeed) < 0.5f;
                if (radar && RadarPrefab == null) { radar = false; }
                if (!radar && CommTowerPrefab == null) { radar = true; }
                AddSimple(best, radar ? SITE_RADAR : SITE_TOWER, radar ? RadarPrefab : CommTowerPrefab, 120f, false);
            }
            else if (kind == PICK_TUNNEL) { AddTunnel(best); }
            else { AddSimple(best, SITE_RUINS, RuinsPrefab, _hexR * 0.4f, false); }
            return true;
        }

        /// 칸 점수(0 이하면 못 쓴다). 조건 + 씨앗 해시로 조금 흔든다.
        private float Score(int kind, int i)
        {
            float h = _ch[i];
            if (h < _sea) { return 0f; }
            float up = h - _sea;
            float jitter = Hash(i, kind * 7919 + 13, _jobSeed);
            if (kind == PICK_CITY)
            {
                if (CityBlockPrefabs == null || CityBlockPrefabs.Length == 0) { return 0f; }
                if (up > LowlandMaxHeight || _flat[i] < 3 || _over[i] > MaxOverhang) { return 0f; }
                return 10f + _flat[i] * 4f + (_seaN[i] > 0 ? 8f : 0f) + jitter * 10f;
            }
            if (kind == PICK_AIRFIELD)
            {
                if (AirfieldPrefab == null || up > LowlandMaxHeight || _over[i] > MaxOverhang) { return 0f; }
                if (AirfieldDir(i, false) < 0) { return 0f; }
                return 10f + jitter * 10f;
            }
            if (kind == PICK_VILLAGE)
            {
                if (VillagePrefabs == null || VillagePrefabs.Length == 0) { return 0f; }
                if (up > VillageMaxHeight || _flat[i] < 1 || _seaN[i] > 3 || _over[i] > VillageMaxOverhang) { return 0f; }
                return 5f + _flat[i] + jitter * 20f;
            }
            if (kind == PICK_LIGHTHOUSE)
            {
                if (LighthousePrefab == null || _seaN[i] < 3 || up > 200f) { return 0f; }
                return _seaN[i] * 5f + jitter * 10f;
            }
            if (kind == PICK_HIGHLAND)
            {
                if ((RadarPrefab == null && CommTowerPrefab == null) || !_peak[i] || up < HighlandMinHeight) { return 0f; }
                return up * 0.02f + jitter * 10f;
            }
            if (kind == PICK_TUNNEL)
            {
                // 긴 터널이 늘 이긴다(칸 수 × 100), 같은 길이끼리는 씨앗 해시로
                int fit = TunnelFit(i);
                if (fit < 0) { return 0f; }
                return (fit / 8) * 100f + jitter * 20f;
            }
            if (RuinsPrefab == null || up < RuinsMinHeight || _flat[i] < 2 || _over[i] > VillageMaxOverhang) { return 0f; }
            return 5f + jitter * 20f;
        }

        /// 같은 높이 칸 4개가 일렬로 이어지는 방향(0~2, 해시로 시작 방향을 돌린다). 없으면 -1.
        /// checkBury면 그 방향으로 놓았을 때 활주로 · 시설 자리가 이웃 기둥 비탈에 덮이는 방향도 뺀다(6-483 — 레이를 쏘므로 고를 때만).
        private int AirfieldDir(int i, bool checkBury)
        {
            int start = Mathf.FloorToInt(Hash(i, 409, _jobSeed) * 2.999f);
            for (int k = 0; k < 3; k++)
            {
                int dir = (start + k) % 3;
                int c = i;
                bool ok = true;
                for (int step = 1; step < 4 && ok; step++)
                {
                    c = _nb[c * 6 + dir];
                    if (c < 0 || _taken[c] || _ch[c] < _sea || Mathf.Abs(_ch[c] - _ch[i]) > 0.5f || _over[c] > MaxOverhang) { ok = false; }
                }
                if (ok && checkBury && !AirfieldFootClear(i, c, dir)) { ok = false; }
                if (ok) { return dir; }
            }
            return -1;
        }

        private bool FarFromSites(int kind, float x, float z)
        {
            bool settlement = kind == PICK_CITY || kind == PICK_AIRFIELD || kind == PICK_VILLAGE;
            for (int s = 0; s < _siteCount; s++)
            {
                int other = _siteKind[s];
                bool otherSettlement = other == SITE_CITY || other == SITE_AIRFIELD || other == SITE_VILLAGE;
                float spacing = MinSiteGap;
                if (settlement && otherSettlement) { spacing = SettlementSpacing; }
                else if (!settlement && PickOfSite(other) == kind) { spacing = LandmarkSpacing; }
                spacing += _siteR[s];
                float dx = _siteX[s] - x;
                float dz = _siteZ[s] - z;
                if (dx * dx + dz * dz < spacing * spacing) { return false; }
            }
            return true;
        }

        private int PickOfSite(int siteKind)
        {
            if (siteKind == SITE_CITY || siteKind == SITE_PORT) { return PICK_CITY; }
            if (siteKind == SITE_AIRFIELD) { return PICK_AIRFIELD; }
            if (siteKind == SITE_VILLAGE) { return PICK_VILLAGE; }
            if (siteKind == SITE_LIGHTHOUSE) { return PICK_LIGHTHOUSE; }
            if (siteKind == SITE_RADAR || siteKind == SITE_TOWER) { return PICK_HIGHLAND; }
            if (siteKind == SITE_TUNNEL) { return PICK_TUNNEL; }
            return PICK_RUINS;
        }

        // ───────────── 자리 만들기 ─────────────

        /// 도시: 가운데 칸 + 같은 높이 이웃을 블록으로 덮고, 블록 칸이 바다에 닿으면 그 해안에 항구.
        private void AddCity(int center)
        {
            int site = AddSite(SITE_CITY, center, _hexR);
            float h = _ch[center];
            int blocks = 0;
            int portCell = -1;
            int portDir = -1;
            int startDir = Mathf.FloorToInt(Hash(center, 419, _jobSeed) * 5.999f);
            // k = -1: 가운데 칸(AddSite가 이미 차지 표시), 0~5: 이웃
            for (int k = -1; k < 6 && blocks < Mathf.Max(CityMaxBlocks, 1); k++)
            {
                int c = k < 0 ? center : _nb[center * 6 + (startDir + k) % 6];
                if (k >= 0 && (c < 0 || _taken[c] || _ch[c] < _sea || Mathf.Abs(_ch[c] - h) > FlatTolerance || _over[c] > MaxOverhang || !CityCellClear(c))) { continue; }
                // 도시 격자는 칸 간격의 정수 배라서 0도, 180도로만 돌려야 칸끼리 도로가 이어진다
                GameObject block = PickVariant(CityBlockPrefabs, c);
                AddBlock(c, block, _hexR * 0.95f, Hash(c, 421, _jobSeed) < 0.5f ? 0f : 180f);
                AddCityCell(c, site, block);
                blocks++;
                if (portCell < 0 && PortPrefab != null && _seaN[c] > 0)
                {
                    int sd = SeaDir(c);
                    if (sd >= 0) { portCell = c; portDir = sd; }
                }
            }
            if (blocks > 1) { _siteR[site] = _hexR * 1.8f; }
            if (portCell >= 0) { AddPort(portCell, portDir, site); }
        }

        /// 항구: 블록 칸의 바다 쪽 변 가운데에서 경사를 따라 해수면에 닿는 곳(경사 치마 끝을 넘지 않게)에 바다를 보고 놓는다.
        private void AddPort(int cell, int dir, int citySite)
        {
            float ang = dir * 60f * Mathf.Deg2Rad;
            float dx = Mathf.Cos(ang);
            float dz = Mathf.Sin(ang);
            float drop = _ch[cell] - _sea;
            // 기둥 경사: 15°(tan ≈ 0.268)로 800m까지, 그 아래는 벽
            float run = Mathf.Min(drop / 0.268f, 800f);
            float edge = _hexR * 0.866f + run;
            float x = _origin.x + _cx[cell] + dx * edge;
            float z = _origin.z + _cz[cell] + dz * edge;
            if (_siteCount >= MAX_SITES) { return; }
            int s = _siteCount;
            _siteKind[s] = SITE_PORT;
            _siteX[s] = x;
            _siteY[s] = _sea;
            _siteZ[s] = z;
            _siteR[s] = 250f;
            _siteName[s] = _siteName[citySite] + PortLabel;
            _siteCount++;
            AddPlacement(PortPrefab, new Vector3(x, _sea, z), DirYaw(dir));
            AddBlockAt(x, z, 330f);   // 항구 콜라이더 끝 약 331m(6-482 — 300이면 창고 하나가 31m 밖으로 나왔다)
        }

        /// 비행장: 일렬 4칸 가운데에 활주로(방향 = 줄 방향, 시설 쪽은 해시로 뒤집기).
        private void AddAirfield(int first)
        {
            int dir = AirfieldDir(first, true);
            if (dir < 0) { return; }
            int site = AddSite(SITE_AIRFIELD, first, 1600f);
            int c = first;
            float sx = _cx[first];
            float sz = _cz[first];
            _taken[first] = true;
            AddBlockAt(_origin.x + _cx[first], _origin.z + _cz[first], _hexR * 0.95f);
            for (int step = 1; step < 4; step++)
            {
                c = _nb[c * 6 + dir];
                _taken[c] = true;
                AddBlockAt(_origin.x + _cx[c], _origin.z + _cz[c], _hexR * 0.95f);
            }
            float mx = (sx + _cx[c]) * 0.5f;
            float mz = (sz + _cz[c]) * 0.5f;
            _siteX[site] = _origin.x + mx;
            _siteZ[site] = _origin.z + mz;
            float yaw = AirfieldYaw(first, dir);
            _siteYaw[site] = yaw;
            AddPlacement(AirfieldPrefab, new Vector3(_origin.x + mx, _ch[first], _origin.z + mz), yaw);
        }

        /// 등대: 바다 쪽으로 윗면 가장자리 가까이, 바다를 보고.
        private void AddLighthouse(int cell)
        {
            int dir = SeaDir(cell);
            if (dir < 0) { dir = 0; }
            Vector3 spot = LighthouseSpot(cell);
            float x = spot.x;
            float z = spot.z;
            int site = AddSite(SITE_LIGHTHOUSE, cell, 100f);
            _siteX[site] = x;
            _siteZ[site] = z;
            _taken[cell] = true;
            AddPlacement(LighthousePrefab, new Vector3(x, _ch[cell], z), DirYaw(dir));
            AddBlockAt(x, z, 80f);
        }

        /// 터널 프리팹(덮는 칸 수 1 · 2 · 3). 2 · 3칸은 이 지형 씨앗으로 곡선형을 고를 수 있다(곡선형이 없으면 직선).
        private GameObject TunnelPrefabFor(int cells) { return TunnelPrefabFor(cells, true); }

        private GameObject TunnelPrefabFor(int cells, bool allowCurve)
        {
            bool curved = allowCurve && Hash(0, 471, _jobSeed) < TunnelCurveChance;
            if (cells == 3) { return curved && TunnelPrefab3C != null ? TunnelPrefab3C : TunnelPrefab3; }
            if (cells == 2) { return curved && TunnelPrefab2C != null ? TunnelPrefab2C : TunnelPrefab2; }
            return cells == 1 ? TunnelPrefab : null;
        }

        /// 칸 i를 능선 첫 칸으로 놓을 수 있는 가장 긴 터널(3 → 2 → 1칸): 칸 수 * 8 + 방향(0~5). 없으면 -1.
        /// 조건: 방향 dir 일렬로 [진입로, 능선 cells칸, 진입로]가 모두 같은 높이(0.5m 안) 육지이고 아무 자리도 차지하지 않았다.
        /// 진입로 칸이 터널 입구 앞 평지(약 690m)가 된다.
        private int TunnelFit(int i)
        {
            if (_ch[i] < _sea || _taken[i]) { return -1; }
            int start = Mathf.FloorToInt(Hash(i, 463, _jobSeed) * 5.999f);
            for (int cells = 3; cells >= 1; cells--)
            {
                if (TunnelPrefabFor(cells) == null) { continue; }
                for (int k = 0; k < 6; k++)
                {
                    int dir = (start + k) % 6;
                    if (TunnelLine(i, dir, cells)) { return cells * 8 + dir; }
                }
            }
            return -1;
        }

        private bool TunnelLine(int i, int dir, int cells)
        {
            if (!SameFree(_nb[i * 6 + (dir + 3) % 6], i)) { return false; }   // 뒤 진입로
            int c = i;
            for (int step = 1; step <= cells; step++)   // 능선 나머지 칸 + 앞 진입로
            {
                c = _nb[c * 6 + dir];
                if (!SameFree(c, i)) { return false; }
            }
            return true;
        }

        /// 같은 높이 · 빈 육지이고, 이웃이 TunnelMaxOverhang보다 높지 않다 — 더 높은 이웃의 경사 치마(15°, 최대 800m)가 칸 위로 흘러내려
        /// 터널 안 · 입구 앞까지 들어오지 않게(6-266 4판 — 테스트 촬영에서 옆 칸 비탈이 터널 바닥 위로 솟아 있었다).
        private bool SameFree(int c, int i)
        {
            return c >= 0 && !_taken[c] && _ch[c] >= _sea && Mathf.Abs(_ch[c] - _ch[i]) <= 0.5f && _over[c] <= TunnelMaxOverhang;
        }

        /// 터널: 놓을 수 있는 가장 긴 능선(TunnelFit)을 능선 칸들의 가운데에 터널 축 = 일렬 방향으로 놓는다.
        /// 능선 칸을 막고(지상 유닛 · 항로가 지나지 않는다) 양 끝 진입로 칸도 차지한다(나무를 끈다 — 저공 진입로).
        /// 이름 = 가장 가까운 도시 이름 + TunnelLabel(도시가 없으면 새 이름).
        private void AddTunnel(int cell)
        {
            int fit = TunnelFit(cell);
            if (fit < 0) { return; }
            int cells = fit / 8;
            int dir = fit % 8;
            // 가운데 · 이웃 넘침(차지하기 전에 — 막혀 있으면 놓지 않는다)
            float sx = 0f;
            float sz = 0f;
            float maxOver = _over[_nb[cell * 6 + (dir + 3) % 6]];
            int c = cell;
            for (int k = 0; k < cells; k++)
            {
                if (k > 0) { c = _nb[c * 6 + dir]; }
                sx += _cx[c];
                sz += _cz[c];
                maxOver = Mathf.Max(maxOver, _over[c]);
            }
            maxOver = Mathf.Max(maxOver, _over[_nb[c * 6 + dir]]);
            float x = _origin.x + sx / cells;
            float z = _origin.z + sz / cells;
            // 곡선형이 휘는 쪽(좌우)을 씨앗으로 — 모델은 앞뒤 대칭이라 180도 돌리면 반대로 휜다
            float flip = Hash(0, 473, _jobSeed) < 0.5f ? 180f : 0f;
            float yaw = DirYaw(dir) + flip;
            Vector3 center = new Vector3(x, _ch[cell], z);
            float half = TunnelHalfLength(cells);
            GameObject prefab = TunnelPrefabFor(cells, maxOver <= TunnelCurveMaxOverhang);
            float curve = TunnelCurveOf(prefab);
            // 터널 안 · 입구 앞이 지형(옆 칸 비탈)에 막혔는가(6-271): 곡선형이 막히면 직선형으로, 그래도 막히면 놓지 않는다
            if (!TunnelClear(center, yaw, half, curve))
            {
                bool ok = false;
                if (curve != 0f)
                {
                    prefab = TunnelPrefabFor(cells, false);
                    curve = 0f;
                    ok = TunnelClear(center, yaw, half, 0f);
                }
                if (!ok)
                {
                    Debug.Log("[ACO] 터널: 터널 안이 지형에 막혀 놓지 않습니다(" + cells + "칸)");
                    return;
                }
            }
            int site = AddSite(SITE_TUNNEL, cell, _hexR * (0.9f * cells + 0.1f));
            c = cell;
            for (int k = 0; k < cells; k++)   // 능선 칸 막기
            {
                if (k > 0) { c = _nb[c * 6 + dir]; }
                _taken[c] = true;
                AddBlockAt(_origin.x + _cx[c], _origin.z + _cz[c], _hexR * 0.95f);
            }
            _taken[_nb[c * 6 + dir]] = true;                   // 앞 진입로
            _taken[_nb[cell * 6 + (dir + 3) % 6]] = true;      // 뒤 진입로
            _siteX[site] = x;
            _siteZ[site] = z;
            string city = NearestCityName(x, z);
            _siteName[site] = (city.Length > 0 ? city : _siteName[site]) + TunnelLabel;
            AddPlacement(prefab, center, yaw);
            if (_tunCount < MAX_TUNNELS)
            {
                _tunCenter[_tunCount] = center;
                _tunYaw[_tunCount] = yaw;
                _tunHalf[_tunCount] = half;
                _tunCurve[_tunCount] = curve;
                _tunSite[_tunCount] = site;
                _tunCount++;
            }
        }

        // ───────────── 터널 모양 (6-271 — 터널 은신 발사대 · 막힘 검사) ─────────────

        /// 산(터널) 반길이 = 칸 간격 절반 × 칸 수 − 20m(모델 aco_tunnel_model.py HALF_LEN과 같다). 입구가 ±반길이.
        private float TunnelHalfLength(int cells) { return _hexR * 0.8660254f * cells - 20f; }

        private float TunnelCurveOf(GameObject prefab)
        {
            if (prefab != null && prefab == TunnelPrefab2C) { return TunnelCurve2C; }
            if (prefab != null && prefab == TunnelPrefab3C) { return TunnelCurve3C; }
            return 0f;
        }

        /// 터널 중심선의 옆 위치(모델 +X, m) — 한쪽 활(포물선), 입구 밖은 끝의 접선으로 곧게(모델 center_x와 같다).
        public static float TunnelCenterX(float curve, float half, float z)
        {
            if (curve == 0f || half <= 0f) { return 0f; }
            float zz = Mathf.Clamp(z, -half, half);
            float x = curve * (1f - (zz / half) * (zz / half));
            if (Mathf.Abs(z) > half) { x += TunnelSlope(curve, half, zz) * (z - zz); }
            return x;
        }

        /// dx/dz(입구 밖은 끝 값).
        public static float TunnelSlope(float curve, float half, float z)
        {
            if (curve == 0f || half <= 0f) { return 0f; }
            float zz = Mathf.Clamp(z, -half, half);
            return -2f * curve * zz / (half * half);
        }

        /// 터널 안 · 입구 앞(입구 밖 TunnelApproachCheck m까지)을 중심선을 따라 20m씩 9줄(옆 −15 · 0 · +15m × 높이 6 · 20 · 34m) 훑어 지형(BuryCheckLayers)에 닿으면 막힘.
        private bool TunnelClear(Vector3 center, float yaw, float half, float curve)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            float end = half + TunnelApproachCheck;
            int steps = Mathf.Max(Mathf.CeilToInt(end * 2f / 20f), 1);
            // 선분은 이미 들어가 있는 콜라이더를 못 맞힌다 — 양 끝(입구 밖 끝, 바닥 위 6m)이 이웃 비탈 속인지 위에서 따로 본다
            for (int e = -1; e <= 1; e += 2)
            {
                float z = e * end;
                Vector3 p = center + rot * new Vector3(TunnelCenterX(curve, half, z), 6f, z);
                if (TerrainTopAbove(new Vector3(p.x, p.y + 2000f, p.z), 4000f, p.y)) { return false; }
            }
            for (int li = 0; li < 3; li++)
            {
                float lat = (li - 1) * 15f;
                for (int hi = 0; hi < 3; hi++)
                {
                    float up = 6f + hi * 14f;
                    Vector3 prev = Vector3.zero;
                    for (int s = 0; s <= steps; s++)
                    {
                        float z = -end + end * 2f * s / steps;
                        Vector3 p = center + rot * new Vector3(TunnelCenterX(curve, half, z) + lat, up, z);
                        if (s > 0 && SegmentHitsTerrain(prev, p)) { return false; }
                        prev = p;
                    }
                }
            }
            return true;
        }

        public int GetTunnelCount() { return _placed ? _tunCount : 0; }
        /// 터널 가운데(월드, y = 바닥 칸 윗면).
        public Vector3 GetTunnelCenter(int k) { return k >= 0 && k < _tunCount ? _tunCenter[k] : Vector3.zero; }
        public float GetTunnelYaw(int k) { return k >= 0 && k < _tunCount ? _tunYaw[k] : 0f; }
        public float GetTunnelHalfLength(int k) { return k >= 0 && k < _tunCount ? _tunHalf[k] : 0f; }
        public float GetTunnelCurve(int k) { return k >= 0 && k < _tunCount ? _tunCurve[k] : 0f; }

        /// 터널 k가 이 화면에 놓여 있고 점 p가 그 중심선 위(가로 tol m 안, 길이 안)인가 — 늦게 들어온 화면이 지형보다 유닛을 먼저 받았는지 본다(6-271).
        public bool IsOnTunnelAxis(int k, Vector3 p, float tol)
        {
            if (!_placed || k < 0 || k >= _tunCount) { return false; }
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, _tunYaw[k], 0f)) * (p - _tunCenter[k]);
            if (Mathf.Abs(local.z) > _tunHalf[k] + 1f) { return false; }
            return Mathf.Abs(local.x - TunnelCenterX(_tunCurve[k], _tunHalf[k], local.z)) <= tol;
        }
        public int GetTunnelSite(int k) { return k >= 0 && k < _tunCount ? _tunSite[k] : -1; }

        /// 터널 k의 중심선 위 점(월드): 축 위치 z(입구 = ±반길이), 옆 lateral, 바닥 위 up.
        public Vector3 TunnelPoint(int k, float z, float lateral, float up)
        {
            if (k < 0 || k >= _tunCount) { return Vector3.zero; }
            return _tunCenter[k] + Quaternion.Euler(0f, _tunYaw[k], 0f) * new Vector3(TunnelCenterX(_tunCurve[k], _tunHalf[k], z) + lateral, up, z);
        }

        /// 터널 k의 축 방향(월드, z가 늘어나는 쪽).
        public Vector3 TunnelForward(int k, float z)
        {
            if (k < 0 || k >= _tunCount) { return Vector3.forward; }
            return Quaternion.Euler(0f, _tunYaw[k], 0f) * new Vector3(TunnelSlope(_tunCurve[k], _tunHalf[k], z), 0f, 1f).normalized;
        }

        /// 범위 피해가 터널 바위에 막히는가(6-271): from → to 사이에 터널 콜라이더(부모 이름 ACO_Tunnel…)가 있으면 참.
        /// 바깥 폭격이 터널 안 유닛에 들어가지 않게 — 다른 지형(기둥)은 막지 않는다(밸런스 그대로).
        /// 양쪽으로 쏜다: 뒷면은 맞지 않으므로(QueriesHitBackfaces 꺼짐) 폭발점이 바위 표면 바로 안쪽이면 바깥 → 안 레이가 바위를 못 맞힌다 — 안 → 바깥 레이가 터널 안벽을 맞힌다.
        public static bool SplashBlockedByTunnel(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 1f) { return false; }
            if (HitsTunnel(from, d / len, len)) { return true; }
            // 되돌아오는 레이는 폭발점 0.5m 앞에서 멈춘다 — 폭발점이 바위 겉면 위면 그 면 자체에 맞아(부동소수 오차) 정상 범위 피해까지 막는다
            return len > 0.5f && HitsTunnel(to, -d / len, len - 0.5f);
        }

        private static bool HitsTunnel(Vector3 origin, Vector3 dir, float len)
        {
            if (!Physics.Raycast(origin, dir, len, 1, QueryTriggerInteraction.Ignore)) { return false; }   // 대부분은 아무것도 없다 — 배열을 만들지 않고 끝낸다
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, len, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider c = hits[i].collider;
                if (c == null) { continue; }
                Transform p = c.transform.parent;
                if (p != null && p.name.StartsWith("ACO_Tunnel")) { return true; }
            }
            return false;
        }

        private string NearestCityName(float x, float z)
        {
            string best = "";
            float bestD = float.MaxValue;
            for (int s = 0; s < _siteCount; s++)
            {
                if (_siteKind[s] != SITE_CITY) { continue; }
                float dx = _siteX[s] - x;
                float dz = _siteZ[s] - z;
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = _siteName[s]; }
            }
            return best;
        }

        /// 칸 가운데에 하나(마을/레이더/통신탑/유적). wholeCell이면 칸 전체를 막는다.
        private void AddSimple(int cell, int siteKind, GameObject prefab, float radius, bool wholeCell)
        {
            AddSite(siteKind, cell, radius);
            AddBlock(cell, prefab, wholeCell ? _hexR * 0.7f : radius, Mathf.Floor(Hash(cell, 439, _jobSeed) * 5.999f) * 60f);
        }

        private int AddSite(int kind, int cell, float radius)
        {
            int s = _siteCount;
            _siteKind[s] = kind;
            _siteX[s] = _origin.x + _cx[cell];
            _siteY[s] = _ch[cell];
            _siteZ[s] = _origin.z + _cz[cell];
            _siteR[s] = radius;
            _siteYaw[s] = 0f;
            _siteName[s] = SiteLabel(kind, MakeName(s));
            _siteCount++;
            _taken[cell] = true;
            return s;
        }

        /// 칸 윗면 가운데에 프리팹 하나 + 막기.
        /// 도시 블록이 묻히지 않는가(6-269): 블록 바닥판 · 도로는 칸 윗면(육각, 꼭짓점이 ±z)과 같은 모양이라, 이웃이 조금이라도 높으면
        /// 그 기둥의 비탈(치마 15°)이 칸 가장자리를 덮어 도로 · 건물이 땅에 묻힌다(높이 차 Δ면 약 3.7Δ m 안쪽까지).
        /// 꼭짓점 6곳 + 변 가운데 6곳(경계 바로 안쪽)에서 위에서 지형(기둥 층)으로 쏴 윗면보다 CityBuryTolerance 넘게 높으면 묻힌다.
        /// 지형 기둥은 이 작업 전에 다 만들어졌고, 이전 지형의 장식은 꺼져 있어 맞지 않는다.
        private bool CityCellClear(int cell)
        {
            float h = _ch[cell];
            float x = _origin.x + _cx[cell];
            float z = _origin.z + _cz[cell];
            float top = h + CityBuryTolerance;
            for (int k = 0; k < 12; k++)
            {
                bool corner = k < 6;
                float ang = (corner ? k * 60f : (k - 6) * 60f + 30f) * Mathf.Deg2Rad;
                float r = corner ? _hexR * 0.98f : _hexR * 0.8660254f * 0.99f;
                Vector3 from = new Vector3(x + Mathf.Sin(ang) * r, h + 2000f, z + Mathf.Cos(ang) * r);
                if (TerrainTopAbove(from, 4000f, top)) { return false; }
            }
            return true;
        }

        // ───────────── 시설 자리 매몰 검사 (6-483) ─────────────
        // 기둥 치마(800m, 15°)는 두 칸 떨어진 높은 기둥에서도 이 칸 위로 내려온다. 비행장은 줄 4칸의 높이 차만,
        // 등대 · 마을은 아무것도 보지 않아 활주로 끝이나 등대가 통째로 비탈 아래 묻혔다(지형 9개 측정: 비행장 5중 4, 등대 22중 9, 마을 18중 2).
        // 시설 콜라이더가 닿는 자리에서 위로부터 지형 기둥만 쏴, 칸 윗면 + CityBuryTolerance보다 높으면 그 칸을 건너뛴다.
        private const float VILLAGE_CLEAR_R = 215f;    // 마을 건물 끝 약 212m
        private const float LIGHTHOUSE_CLEAR_R = 40f;  // 등대 콜라이더 끝 약 35m
        private const float HIGHLAND_CLEAR_R = 45f;    // 레이더 끝 약 42m(통신탑 약 20m)
        private const float RUINS_CLEAR_R = 95f;       // 유적 ±65m 네모의 모서리 약 92m

        private bool SiteClear(int kind, int cell)
        {
            float x = _origin.x + _cx[cell];
            float z = _origin.z + _cz[cell];
            if (kind == PICK_AIRFIELD) { return AirfieldDir(cell, true) >= 0; }
            if (kind == PICK_VILLAGE) { return RingClear(x, z, _ch[cell], VILLAGE_CLEAR_R); }
            if (kind == PICK_LIGHTHOUSE)
            {
                Vector3 spot = LighthouseSpot(cell);
                return RingClear(spot.x, spot.z, _ch[cell], LIGHTHOUSE_CLEAR_R);
            }
            if (kind == PICK_HIGHLAND) { return RingClear(x, z, _ch[cell], HIGHLAND_CLEAR_R); }
            if (kind == PICK_RUINS) { return RingClear(x, z, _ch[cell], RUINS_CLEAR_R); }
            return true;   // 터널은 입구 진입로가 2~6% 걸치는 정도라 그대로
        }

        /// 가운데 + 반지름 r 둘레 12곳에서 지형 기둥 윗면이 h + CityBuryTolerance보다 높지 않은가.
        private bool RingClear(float x, float z, float h, float r)
        {
            float top = h + CityBuryTolerance;
            if (TerrainTopAbove(new Vector3(x, h + 2000f, z), 4000f, top)) { return false; }
            for (int k = 0; k < 12; k++)
            {
                float ang = k * 30f * Mathf.Deg2Rad;
                Vector3 from = new Vector3(x + Mathf.Sin(ang) * r, h + 2000f, z + Mathf.Cos(ang) * r);
                if (TerrainTopAbove(from, 4000f, top)) { return false; }
            }
            return true;
        }

        /// 등대 자리(바다 쪽 윗면 가장자리 가까이). y는 쓰지 않는다.
        private Vector3 LighthouseSpot(int cell)
        {
            int dir = SeaDir(cell);
            if (dir < 0) { dir = 0; }
            float ang = dir * 60f * Mathf.Deg2Rad;
            return new Vector3(_origin.x + _cx[cell] + Mathf.Cos(ang) * _hexR * 0.55f, 0f, _origin.z + _cz[cell] + Mathf.Sin(ang) * _hexR * 0.55f);
        }

        /// 비행장 방향(줄 방향, 시설 쪽은 해시로 뒤집기).
        private float AirfieldYaw(int first, int dir)
        {
            return DirYaw(dir) + (Hash(first, 431, _jobSeed) < 0.5f ? 180f : 0f);
        }

        /// 줄 first → last(4칸)에 놓을 비행장 콜라이더 자리가 덮이지 않는가. 프리팹 로컬(x 옆, z 활주로 방향):
        /// 활주로 x −30~30 · 유도로 x 30~163 (z −1200~1200), 시설 x 160~320 · z 190~540.
        private bool AirfieldFootClear(int first, int last, int dir)
        {
            float h = _ch[first];
            float top = h + CityBuryTolerance;
            Vector3 mid = new Vector3(_origin.x + (_cx[first] + _cx[last]) * 0.5f, h + 2000f, _origin.z + (_cz[first] + _cz[last]) * 0.5f);
            Quaternion rot = Quaternion.Euler(0f, AirfieldYaw(first, dir), 0f);
            // 활주로 · 유도로: 100m마다 옆 다섯 줄(칸 이음매 z 0 · ±700 근처는 옆 칸 비탈이 유도로 x 145까지 들어온다 — 200m 간격이면 놓쳤다)
            for (int a = -12; a <= 12; a++)
            {
                for (int l = 0; l < 5; l++)
                {
                    float lx = l == 0 ? -30f : (l == 1 ? 30f : (l == 2 ? 84f : (l == 3 ? 138f : 163f)));
                    if (TerrainTopAbove(mid + rot * new Vector3(lx, 0f, a * 100f), 4000f, top)) { return false; }
                }
            }
            // 시설 구역
            for (int fx = 0; fx < 3; fx++)
            {
                for (int fz = 0; fz < 4; fz++)
                {
                    Vector3 lp = new Vector3(200f + fx * 60f, 0f, 190f + fz * 116f);
                    if (TerrainTopAbove(mid + rot * lp, 4000f, top)) { return false; }
                }
            }
            return true;
        }

        // ───────────── 지형 판정 레이 (6-269 · 6-271) ─────────────
        // 도시 매몰 · 터널 막힘 판정은 모든 화면이 같은 답을 내야 한다(장소 번호가 어긋나면 배치 위치가 갈린다).
        // 같은 층(Default)에 움직이는 콜라이더(플레이어 · NPC 기체, 유닛)가 있어 그 순간 위치에 따라 답이 달라질 수 있다 — 지형 기둥(Terrain 자식)만 센다.

        private bool IsTerrainCollider(Collider c)
        {
            if (c == null) { return false; }
            if (Terrain == null) { return true; }   // 지형 연결이 없으면 예전처럼 다 센다
            return c.transform.IsChildOf(Terrain.transform);
        }

        /// a → b 선분이 지형 기둥에 닿는가. 첫 충돌이 지형이 아니면 선분 전체를 다시 훑는다(드묾).
        private bool SegmentHitsTerrain(Vector3 a, Vector3 b)
        {
            RaycastHit hit;
            if (!Physics.Linecast(a, b, out hit, BuryCheckLayers, QueryTriggerInteraction.Ignore)) { return false; }
            if (IsTerrainCollider(hit.collider)) { return true; }
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) { return false; }
            RaycastHit[] hits = Physics.RaycastAll(a, d / len, len, BuryCheckLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++) { if (IsTerrainCollider(hits[i].collider)) { return true; } }
            return false;
        }

        /// from에서 아래로 쏴 지형 기둥 윗면이 top보다 높은가.
        private bool TerrainTopAbove(Vector3 from, float dist, float top)
        {
            RaycastHit hit;
            if (!Physics.Raycast(from, Vector3.down, out hit, dist, BuryCheckLayers, QueryTriggerInteraction.Ignore)) { return false; }
            if (IsTerrainCollider(hit.collider)) { return hit.point.y > top; }
            RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, dist, BuryCheckLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++) { if (IsTerrainCollider(hits[i].collider) && hits[i].point.y > top) { return true; } }
            return false;
        }

        private void AddBlock(int cell, GameObject prefab, float blockRadius, float yaw)
        {
            _taken[cell] = true;
            float x = _origin.x + _cx[cell];
            float z = _origin.z + _cz[cell];
            AddPlacement(prefab, new Vector3(x, _ch[cell], z), yaw);
            AddBlockAt(x, z, blockRadius);
        }

        private void AddPlacement(GameObject prefab, Vector3 pos, float yaw)
        {
            if (prefab == null || _plCount >= MAX_PLACE) { return; }
            _plPrefab[_plCount] = prefab;
            _plPos[_plCount] = pos;
            _plYaw[_plCount] = yaw;
            _plCount++;
        }

        private void AddBlockAt(float x, float z, float r)
        {
            if (_blockCount >= MAX_BLOCKS) { return; }
            _blockX[_blockCount] = x;
            _blockZ[_blockCount] = z;
            _blockR[_blockCount] = r;
            _blockCount++;
        }

        /// 바다(또는 범위 밖) 이웃 방향 하나(해시로 시작 방향을 돌린다). 없으면 -1.
        private int SeaDir(int cell)
        {
            int start = Mathf.FloorToInt(Hash(cell, 443, _jobSeed) * 5.999f);
            for (int k = 0; k < 6; k++)
            {
                int dir = (start + k) % 6;
                int n = _nb[cell * 6 + dir];
                if (n < 0 || _ch[n] < _sea) { return dir; }
            }
            return -1;
        }

        /// 이웃 방향(0~5, +X에서 +Z 쪽으로 60°씩)을 바라보는 Y 회전(+Z가 그 방향).
        private float DirYaw(int dir)
        {
            return 90f - dir * 60f;
        }

        private GameObject PickVariant(GameObject[] list, int cell)
        {
            if (list == null || list.Length == 0) { return null; }
            int k = Mathf.Clamp(Mathf.FloorToInt(Hash(cell, 449, _jobSeed) * list.Length), 0, list.Length - 1);
            return list[k];
        }

        // ───────────── 이름 ─────────────

        private string MakeName(int site)
        {
            // 목록이 비면 번호로(배너에 이름 대신 "SITE 3").
            if (NamePrefixes == null || NameSuffixes == null || NamePrefixes.Length == 0 || NameSuffixes.Length == 0) { return "SITE " + (site + 1); }
            string name = "";
            for (int attempt = 0; attempt < 8; attempt++)
            {
                int a = Mathf.FloorToInt(Hash(site, 457 + attempt, _jobSeed) * NamePrefixes.Length) % NamePrefixes.Length;
                int b = Mathf.FloorToInt(Hash(site, 461 + attempt * 7, _jobSeed) * NameSuffixes.Length) % NameSuffixes.Length;
                name = NamePrefixes[a] + NameSuffixes[b];
                if (!NameUsed(name)) { break; }
            }
            return name;
        }

        private bool NameUsed(string name)
        {
            for (int s = 0; s < _siteCount; s++)
            {
                if (_siteName[s] != null && _siteName[s].Contains(name)) { return true; }
            }
            return false;
        }

        private string SiteLabel(int kind, string name)
        {
            if (kind == SITE_AIRFIELD) { return name + AirfieldLabel; }
            if (kind == SITE_LIGHTHOUSE) { return name + LighthouseLabel; }
            if (kind == SITE_RADAR) { return name + RadarLabel; }
            if (kind == SITE_TOWER) { return name + TowerLabel; }
            if (kind == SITE_RUINS) { return RuinsLabel + name; }
            return name;
        }

        // ───────────── 3. 놓기 ─────────────

        private void SpawnStep()
        {
            int end = Mathf.Min(_index + Mathf.Max(ObjectsPerFrame, 1), _plCount);
            for (int p = _index; p < end; p++)
            {
                GameObject go = TakeInstance(_plPrefab[p]);
                if (go == null) { continue; }
                go.transform.SetPositionAndRotation(_plPos[p], Quaternion.Euler(0f, _plYaw[p], 0f));
                if (!go.activeSelf) { go.SetActive(true); }
            }
            _index = end;
            if (end < _plCount) { return; }
            _placed = true;
            _placedSeed = _jobSeed;
            _stage = STAGE_DONE;
            // 장식이 놓인 칸(도시 블록·마을·비행장·등대·레이더 등)은 나무를 끈다 — 칸 수만큼 한 번 돈다.
            if (Terrain != null)
            {
                for (int i = 0; i < _cellCount; i++) { if (_taken[i]) { Terrain.SetCellTrees(i, false); } }
            }
            Debug.Log("[ACO] 지형 장식 완성: 자리 " + _siteCount + "곳, 장식 " + _plCount + "개");
        }

        /// 이 프리팹의 안 쓰는 인스턴스를 꺼내거나 새로 만든다.
        private GameObject TakeInstance(GameObject prefab)
        {
            for (int i = 0; i < _instCount; i++)
            {
                if (_instUsed[i] || _instSrc[i] != prefab || _inst[i] == null) { continue; }
                _instUsed[i] = true;
                return _inst[i];
            }
            if (_instCount >= MAX_INST) { return null; }
            GameObject go = Object.Instantiate(prefab);
            go.transform.SetParent(transform, true);
            _inst[_instCount] = go;
            _instSrc[_instCount] = prefab;
            _instUsed[_instCount] = true;
            _instCount++;
            return go;
        }

        // ───────────── 생성기/관리자/UI가 부른다 ─────────────

        public bool HasSites() { return _placed && _siteCount > 0; }
        public int GetSiteCount() { return _placed ? _siteCount : 0; }

        // ───────────── 도시 블록 칸 (6-270) ─────────────

        private void AddCityCell(int cell, int site, GameObject block)
        {
            if (_cityCellCount >= MAX_CITY_CELLS) { return; }
            int variant = -1;
            for (int i = 0; CityBlockPrefabs != null && i < CityBlockPrefabs.Length; i++) { if (CityBlockPrefabs[i] == block) { variant = i; break; } }
            _cityCell[_cityCellCount] = new Vector3(_origin.x + _cx[cell], _ch[cell], _origin.z + _cz[cell]);
            _cityCellSite[_cityCellCount] = site;
            _cityCellVariant[_cityCellCount] = variant;
            _cityCellCount++;
        }

        public int GetCityCellCount() { return _placed ? _cityCellCount : 0; }
        /// 블록 칸 윗면 중심(월드). 도로 격자는 이 점 기준 x = i × 86.6m, z = j × 100m(블록은 0 · 180도로만 돌아 격자가 같다).
        public Vector3 GetCityCellCenter(int k) { return k >= 0 && k < _cityCellCount ? _cityCell[k] : Vector3.zero; }
        public int GetCityCellSite(int k) { return k >= 0 && k < _cityCellCount ? _cityCellSite[k] : -1; }

        /// 자리(도시) site의 가장 높은 건물 꼭대기(칸 윗면 기준, m). 블록 높이 표가 없으면 0.
        public float GetCityTopHeight(int site)
        {
            float top = 0f;
            for (int k = 0; k < _cityCellCount; k++)
            {
                if (_cityCellSite[k] != site) { continue; }
                int v = _cityCellVariant[k];
                if (CityBlockTopHeights != null && v >= 0 && v < CityBlockTopHeights.Length) { top = Mathf.Max(top, CityBlockTopHeights[v]); }
            }
            return top;
        }
        public int GetSiteKind(int i) { return _siteKind[i]; }
        public Vector3 GetSitePosition(int i) { return new Vector3(_siteX[i], _siteY[i], _siteZ[i]); }
        public float GetSiteRadius(int i) { return _siteR[i]; }
        /// 비행장 활주로 방향(Y 회전, 도). 활주로 축 = (sin, 0, cos), 가운데 = GetSitePosition, 표면 = 그 높이 + 0.5m, 길이 2.4km.
        public float GetSiteYaw(int i) { return _siteYaw[i]; }
        public string GetSiteName(int i) { return (_placed && i >= 0 && i < _siteCount) ? _siteName[i] : ""; }

        /// 건물 자리 원에 더하는 여유(m, 6-482): 생성기는 유닛 중심점만 본다 — 땅 위 유닛 히트박스가 중심에서 최대 약 13m(TEL)라
        /// 원이 건물 콜라이더를 다 덮어도 가장자리에 붙은 유닛의 히트박스가 건물에 들어갔다. 원 + 이 여유 ≥ 건물 끝 + 히트박스.
        private const float UNIT_CLEARANCE = 20f;

        /// (x, z)가 건물 자리(+ 유닛 히트박스 여유) 안이면 true — 생성기가 여기에 유닛을 놓지 않고, 전차 경로도 지나지 않는다.
        public bool IsBlocked(float x, float z)
        {
            if (!_placed) { return false; }
            for (int i = 0; i < _blockCount; i++)
            {
                float dx = _blockX[i] - x;
                float dz = _blockZ[i] - z;
                float r = _blockR[i] + UNIT_CLEARANCE;
                if (dx * dx + dz * dz < r * r) { return true; }
            }
            return false;
        }

        /// 적이 주둔할 만한 자리(도시/마을/비행장/레이더/통신탑) 중 focus에서 minDist~maxDist(maxDist ≤ 0이면 어디든)인 곳을
        /// 무작위로 골라 그 둘레(가장자리에서 GarrisonDistanceMin~Max) 한 점을 GetPickX/Z에 둔다. 지면 확인은 생성기가 한다.
        public bool PickSitePoint(Vector3 focus, float minDist, float maxDist)
        {
            if (!_placed) { return false; }
            int n = 0;
            for (int s = 0; s < _siteCount; s++)
            {
                int k = _siteKind[s];
                if (k == SITE_PORT || k == SITE_LIGHTHOUSE || k == SITE_RUINS || k == SITE_TUNNEL) { continue; }
                if (maxDist > 0f)
                {
                    float dx = _siteX[s] - focus.x;
                    float dz = _siteZ[s] - focus.z;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d < minDist || d > maxDist) { continue; }
                }
                _pickList[n] = s;
                n++;
            }
            if (n == 0) { return false; }
            int site = _pickList[Random.Range(0, n)];
            float a = Random.Range(0f, Mathf.PI * 2f);
            float r = _siteR[site] + Random.Range(GarrisonDistanceMin, Mathf.Max(GarrisonDistanceMax, GarrisonDistanceMin));
            _pickX = _siteX[site] + Mathf.Cos(a) * r;
            _pickZ = _siteZ[site] + Mathf.Sin(a) * r;
            return true;
        }

        public float GetPickX() { return _pickX; }
        public float GetPickZ() { return _pickZ; }

        /// (x, z)에서 가장자리까지 maxDist 안에 있는 가장 가까운 자리(이름 붙일 작전 지역). 없으면 -1.
        public int FindSiteNear(float x, float z, float maxDist)
        {
            if (!_placed) { return -1; }
            int best = -1;
            float bestD = maxDist;
            for (int s = 0; s < _siteCount; s++)
            {
                float dx = _siteX[s] - x;
                float dz = _siteZ[s] - z;
                float d = Mathf.Sqrt(dx * dx + dz * dz) - _siteR[s];
                if (d <= bestD) { bestD = d; best = s; }
            }
            return best;
        }

        /// 정수 해시(0~1) — 지형과 같은 식(모든 클라이언트에서 같다).
        private float Hash(int x, int z, int seed)
        {
            int h = seed;
            h ^= x * 374761393;
            h ^= z * 668265263;
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7fffffff) / 2147483647f;
        }
    }
}
