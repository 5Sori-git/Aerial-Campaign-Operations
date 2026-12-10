using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using SaccFlightAndVehicles;

namespace ACO
{
    /// 레이더 접촉 목록(로컬 전용, 동기화 없음, 씬에 하나 — HUD 레이더와 같은 오브젝트). HUD 레이더(ACO_HudRadar)와 조종석 지도(ACO_CockpitMap)가 같이 읽는다.
    /// - 유닛: 생성기 풀(전투기·지상·고가치 표적·호위 대상)과 게임 진행의 참가자 기체를 처음에 한 번 훑어 둔다. RefreshInterval마다 '배치됐고 살아 있는가'와
    ///   종류(적/아군 × 공중/지상, 페이즈 목표)를 다시 정한다. 위치는 그리는 쪽이 트랜스폼을 바로 읽는다(이미 동기화돼 오는 값 — 네트워크 추가 없음).
    /// - 미사일: NPC 런처(ACO_MissileLauncher)가 쏠 때 AddMissile로 등록하고, 날고 있는 동안만 보인다(터지거나 회수되면 빠진다).
    /// - LocalVehicle: 내가 탄 참가자 기체(없으면 null). 아무 기체에도 타지 않았고 미리보기도 아니면 쉰다.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ACO_RadarContacts : UdonSharpBehaviour
    {
        public const int KIND_ENEMY_AIR = 0;
        public const int KIND_ENEMY_GROUND = 1;
        public const int KIND_FRIENDLY_AIR = 2;
        public const int KIND_FRIENDLY_GROUND = 3;
        public const int KIND_OBJECTIVE_AIR = 4;
        public const int KIND_OBJECTIVE_GROUND = 5;
        public const int MAX_MISSILES = 32;

        private const int SRC_PLAYER = 0;
        private const int SRC_FIGHTER = 1;
        private const int SRC_GROUND = 2;
        private const int SRC_HVT = 3;
        private const int SRC_ESCORT = 4;
        private const int SRC_SLCM = 5;   // 잠수함 보스의 SLCM(번호 = 잠수함의 고가치 표적 번호 — 목표 태그를 따른다)
        private const int SRC_WINGMAN = 6;   // 아군 편대(6-273 — 지원 관리자 풀)

        [Header("참조 (빌드 시 ACO_SceneBaker가 넣는다)")]
        public ACO_MissionGenerator Generator;
        public ACO_GameFlow Flow;
        [Tooltip("지원 관리자(Bake) — 아군 편대(6-273)를 아군 항공기로 그린다")]
        public ACO_SupportManager Support;

        [Tooltip("배치·격파·종류를 다시 보는 간격(초). 위치는 그리는 쪽이 매번 읽는다")]
        public float RefreshInterval = 0.5f;

        // 그리는 쪽이 읽는다(Count까지)
        [System.NonSerialized] public int Count;
        [System.NonSerialized] public Transform[] Targets;
        [System.NonSerialized] public int[] Kinds;
        [System.NonSerialized] public bool[] Visible;
        [System.NonSerialized] public int MissileCount;
        [System.NonSerialized] public Transform[] Missiles = new Transform[MAX_MISSILES];
        [System.NonSerialized] public SaccEntity LocalVehicle;

        /// 지금 페이즈의 교전 공역(6-333 브레이킹 포인트) — 없으면 null. HUD 레이더 · 조종석 지도가 원을 그린다.
        public ACO_PhaseModule GetZoneModule()
        {
            if (Flow == null || Flow.Manager == null) { return null; }
            ACO_PhaseModule m = Flow.Manager.GetActiveModule();
            return m != null && m.HasZone() ? m : null;
        }

        private int[] _source;
        private int[] _index;
        private bool[] _air;
        private SaccTarget[] _health;
        private ACO_Missile[] _missileScripts = new ACO_Missile[MAX_MISSILES];
        private bool _built;
        private float _timer;
        private float _wakeUntil;

        [Header("전자전 (플레이어 ECM)")]
        [Tooltip("빌드 시 ACO_SceneBaker가 넣는다 — 기체마다 있는 ECM 모듈")]
        public ACO_DFUNC_Missile[] EcmPods;
        [Tooltip("재밍 구역 반경(m)")]
        public float EcmRange = 5000f;
        [Tooltip("내 기체가 재밍 구역 안에 있는 동안 나오는 소리(Bake가 만든다)")]
        public AudioSource EcmSound;
        /// 내 기체가 재밍 구역 안인가 — 비행 HUD의 ECM SUPPORT 표시.
        [System.NonSerialized] public bool LocalJammed;
        private bool _ecmSoundOn;
        private int _ecmUntilMs;

        [Header("전자전 (적 재머 — 6-332)")]
        [Tooltip("씬의 적 재머(Bake가 모은다). 살아 있는 재머 구역 안의 내 기체는 미사일 락온이 느리게 쌓인다")]
        public ACO_EnemyJammer[] EnemyJammers;
        [Tooltip("내 기체가 적 재밍 구역 안에 있는 동안 나오는 소리(특수무장 설치가 만들고 Bake가 잇는다)")]
        public AudioSource EnemyJamSound;
        /// 내 기체가 적 재밍 구역 안인가 — 비행 HUD의 JAMMED 표시.
        [System.NonSerialized] public bool LocalEnemyJammed;
        /// 내 기체의 락온 속도 배율(구역 밖 1) — ACO_DFUNC_Missile이 락온을 쌓을 때 곱한다.
        [System.NonSerialized] public float LocalLockFactor = 1f;

        [Header("ECM 노이즈 (6-385 — 적 재머 구역 안의 화면 방해)")]
        [Tooltip("내 기체 자리의 적 재밍 세기(0~1): 재머마다 1 − 거리 ÷ 반경 중 가장 큰 값(겹쳐도 하나). RefreshInterval마다 — 비행 HUD 노이즈 · 표적 마커 흔들림이 읽는다")]
        [System.NonSerialized] public float LocalJamStrength;
        [Tooltip("켜면 화면 노이즈(HUD 정전기 · 마커 흔들림 · 레이더 깜빡임). HUD 설정 'ECM 노이즈'(로컬)가 바꾼다")]
        public bool JamNoiseEnabled = true;
        // 레이더 점 깜빡임 확률 = 세기 × JamFlickerChance(접촉 갱신 때마다), 재밍 경고음 볼륨 = 원래 볼륨 × (JamSoundMinVolume ~ 1).
        // 사용자 2026-12-02 "인지될 정도로만" — 깜빡임 25% → 10%. 코드가 값을 정한다
        [System.NonSerialized] public float JamFlickerChance = 0.1f;
        [System.NonSerialized] public float JamSoundMinVolume = 0.3f;
        /// 레이더 점을 이번 갱신 동안 숨기는가(ECM 노이즈 — HUD 레이더 · 조종석 지도가 그릴 때 건너뛴다). 접촉 갱신(RefreshContact) 때 정한다.
        [System.NonSerialized] public bool[] JamFlicker;
        private float _jamSoundVolume = -1f;
        private bool _ecmOn;

        [Header("AEWS (발전형 전자전 — 6-471, 프레스티지 ★4)")]
        [Tooltip("아군 AEWS 구역 안에서 쏜 미사일 · 유도폭탄의 선회력 배율")]
        public float AewsTurnFactor = 1.5f;
        [Tooltip("아군 AEWS 구역 안에서 쏜 탄의 시커 각도 배율(최대 180°)")]
        public float AewsSeekerFactor = 1.15f;
        [Tooltip("아군 AEWS 구역 안에 있는 동안 슬롯 장전이 차는 속도 배율(ECM · AEWS 재충전 제외)")]
        public float AewsReloadSpeed = 2f;
        /// 내 기체가 켜진 아군 지원 구역(AEWS 또는 ESM) 안인가(RefreshInterval마다) — 적 재머 중화.
        [System.NonSerialized] public bool LocalAews;
        /// 지원 구역 종류(RefreshInterval마다): 1 = AEWS 구역 안, 2 = ESM 구역 안(6-472) — 비행 HUD 글자(AEWS SUPPORT · ESM SUPPORT).
        [System.NonSerialized] public int LocalSupportKind;
        private int _aewsUntilMs;
        private bool _aewsOn;

        /// AEWS가 켜졌다(모든 클라이언트 — ACO_DFUNC_Missile.NetEcm). 켜진 동안만 거리를 잰다.
        public void NotifyAews(int untilMs)
        {
            if (!_aewsOn || untilMs - _aewsUntilMs > 0) { _aewsUntilMs = untilMs; }
            _aewsOn = true;
        }

        /// 켜진 AEWS가 있을 수 있는가(아무도 안 켰거나 다 끝났으면 false — 장전 · 발사 쪽이 먼저 묻는다).
        public bool AnyAews()
        {
            if (!_aewsOn) { return false; }
            if (Networking.GetServerTimeInMilliseconds() - _aewsUntilMs >= 0) { _aewsOn = false; return false; }
            return true;
        }

        /// 이 자리를 덮는 켜진 지원 구역 종류: 1 = AEWS, 2 = ESM(둘 다면 3). 없으면 0.
        public int SupportKind(Vector3 pos)
        {
            if (!AnyAews() || EcmPods == null) { return 0; }
            int now = Networking.GetServerTimeInMilliseconds();
            float rangeSq = EcmRange * EcmRange;
            int k = 0;
            for (int i = 0; i < EcmPods.Length; i++)
            {
                ACO_DFUNC_Missile pod = EcmPods[i];
                if (pod == null || !pod.AewsMode || !pod.IsEcmActive(now) || (pod.transform.position - pos).sqrMagnitude > rangeSq) { continue; }
                k |= pod.EsmMode ? 2 : 1;
            }
            return k;
        }

        /// 이 자리가 켜진 아군 지원 구역(AEWS · ESM — 반경 EcmRange) 안인가. 겹쳐도 한 번.
        public bool InAews(Vector3 pos)
        {
            if (!AnyAews() || EcmPods == null) { return false; }
            int now = Networking.GetServerTimeInMilliseconds();
            float rangeSq = EcmRange * EcmRange;
            for (int i = 0; i < EcmPods.Length; i++)
            {
                ACO_DFUNC_Missile pod = EcmPods[i];
                if (pod != null && pod.AewsMode && pod.IsEcmActive(now) && (pod.transform.position - pos).sqrMagnitude <= rangeSq) { return true; }
            }
            return false;
        }

        /// ECM이 켜졌다(모든 클라이언트) — 켜진 동안만 거리를 잰다.
        public void NotifyEcm(int untilMs)
        {
            if (!_ecmOn || untilMs - _ecmUntilMs > 0) { _ecmUntilMs = untilMs; }
            _ecmOn = true;
        }

        /// 켜진 ECM이 있는가 — 지도가 구역 원을 그릴지 정한다.
        public bool IsEcmOn() { return _ecmOn; }

        /// 적 재머(6-332): 이 자리의 락온 속도 배율 — 살아 있는 재머 구역 안이면 그 배율(겹치면 가장 작은 값), 밖이면 1.
        public float EnemyLockFactor(Vector3 pos)
        {
            if (EnemyJammers == null) { return 1f; }
            float f = 1f;
            for (int i = 0; i < EnemyJammers.Length; i++)
            {
                ACO_EnemyJammer j = EnemyJammers[i];
                if (j == null || !j.IsJamming()) { continue; }
                if ((j.GetCenter() - pos).sqrMagnitude <= j.Radius * j.Radius && j.LockSpeedFactor < f) { f = j.LockSpeedFactor; }
            }
            return f;
        }

        /// 적 재밍 세기(6-385): 살아 있는 재머마다 1 − 거리 ÷ 반경(구역 밖 0) 중 가장 큰 값.
        public float EnemyJamStrength(Vector3 pos)
        {
            if (EnemyJammers == null) { return 0f; }
            float s = 0f;
            for (int i = 0; i < EnemyJammers.Length; i++)
            {
                ACO_EnemyJammer j = EnemyJammers[i];
                if (j == null || !j.IsJamming() || j.Radius <= 0f) { continue; }
                float v = 1f - Vector3.Distance(j.GetCenter(), pos) / j.Radius;
                if (v > s) { s = v; }
            }
            return s;
        }

        /// 이 자리가 재밍 구역 안인가. 아무도 안 켰으면 바로 false.
        public bool IsJammed(Vector3 pos)
        {
            if (!_ecmOn) { return false; }
            int now = Networking.GetServerTimeInMilliseconds();
            if (now - _ecmUntilMs >= 0)
            {
                _ecmOn = false;
                return false;
            }
            if (EcmPods == null) { return false; }
            float rangeSq = EcmRange * EcmRange;
            for (int i = 0; i < EcmPods.Length; i++)
            {
                ACO_DFUNC_Missile pod = EcmPods[i];
                if (pod != null && !pod.EsmMode && pod.IsEcmActive(now) && (pod.transform.position - pos).sqrMagnitude <= rangeSq) { return true; }   // ESM(6-472)은 재밍하지 않는다
            }
            return false;
        }

        void Start() { Build(); }

        /// 그리는 쪽이 미리보기 등으로 기체 밖에서도 seconds 동안 목록을 갱신하게 한다.
        public void Wake(float seconds) { _wakeUntil = Mathf.Max(_wakeUntil, Time.time + seconds); }

        /// NPC 런처가 미사일을 쏜 직후 부른다.
        public void AddMissile(ACO_Missile missile)
        {
            if (missile == null) { return; }
            for (int i = 0; i < MissileCount; i++) { if (_missileScripts[i] == missile) { return; } }
            if (MissileCount >= MAX_MISSILES) { PruneMissiles(); }
            if (MissileCount >= MAX_MISSILES) { return; }
            _missileScripts[MissileCount] = missile;
            Missiles[MissileCount] = missile.transform;
            MissileCount++;
        }

        // ───────────── 목록 ─────────────

        private void Build()
        {
            if (_built) { return; }
            _built = true;
            SaccEntity[] aircraft = Flow != null ? Flow.Aircraft : null;
            int players = aircraft != null ? aircraft.Length : 0;
            int fighters = Generator != null && Generator.Fighters != null ? Generator.Fighters.Length : 0;
            int ground = Generator != null && Generator.GroundUnits != null ? Generator.GroundUnits.Length : 0;
            int hvts = Generator != null && Generator.HighValueTargets != null ? Generator.HighValueTargets.Length : 0;
            int escorts = Generator != null && Generator.EscortUnits != null ? Generator.EscortUnits.Length : 0;
            ACO_Submarine sub = Generator != null ? Generator.Submarine : null;
            int slcms = sub != null && sub.Slcms != null ? sub.Slcms.Length : 0;
            ACO_Slcm[] hydraSlcms = Generator != null ? Generator.HydraSlcms : null;   // HYDRA 대함 미사일(6-359)
            int hydraSlcmCount = hydraSlcms != null ? hydraSlcms.Length : 0;
            int wingmen = Support != null && Support.Wingmen != null ? Support.Wingmen.Length : 0;
            int total = players + fighters + ground + hvts + escorts + slcms + hydraSlcmCount + wingmen;
            Targets = new Transform[total];
            Kinds = new int[total];
            Visible = new bool[total];
            JamFlicker = new bool[total];
            _source = new int[total];
            _index = new int[total];
            _air = new bool[total];
            _health = new SaccTarget[total];
            Count = 0;
            for (int i = 0; i < players; i++) { if (aircraft[i]) { Add(SRC_PLAYER, i, aircraft[i].transform, true, null); } }
            for (int i = 0; i < fighters; i++)
            {
                ACO_NPCFighterAI f = Generator.Fighters[i];
                if (f) { Add(SRC_FIGHTER, i, f.transform, true, f.TargetHealth); }
            }
            for (int i = 0; i < ground; i++)
            {
                UdonSharpBehaviour g = Generator.GroundUnits[i];
                if (!g) { continue; }
                // 지상 풀의 헬리콥터는 공중
                ACO_MobileUnit tank = g.GetComponent<ACO_MobileUnit>();
                bool heli = tank != null && tank.Kind == ACO_MobileUnit.KIND_HELICOPTER;
                Add(SRC_GROUND, i, g.transform, heli, g.GetComponent<SaccTarget>());
            }
            for (int i = 0; i < hvts; i++)
            {
                UdonSharpBehaviour h = Generator.HighValueTargets[i];
                if (!h) { continue; }
                Add(SRC_HVT, i, h.transform, Generator.IsFortressTarget(ACO_MissionGenerator.CAT_HVT, i), h.GetComponent<SaccTarget>());
                if (hydraSlcmCount > 0 && Generator.Hydras != null && Generator.Hydras.Length > 0 && Generator.Hydras[0] != null && h == (UdonSharpBehaviour)Generator.Hydras[0].Warship)
                {
                    for (int k = 0; k < hydraSlcmCount; k++)
                    {
                        ACO_Slcm m = hydraSlcms[k];
                        if (m != null && m.LockMarker != null) { Add(SRC_SLCM, i, m.LockMarker.transform, true, m.TargetHealth); }
                    }
                }
                if (sub == null || h != (UdonSharpBehaviour)sub.Warship) { continue; }
                for (int k = 0; k < slcms; k++)
                {
                    ACO_Slcm m = sub.Slcms[k];
                    if (m != null && m.LockMarker != null) { Add(SRC_SLCM, i, m.LockMarker.transform, true, m.TargetHealth); }
                }
            }
            for (int i = 0; i < escorts; i++)
            {
                ACO_EscortUnit e = Generator.EscortUnits[i];
                if (e) { Add(SRC_ESCORT, i, e.transform, e.MoveMode == ACO_EscortUnit.MOVE_AIR, e.TargetHealth); }
            }
            for (int i = 0; i < wingmen; i++)
            {
                ACO_Wingman w = Support.Wingmen[i];
                if (w) { Add(SRC_WINGMAN, i, w.transform, true, null); }
            }
        }

        private void Add(int source, int index, Transform t, bool air, SaccTarget health)
        {
            int k = Count;
            _source[k] = source;
            _index[k] = index;
            _air[k] = air;
            _health[k] = health;
            Targets[k] = t;
            Kinds[k] = air ? KIND_ENEMY_AIR : KIND_ENEMY_GROUND;
            Visible[k] = false;
            Count++;
        }

        private bool _sliceOn;
        private int _slicePos;

        void Update()
        {
            // 접촉 갱신: RefreshInterval에 한 바퀴, 매 프레임 조금씩(2026-11-30 — 0.5초마다 접촉 약 200개를 한 프레임에 갱신해 끊겼다)
            if (_sliceOn && Count > 0)
            {
                int step = Mathf.Clamp(Mathf.CeilToInt(Count * Time.deltaTime / Mathf.Max(RefreshInterval, 0.05f)), 1, Count);
                int end = Mathf.Min(_slicePos + step, Count);
                for (int k = _slicePos; k < end; k++) { RefreshContact(k); }
                _slicePos = end >= Count ? 0 : end;
            }
            _timer -= Time.deltaTime;
            if (_timer > 0f) { return; }
            _timer = RefreshInterval;
            Build();
            LocalVehicle = FindLocalVehicle();
            bool jammed = LocalVehicle != null && IsJammed(LocalVehicle.transform.position);
            // 아군 AEWS 구역 안이면 적 재머를 중화한다(락온 그대로 · JAMMED · 노이즈 · 소리 없음 — 노란 원은 그대로 그린다)
            LocalSupportKind = LocalVehicle != null ? SupportKind(LocalVehicle.transform.position) : 0;
            LocalAews = LocalSupportKind != 0;
            float lockFactor = LocalVehicle != null && !LocalAews ? EnemyLockFactor(LocalVehicle.transform.position) : 1f;
            bool enemyJammed = lockFactor < 0.999f;
            LocalLockFactor = lockFactor;
            LocalJamStrength = enemyJammed ? EnemyJamStrength(LocalVehicle.transform.position) : 0f;
            if (EnemyJamSound)
            {
                if (_jamSoundVolume < 0f) { _jamSoundVolume = EnemyJamSound.volume; }
                if (enemyJammed) { EnemyJamSound.volume = _jamSoundVolume * Mathf.Lerp(JamSoundMinVolume, 1f, LocalJamStrength); }   // 가까울수록 크게(6-385)
            }
            if (enemyJammed != LocalEnemyJammed)
            {
                LocalEnemyJammed = enemyJammed;
                if (EnemyJamSound)
                {
                    if (enemyJammed) { EnemyJamSound.Play(); }
                    else { EnemyJamSound.Stop(); }
                }
            }
            LocalJammed = jammed;
            // ECM 루프 소리 — 재밍 구역 안이거나 ESM 지원 구역 안(6-472: ESM도 같은 소리)
            bool ecmSound = jammed || (LocalSupportKind & 2) != 0;
            if (ecmSound != _ecmSoundOn)
            {
                _ecmSoundOn = ecmSound;
                if (EcmSound)
                {
                    if (ecmSound) { EcmSound.Play(); }
                    else { EcmSound.Stop(); }
                }
            }
            if (LocalVehicle == null && Time.time > _wakeUntil) { _sliceOn = false; return; }
            if (!_sliceOn)
            {
                // 막 켜졌다(탑승 · 깨우기) — 첫 바퀴는 한 번에(예전처럼 바로 보이게), 그다음부터 나눠서
                for (int k = 0; k < Count; k++) { RefreshContact(k); }
                _slicePos = 0;
                _sliceOn = true;
            }
            PruneMissiles();
        }

        private SaccEntity FindLocalVehicle()
        {
            if (Flow == null || Flow.Aircraft == null) { return null; }
            SaccEntity[] a = Flow.Aircraft;
            for (int i = 0; i < a.Length; i++) { if (a[i] != null && a[i].InVehicle) { return a[i]; } }
            return null;
        }

        private void RefreshContact(int k)
        {
            // ECM 노이즈(6-385): 이번 갱신 동안 이 점을 숨길지(그리는 쪽이 건너뛴다)
            JamFlicker[k] = JamNoiseEnabled && LocalJamStrength > 0f && Random.value < LocalJamStrength * JamFlickerChance;
            Transform t = Targets[k];
            int src = _source[k];
            if (t == null || !t.gameObject.activeInHierarchy) { Visible[k] = false; return; }
            if (src == SRC_PLAYER)
            {
                // 다른 플레이어가 탄 참가자 기체만(내 기체는 그리는 쪽이 따로 그린다)
                SaccEntity e = Flow.Aircraft[_index[k]];
                Visible[k] = e != null && e.Occupied && e != LocalVehicle;
                Kinds[k] = KIND_FRIENDLY_AIR;
                return;
            }
            if (src == SRC_WINGMAN)
            {
                ACO_Wingman w = Support.Wingmen[_index[k]];
                Visible[k] = w != null && w.IsActive() && !w.IsDead() && t.gameObject.activeInHierarchy;
                Kinds[k] = KIND_FRIENDLY_AIR;
                return;
            }
            int cat = Category(src);
            if (Generator == null || !Generator.IsUnitUsed(cat, _index[k])) { Visible[k] = false; return; }
            SaccTarget h = _health[k];
            if (h != null && h.Health <= 0f) { Visible[k] = false; return; }
            if (src == SRC_HVT && Generator.IsHvtHidden(_index[k])) { Visible[k] = false; return; }   // 물속의 잠수함
            if (src == SRC_GROUND && Generator.IsCityContactHidden(_index[k])) { Visible[k] = false; return; }   // 미확인 · 민간 도시 차량(6-270)
            Visible[k] = true;
            bool friendly = src == SRC_ESCORT && !Generator.EscortUnits[_index[k]].Hostile;
            if (src == SRC_FIGHTER)
            {
                // IFF 위장(6-382 8294SQ): 정체를 드러내기 전엔 아군 접촉
                ACO_NPCFighterAI f = Generator.Fighters[_index[k]];
                if (f != null && f.Ace != null && f.Ace.IsDisguised()) { friendly = true; }
            }
            bool objective = !friendly && Generator.GetUnitTag(cat, _index[k]) != 0;
            if (_source[k] == SRC_GROUND && Generator.IsTelUnit(_index[k])) { _air[k] = Generator.IsTelAirborne(_index[k]); }   // 탄도탄이 뜨면 공중
            if (friendly) { Kinds[k] = _air[k] ? KIND_FRIENDLY_AIR : KIND_FRIENDLY_GROUND; }
            else if (objective) { Kinds[k] = _air[k] ? KIND_OBJECTIVE_AIR : KIND_OBJECTIVE_GROUND; }
            else { Kinds[k] = _air[k] ? KIND_ENEMY_AIR : KIND_ENEMY_GROUND; }
        }

        private int Category(int src)
        {
            if (src == SRC_FIGHTER) { return ACO_MissionGenerator.CAT_FIGHTER; }
            if (src == SRC_GROUND) { return ACO_MissionGenerator.CAT_GROUND; }
            if (src == SRC_HVT || src == SRC_SLCM) { return ACO_MissionGenerator.CAT_HVT; }
            return ACO_MissionGenerator.CAT_ESCORT;
        }

        /// 날고 있는 미사일만 남긴다(터졌거나 회수됐으면 뺀다).
        public void PruneMissiles()
        {
            for (int i = MissileCount - 1; i >= 0; i--)
            {
                ACO_Missile m = _missileScripts[i];
                if (m != null && m.gameObject.activeInHierarchy && m.IsFlying()) { continue; }
                int last = MissileCount - 1;
                _missileScripts[i] = _missileScripts[last];
                Missiles[i] = Missiles[last];
                _missileScripts[last] = null;
                Missiles[last] = null;
                MissileCount = last;
            }
        }

        /// 그리는 쪽이 미사일 하나를 그려도 되는지(목록 갱신 사이에 터진 것을 거른다).
        public bool IsMissileFlying(int i)
        {
            if (i < 0 || i >= MissileCount) { return false; }
            ACO_Missile m = _missileScripts[i];
            return m != null && m.gameObject.activeInHierarchy && m.IsFlying();
        }
    }
}
