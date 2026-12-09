using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace ACO
{
    /// 보스 HYDRA(6-359) — 초음속 전략폭격기 2기 편대가 해면을 마하 2로 날아 항모를 공격한다. 실패 = 항모 체력 0(CARRIER LOST), 성공 = 두 기 추락.
    ///  - 런(공격 한 번): 출발점에서 항모 옆 PassOffset 자리를 향해 구름 위에서 가속 · 재진입 강하 → 해면 수평(뇌격) → 항모 LaunchDistance 앞에서 대함 미사일 → 항모 옆을 스쳐 지남 → 급상승
    ///    → 반대편으로 ExitDistance 감속 · 상승 → 반경 TurnRadius 선회(다음 통과 자리를 향할 때까지) → 다음 런. 윙맨은 FormationSide 쪽(항모 반대쪽) FormationOffset.
    ///  - 대함 미사일: 발사 순간 살아 있는 폭격기마다 MissilesPerRun발(1~2인 출격이면 MissilesSmallTeam) — 모듈 아래 SLCM 풀(ACO_Slcm 공중 발사).
    ///    끝까지 날아온 미사일은 항모 체력 −SlcmDamage. 순양함 CIWS가 붙잡는 것은 모항 방어 공용 부품(ACO_CarrierDefense)이 한다.
    ///  - 2페이즈: 한 기가 떨어진 뒤부터 진입마다 남은 기체의 폭탄창에서 무인기 DronesPerRun기(동시 DroneMaxAlive, 잠수함 무인기 풀).
    ///  - 디코이: 처음 하나 + 예비 DecoySpares — 부서지면 다음 선회 때 다시 내보낸다.
    ///  - 재무장(사용자 "한쪽이 파괴되면 나머지 한쪽 포탑들을 부활"): 한 기가 떨어지고 RearmDelay초 뒤 남은 기체의 포탑(레이저 CIWS · 기총 · 후방 VLS)을 모두 되살리고(발사기 탄 포함)
    ///    디코이가 부서져 있으면 예비를 쓰지 않고 하나 더 내보낸다. 미션 중 한 번. 엔진 · 날개 런처는 그대로.
    ///  - 끝맺음: 두 기가 다 땅 · 바다에 충돌하고 CrashClearDelay 뒤 남은 무인기를 물러나게 하고(RetreatTime) 거둔 뒤 성공.
    ///
    /// 자체 동기화(Manual): 런 계획(시작 시각 · 출발점 · 방향 · 속도 · 길이 · 선회), 미사일 발사(런 번호 · 쏜 칸), 항모 체력, 2페이즈, 무인기 사출, 디코이 예비, 물러나기.
    /// 위치는 보내지 않는다 — 모든 클라이언트가 계획 + 서버 시각으로 같은 자리를 계산한다(ACO_HydraBomber). 판정은 관리자 오너만.
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ACO_PhaseHydra : ACO_PhaseBoss
    {
        public override string GetAchievementId() { return "hydra"; }

        [Header("참조 (Bake)")]
        public ACO_CarrierDefense Defense;
        [Tooltip("Bake — 동기화 값 보관함(이 모듈 대신 런 계획 · 상태를 보낸다)")]
        public ACO_HydraSync Sync;
        public ACO_GameFlow Flow;
        [Tooltip("대함 미사일 풀 — [폭격기 × 2 + 몇 번째]. 모듈 아래(Setup Check가 만든다)")]
        public ACO_Slcm[] Slcms;
        [Tooltip("미사일 명중 · 격추 폭발(기존 LASM 폭발 사본 — 켤 때 재생, 차례로 돌려 쓴다)")]
        public GameObject[] FxBlasts;
        [Tooltip("미사일 격추 파편")]
        public ParticleSystem[] FxWrecks;

        [Header("런")]
        [Tooltip("첫 출발점의 항모 거리(m)")]
        public float StartDistance = 21000f;
        [Tooltip("항모 옆을 스치는 거리(m) — 편대장 기준")]
        public float PassOffset = 1000f;
        [Tooltip("항모를 지난 뒤 감속 · 급상승하며 가는 거리(m) — 12 → 15km: 다음 런 직선에 구름 위(3200m)에서 해면까지 재진입 강하할 자리를 남긴다(런 약 70 → 81초)")]
        public float ExitDistance = 15000f;
        public float TurnRadius = 3000f;
        [Tooltip("대함 미사일을 쏘는 항모 거리(m)")]
        public float LaunchDistance = 9000f;
        [Tooltip("직선이 짧아 LaunchDistance까지 해면 수평이 안 되면 수평에 들어간 뒤 쏜다 — 그래도 이 거리(m)보다 가까이서는 쏘지 않는다(강하 중이라도 여기서 발사)")]
        public float MinLaunchDistance = 6000f;
        [Tooltip("공역 가장자리에서 이만큼(m) 안쪽까지만 날아간다(이탈 길이를 줄인다)")]
        public float FieldMargin = 1500f;

        [Header("대함 미사일")]
        public int MissilesPerRun = 2;
        public int MissilesSmallTeam = 1;
        [Tooltip("출격 인원이 이 수 이하면 MissilesSmallTeam")]
        public int SmallTeamPlayers = 2;
        [Tooltip("한 기의 두 발 사이(초)")]
        public float MissileSpacing = 0.6f;
        [Tooltip("발사 몇 초 전에 쏠 칸을 정하고 체력을 채우나")]
        public float LaunchLead = 1.5f;
        [Tooltip("판정이 발사 시각에서 이보다 가깝거나 지났으면(오너가 바뀌어 늦은 판정) 지금부터 LaunchLead 뒤로 미룬다(초)")]
        public float LateLaunchMargin = 0.2f;
        public int SlcmDamage = 12;
        [Tooltip("도착 시각 뒤 이만큼(초) 지나도 격추되지 않았으면 명중")]
        public float HitGrace = 1f;
        public int CarrierLowAt = 40;

        [Header("2페이즈 · 무인기")]
        public int DronesPerRun = 2;
        public int DroneMaxAlive = 4;
        [Tooltip("항모를 지나고 이만큼(초) 뒤 첫 사출")]
        public float DroneAfterPass = 6f;
        [Tooltip("폭탄창이 사출보다 먼저 열리는 시간(초)")]
        public float BayLead = 1.5f;
        public float DroneSpacing = 1.5f;

        [Header("디코이")]
        public int DecoySpares = 2;

        [Header("재무장")]
        [Tooltip("한 기가 떨어지고 남은 기체의 포탑을 되살리기까지(초) — 격추 대사가 먼저 나오게")]
        public float RearmDelay = 3f;
        [Tooltip("이보다 오래 지난 재무장은 늦게 들어온 화면에서 다시 하지 않는다(초) — 체력은 이미 동기화돼 있다")]
        public float RearmLateSkip = 8f;

        [Header("끝맺음")]
        public float CrashClearDelay = 4f;
        public float CrashHoldMax = 30f;
        [Tooltip("두 기가 떨어진 뒤 남은 무인기가 물러나는 시간(초) — 지나면 거둔다")]
        public float RetreatTime = 10f;
        public float FailDelay = 4f;

        // 대사 상황
        public const int SIT_START = 0;
        public const int SIT_LAUNCH = 1;
        public const int SIT_TURN = 2;
        public const int SIT_ENGINE_DOWN = 3;
        public const int SIT_BOMBER_DOWN = 4;
        public const int SIT_DRONES = 5;
        public const int SIT_DECOY_DOWN = 6;
        public const int SIT_CARRIER_HIT = 7;
        public const int SIT_CARRIER_LOW = 8;
        public const int SIT_ALL_DOWN = 9;
        public const int SIT_PASS = 10;
        public const int SIT_REARM = 11;

        [Header("상황별 대사 표 (같은 순서의 배열 — 한 줄 = 대사 하나)")]
        public int[] LineEvent = new int[] {
            -1,   // AWACS 등장 대사 — 페이즈 시작 대사(StartText · Hydra_L01)로 옮겨 표에선 끈다(6-446)
            SIT_START,
            SIT_START,
            SIT_LAUNCH,
            SIT_LAUNCH,
            SIT_PASS,
            SIT_TURN,
            SIT_ENGINE_DOWN,
            SIT_ENGINE_DOWN,
            SIT_BOMBER_DOWN,
            SIT_BOMBER_DOWN,
            SIT_REARM,
            SIT_DRONES,
            SIT_DRONES,
            SIT_DECOY_DOWN,
            SIT_CARRIER_HIT,
            SIT_CARRIER_LOW,
            SIT_CARRIER_LOW,
            SIT_ALL_DOWN,
            SIT_ALL_DOWN };
        public int[] LineSpeaker = new int[] {
            SPEAKER_AWACS,
            SPEAKER_ENEMY,
            SPEAKER_AWACS,
            SPEAKER_ENEMY,
            SPEAKER_AWACS,
            SPEAKER_ENEMY,
            SPEAKER_AWACS,
            SPEAKER_ENEMY,
            SPEAKER_AWACS,
            SPEAKER_ENEMY,
            SPEAKER_AWACS,
            SPEAKER_AWACS,
            SPEAKER_ENEMY,
            SPEAKER_AWACS,
            SPEAKER_AWACS,
            SPEAKER_ALLY,
            SPEAKER_ALLY,
            SPEAKER_ENEMY,
            SPEAKER_ENEMY,
            SPEAKER_AWACS };
        [Tooltip("대사(영어 원문 — 번역은 Localization/ACO_Strings.tsv radio.phasehydra.*). 적은 콜사인 히드라, AWACS는 '전략폭격기'라고 부른다. 대함 미사일: 적은 브루저, AWACS는 뱀파이어")]
        public string[] LineText = new string[] {
            "Two contacts, low and fast, Mach two on the waves! Strategic bombers, heading for the carrier!",
            "Hydra flight, weapons free. Today a carrier goes to the bottom.",
            "Listen up. Their jamming means you won't get a lock unless you're close. Go for the engines!",
            "Bruiser!",
            "Vampire, vampire! Inbound on the carrier, splash them!",
            "Too slow.",
            "The bombers are coming around! Get on their tail while they're slow in the turn!",
            "Lost an engine! Hold formation!",
            "Engine down! It's losing speed!",
            "We lost a head... but a hydra doesn't die from losing one.",
            "One strategic bomber down! Stay on the other one!",
            "The last bomber just brought its defenses back online! Watch the guns!",
            "Bay doors open. Release the drones.",
            "Drones launching from the bomb bay!",
            "Decoy destroyed! Now go for the bomber!",
            "We've been hit! Damage control to the hangar deck!",
            "Hull integrity critical! We can't take much more!",
            "The carrier's burning. Finish it.",
            "Hydra is... going down...!",
            "Both strategic bombers splashed!" };
        public AudioClip[] LineClip = new AudioClip[20];

        // 동기화 값(모든 화면 — 오너가 정하고 보관함 ACO_HydraSync가 보낸다. 모듈 자체 [UdonSynced]는 다른 화면에서 값이 들어가지 않아 옮겼다)
        private int _stamp;
        private int _runIndex;
        private int _runMs;
        private Vector3 _runStart;
        private Vector3 _runDir;
        private float _runV0;
        private float _runVMax;
        private float _runVTurn;
        private float _lenA;
        private float _lenB;
        private float _arcSweep;
        private float _formSide = 1f;
        private int _launchRun = -1;
        private int _launchMask;
        private int _launchMs;
        private int _slcmDone;
        private int _carrierHp = 100;
        private int _carrierHits;
        private bool _phase2;
        private int _droneRun = -1;
        private int _droneShooter;
        private int _droneMs;
        private int _droneWant;
        private int _droneDone;
        private int _decoyRun = -1;
        private int _decoyUsed0;
        private int _decoyUsed1;
        private int _retreatMs;
        private int _rearmMs;        // 재무장 시각(0 = 아직)
        private int _rearmShooter = -1;
        private bool _rearmDone;

        // 오너 지역 상태
        private int _planYaw;
        private Vector3 _planStart;
        private bool _planned;
        private bool _beginFailed;   // 이번 페이즈 Begin이 폭격기를 못 내보냈다(출발점 없음 · 생성기 불가) — Tick이 바로 다른 페이즈로 바꾼다
        private int _downMs;
        private int _lostMs;
        private bool _released;

        // 모든 클라이언트 지역 상태
        private int _appliedStamp;
        private int _appliedRunMs;
        private int _appliedRearmStamp;
        private bool _armedAny;
        private float _armTimer;
        private float _lineTimer;
        private int _blastNext;
        private int _wreckNext;
        [System.NonSerialized] public Vector3 FxPoint;
        [System.NonSerialized] public Vector3 FxForward;

        // 대사(모든 클라이언트)
        private int _lineStamp;
        private int _saidLaunch = -1;
        private int _saidPass = -1;
        private int _saidTurn = -1;
        private int _saidDrone = -1;
        private int _saidEngines;
        private int _saidAlive;
        private int _saidHits;
        private bool _saidLow;
        private bool _saidDecoy0;
        private bool _saidDecoy1;
        private bool _saidRearm;

        // ───────────── 폭격기 ─────────────

        private ACO_HydraBomber Bomber(int k)
        {
            if (Generator == null || Generator.Hydras == null || k < 0 || k >= Generator.Hydras.Length) { return null; }
            return Generator.Hydras[k];
        }

        private bool BomberAlive(int k)
        {
            ACO_HydraBomber b = Bomber(k);
            return b != null && b.gameObject.activeInHierarchy && !b.IsDown();
        }

        private int CountAlive()
        {
            int n = 0;
            for (int k = 0; k < 2; k++) { if (BomberAlive(k)) { n++; } }
            return n;
        }

        /// 계획 계산에 쓰는 폭격기(경로 함수는 살았든 떨어졌든 같다 — 편대장 경로).
        private ACO_HydraBomber PlanBomber()
        {
            ACO_HydraBomber b = Bomber(0);
            return b != null ? b : Bomber(1);
        }

        private Vector3 Carrier()
        {
            Vector3 c = Defense != null ? Defense.CarrierPoint() : Vector3.zero;
            return new Vector3(c.x, 0f, c.z);
        }

        private float FieldRadius()
        {
            float r = Generator != null && Generator.NpcFieldRadius > 0f ? Generator.NpcFieldRadius - Generator.NpcFieldMargin : 24500f;
            return Mathf.Max(r - FieldMargin, 8000f);
        }

        // ───────────── 오너 ─────────────

        public override bool IsFeasible(int phaseIndex, Vector3 focus)
        {
            if (Generator == null || !Generator.CanDeployHydra() || Defense == null) { return false; }
            if (Slcms == null || Slcms.Length < 4) { return false; }
            // 출발 방위: 출발점이 공역 안인 곳(항모가 가운데면 어디든)
            Vector3 c = Carrier();
            float field = FieldRadius();
            int start = Random.Range(0, 360);
            for (int i = 0; i < 12; i++)
            {
                int yaw = (start + i * 30) % 360;
                Vector3 outDir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float dist = StartDistance;
                Vector3 s = c + outDir * dist;
                while (new Vector2(s.x, s.z).magnitude > field && dist > 12000f) { dist -= 1000f; s = c + outDir * dist; }
                if (new Vector2(s.x, s.z).magnitude > field) { continue; }
                _planStart = s;
                _planYaw = (yaw + 180) % 360;   // 항모 쪽을 본다
                _planned = true;
                return true;
            }
            return false;
        }

        public override void Begin(int phaseIndex, int tag, Vector3 focus, int now)
        {
            Manager.SetModuleProgress(0, 2, false);
            _beginFailed = false;
            // 계획 없이 불린 Begin(관리자 대체 · 예비 경로)에서 출발점을 못 찾으면: 시작하지 않는다(예전엔 Tick이 풀 자리에서 런을 세워 시작 대사 · "HYDRA 0/2"만 나오다 시간 초과로 바뀌었다)
            if (!_planned && !IsFeasible(phaseIndex, focus)) { _beginFailed = true; return; }
            ACO_HydraBomber pb = PlanBomber();
            float hi = pb != null ? pb.HighAltitude : 1500f;
            Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_HYDRA, tag, 2, _planYaw, new Vector3(_planStart.x, hi, _planStart.z), 0f, 0f);
            StartAt(now, _planStart, Quaternion.Euler(0f, _planYaw, 0f) * Vector3.forward);
        }

        private void StartAt(int now, Vector3 start, Vector3 dir)
        {
            _stamp = CurrentStamp();
            _formSide = Random.value < 0.5f ? -1f : 1f;
            _launchRun = -1;
            _launchMask = 0;
            _slcmDone = 0;
            _carrierHp = 100;
            _carrierHits = 0;
            _phase2 = false;
            _droneRun = -1;
            _droneWant = 0;
            _droneDone = 0;
            _decoyRun = -1;
            _decoyUsed0 = 0;
            _decoyUsed1 = 0;
            _retreatMs = 0;
            _rearmMs = 0;
            _rearmShooter = -1;
            _rearmDone = false;
            _downMs = 0;
            _lostMs = 0;
            _released = false;
            _runIndex = -1;
            PlanRun(now, start, dir, -1f);
            PushSync();
        }

        /// 런 하나를 세운다: start에서 항모 옆 통과 자리로 → 이탈 → 다음 통과 자리를 향할 때까지 선회. v0 < 0이면 선회 속도에서 출발.
        private void PlanRun(int runMs, Vector3 start, Vector3 heading, float v0)
        {
            ACO_HydraBomber pb = PlanBomber();
            float vMax = 680f;
            float vTurn = 200f;
            bool any = false;
            for (int k = 0; k < 2; k++)
            {
                ACO_HydraBomber b = Bomber(k);
                if (b == null || !BomberAlive(k)) { continue; }
                // 편대는 느린 쪽에 맞춘다(엔진을 잃은 기체 — 마하 1.3)
                float m = b.GetMaxSpeed();
                float t = b.GetTurnSpeed();
                if (!any || m < vMax) { vMax = m; }
                if (!any || t < vTurn) { vTurn = t; }
                any = true;
            }
            if (!any && pb != null) { vMax = pb.MaxSpeed; vTurn = pb.TurnSpeed; }
            Vector3 c = Carrier();
            Vector3 s = new Vector3(start.x, 0f, start.z);
            Vector3 pass = PassPoint(s, c);
            Vector3 dir = pass - s;
            float lenA = Mathf.Max(dir.magnitude, 3000f);
            dir = dir.sqrMagnitude > 1f ? dir.normalized : new Vector3(heading.x, 0f, heading.z).normalized;
            float lenB = ExitLength(pass, dir);
            Vector3 x = pass + dir * lenB;
            // 선회: 두 방향 중 다음 통과 자리를 향하기까지 덜 도는 쪽
            float sweep = BestSweep(x, dir, c);

            _runIndex++;
            _runMs = runMs;
            _runStart = s;
            _runDir = dir;
            _runV0 = v0 > 0f ? v0 : vTurn;
            _runVMax = vMax;
            _runVTurn = vTurn;
            _lenA = lenA;
            _lenB = lenB;
            _arcSweep = sweep;
            ApplyRun(true);
        }

        /// 출발점 s에서 본 항모 옆 통과 자리: 편대장이 항모를 FormationSide 반대쪽에 두고 PassOffset 떨어져 지난다(윙맨은 바깥).
        private Vector3 PassPoint(Vector3 s, Vector3 c)
        {
            Vector3 d = c - s;
            d.y = 0f;
            if (d.sqrMagnitude < 1f) { d = Vector3.forward; }
            d = d.normalized;
            Vector3 right = new Vector3(d.z, 0f, -d.x);
            return c + right * (_formSide * PassOffset);
        }

        /// 이탈 길이: 끝 자리 + 선회 반경이 공역 안에 들게 줄인다(최소 4km).
        private float ExitLength(Vector3 pass, Vector3 dir)
        {
            float field = FieldRadius() - TurnRadius;
            float len = ExitDistance;
            while (len > 4000f)
            {
                Vector3 x = pass + dir * len;
                if (new Vector2(x.x, x.z).magnitude <= field) { break; }
                len -= 500f;
            }
            return len;
        }

        /// 선회 각(라디안, 부호 = 방향 + 오른쪽): 끝 자리 x에서 진행 방향 dir로 들어와 반경 TurnRadius로 돌아 다음 통과 자리를 향할 때까지. 두 방향 중 작은 쪽.
        private float BestSweep(Vector3 x, Vector3 dir, Vector3 c)
        {
            float bestAbs = -1f;
            float bestSigned = Mathf.PI;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? 1f : -1f;
                float sw = SweepTo(x, dir, side, c);
                if (sw < 0f) { continue; }
                // 다음 통과 자리는 선회를 마친 자리에서 본 방향으로 다시 잡는다(한 번 더 맞춘다)
                Vector3 end = ArcPoint(x, dir, side, sw);
                Vector3 pass2 = PassPoint(end, c);
                float sw2 = SweepTo(x, dir, side, pass2);
                if (sw2 >= 0f) { sw = sw2; }
                if (bestAbs < 0f || sw < bestAbs) { bestAbs = sw; bestSigned = sw * side; }
            }
            return bestSigned;
        }

        /// 반경 TurnRadius · 방향 side로 돌아 target을 향하게 되는 선회 각(라디안, 0 ~ 2π). 표적이 원 안이면 -1.
        private float SweepTo(Vector3 x, Vector3 dir, float side, Vector3 target)
        {
            float r = TurnRadius;
            Vector3 right = new Vector3(dir.z, 0f, -dir.x);
            Vector3 o = x + right * (side * r);
            Vector3 oq = target - o;
            oq.y = 0f;
            float d = oq.magnitude;
            if (d <= r + 50f) { return -1f; }
            Vector3 ox = x - o;
            float a0 = Mathf.Atan2(ox.z, ox.x);
            float aq = Mathf.Atan2(oq.z, oq.x);
            float beta = Mathf.Acos(Mathf.Clamp(r / d, -1f, 1f));
            float best = -1f;
            for (int k = 0; k < 2; k++)
            {
                float at = aq + (k == 0 ? beta : -beta);
                Vector3 radial = new Vector3(Mathf.Cos(at), 0f, Mathf.Sin(at));
                Vector3 fwd = new Vector3(-radial.z, 0f, radial.x) * -side;
                Vector3 t = o + radial * r;
                if (Vector3.Dot(fwd, target - t) <= 0f) { continue; }
                // 오른쪽(side +) = 각도가 줄어드는 쪽
                float sw = side > 0f ? a0 - at : at - a0;
                sw = Mathf.Repeat(sw, Mathf.PI * 2f);
                if (best < 0f || sw < best) { best = sw; }
            }
            return best;
        }

        private Vector3 ArcPoint(Vector3 x, Vector3 dir, float side, float sweep)
        {
            float r = TurnRadius;
            Vector3 right = new Vector3(dir.z, 0f, -dir.x);
            Vector3 o = x + right * (side * r);
            Vector3 ox = x - o;
            float a = Mathf.Atan2(ox.z, ox.x) - side * sweep;
            return o + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
        }

        public override int Tick(int now)
        {
            ACO_HydraBomber pb = PlanBomber();
            if (pb == null || Defense == null || _beginFailed) { return RESULT_REPLACE; }
            int tag = Manager.GetModuleTag();
            // 이번 페이즈 값을 못 받은 새 오너: 편대장 자리에서 새 런으로 이어 간다
            if (_stamp != CurrentStamp())
            {
                Vector3 p = pb.transform.position;
                StartAt(now, p, pb.transform.forward);
            }
            ApplyRun(false);
            Manager.CountTaggedObjectives(tag);
            int total = Manager.GetTaggedTotal();
            int alive = CountAlive();
            bool changed = false;

            if (total == 0)
            {
                if (now - Manager.GetPhaseStartMs() >= Mathf.RoundToInt(Manager.GetDeployTimeout() * 1000f)) { return RESULT_REPLACE; }
                return RESULT_RUNNING;
            }
            if (now - Manager.GetPhaseStartMs() < Mathf.RoundToInt(Manager.GetObjectiveSettleTime() * 1000f)) { return RESULT_RUNNING; }

            bool allDown = Manager.GetTaggedDone() >= total;
            if (ResolveMissiles(now, allDown)) { changed = true; }
            Manager.SetModuleProgress(Mathf.Clamp(total - alive, 0, total), total, false);

            // 항모 격침이 먼저면 실패
            if (_carrierHp <= 0)
            {
                if (_lostMs == 0) { _lostMs = now; }
                if (changed) { PushSync(); }
                bool fail = now - _lostMs >= Mathf.RoundToInt(FailDelay * 1000f);
                if (fail && !_released)
                {
                    _released = true;
                    Generator.RequestReleaseTag(tag);
                    Generator.RequestReleaseDrones();
                }
                return fail ? RESULT_FAIL : RESULT_RUNNING;
            }

            // 두 기 모두 추락: 충돌을 기다리고 → 무인기를 물러나게 하고 → 거둔 뒤 성공
            if (Manager.GetTaggedDone() >= total)
            {
                if (_downMs == 0) { _downMs = now; }
                if (_retreatMs == 0)
                {
                    bool landed = true;
                    for (int k = 0; k < 2; k++) { ACO_HydraBomber b = Bomber(k); if (b != null && b.GetImpactAge() < CrashClearDelay) { landed = false; } }
                    if (!landed && now - _downMs < Mathf.RoundToInt(CrashHoldMax * 1000f)) { if (changed) { PushSync(); } return RESULT_RUNNING; }
                    _retreatMs = now;
                    PushSync();
                    if (Generator.CountActiveDrones() > 0) { return RESULT_RUNNING; }
                }
                if (Generator.CountActiveDrones() > 0 && now - _retreatMs < Mathf.RoundToInt(RetreatTime * 1000f)) { return RESULT_RUNNING; }
                Manager.AddModuleTime((now - _downMs) * 0.001f);
                Generator.RequestReleaseDrones();
                Generator.RequestReleaseTag(tag);
                return RESULT_CLEAR;
            }
            if (_downMs != 0) { _downMs = 0; }   // 확정 전 오판(목표가 다시 살아 있다)

            // 2페이즈: 한 기가 떨어졌다
            if (!_phase2 && alive < 2) { _phase2 = true; changed = true; }
            if (TickRearm(now, alive)) { changed = true; }

            float t = (now - _runMs) * 0.001f;
            if (t >= pb.GetRunDuration())
            {
                // 다음 런: 지금 시각, 호 다음 대기 구간의 지금 자리에서(선회 속도로 곧게 온 만큼) — 예전엔 호 끝 시각으로 정해
                // 오너 판정 간격(약 1초) + 지연만큼 가속 구간을 건너뛰어 모든 화면에서 20~50m 앞으로 튀었다
                float over = t - pb.GetRunDuration();
                Vector3 hold = pb.GetArcEndPos() + pb.GetArcEndDir() * (_runVTurn * over);
                PlanRun(now, hold, pb.GetArcEndDir(), _runVTurn);
                PushSync();
                return RESULT_RUNNING;
            }
            if (TickLaunch(now, t, pb)) { changed = true; }
            if (DropDeadShooters(now)) { changed = true; }
            if (TickDecoys(t, pb)) { changed = true; }
            if (TickDrones(now, t, pb)) { changed = true; }
            if (changed) { PushSync(); }
            return RESULT_RUNNING;
        }

        /// 대함 미사일: 발사 LaunchLead초 전에 살아 있는 폭격기의 칸을 정하고 체력을 채운다.
        private bool TickLaunch(int now, float t, ACO_HydraBomber pb)
        {
            if (_launchRun == _runIndex) { return false; }
            float tLaunch = LaunchTime(pb);
            if (t < tLaunch - LaunchLead || t > pb.GetPassTime()) { return false; }
            // 판정이 늦었다(오너가 발사 직전에 바뀌어 새 오너의 첫 판정이 발사 시각을 넘김): 발사를 지금부터 LaunchLead 뒤로 미룬다.
            // 예전엔 지난 발사 시각 그대로라 미사일이 Revive(2프레임 뒤)보다 먼저 '체력 0 = 격추'로 보여 피해 · 점수 없이 사라졌다.
            // 미뤄도 항모 MinLaunchDistance 앞을 넘으면 이번 런은 쏘지 않는다.
            // 문턱은 LateLaunchMargin(0.2초) — 평소 판정(관리자 PollInterval 1초)은 창(발사 LaunchLead 전) 안에서 늦어도 발사 0.5초 전이라 걸리지 않는다
            // (처음엔 LaunchLead의 절반(0.75초)이라 평소 런의 약 1/4이 미뤄지고 짧은 직선 런은 아예 쏘지 않았다 — 2026-11-24 검토).
            if (tLaunch - t < LateLaunchMargin)
            {
                tLaunch = t + LaunchLead;
                if (tLaunch > pb.TimeAtDistance(Mathf.Max(_lenA - LaunchBack(MinLaunchDistance), 500f))) { return false; }
            }
            int players = Flow != null ? Flow.GetRosterCount() : 0;
            int per = players > 0 && players <= SmallTeamPlayers ? MissilesSmallTeam : MissilesPerRun;
            per = Mathf.Clamp(per, 0, 2);
            int mask = 0;
            for (int k = 0; k < 2; k++)
            {
                if (!BomberAlive(k)) { continue; }
                for (int j = 0; j < per; j++) { mask |= 1 << (k * 2 + j); }
            }
            _launchRun = _runIndex;
            _launchMask = mask;
            _launchMs = _runMs + Mathf.RoundToInt(tLaunch * 1000f);
            _slcmDone = 0;
            for (int i = 0; i < 4; i++)
            {
                if ((mask & (1 << i)) == 0) { continue; }
                ACO_Slcm m = i < Slcms.Length ? Slcms[i] : null;
                if (m != null) { m.Revive(); }
            }
            return true;
        }

        /// 재무장: 한 기만 남으면 RearmDelay초 뒤 그 기체의 포탑을 되살린다(모든 화면 — 동기화 값 _rearmDone을 보고 Update가 부른다). 디코이가 없으면 덤으로 하나.
        private bool TickRearm(int now, int alive)
        {
            if (_rearmDone || alive != 1) { return false; }
            int k = BomberAlive(0) ? 0 : 1;
            if (_rearmMs == 0)
            {
                _rearmMs = now + Mathf.RoundToInt(RearmDelay * 1000f);
                _rearmShooter = k;
                return true;
            }
            if (now - _rearmMs < 0) { return false; }
            _rearmShooter = k;
            _rearmDone = true;
            ACO_HydraBomber b = Bomber(k);
            if (b != null && !b.IsDecoyAlive()) { b.ReviveDecoy(); }   // 예비 개수에서 빼지 않는다(사용자 "덤으로")
            Debug.Log("[ACO] HYDRA: 재무장 — 남은 " + (k + 1) + "번기 포탑 부활");
            return true;
        }

        /// 발사 전에 떨어진 폭격기의 미사일 칸을 지운다(아직 안 쏜 칸만 — 떨어지는 기체에서 미사일이 나오지 않게, 발사 대사도 없다).
        private bool DropDeadShooters(int now)
        {
            if (_launchRun != _runIndex || _launchMask == 0) { return false; }
            bool changed = false;
            for (int i = 0; i < 4; i++)
            {
                int bit = 1 << i;
                if ((_launchMask & bit) == 0) { continue; }
                int ms = _launchMs + Mathf.RoundToInt((i % 2) * MissileSpacing * 1000f);
                if (now - ms >= 0 || BomberAlive(i / 2)) { continue; }
                _launchMask &= ~bit;
                changed = true;
            }
            return changed;
        }

        /// 런 시작부터 항모 LaunchDistance 앞(직선 위)까지의 시간(초).
        /// 직선이 짧으면 해면 수평에 들어간 자리(GetLevelDistance)까지 늦추되 항모 MinLaunchDistance 앞을 넘기지 않는다(뇌격 — 강하 중에 쏘지 않게).
        private float LaunchTime(ACO_HydraBomber pb)
        {
            float s = _lenA - LaunchBack(LaunchDistance);
            float level = pb.GetLevelDistance();
            if (s < level) { s = Mathf.Min(level, _lenA - LaunchBack(MinLaunchDistance)); }
            return pb.TimeAtDistance(Mathf.Max(s, 500f));
        }

        /// 항모에서 dist 떨어진 발사 자리가 통과 자리(직선 lenA)에서 거꾸로 얼마인지(m) — 직선은 항모 옆 PassOffset를 지난다.
        private float LaunchBack(float dist)
        {
            return Mathf.Sqrt(Mathf.Max(dist * dist - PassOffset * PassOffset, 0f));
        }

        /// 날아간 미사일 판정: 격추(플레이어면 점수) · 명중(항모 체력).
        private bool ResolveMissiles(int now, bool allDown)
        {
            if (_launchRun < 0 || Slcms == null) { return false; }
            bool changed = false;
            for (int i = 0; i < 4 && i < Slcms.Length; i++)
            {
                int bit = 1 << i;
                if ((_launchMask & bit) == 0 || (_slcmDone & bit) != 0) { continue; }
                ACO_Slcm m = Slcms[i];
                if (m == null) { _slcmDone |= bit; changed = true; continue; }
                if (m.GetKey() != SlcmKey(_launchRun, i)) { continue; }
                if (m.IsDown())
                {
                    _slcmDone |= bit;
                    changed = true;
                    if (m.KilledByPlayer() && Manager != null) { Manager.AddModuleScore(m.ScoreValue); }
                    continue;
                }
                if (now - (m.GetArrivalMs() + Mathf.RoundToInt(HitGrace * 1000f)) < 0) { continue; }
                _slcmDone |= bit;
                if (allDown) { changed = true; continue; }   // 이미 이겼다 — 날아오던 미사일은 피해 없이 끝(폭발 연출은 그대로)
                _carrierHp = Mathf.Max(_carrierHp - SlcmDamage, 0);
                _carrierHits++;
                changed = true;
                Debug.Log("[ACO] HYDRA: 대함 미사일 명중 — 항모 " + _carrierHp + "%");
            }
            return changed;
        }

        /// 미사일 칸 키: 페이즈 도장 + 런 + 칸(잠수함과 같은 방식) — 다시 쓴 HYDRA의 같은 런 · 칸이 지난 미션 미사일과 겹치지 않게.
        private int SlcmKey(int run, int slot) { return ((_stamp & 0x1FFFFF) << 10) + ((run & 0xFF) << 2) + (slot & 3); }

        /// 디코이 예비: 선회에 들어서면 살아 있는 폭격기의 부서진 디코이를 다시 내보낸다(런마다 한 번).
        private bool TickDecoys(float t, ACO_HydraBomber pb)
        {
            if (_decoyRun == _runIndex) { return false; }
            pb.EvaluateFlat(t);
            if (pb.EvalSeg != ACO_HydraBomber.SEG_ARC) { return false; }
            _decoyRun = _runIndex;
            for (int k = 0; k < 2; k++)
            {
                ACO_HydraBomber b = Bomber(k);
                if (b == null || !BomberAlive(k) || b.IsDecoyAlive()) { continue; }
                int used = k == 0 ? _decoyUsed0 : _decoyUsed1;
                if (used >= DecoySpares) { continue; }
                b.ReviveDecoy();
                if (k == 0) { _decoyUsed0++; } else { _decoyUsed1++; }
            }
            return true;
        }

        /// 2페이즈 무인기: 항모를 지나고 DroneAfterPass초 뒤 남은 기체의 폭탄창에서 DroneSpacing 간격으로.
        private bool TickDrones(int now, float t, ACO_HydraBomber pb)
        {
            bool changed = false;
            if (_phase2 && _droneRun != _runIndex && DronesPerRun > 0 && t >= pb.GetPassTime() + DroneAfterPass - BayLead)
            {
                _droneRun = _runIndex;
                int shooter = BomberAlive(0) ? 0 : 1;
                int want = Mathf.Min(DronesPerRun, Mathf.Max(DroneMaxAlive - Generator.CountActiveDrones(), 0));
                want = Mathf.Min(want, Generator.CountFreeDrones());
                _droneShooter = shooter;
                _droneWant = BomberAlive(shooter) ? want : 0;
                _droneDone = 0;
                _droneMs = now + Mathf.RoundToInt(BayLead * 1000f);
                changed = true;
            }
            if (_droneRun == _runIndex && _droneDone < _droneWant && now - (_droneMs + Mathf.RoundToInt(_droneDone * DroneSpacing * 1000f)) >= 0)
            {
                ACO_HydraBomber b = Bomber(_droneShooter);
                if (b != null && BomberAlive(_droneShooter))
                {
                    Generator.RequestDeployObjective(ACO_MissionGenerator.OBJ_SUB_DRONE, 0, 1, ACO_NPCFighterAI.SKILL_ROOKIE, b.GetDroneLaunchPoint(), b.GetDroneLaunchYaw(), 0f);
                }
                _droneDone++;
                changed = true;
            }
            return changed;
        }

        public override void End()
        {
            _planned = false;
            _beginFailed = false;
            _downMs = 0;
            _lostMs = 0;
            _released = false;
        }

        public override bool HoldsResult()
        {
            if (_downMs != 0 || _lostMs != 0 || _retreatMs != 0) { return true; }
            // 오너 지역 값(_downMs · _lostMs)이 없는 새 오너도: 동기화된 항모 체력 · 폭격기 체력으로 결과 대기 중인지 안다
            if (!IsLive()) { return false; }
            if (_carrierHp <= 0) { return true; }
            ACO_HydraBomber b0 = Bomber(0);
            ACO_HydraBomber b1 = Bomber(1);
            return b0 != null && b1 != null && b0.IsDown() && b1.IsDown();
        }

        // ───────────── 모든 클라이언트 ─────────────

        /// 이번 페이즈가 지금 진행 중인가 — 도장 + 미션 진행 중 + 지금 페이즈가 이 모듈(잠수함과 같은 조건: 미션이 끝난 뒤 로비에서 항모 화재 · 대사 · 미사일 처리가 돌지 않게).
        public bool IsLive()
        {
            if (Manager == null || _stamp == 0 || _stamp != CurrentStamp()) { return false; }
            if (Manager.GetState() != ACO_MissionManager.STATE_RUNNING || !Manager.IsPhaseActive()) { return false; }
            return Manager.GetModule(Manager.GetCurrentPhaseType()) == (ACO_PhaseModule)this;
        }

        /// 오너: 지금 값을 보관함에 복사해 보낸다(모듈 자체 동기화 대신).
        private void PushSync()
        {
            if (Sync == null) { SyncNow(); return; }
            Sync.stamp = _stamp;
            Sync.runIndex = _runIndex;
            Sync.runMs = _runMs;
            Sync.runStart = _runStart;
            Sync.runDir = _runDir;
            Sync.runV0 = _runV0;
            Sync.runVMax = _runVMax;
            Sync.runVTurn = _runVTurn;
            Sync.lenA = _lenA;
            Sync.lenB = _lenB;
            Sync.arcSweep = _arcSweep;
            Sync.formSide = _formSide;
            Sync.launchRun = _launchRun;
            Sync.launchMask = _launchMask;
            Sync.launchMs = _launchMs;
            Sync.slcmDone = _slcmDone;
            Sync.carrierHp = _carrierHp;
            Sync.carrierHits = _carrierHits;
            Sync.phase2 = _phase2;
            Sync.droneRun = _droneRun;
            Sync.droneShooter = _droneShooter;
            Sync.droneMs = _droneMs;
            Sync.droneWant = _droneWant;
            Sync.droneDone = _droneDone;
            Sync.decoyRun = _decoyRun;
            Sync.decoyUsed0 = _decoyUsed0;
            Sync.decoyUsed1 = _decoyUsed1;
            Sync.retreatMs = _retreatMs;
            Sync.rearmMs = _rearmMs;
            Sync.rearmShooter = _rearmShooter;
            Sync.rearmDone = _rearmDone;
            if (!Networking.IsOwner(Sync.gameObject)) { Networking.SetOwner(Networking.LocalPlayer, Sync.gameObject); }
            Sync.RequestSerialization();
        }

        /// 다른 화면: 보관함이 받은 값을 모듈로 복사하고 런을 폭격기에 넣는다(보관함 OnDeserialization이 부른다).
        public void OnSyncReceived()
        {
            if (Sync == null) { return; }
            if (Networking.IsOwner(Sync.gameObject)) { return; }   // 오너는 자기 값이 기준
            _stamp = Sync.stamp;
            _runIndex = Sync.runIndex;
            _runMs = Sync.runMs;
            _runStart = Sync.runStart;
            _runDir = Sync.runDir;
            _runV0 = Sync.runV0;
            _runVMax = Sync.runVMax;
            _runVTurn = Sync.runVTurn;
            _lenA = Sync.lenA;
            _lenB = Sync.lenB;
            _arcSweep = Sync.arcSweep;
            _formSide = Sync.formSide;
            _launchRun = Sync.launchRun;
            _launchMask = Sync.launchMask;
            _launchMs = Sync.launchMs;
            _slcmDone = Sync.slcmDone;
            _carrierHp = Sync.carrierHp;
            _carrierHits = Sync.carrierHits;
            _phase2 = Sync.phase2;
            _droneRun = Sync.droneRun;
            _droneShooter = Sync.droneShooter;
            _droneMs = Sync.droneMs;
            _droneWant = Sync.droneWant;
            _droneDone = Sync.droneDone;
            _decoyRun = Sync.decoyRun;
            _decoyUsed0 = Sync.decoyUsed0;
            _decoyUsed1 = Sync.decoyUsed1;
            _retreatMs = Sync.retreatMs;
            _rearmMs = Sync.rearmMs;
            _rearmShooter = Sync.rearmShooter;
            _rearmDone = Sync.rearmDone;
            ApplyRun(false);
        }

        /// 런 계획을 폭격기에 넣는다(바뀌었거나, 폭격기가 아직 없거나 풀에서 다시 켜졌으면).
        private void ApplyRun(bool force)
        {
            if (!IsLive()) { return; }
            bool need = force || _appliedStamp != _stamp || _appliedRunMs != _runMs;
            for (int k = 0; k < 2 && !need; k++)
            {
                ACO_HydraBomber b = Bomber(k);
                if (b != null && (!b.HasRun() || b.GetRunMs() != _runMs)) { need = true; }
            }
            if (!need) { return; }
            if (_appliedStamp != _stamp && Slcms != null)
            {
                for (int i = 0; i < Slcms.Length; i++) { if (Slcms[i] != null) { Slcms[i].Disarm(); } }
            }
            _appliedStamp = _stamp;
            _appliedRunMs = _runMs;
            for (int k = 0; k < 2; k++)
            {
                ACO_HydraBomber b = Bomber(k);
                if (b == null) { continue; }
                b.Slot = k;
                b.SetRun(_runMs, _runStart, _runDir, _runV0, _runVMax, _runVTurn, _lenA, _lenB, TurnRadius, _arcSweep, _formSide, LaunchBack(LaunchDistance));
            }
        }

        void Update()
        {
            if (!IsLive())
            {
                // 페이즈 · 미션이 끝났다: 날거나 발사를 기다리는 미사일을 내린다(로비로 날아오거나 결과 뒤에 터지지 않게)
                if (_armedAny && Slcms != null)
                {
                    _armedAny = false;
                    for (int i = 0; i < Slcms.Length; i++) { if (Slcms[i] != null) { Slcms[i].Disarm(); } }
                }
                return;
            }
            ApplyRun(false);
            if (Defense != null) { Defense.ReportCarrierHp(_carrierHp); }
            _armTimer -= Time.deltaTime;
            if (_armTimer <= 0f)
            {
                _armTimer = 0.25f;
                if (ArmMissiles()) { _armTimer = 0f; }   // 한 발 넣었으면 다음 프레임에 다음 발(지면 표 계산을 프레임마다 나눈다)
                ApplyBay();
                ApplyRearm();
                if (_retreatMs != 0) { ApplyRetreat(); }
            }
            _lineTimer -= Time.deltaTime;
            if (_lineTimer <= 0f)
            {
                _lineTimer = 0.5f;
                CheckLines();
            }
        }

        /// 이번 런의 미사일을 칸에 넣는다(같은 키면 그대로 — 0.25초마다). 자리 · 속도는 쏜 폭격기의 경로에서.
        /// 한 번에 한 발만 새로 넣는다(ArmAir가 경로 위 지면 표를 만든다 — 네 발을 한 프레임에 하면 멈칫) — 넣었으면 true.
        private bool ArmMissiles()
        {
            if (_launchRun != _runIndex || _launchRun < 0 || Slcms == null || Defense == null) { return false; }
            int launchRun = _launchRun;
            for (int i = 0; i < 4 && i < Slcms.Length; i++)
            {
                if ((_launchMask & (1 << i)) == 0)
                {
                    // 오너가 지운 칸(발사 전에 떨어진 폭격기): 이미 넣어 둔 미사일을 내린다
                    ACO_Slcm g = Slcms[i];
                    if (g != null && g.IsArmed() && g.GetKey() == SlcmKey(launchRun, i)) { g.Disarm(); }
                    continue;
                }
                ACO_Slcm m = Slcms[i];
                ACO_HydraBomber b = Bomber(i / 2);
                if (m == null || b == null || !b.HasRun()) { continue; }
                int key = SlcmKey(launchRun, i);
                if (m.GetKey() == key && m.IsArmed()) { continue; }
                int ms = _launchMs + Mathf.RoundToInt((i % 2) * MissileSpacing * 1000f);
                float tl = (ms - _runMs) * 0.001f;
                Vector3 from = b.PositionAt(tl) + Vector3.down * 6f;
                float speed = b.EvalSpeed;
                Vector3 impact = Defense.ImpactToward(from, Defense.ImpactHeight);
                m.FxOwner = this;
                m.ArmAir(key, ms, from, impact, speed);
                _armedAny = true;
                return true;
            }
            return false;
        }

        /// 재무장 적용(모든 화면, 한 번): 막 일어난 재무장만 — 늦게 들어온 화면에서 지난 재무장을 다시 하면 그 뒤에 부서진 포탑이 이 화면에서만 되살아난다.
        private void ApplyRearm()
        {
            if (!_rearmDone || _appliedRearmStamp == _stamp) { return; }
            _appliedRearmStamp = _stamp;
            if (Networking.GetServerTimeInMilliseconds() - _rearmMs > Mathf.RoundToInt(RearmLateSkip * 1000f)) { return; }
            ACO_HydraBomber b = Bomber(_rearmShooter);
            if (b != null) { b.RearmTurrets(); }
        }

        private void ApplyBay()
        {
            for (int k = 0; k < 2; k++)
            {
                ACO_HydraBomber b = Bomber(k);
                if (b == null) { continue; }
                if (_droneRun == _runIndex && _droneWant > 0 && k == _droneShooter)
                {
                    int from = _droneMs - Mathf.RoundToInt(BayLead * 1000f);
                    int until = _droneMs + Mathf.RoundToInt(((_droneWant - 1) * DroneSpacing + 1.5f) * 1000f);
                    b.SetBayWindow(from, until);
                }
                else { b.SetBayWindow(0, 0); }
            }
        }

        /// 남은 무인기를 물러나게 한다(사격 멈춤 · 항모 반대쪽 바깥 위로 — 모든 화면).
        private void ApplyRetreat()
        {
            if (Generator == null || Generator.Fighters == null) { return; }
            Vector3 c = Carrier();
            for (int i = 0; i < Generator.Fighters.Length; i++)
            {
                ACO_NPCFighterAI f = Generator.Fighters[i];
                if (f == null || !f.Drone || f.Retreating) { continue; }
                if (!Generator.IsUnitUsed(ACO_MissionGenerator.CAT_FIGHTER, i) || Generator.IsUnitDestroyed(ACO_MissionGenerator.CAT_FIGHTER, i)) { continue; }
                Vector3 p = f.transform.position;
                Vector3 out1 = new Vector3(p.x - c.x, 0f, p.z - c.z);
                if (out1.sqrMagnitude < 1f) { out1 = f.transform.forward; out1.y = 0f; }
                if (out1.sqrMagnitude < 0.0001f) { out1 = Vector3.forward; }
                f.SetRetreat(true, p + out1.normalized * 15000f + Vector3.up * 3000f);
            }
        }

        // ───────────── 미사일 연출 (ACO_Slcm이 FxPoint · FxForward를 넣고 부른다) ─────────────

        public void OnSlcmLaunch() { }

        public void OnSlcmImpact()
        {
            PlayBlast(FxPoint);
            PlayBlast(FxPoint + Vector3.up * 12f);
        }

        public void OnSlcmShootDown()
        {
            PlayBlast(FxPoint);
            if (FxWrecks == null || FxWrecks.Length == 0) { return; }
            ParticleSystem ps = FxWrecks[_wreckNext % FxWrecks.Length];
            _wreckNext++;
            if (!ps) { return; }
            ps.transform.SetPositionAndRotation(FxPoint, FxForward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(FxForward) : Quaternion.identity);
            ps.Play(true);
        }

        private void PlayBlast(Vector3 point)
        {
            if (FxBlasts == null || FxBlasts.Length == 0) { return; }
            GameObject g = FxBlasts[_blastNext % FxBlasts.Length];
            _blastNext++;
            if (!g) { return; }
            g.transform.SetPositionAndRotation(point, Quaternion.identity);
            if (g.activeSelf) { g.SetActive(false); }
            g.SetActive(true);
        }

        // ───────────── 대사 ─────────────

        private int CountEngines()
        {
            int n = 0;
            for (int k = 0; k < 2; k++) { ACO_HydraBomber b = Bomber(k); if (b != null && BomberAlive(k)) { n += b.CountEnginesAlive(); } }
            return n;
        }

        private bool DecoyAlive(int k)
        {
            ACO_HydraBomber b = Bomber(k);
            return b != null && BomberAlive(k) && b.IsDecoyAlive();
        }

        private void CheckLines()
        {
            if (Chatter == null) { return; }
            ACO_HydraBomber pb = PlanBomber();
            if (pb == null) { return; }
            int now = Networking.GetServerTimeInMilliseconds();
            float t = (now - _runMs) * 0.001f;
            int engines = CountEngines();
            int alive = CountAlive();
            bool d0 = DecoyAlive(0);
            bool d1 = DecoyAlive(1);
            if (_lineStamp != _stamp)
            {
                // 처음 본다: 지금 상태를 기준으로(늦게 들어온 사람은 지난 대사를 듣지 않는다)
                _lineStamp = _stamp;
                _saidLaunch = _launchRun;
                _saidPass = _runIndex;
                _saidTurn = _runIndex;
                _saidDrone = _droneRun;
                _saidEngines = engines;
                _saidAlive = alive;
                _saidHits = _carrierHits;
                _saidLow = _carrierHp <= CarrierLowAt;
                _saidDecoy0 = d0;
                _saidDecoy1 = d1;
                _saidRearm = _rearmDone;
                if (_runIndex == 0 && t < 10f) { Say(SIT_START, ""); _saidPass = -1; _saidTurn = -1; }
                return;
            }
            // 풀에서 다시 쓰는 유닛: 되살아난 게 보이면 기준을 올린다
            if (engines > _saidEngines) { _saidEngines = engines; }
            if (alive > _saidAlive) { _saidAlive = alive; }
            if (d0) { _saidDecoy0 = true; }
            if (d1) { _saidDecoy1 = true; }

            // 폭격기가 꺼졌다(풀로 거둠 — 미션 끝 · 실패): 떨어진 게 아니다 — 기준만 맞춘다(다른 화면에서 생성기 값이 관리자보다 먼저 와도 거짓 '격추' 대사가 없게)
            ACO_HydraBomber b0 = Bomber(0);
            ACO_HydraBomber b1 = Bomber(1);
            bool bothActive = b0 != null && b1 != null && b0.gameObject.activeInHierarchy && b1.gameObject.activeInHierarchy;
            if (!bothActive) { _saidAlive = alive; _saidEngines = engines; }
            if (alive < _saidAlive)
            {
                _saidAlive = alive;
                _saidEngines = engines;
                Chatter.ClearQueue();
                Say(alive == 0 ? SIT_ALL_DOWN : SIT_BOMBER_DOWN, alive.ToString());
                return;
            }
            if (engines < _saidEngines)
            {
                _saidEngines = engines;
                Say(SIT_ENGINE_DOWN, engines.ToString());
            }
            if (_launchRun != _saidLaunch && _launchRun == _runIndex && now - _launchMs >= 0)
            {
                _saidLaunch = _launchRun;
                if (_launchMask != 0) { Say(SIT_LAUNCH, ""); }
            }
            if (_saidPass != _runIndex && t >= pb.GetPassTime() && t < pb.GetPassTime() + 5f && alive > 0)
            {
                _saidPass = _runIndex;
                Say(SIT_PASS, "");
            }
            if (_saidTurn != _runIndex && alive > 0)
            {
                pb.EvaluateFlat(t);
                if (pb.EvalSeg == ACO_HydraBomber.SEG_ARC) { _saidTurn = _runIndex; Say(SIT_TURN, ""); }
            }
            if (_droneRun != _saidDrone && _droneRun == _runIndex && _droneWant > 0 && now - _droneMs >= 0)
            {
                _saidDrone = _droneRun;
                Say(SIT_DRONES, "");
            }
            if ((_saidDecoy0 && !d0 && BomberAlive(0)) || (_saidDecoy1 && !d1 && BomberAlive(1)))
            {
                Say(SIT_DECOY_DOWN, "");
            }
            _saidDecoy0 = d0;
            _saidDecoy1 = d1;
            if (_rearmDone && !_saidRearm)
            {
                _saidRearm = true;
                if (alive > 0) { Say(SIT_REARM, ""); }
            }
            if (_carrierHits != _saidHits)
            {
                _saidHits = _carrierHits;
                if (!_saidLow && _carrierHp <= CarrierLowAt) { _saidLow = true; Say(SIT_CARRIER_LOW, ""); }
                else if (_carrierHp > 0) { Say(SIT_CARRIER_HIT, ""); }
            }
        }

        private void Say(int situation, string left) { SayTable(situation, left, LineEvent, LineSpeaker, LineText, LineClip); }

        // ───────────── 글자 ─────────────

        public override int GetBgmStage() { return IsLive() && _phase2 ? 1 : 0; }

        public int GetCarrierHp() { return _carrierHp; }
        public bool IsRetreating() { return IsLive() && _retreatMs != 0; }

        public override string GetDescription()
        {
            if (!IsLive()) { return Description; }
            if (_retreatMs != 0) { return "BOTH BOMBERS DOWN"; }
            return "INTERCEPT HYDRA BEFORE IT REACHES THE CARRIER";
        }

        /// "HYDRA 2/2 · CVN 82% · RUN 0:12" — 항모를 지나기까지 남은 시간, 지난 뒤엔 TURN. 항모 40% 아래면 빨갛게.
        public override string GetProgressText()
        {
            ACO_HydraBomber pb = PlanBomber();
            if (pb == null || !IsLive() || !pb.HasRun()) { return ""; }
            int alive = CountAlive();
            string cvn = "CVN " + _carrierHp + "%";
            if (_carrierHp < CarrierLowAt) { cvn = "<color=#FF5544>" + cvn + "</color>"; }
            string s = "HYDRA " + alive + "/2  " + cvn;
            if (alive == 0) { return s; }
            float t = (Networking.GetServerTimeInMilliseconds() - _runMs) * 0.001f;
            float left = pb.GetPassTime() - t;
            if (left > 0f)
            {
                int sec = Mathf.CeilToInt(left);
                s += "  RUN " + (sec / 60) + ":" + (sec % 60).ToString("00");
            }
            else { s += "  TURN"; }
            return s;
        }

        public override string GetLocation() { return "DEFEND: CARRIER"; }
    }
}
