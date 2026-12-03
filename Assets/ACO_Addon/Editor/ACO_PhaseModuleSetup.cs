using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using ACO;

/// 페이즈 모듈(ACO_PhaseModule 상속)을 미션 관리자 아래에 만든다. 모듈 목록 연결은 Bake(ACO_SceneBaker.BakePhaseModules)가 한다.
///  - Create Default Phase Modules: 기본 모듈 10개(타격·방공망·할당량·시한 표적·제공권·보스·호위·지상 호위·요격·보너스 슈퍼에이스)를 기본값과 기본 대사로.
///    이름이 같은 모듈이 이미 있으면 건너뛴다(새 씬, 지운 모듈 되살리기). 값·대사는 만든 뒤 모듈 인스펙터에서 바꾼다.
///  - Add Amphibious Assault Phase: 상륙전.
public static class ACO_PhaseModuleSetup
{
    [MenuItem("ACO/Missions/Add Amphibious Assault Phase")]
    public static void AddAmphibious()
    {
        ACO_MissionManager manager = FindManager();
        if (manager == null) { return; }
        if (manager.GetComponentInChildren<ACO_PhaseAmphibious>(true) != null)
        {
            EditorUtility.DisplayDialog("ACO", "상륙전 페이즈 모듈이 이미 있습니다.", "확인");
            return;
        }
        ACO_PhaseAmphibious m = Create<ACO_PhaseAmphibious>(manager, "Phase_Amphibious");
        m.PhaseName = "AMPHIBIOUS ASSAULT";
        m.Description = "PROTECT THE LANDING CRAFT UNTIL THEY REACH THE BEACH";
        m.FailText = "LANDING CRAFT LOST";
        m.StartText = "LCACs are away. Gunships are moving in ahead of them. Clear the beach and keep those hovercraft alive.";
        m.SuccessText = "The landing craft are on the beach. Troops are going ashore.";
        m.FailChatterText = "All landing craft are down. The assault has failed.";
        m.ClearBonus = 1500;
        m.GrantTravelTime = true;
        m.MinPhase = 2;
        Finish(m);
        Selection.activeGameObject = m.gameObject;
        Debug.Log("[ACO] 상륙전 페이즈 모듈을 미션 관리자 아래에 만들었습니다. 생성기 유닛 풀에 LCAC·아군 공격헬기·강습상륙함·호위함(프리팹 생성 창 → 상륙전 부대)을 두고 Bake하세요.", m);
    }

    [MenuItem("ACO/Missions/Create Default Phase Modules")]
    public static void CreateDefaults()
    {
        ACO_MissionManager mgr = FindManager();
        if (mgr == null) { return; }
        var log = new System.Text.StringBuilder();
        int made = 0;

        if (!HasChild(mgr, "Phase_Strike"))
        {
            ACO_PhaseDestroy m = Create<ACO_PhaseDestroy>(mgr, "Phase_Strike");
            m.Kind = ACO_PhaseDestroy.KIND_STRIKE;
            m.Count = 2;
            Setup(m, "STRIKE", "", 1, false, "Primary target located. All aircraft, destroy the enemy facility.", "Target destroyed. Good work, all aircraft.", "");
            made++; log.Append("\n  타격");
        }
        if (!HasChild(mgr, "Phase_SEAD"))
        {
            ACO_PhaseDestroy m = Create<ACO_PhaseDestroy>(mgr, "Phase_SEAD");
            m.Kind = ACO_PhaseDestroy.KIND_SEAD;
            m.Count = 4;
            m.CountPerPhase = 1;
            Setup(m, "SEAD", "", 1, false, "Enemy air defense network detected. Suppress the SAM and AA sites.", "Enemy air defenses are down. The skies are ours.", "");
            made++; log.Append("\n  방공망 제압");
        }
        if (!HasChild(mgr, "Phase_ScoreAttack"))
        {
            ACO_PhaseQuota m = Create<ACO_PhaseQuota>(mgr, "Phase_ScoreAttack");
            Setup(m, "SCORE ATTACK", "", 1, false, "Free hunting zone. Engage any target and meet the score quota.", "Score quota met. Outstanding hunting.", "");
            made++; log.Append("\n  점수 할당량");
        }
        if (!HasChild(mgr, "Phase_TimeSensitive"))
        {
            ACO_PhaseTimeSensitive m = Create<ACO_PhaseTimeSensitive>(mgr, "Phase_TimeSensitive");
            Setup(m, "TIME SENSITIVE", "MISSILE LAUNCHED", 2, false, "Ballistic missile launchers are setting up! Stop every launch!", "All launchers are down. No missiles got through.",
                "The missile is out of reach. We failed. All aircraft, return to base.");
            made++; log.Append("\n  시한 표적");
        }
        if (!HasChild(mgr, "Phase_AirSuperiority"))
        {
            ACO_PhaseDestroy m = Create<ACO_PhaseDestroy>(mgr, "Phase_AirSuperiority");
            m.Kind = ACO_PhaseDestroy.KIND_AIR;
            m.Count = 4;
            m.CountPerPhase = 1;
            Setup(m, "AIR SUPERIORITY", "", 1, false, "Multiple bogeys inbound. Engage and take control of the airspace.", "Airspace secured. No more contacts.", "");
            made++; log.Append("\n  제공권");
        }
        if (!HasChild(mgr, "Phase_AceSquadron"))
        {
            ACO_PhaseDestroy m = Create<ACO_PhaseDestroy>(mgr, "Phase_AceSquadron");
            m.Kind = ACO_PhaseDestroy.KIND_BOSS;
            m.Count = 4;
            Setup(m, "ACE SQUADRON - {BOSS}", "", 3, false, "Caution - an enemy ace squadron has been sighted. Stay sharp.", "The ace squadron has been shot down. Incredible.", "");
            made++; log.Append("\n  보스 편대");
        }
        if (!HasChild(mgr, "Phase_Escort"))
        {
            ACO_PhaseEscort m = Create<ACO_PhaseEscort>(mgr, "Phase_Escort");
            Setup(m, "ESCORT", "VIP LOST", 1, true, "The transport is taking off. Escort it to the drop zone.", "The transport has reached the drop zone. Delivery confirmed.",
                "We lost the transport. Mission failed. Return to base.");
            made++; log.Append("\n  호위");
        }
        if (!HasChild(mgr, "Phase_Convoy"))
        {
            ACO_PhaseConvoy m = Create<ACO_PhaseConvoy>(mgr, "Phase_Convoy");
            Setup(m, "CONVOY", "CONVOY LOST", 1, true, "The convoy is rolling out. Cover it from the ambush.", "The convoy made it through. Good cover.",
                "The convoy is gone. Mission failed. Return to base.");
            made++; log.Append("\n  지상 호위");
        }
        if (!HasChild(mgr, "Phase_Intercept"))
        {
            ACO_PhaseIntercept m = Create<ACO_PhaseIntercept>(mgr, "Phase_Intercept");
            Setup(m, "INTERCEPT", "CITY BOMBED", 1, false, "Enemy bombers are heading for the city! Intercept them before they arrive!", "All bombers down! The city is safe.",
                "The city has been bombed... Mission failed. All units, withdraw.");
            made++; log.Append("\n  폭격기 요격");
        }
        if (!HasChild(mgr, "Phase_Twins") && !HasChild(mgr, "Phase_SuperAce"))   // 예전 이름(콜사인으로 바꾸기 전 — callsign-names-1)도 있는 걸로 본다
        {
            EnsureTwins(mgr);
            made++; log.Append("\n  분신 에이스 형제");
        }
        if (!HasChild(mgr, "Phase_Shade"))
        {
            EnsureShade(mgr);
            made++; log.Append("\n  SHADE 편대");
        }
        ACO_SceneBaker.BakePhaseModulesNow();
        Debug.Log(made > 0 ? "[ACO] 기본 페이즈 모듈을 만들었습니다(" + made + "개):" + log + "\n  값·대사는 모듈 인스펙터에서 바꾸고 씬을 저장하세요."
                           : "[ACO] 기본 페이즈 모듈 10개가 이미 모두 있습니다.", mgr);
    }

    /// 공중 요새 페이즈(없으면 만든다 — Bake가 부른다). 값·대사는 모듈 인스펙터, 나오는 때는 ACO → Missions → Phase Weights.
    /// 이전 기본값(보너스 전용, 3페이즈부터)으로 만든 모듈은 5번째 페이즈 기본값으로 한 번 옮긴다(직접 고친 값은 건드리지 않는다).
    public static void EnsureFortress(ACO_MissionManager manager)
    {
        ACO_PhaseFortress existing = manager.GetComponentInChildren<ACO_PhaseFortress>(true);
        if (existing != null)
        {
            bool oldBonus = existing.BonusOnly && existing.PhaseName == "BONUS - FLYING FORTRESS";
            bool oldNormal = !existing.BonusOnly && existing.MinPhase == 3 && (existing.PhaseWeights == null || existing.PhaseWeights.Length == 0);
            if (!oldBonus && !oldNormal) { return; }
            existing.PhaseName = ACO_PrefabTuning.FortressPhaseName;
            FortressDefaults(existing);
            EditorUtility.SetDirty(existing);
            Debug.Log("[ACO] 공중 요새 페이즈를 5번째 페이즈 기본값으로 옮겼습니다.", existing);
            return;
        }
        ACO_PhaseFortress m = Create<ACO_PhaseFortress>(manager, "Phase_Fortress");
        Setup(m, ACO_PrefabTuning.FortressPhaseName, "CITY DESTROYED", 1, false,
            "A massive contact is circling the city. It's a flying fortress! Take out its air defenses first!",
            "The core is gone! The fortress is going down! Outstanding work!",
            "The fortress has hit the city... We've lost it. All units, withdraw.");
        FortressDefaults(m);
        m.ClearBonus = 8000;
        Debug.Log("[ACO] 공중 요새 페이즈 모듈 Phase_Fortress를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 일반 페이즈, 5번째 페이즈에서만 나온다(다른 종류 가중치 1 기준 3배 — 표에서 바꾼다).
    private static void FortressDefaults(ACO_PhaseFortress m)
    {
        m.BonusOnly = false;
        m.MinPhase = 1;
        m.Weight = 1f;
        m.PhaseWeights = new[] { 0f, 0f, 0f, 0f, 3f };
    }

    /// 함대전 지원 페이즈(없으면 만든다 — Bake가 부른다). 4번째 페이즈 위주. 값·대사는 모듈 인스펙터, 나오는 때는 ACO → Missions → Phase Weights.
    public static void EnsureFleet(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseFleet>(true) != null) { return; }
        ACO_PhaseFleet m = Create<ACO_PhaseFleet>(manager, "Phase_Fleet");
        Setup(m, "FLEET ACTION", "FLAGSHIP LOST", 1, false,
            "Enemy carrier group ahead. Our fleet is closing to gun range. Support them and sink that carrier!",
            "The carrier is going down! The enemy fleet is breaking off!",
            "The flagship is lost... All units, withdraw.");
        m.PhaseWeights = new[] { 0f, 0f, 0f, 2f, 0.5f };
        m.ClearBonus = 5000;
        m.EnemyName = "CARRIER GROUP";
        Debug.Log("[ACO] 함대전 페이즈 모듈 Phase_Fleet을 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 랜스 포대 페이즈(없으면 만든다 — Bake가 부른다). 5번째 페이즈의 보스 — 요새와 같은 가중치라 지형이 허락하면 반반으로 나온다.
    public static void EnsureRailgun(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseRailgun>(true) != null) { return; }
        ACO_PhaseRailgun m = Create<ACO_PhaseRailgun>(manager, "Phase_Railgun");
        Setup(m, "LANCE BATTERY", "BASE DESTROYED", 1, false,
            "Strategic railgun detected, and it is locked on our base! Bring air-to-ground ordnance!",
            "The Lance is down. All aircraft, good kill.",
            "The base is gone. All units, withdraw.");
        m.PhaseWeights = new[] { 0f, 0f, 0f, 0f, 3f };
        m.ClearBonus = 8000;
        m.EnemyName = "LANCE COMMAND";
        Debug.Log("[ACO] 랜스 포대 페이즈 모듈 Phase_Railgun을 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 레이저 탑 페이즈(6-331, 없으면 만든다 — Bake가 부른다). 5번째 페이즈의 보스 — 요새 · 랜스와 같은 가중치. 실패 조건 없음.
    public static void EnsureLaserTower(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseLaserTower>(true) != null) { return; }
        ACO_PhaseLaserTower m = Create<ACO_PhaseLaserTower>(manager, "Phase_LaserTower");
        Setup(m, "CALIBURN", "", 1, false,
            "Optical weapon tower detected. Its jammers are shielding the power grid. Take out the ECM vehicles first!",
            "The tower is down. All aircraft, outstanding work.",
            "We could not bring down the tower. All units, withdraw.");
        m.PhaseWeights = new[] { 0f, 0f, 0f, 0f, 3f };
        m.ClearBonus = 8000;
        m.EnemyName = "CALIBURN CONTROL";
        m.AllyName = "WINGMAN";
        m.SystemName = "TOWER FCS";
        ACO_VoiceLines.ApplyPhase(m);   // 음성(Caliburn/*) — 있는 것만
        Debug.Log("[ACO] 레이저 탑 페이즈 모듈 Phase_LaserTower를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 브레이킹 포인트 페이즈 가중치(1~5번째) — 사용자 "0, 0, 1, 3, 0.01".
    public static readonly float[] BreakingPointWeights = { 0f, 0f, 1f, 3f, 0.01f };

    /// 브레이킹 포인트(6-333 — 대규모 공중전, 일반 페이즈). 없으면 만든다(Setup Check · Bake).
    public static void EnsureBreakingPoint(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseBreakingPoint>(true) != null) { return; }
        ACO_PhaseBreakingPoint m = Create<ACO_PhaseBreakingPoint>(manager, "Phase_BreakingPoint");
        Setup(m, "BREAKING POINT", "", 2, false,   // 이동 시간 없음(호위 대상이 없어 더해지지 않았다)
            "Enemy is committing its entire air wing to this sector. Bleed them until they break.",
            "Airspace is ours. Their air wing is broken. Outstanding work.",
            "");
        m.PhaseWeights = BreakingPointWeights;
        m.EnemyName = "ENEMY AIR WING";
        m.AllyName = "WINGMAN";
        ACO_VoiceLines.ApplyPhase(m);   // 음성(BreakingPoint/*) — 있는 것만
        Debug.Log("[ACO] 브레이킹 포인트 페이즈 모듈 Phase_BreakingPoint를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 육상전함 페이즈(없으면 만든다 — Bake가 부른다). 5번째 페이즈의 보스 — 요새·랜스 포대와 같은 가중치. 도시가 있어야 나온다.
    public static void EnsureLandShip(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseLandShip>(true) != null) { return; }
        ACO_PrefabBuilder.EnsureLandShipPrograms();
        ACO_PhaseLandShip m = Create<ACO_PhaseLandShip>(manager, "Phase_LandShip");
        Setup(m, "LAND DREADNOUGHT", "CITY OVERRUN", 1, false, "", "", "");
        m.PhaseWeights = new[] { 0f, 0f, 0f, 0f, 3f };
        m.ClearBonus = 8000;
        m.EnemyName = "BATTLESHIP COMMAND";
        ApplyLandShipTexts(m);   // 이름·배너·성공/실패 글자·상황별 대사
        ACO_VoiceLines.ApplyPhase(m);
        Debug.Log("[ACO] 육상전함 페이즈 모듈 Phase_LandShip을 미션 관리자 아래에 만들었습니다.", m);
    }

    /// HYDRA 보스 페이즈(6-359 — 없으면 만든다, Setup Check · Bake). 4 · 5번째 페이즈 — 초음속 폭격기 2기의 항모 공격. 대함 미사일 풀 · 폭발은 모듈 아래.
    public static void EnsureHydra(ACO_MissionManager manager)
    {
        ACO_PhaseHydra m = manager.GetComponentInChildren<ACO_PhaseHydra>(true);
        if (m == null)
        {
            m = Create<ACO_PhaseHydra>(manager, "Phase_Hydra");
            Setup(m, "HYDRA", "CARRIER LOST", 1, false, "",   // 시작은 대사 표(SIT_START)가 말한다
                "The carrier is safe. Outstanding work, all aircraft.",
                "The carrier is lost... All units, withdraw.");
            m.PhaseWeights = new[] { 0f, 0f, 0f, 2f, 2f };
            m.ClearBonus = 10000;
            m.EnemyName = "HYDRA LEAD";
            m.AllyName = "CARRIER";
            ACO_VoiceLines.ApplyPhase(m);   // 음성(Hydra/*) — 있는 것만
            Debug.Log("[ACO] HYDRA 페이즈 모듈 Phase_Hydra를 미션 관리자 아래에 만들었습니다.", m);
        }
        ACO_PrefabBuilder.EnsureHydraModuleParts(m);
    }

    /// 잠수함 보스 페이즈(없으면 만든다 — Setup Check · Bake가 부른다, 6-202). 4·5번째 페이즈 — 모항 방어(SLCM) → 간헐 부상 → 완전 부상.
    public static void EnsureSubmarine(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseSubmarine>(true) != null) { return; }
        ACO_PrefabBuilder.EnsureSubmarinePrograms();
        ACO_PhaseSubmarine m = Create<ACO_PhaseSubmarine>(manager, "Phase_Submarine");
        Setup(m, "SUBMARINE - LEVIATHAN", "CARRIER LOST", 1, false, "", "", "");
        m.PhaseWeights = new[] { 0f, 0f, 0f, 2f, 2f };
        m.ClearBonus = 10000;
        ApplySubmarineTexts(m);
        Debug.Log("[ACO] 잠수함 페이즈 모듈 Phase_Submarine을 미션 관리자 아래에 만들었습니다.", m);
    }

    // 잠수함 대사 표(6-202, 2판 6-205, 3판 6-209 — 페이즈가 넘어갈 때 항모 함장의 명령 + 승무원의 "Aye aye", 4판 6-211 — 시작은 소나 접촉 · CAP 지시, 발사 경보는 첫 발사 때, 5판 6-217 — 무인기 사출, 6판 6-219 — 사출 대사는 AWACS만) — 영어 원문. 번역은 Localization/ACO_Strings.tsv(radio.phasesubmarine.*), 음성은 Audio/AWACSVoiceLines/Submarine/Submarine_L01~26.
    // 적 함장은 충각 단계부터 "항모 하나로 전쟁을 끝내 천만 명을 구한다"는 광기, 항모는 승조원 모두가 조종사를 믿고 버티는 목소리.
    private static readonly int[] SubmarineLineEvent =
    {
        ACO_PhaseSubmarine.SIT_START,
        ACO_PhaseSubmarine.SIT_FIRST_SALVO, ACO_PhaseSubmarine.SIT_FIRST_SALVO,
        ACO_PhaseSubmarine.SIT_SALVO,
        ACO_PhaseSubmarine.SIT_SPRINT,
        ACO_PhaseSubmarine.SIT_CARRIER_HIT,
        ACO_PhaseSubmarine.SIT_CARRIER_LOW,
        ACO_PhaseSubmarine.SIT_SLCM_OUT, ACO_PhaseSubmarine.SIT_SLCM_OUT, ACO_PhaseSubmarine.SIT_SLCM_OUT, ACO_PhaseSubmarine.SIT_SLCM_OUT,
        ACO_PhaseSubmarine.SIT_SONAR,
        ACO_PhaseSubmarine.SIT_SURFACE,
        ACO_PhaseSubmarine.SIT_REPAIR, ACO_PhaseSubmarine.SIT_REPAIR,
        ACO_PhaseSubmarine.SIT_DIVE,
        ACO_PhaseSubmarine.SIT_FINAL, ACO_PhaseSubmarine.SIT_FINAL, ACO_PhaseSubmarine.SIT_FINAL, ACO_PhaseSubmarine.SIT_FINAL,
        ACO_PhaseSubmarine.SIT_TORPEDO,
        ACO_PhaseSubmarine.SIT_SUNK, ACO_PhaseSubmarine.SIT_SUNK, ACO_PhaseSubmarine.SIT_SUNK,
        ACO_PhaseSubmarine.SIT_CARRIER_LOST,
        ACO_PhaseSubmarine.SIT_RAM_NEAR, ACO_PhaseSubmarine.SIT_RAM_NEAR, ACO_PhaseSubmarine.SIT_RAM_NEAR,
        ACO_PhaseSubmarine.SIT_RAM_HIT, ACO_PhaseSubmarine.SIT_RAM_HIT,
        ACO_PhaseSubmarine.SIT_RAM_REPAIR,
        ACO_PhaseSubmarine.SIT_DRONE_FIRST,
        ACO_PhaseSubmarine.SIT_DRONE,
        ACO_PhaseSubmarine.SIT_CRASH_DIVE,
    };
    private static readonly int[] SubmarineLineSpeaker =
    {
        ACO_PhaseBoss.SPEAKER_ENEMY,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_ALLY,
        ACO_PhaseBoss.SPEAKER_ALLY,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ALLY, ACO_PhaseBoss.SPEAKER_ALLY_CREW,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ALLY, ACO_PhaseBoss.SPEAKER_ALLY_CREW,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ALLY,
        ACO_PhaseBoss.SPEAKER_ALLY,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ALLY,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_ALLY,
        ACO_PhaseBoss.SPEAKER_ENEMY,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_AWACS,
        ACO_PhaseBoss.SPEAKER_ENEMY,
    };
    // 페이즈 시작 대사(StartText — 6-236). 음성은 Submarine_N05(ACO_VoiceLines가 StartClip에 넣는다).
    public const string SubmarineStartLine = "Sonar has a large submerged contact closing on the fleet! All aircraft, return to the carrier and fly CAP!";

    private static readonly string[] SubmarineLineText =
    {
        "Periscope depth. There she is... the carrier. Flood all tubes.",
        "All tubes, fire! Bury that carrier!",
        "Vampire, vampire! Cruise missiles launched from the sub, bearing {left}! Splash them before they reach the carrier!",
        "Vampire, vampire! Missiles inbound, bearing {left}!",
        "Missiles are pulling up for a terminal dive! Splash them before they come down on the carrier!",
        "We're hit! Damage control's on it. We'll hold. You just stop the next one!",
        "Hull integrity critical... but nobody's left their post. Every one of us is counting on you!",
        "Launch tubes are empty. Surface the boat. We finish this ourselves.",
        "Its missiles are spent. It has to come up to fight. Watch for the sonar marks!",
        "Missiles are done. Deck crew, clear the flight deck! Hangar, load ordnance for our pilots! We'll have a deck waiting for you. Go hunt that sub!",
        "Aye aye, sir! Clearing the deck, ordnance coming up!",
        "Sonar contact! It's surfacing inside the marked circle!",
        "The sub has surfaced! Hit it before it dives!",
        "Damaged mounts back online. Engage!",   // 6-209: 부상 때 3문만 수리 — "all mounts"를 뺐다
        "It repaired its guns while it was under. Watch yourselves!",
        "It's diving! Torpedo in the water, headed for the carrier!",
        "Blow all ballast! Ramming speed! One carrier, and this war ends tomorrow. Ten million lives saved, and all it costs is ours! This isn't suicide. It's salvation!",
        "It's going to ram the carrier! That captain's lost his mind. Sink it before it hits!",
        "It's coming straight for us. Damage control teams, stand by! Our pilots will stop it. Helm, hold course!",
        "Aye aye, sir! Holding course!",
        "Torpedoes in the water! Sink it before it fires again!",
        "No... so close... ten million people... they'll die because of you...!",
        "Leviathan is sinking! Splash the sub!",
        "It's down! The whole crew's cheering on the flight deck. Thank you, all of you!",
        "We're going under! Abandon ship!",
        "Do you see it? Peace, floating right there! History will remember us as saviors!",
        "Two kilometers to the carrier! Stop that sub!",
        "Nobody's running. We trust you!",
        "For the ten million—!",
        "Collision! It rammed us... we're going down!",
        "Fix those guns! Weld the hatches shut if you have to! Today we save ten million!",
        "The sub is launching drones! Watch your six!",   // 6-217: 부상 때 사출 무인기 — AWACS만(6-219: 적 "Drones away…"는 뺐다)
        "More drones from the sub!",
        "Critical damage! Emergency dive!",   // 2026-12-02 긴급 잠항(사용자 "임계 손상, 긴급 잠항하라!") — 적 함장, 음성 Submarine_N12
    };

    /// 잠수함 페이즈 이름 · 배너 · 성공/실패 글자 · 화자 이름과 상황별 대사 표를 넣는다(음성은 비운다 — 자막만).
    public static void ApplySubmarineTexts(ACO_PhaseSubmarine m)
    {
        m.PhaseName = "SUBMARINE - LEVIATHAN";
        m.Description = "DEFEND THE CARRIER FROM THE SUBMARINE";
        m.FailText = "CARRIER LOST";
        // 6-236: 등장 대사(소나 접촉 · 항모로 돌아와 CAP)를 페이즈 시작 대사로 — 예전엔 비워 두어 공통 기본 시작 대사가 먼저 나오고 표의 같은 뜻 대사가 이어졌다
        m.StartText = SubmarineStartLine;
        m.StartSpeaker = 0;   // AWACS
        m.SuccessText = "Leviathan confirmed destroyed. The carrier is safe. Outstanding work, all aircraft!";
        m.FailChatterText = "The carrier is lost... All aircraft, divert to the nearest airfield.";
        m.EnemyName = "LEVIATHAN";
        m.AllyName = "CARRIER";
        m.AllyCrewName = "CARRIER CREW";
        m.LineEvent = (int[])SubmarineLineEvent.Clone();
        m.LineSpeaker = (int[])SubmarineLineSpeaker.Clone();
        m.LineText = (string[])SubmarineLineText.Clone();
        m.LineClip = new AudioClip[SubmarineLineText.Length];
        m.StartClip = null;
        m.SuccessClip = null;
        m.FailClip = null;
        ACO_VoiceLines.ApplyPhase(m);   // 음성(Submarine/*) — 있는 것만
        EditorUtility.SetDirty(m);
    }

    /// Setup Check submarine-ram-20-1: 씬 잠수함 모듈의 완전 부상(충각 돌격) 시작을 선체 50% → 20%로(체력 6000 → 12000과 함께 — 6-205).
    public static void TuneSubmarineRam()
    {
        int n = 0;
        foreach (ACO_PhaseSubmarine m in Object.FindObjectsOfType<ACO_PhaseSubmarine>(true))
        {
            Undo.RecordObject(m, "ACO submarine ram ratio");
            m.FinalRatio = 0.2f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            EditorUtility.SetDirty(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            n++;
        }
        Debug.Log($"[ACO] 잠수함 모듈 {n}개: 충각 돌격을 선체 20%에서 시작합니다. 씬을 저장하세요.");
    }

    /// Setup Check submarine-ram-30-1(6-208): 씬 잠수함 모듈의 충각 돌격 시작을 선체 20 → 30%로.
    public static void TuneSubmarineRam30()
    {
        int n = 0;
        foreach (ACO_PhaseSubmarine m in Object.FindObjectsOfType<ACO_PhaseSubmarine>(true))
        {
            Undo.RecordObject(m, "ACO submarine ram ratio 30");
            m.FinalRatio = 0.3f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            EditorUtility.SetDirty(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            n++;
        }
        Debug.Log($"[ACO] 잠수함 모듈 {n}개: 충각 돌격을 선체 30%에서 시작합니다. 씬을 저장하세요.");
    }

    /// Setup Check submarine-cycle-2(6-207): 씬 잠수함 모듈 — 잠항 25 → 15초, 격침 뒤 다 가라앉은 다음 2초(최대 35초)에 성공.
    public static void TuneSubmarineCycle()
    {
        int n = 0;
        foreach (ACO_PhaseSubmarine m in Object.FindObjectsOfType<ACO_PhaseSubmarine>(true))
        {
            Undo.RecordObject(m, "ACO submarine cycle");
            m.SubmergedTime = 15f;
            m.SurfaceRepairCount = 3;
            m.ClearDelay = 2f;
            m.ClearMaxWait = 35f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            EditorUtility.SetDirty(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            n++;
        }
        Debug.Log($"[ACO] 잠수함 모듈 {n}개: 잠항 15초, 부상 수리 3문, 다 가라앉은 뒤 성공. 씬을 저장하세요.");
    }

    /// Setup Check submarine-torpedo-500-1(6-212): 씬 잠수함 모듈의 어뢰 속도 150 → 500m/s(초공동 어뢰 — 명중이 늦어 피해가 늦게 들어갔다).
    public static void TuneSubmarineTorpedo()
    {
        int n = 0;
        foreach (ACO_PhaseSubmarine m in Object.FindObjectsOfType<ACO_PhaseSubmarine>(true))
        {
            Undo.RecordObject(m, "ACO submarine torpedo speed");
            m.TorpedoSpeed = ACO_FxBuilder.TorpedoWakeSpeed;
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            EditorUtility.SetDirty(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            n++;
        }
        Debug.Log($"[ACO] 잠수함 모듈 {n}개: 어뢰 속도 {ACO_FxBuilder.TorpedoWakeSpeed}m/s. 씬을 저장하세요.");
    }

    /// Setup Check submarine-lines-2 · 3 · 4: 씬 잠수함 모듈의 대사 표를 지금 판(4판 6-211)으로 바꾸고 음성을 넣는다(손으로 고친 대사는 덮어쓴다).
    public static void TuneSubmarineTexts()
    {
        int n = 0;
        foreach (ACO_PhaseSubmarine m in Object.FindObjectsOfType<ACO_PhaseSubmarine>(true))
        {
            Undo.RecordObject(m, "ACO submarine lines");
            ApplySubmarineTexts(m);
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            n++;
        }
        Debug.Log($"[ACO] 잠수함 대사 표({SubmarineLineText.Length}줄)와 음성을 모듈 {n}개에 넣었습니다. 씬을 저장하세요.");
    }

    /// 분신 에이스 형제 페이즈(없으면 만든다). 3~5번째 페이즈의 공중 보스 — 슈퍼에이스 HEADS·TAILS 2기 편대, 실패 조건 없음.
    /// 예전 보너스 페이즈 모듈(Phase_Bonus_SuperAce)은 지우지 않고 끈다(보너스 후보가 없어지면 미션 끝 보너스가 나오지 않는다).
    public static void EnsureTwins(ACO_MissionManager manager)
    {
        ACO_PhaseTwins normal = null;
        foreach (ACO_PhaseTwins s in manager.GetComponentsInChildren<ACO_PhaseTwins>(true))
        {
            if (s.BonusOnly)
            {
                if (s.gameObject.activeSelf || s.Enabled)
                {
                    Undo.RecordObject(s.gameObject, "ACO disable bonus super ace");
                    Undo.RecordObject(s, "ACO disable bonus super ace");
                    s.Enabled = false;   // Bake는 꺼진 모듈도 모으므로 후보에서 빼는 값도 끈다
                    s.gameObject.SetActive(false);
                    EditorUtility.SetDirty(s);
                    EditorUtility.SetDirty(s.gameObject);
                    Debug.Log("[ACO] 예전 보너스 페이즈 모듈(슈퍼에이스)을 껐습니다 — 분신 에이스는 일반 페이즈로 나온다.", s);
                }
                continue;
            }
            normal = s;
        }
        if (normal != null) { return; }
        ACO_PhaseTwins m = Create<ACO_PhaseTwins>(manager, "Phase_Twins");
        Setup(m, ACO_PrefabTuning.TwinsPhaseName, "", 1, false,
            "Two bogeys in tight formation... They're aces, and they fly like brothers. Expect decoys. Make sure you're locking the real one!",
            "Both aces are down! Heads or tails, it doesn't matter now. Good work!",
            "");
        m.BonusOnly = false;
        m.PhaseWeights = new[] { 0f, 0f, 1f, 1f, 1f };
        m.ClearBonus = 12000;
        m.Aces = 2;
        ACO_VoiceLines.ApplyPhase(m);
        Finish(m);
        Debug.Log("[ACO] 분신 에이스 형제 페이즈 모듈 Phase_Twins를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// SHADE 편대 페이즈(없으면 만든다). 3~5번째 페이즈의 공중 보스 — 4기 편대(코브라·전방위 미사일·교차 플레어), 실패 조건 없음.
    public static void EnsureShade(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseShade>(true) != null) { return; }
        ACO_PhaseShade m = Create<ACO_PhaseShade>(manager, "Phase_Shade");
        Setup(m, "ACE SQUADRON - SHADE", "", 1, false,
            "Four bandits, tight diamond. Shade squadron... They'll stall right in front of you. Don't sit on their tails, and they can fire in any direction!",
            "Shade squadron is wiped out! Outstanding flying, all aircraft!",
            "");
        m.BonusOnly = false;
        m.PhaseWeights = new[] { 0f, 0f, 1f, 1f, 1f };
        m.ClearBonus = 14000;
        m.Aces = ACO_PrefabBuilder.ShadePoolSize;
        ACO_VoiceLines.ApplyPhase(m);
        Finish(m);
        Debug.Log("[ACO] SHADE 편대 페이즈 모듈 Phase_Shade를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 8294SQ 페이즈(6-382 — 없으면 만든다). 3 · 4번째 페이즈의 공중 보스 — IFF 위장 에이스 8기(아군인 척 다가와 공개, AWACS 통신 두절), 실패 조건 없음.
    /// 대사 흐름(사용자 2026-12-02): AWACS "아군기 공역 접근" → 8294SQ 아군 채널 합류(모듈 CheckInText) → 공개 때 AWACS가 전파 간섭을 알리다 간섭원을 말하기 전에 끊김 → 복구 뒤 "8294는 스파이였다 · 잘 버텨 줬다".
    public static void Ensure8294(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_Phase8294>(true) != null) { return; }
        ACO_Phase8294 m = Create<ACO_Phase8294>(manager, "Phase_8294");
        Setup(m, "ACE SQUADRON - 8294SQ", "", 1, false,
            "All aircraft, friendly aircraft approaching the airspace.",
            "...Link restored. All aircraft, do you read? 8294 were spies... Good work holding out.",
            "");
        m.BonusOnly = false;
        m.PhaseWeights = new[] { 0f, 0f, 1f, 1f, 0f };   // 3 · 4번째 페이즈만(사용자 2026-12-02)
        m.ClearBonus = 16000;
        m.Aces = ACO_PrefabBuilder.Pool8294;
        m.LinkLostClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ACO_Addon/Audio/Generated/ACO_Radio_Static_Loop.wav");
        Apply8294Texts(m);   // 화자 이름 · 색 · 대사 표 + 음성(8294SQ/* — 있으면, 끊김은 목소리 + 잡음으로 바꾼다)
        Finish(m);
        Debug.Log("[ACO] 8294SQ 페이즈 모듈 Phase_8294를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 8294SQ 대사 표(2026-12-02 — 다른 보스와 같은 형식으로 옮김, ACO_Phase8294.SIT_* 순서). 음성 8294SQ_CheckIn … _Down과 같은 순서.
    private static readonly int[] Sq8294LineEvent = { 0, 1, 2, 3, 4, 5, 6 };
    private static readonly int[] Sq8294LineSpeaker =
    {
        ACO_PhaseBoss.SPEAKER_ALLY, ACO_PhaseBoss.SPEAKER_ALLY, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_ENEMY,
        ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_ENEMY,
    };
    private static readonly string[] Sq8294LineText =
    {
        "AWACS, this is 8294 Squadron. We're here to support you. Joining up now.",
        "AWACS, we have the friendlies on radar. Closing in to join.",
        "8294, drop the act. Weapons free.",
        "Two years we flew your colors. You never once asked who we were.",
        "Half the squadron... They're better than the files said.",
        "Just me now. Then I'll make it count.",
        "For the homeland...",
    };

    /// 8294SQ 화자 이름 · 색과 대사 표를 넣고 음성을 채운다(손으로 고친 대사는 덮어쓴다). 위장 대사는 아군(8294SQ · 하늘색), 공개 뒤는 적(8294SQ · 빨강).
    public static void Apply8294Texts(ACO_Phase8294 m)
    {
        m.EnemyName = "8294SQ";
        m.EnemyColor = new Color(1f, 0.35f, 0.3f, 1f);
        m.AllyName = "8294SQ";
        m.AllyColor = new Color(0.5f, 0.8f, 1f, 1f);
        m.LineEvent = (int[])Sq8294LineEvent.Clone();
        m.LineSpeaker = (int[])Sq8294LineSpeaker.Clone();
        m.LineText = (string[])Sq8294LineText.Clone();
        m.LineClip = new AudioClip[Sq8294LineText.Length];
        ACO_VoiceLines.ApplyPhase(m);
        EditorUtility.SetDirty(m);
    }

    /// Setup Check 8294-lines-1: 씬 8294SQ 모듈의 대사를 표 형식으로(Apply8294Texts — 손으로 고친 대사는 덮어쓴다).
    public static void Tune8294Texts()
    {
        int n = 0;
        foreach (ACO_Phase8294 m in Object.FindObjectsOfType<ACO_Phase8294>(true))
        {
            Undo.RecordObject(m, "ACO 8294 lines");
            Apply8294Texts(m);
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
            n++;
        }
        Debug.Log($"[ACO] 8294SQ 대사 표({Sq8294LineText.Length}줄)와 음성을 모듈 {n}개에 넣었습니다. 씬을 저장하세요.");
    }

    /// 레이저 에이스 페이즈(없으면 만든다). 4·5번째 페이즈의 공중 보스(단독 에이스 — 2단계에 탄도미사일). 사일로 연출(IcbmSite)이 없으면 만든다.
    public static void EnsureBorderless(ACO_MissionManager manager)
    {
        ACO_PhaseBorderless m = manager.GetComponentInChildren<ACO_PhaseBorderless>(true);
        if (m == null)
        {
            m = Create<ACO_PhaseBorderless>(manager, "Phase_Borderless");
            Setup(m, "ACE - {ACE}", "BASE DESTROYED", 1, false,
                "All aircraft. A single enemy ace is inbound. Something about that aircraft is not right. Engage with caution.",
                "The ace is down and the missile is gone. Outstanding work, all aircraft!",
                "The missile hit the base... All units, withdraw.");
            m.PhaseWeights = new[] { 0f, 0f, 0f, 2f, 2f };
            m.ClearBonus = 10000;
            m.EnemyName = "BORDERLESS";
            ACO_VoiceLines.ApplyPhase(m);
            Debug.Log("[ACO] 레이저 에이스 페이즈 모듈 Phase_Borderless를 미션 관리자 아래에 만들었습니다.", m);
        }
        if (!SiteComplete(m))
        {
            ACO_IcbmSite site = ACO_PrefabBuilder.BuildIcbmSite(m.transform);   // 예전(빈 껍데기 포함) IcbmSite 자식은 지우고 새로
            if (site != null)
            {
                Undo.RecordObject(m, "ACO ICBM site");
                site.Phase = m;
                m.Site = site;
                ACO_SyncModeFixer.FixHierarchy(m.gameObject, false);
                EditorUtility.SetDirty(m);
            }
        }
    }

    /// UAV 에이스 LUNA 페이즈(없으면 만든다). 4·5번째 페이즈의 공중 보스(도시 유도 — 궤도 폭격). 궤도 폭격 연출(OrbitalStrike)이 없거나 비었으면 만든다.
    public static void EnsureLuna(ACO_MissionManager manager)
    {
        ACO_PhaseLuna m = manager.GetComponentInChildren<ACO_PhaseLuna>(true);
        if (m == null)
        {
            m = Create<ACO_PhaseLuna>(manager, "Phase_Luna");
            Setup(m, "ACE - {ACE}", "CITY DESTROYED", 1, false,
                "All aircraft. An enemy ace is circling over the city, and she is painting it with a laser. Something is coming down from orbit. Stop her!",
                "The strike missed the city! Outstanding work, all aircraft!",
                "The city has been hit... All units, withdraw.");
            m.PhaseWeights = new[] { 0f, 0f, 0f, 2f, 2f };
            m.ClearBonus = 12000;
            m.EnemyName = "LUNA";
            m.EnemyColor = new Color(0.72f, 0.82f, 1f, 1f);
            ACO_VoiceLines.ApplyPhase(m);
            Debug.Log("[ACO] LUNA 페이즈 모듈 Phase_Luna를 미션 관리자 아래에 만들었습니다.", m);
        }
        if (!StrikeComplete(m))
        {
            ACO_OrbitalStrike strike = ACO_PrefabBuilder.BuildOrbitalStrike(m.transform);
            if (strike != null)
            {
                Undo.RecordObject(m, "ACO orbital strike");
                strike.Phase = m;
                m.Strike = strike;
                ACO_SyncModeFixer.FixHierarchy(m.gameObject, false);
                EditorUtility.SetDirty(m);
            }
        }
    }

    /// 태양 에이스 MR. S 페이즈(없으면 만든다). 4·5번째 페이즈의 공중 보스(단독). AWACS 등장 설명은 시작 대사.
    public static void EnsureMrS(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseMrS>(true) != null) { return; }
        ACO_PhaseMrS m = Create<ACO_PhaseMrS>(manager, "Phase_MrS");
        Setup(m, "ACE - {ACE}", "", 1, false,
            "New contact, single bandit, unknown type! He's coming out of the sun. Watch your missiles!",
            "The enemy ace is down! Outstanding flying, all aircraft!",
            "");
        m.BonusOnly = false;
        m.PhaseWeights = new[] { 0f, 0f, 0f, 2f, 2f };
        m.ClearBonus = 12000;
        ACO_VoiceLines.ApplyPhase(m);
        Debug.Log("[ACO] MR. S 페이즈 모듈 Phase_MrS를 미션 관리자 아래에 만들었습니다.", m);
    }

    /// 시가지 정밀 타격 페이즈(6-270, 없으면 만든다): 도시 차량 사이에 숨은 적 지휘 차량 — 2페이즈부터.
    public static void EnsurePrecision(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhasePrecision>(true) != null) { return; }
        ACO_PhasePrecision m = Create<ACO_PhasePrecision>(manager, "Phase_Precision");
        Setup(m, "URBAN STRIKE", "TOO MANY CIVILIAN CASUALTIES", 2, false,
            "Enemy command vehicles are hiding in the city among civilian traffic. Fly low and get eyes on before you shoot.",
            "All hostile vehicles are down. Clean work, all aircraft.",
            "Too many civilian casualties. We're calling off the operation. All aircraft, return to base.");
        m.ClearBonus = 1500;
        ACO_VoiceLines.ApplyPhase(m);   // 음성(Precision/*)
        Debug.Log("[ACO] 시가지 정밀 타격 페이즈 모듈 Phase_Precision을 미션 관리자 아래에 만들었습니다. 유닛 풀에 NPC_CityVehicle 20대가 필요합니다(Setup Check).", m);
    }

    /// 터널 은신 발사대 페이즈(6-271, 없으면 만든다): 터널 랜드마크가 있는 지형 — 2페이즈부터. 성공 · 실패 대사는 시한 표적과 같다.
    public static void EnsureTunnelPhase(ACO_MissionManager manager)
    {
        if (manager.GetComponentInChildren<ACO_PhaseTunnel>(true) != null) { return; }
        ACO_PhaseTunnel m = Create<ACO_PhaseTunnel>(manager, "Phase_Tunnel");
        Setup(m, "TUNNEL HIDEOUT", "MISSILE LAUNCHED", 2, false,
            "Enemy TELs are hiding inside the tunnel. They'll roll out one at a time. Don't let them launch!",
            "All launchers destroyed. Threat eliminated. Outstanding work, pilots!",
            "Intercept failed. The warhead is on its way. God help them.");
        m.ClearBonus = 1500;
        ACO_VoiceLines.ApplyPhase(m);
        Debug.Log("[ACO] 터널 은신 발사대 페이즈 모듈 Phase_Tunnel을 미션 관리자 아래에 만들었습니다. 지형에 터널이 있고 유닛 풀에 TEL 3대가 있어야 나옵니다.", m);
    }

    /// 궤도 폭격 연출이 온전한가(빛줄기·대폭발이 있다).
    public static bool StrikeComplete(ACO_PhaseLuna m)
    {
        ACO_OrbitalStrike s = m != null ? m.Strike : null;
        return s != null && s.Streak != null && s.Blast != null;
    }

    /// 사일로 연출이 온전한가 — 연결만 있고 자식(사일로·미사일·연기)이 빠진 빈 껍데기(실행 취소 뒤 등)도 다시 만들어야 한다.
    public static bool SiteComplete(ACO_PhaseBorderless m)
    {
        ACO_IcbmSite s = m != null ? m.Site : null;
        return s != null && s.SiloRoot != null && s.Missile != null && s.Trail != null && s.LaunchSmoke != null;
    }

    // 육상전함 글자·대사(새 모듈과 Setup Check landship-lines-1이 같이 쓴다)
    private static readonly int[] LandShipLineEvent = { ACO_PhaseLandShip.SIT_SPAWN, ACO_PhaseLandShip.SIT_SPAWN, ACO_PhaseLandShip.SIT_SKIRT_DOWN, ACO_PhaseLandShip.SIT_TRACK_HALF, ACO_PhaseLandShip.SIT_TRACK_HALF, ACO_PhaseLandShip.SIT_VENT_OPEN, ACO_PhaseLandShip.SIT_VENT_OPEN, ACO_PhaseLandShip.SIT_VENT_HALF, ACO_PhaseLandShip.SIT_CORE_OPEN, ACO_PhaseLandShip.SIT_CORE_OPEN, ACO_PhaseLandShip.SIT_CORE_HALF, ACO_PhaseLandShip.SIT_CORE_HALF, ACO_PhaseLandShip.SIT_CITY_FAR, ACO_PhaseLandShip.SIT_CITY_NEAR, ACO_PhaseLandShip.SIT_CITY_LAST, ACO_PhaseLandShip.SIT_CITY_LAST, ACO_PhaseLandShip.SIT_CORE_DOWN, ACO_PhaseLandShip.SIT_CORE_DOWN, ACO_PhaseLandShip.SIT_CITY_HIT, ACO_PhaseLandShip.SIT_CITY_HIT, ACO_PhaseLandShip.SIT_REPAIR, ACO_PhaseLandShip.SIT_REPAIR };
    private static readonly int[] LandShipLineSpeaker = { ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS, ACO_PhaseBoss.SPEAKER_ENEMY, ACO_PhaseBoss.SPEAKER_AWACS };
    private static readonly string[] LandShipLineText =
    {
        "All batteries, open fire. Grind a path to the city.",
        "A land battleship is moving on the city! Strip its armor plates, then go for the tracks!",
        "Armor plate down! The track behind it is exposed!",
        "Half our tracks are gone! Keep moving, full power to the rest!",
        "Half its tracks are destroyed! It is losing speed. {left} tracks left!",
        "Exhaust ducts exposed! Seal them, now!",
        "Those glowing vents behind the tracks are its weak point. Destroy them!",
        "Half its exhaust vents are gone! Keep at it!",
        "Reactor overheating! Open the core shutters!",
        "The shutters on top are open! The core is exposed, hit it with everything you have!",
        "Core integrity at fifty percent! Hold together!",
        "The core is failing! Keep hitting it!",
        "Three kilometers to the city!",
        "It is almost at the city limits! Stop it now!",
        "Nothing can stop us now!",
        "Five hundred meters! Bring it down!",
        "The reactor... it is going critical!",
        "Core destroyed! The battleship is going up!",
        "We have reached the city. Commence bombardment.",
        "It is inside the city... It is shelling the city!",
        "Damage control, bring the batteries back online!",
        "Some of its guns are back online. Watch yourselves!",
    };

    /// 육상전함 페이즈 이름·배너·성공/실패 글자와 상황별 대사 표를 넣는다(음성은 비운다 — 자막만).
    public static void ApplyLandShipTexts(ACO_PhaseLandShip m)
    {
        m.PhaseName = "LAND DREADNOUGHT";
        m.Description = "STOP THE LAND BATTLESHIP BEFORE IT REACHES THE CITY";
        m.FailText = "CITY OVERRUN";
        m.StartText = "An enemy land battleship is advancing on the city. Strip its armor, cut its tracks and kill the reactor before it arrives!";
        m.SuccessText = "Reactor destroyed! The land battleship is finished. Outstanding work, all aircraft!";
        m.FailChatterText = "The city has fallen... All units, withdraw.";
        m.LineEvent = (int[])LandShipLineEvent.Clone();
        m.LineSpeaker = (int[])LandShipLineSpeaker.Clone();
        m.LineText = (string[])LandShipLineText.Clone();
        m.LineClip = new AudioClip[LandShipLineText.Length];
        EditorUtility.SetDirty(m);
    }

    /// Setup Check: 씬의 육상전함 모듈 글자·대사를 새 표로 바꾼다(손으로 고친 대사도 덮어쓴다).
    public static void TuneLandShipTexts()
    {
        foreach (ACO_PhaseLandShip m in Object.FindObjectsOfType<ACO_PhaseLandShip>(true))
        {
            Undo.RecordObject(m, "ACO land ship lines");
            ApplyLandShipTexts(m);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
        }
        Debug.Log("[ACO] 육상전함 페이즈 글자와 대사를 바꿨습니다. 씬을 저장하세요.");
    }

    /// 모듈 이름별 페이즈 가중치 기본값(1~5). 뒤로 갈수록 어려운 임무 — 4는 함대전, 5는 공중 요새 위주.
    private static readonly string[] WeightNames = { "Phase_Strike", "Phase_SEAD", "Phase_AirSuperiority", "Phase_ScoreAttack", "Phase_TimeSensitive", "Phase_Escort", "Phase_Convoy", "Phase_Amphibious", "Phase_Intercept", "Phase_AceSquadron" };
    private static readonly float[][] WeightValues =
    {
        new[] { 3f, 2f, 0.5f, 0.2f, 0.1f },
        new[] { 2f, 2f, 0.5f, 0.2f, 0.1f },
        new[] { 3f, 2f, 0.5f, 0.2f, 0.1f },
        new[] { 0f, 2f, 1f, 0.2f, 0.1f },
        new[] { 0f, 2f, 1.5f, 0.3f, 0.1f },
        new[] { 0f, 2f, 2f, 0.3f, 0.1f },
        new[] { 0f, 0.5f, 3f, 0.5f, 0.1f },
        new[] { 0f, 0f, 3f, 0.5f, 0.1f },
        new[] { 0f, 0.5f, 2f, 0.5f, 0.1f },
        new[] { 0f, 0f, 2f, 1f, 0.3f },
    };

    /// 보스 모듈이 빠졌는가(요새·함대전·랜스 포대).
    public static List<string> MissingBossModules(ACO_MissionManager manager)
    {
        var missing = new List<string>();
        if (manager.GetComponentInChildren<ACO_PhaseFortress>(true) == null) { missing.Add("Phase_Fortress"); }
        if (manager.GetComponentInChildren<ACO_PhaseFleet>(true) == null) { missing.Add("Phase_Fleet"); }
        if (manager.GetComponentInChildren<ACO_PhaseRailgun>(true) == null) { missing.Add("Phase_Railgun"); }
        if (manager.GetComponentInChildren<ACO_PhaseLaserTower>(true) == null) { missing.Add("Phase_LaserTower"); }
        if (manager.GetComponentInChildren<ACO_PhaseBreakingPoint>(true) == null) { missing.Add("Phase_BreakingPoint"); }
        if (manager.GetComponentInChildren<ACO_PhaseLandShip>(true) == null) { missing.Add("Phase_LandShip"); }
        ACO_PhaseBorderless laser = manager.GetComponentInChildren<ACO_PhaseBorderless>(true);
        if (laser == null || !SiteComplete(laser)) { missing.Add("Phase_Borderless"); }
        bool twins = false, oldBonus = false;
        foreach (ACO_PhaseTwins s in manager.GetComponentsInChildren<ACO_PhaseTwins>(true))
        {
            if (!s.BonusOnly) { twins = true; }
            else if (s.gameObject.activeSelf || s.Enabled) { oldBonus = true; }
        }
        if (!twins || oldBonus) { missing.Add("Phase_Twins"); }
        if (manager.GetComponentInChildren<ACO_PhaseShade>(true) == null) { missing.Add("Phase_Shade"); }
        ACO_PhaseLuna luna = manager.GetComponentInChildren<ACO_PhaseLuna>(true);
        if (luna == null || !StrikeComplete(luna)) { missing.Add("Phase_Luna"); }
        if (manager.GetComponentInChildren<ACO_PhaseMrS>(true) == null) { missing.Add("Phase_MrS"); }
        if (manager.GetComponentInChildren<ACO_Phase8294>(true) == null) { missing.Add("Phase_8294"); }
        if (manager.GetComponentInChildren<ACO_PhaseSubmarine>(true) == null) { missing.Add("Phase_Submarine"); }
        if (manager.GetComponentInChildren<ACO_PhasePrecision>(true) == null) { missing.Add("Phase_Precision"); }
        if (manager.GetComponentInChildren<ACO_PhaseTunnel>(true) == null) { missing.Add("Phase_Tunnel"); }
        return missing;
    }

    /// 가중치가 비어 있어 기본값을 받을 모듈 수.
    public static int CountEmptyWeights(ACO_MissionManager manager)
    {
        int n = 0;
        foreach (ACO_PhaseModule m in manager.GetComponentsInChildren<ACO_PhaseModule>(true))
        {
            if (System.Array.IndexOf(WeightNames, m.gameObject.name) >= 0 && !m.BonusOnly && (m.PhaseWeights == null || m.PhaseWeights.Length == 0)) { n++; }
        }
        return n;
    }

    /// Setup Check [고치기]: 빠진 보스 모듈을 넣고 빈 가중치를 채운다.
    public static void AddBossModules(ACO_MissionManager manager)
    {
        EnsureFortress(manager);
        EnsureFleet(manager);
        EnsureRailgun(manager);
        EnsureLaserTower(manager);
        EnsureBreakingPoint(manager);
        EnsureLandShip(manager);
        EnsureBorderless(manager);
        EnsureTwins(manager);
        EnsureShade(manager);
        EnsureLuna(manager);
        EnsureMrS(manager);
        Ensure8294(manager);
        EnsureSubmarine(manager);
        EnsureHydra(manager);
        EnsurePrecision(manager);
        EnsureTunnelPhase(manager);
        ApplyDefaultWeights(manager);
    }

    /// 페이즈 가중치가 비어 있는 기본 모듈에 기본값을 넣는다(Bake가 부른다 — 직접 넣은 값은 건드리지 않는다).
    public static void ApplyDefaultWeights(ACO_MissionManager manager)
    {
        int applied = 0;
        foreach (ACO_PhaseModule m in manager.GetComponentsInChildren<ACO_PhaseModule>(true))
        {
            int k = System.Array.IndexOf(WeightNames, m.gameObject.name);
            if (k < 0 || m.BonusOnly || (m.PhaseWeights != null && m.PhaseWeights.Length > 0)) { continue; }
            m.PhaseWeights = (float[])WeightValues[k].Clone();
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            EditorUtility.SetDirty(m);
            applied++;
        }
        if (applied > 0) { Debug.Log($"[ACO] 페이즈 가중치 기본값을 모듈 {applied}개에 넣었습니다(ACO → Missions → Phase Weights)."); }
    }

    private static ACO_MissionManager FindManager()
    {
        ACO_MissionManager manager = Object.FindObjectOfType<ACO_MissionManager>(true);
        if (manager == null) { EditorUtility.DisplayDialog("ACO", "씬에 미션 관리자(ACO_MissionManager)가 없습니다.", "확인"); }
        return manager;
    }

    private static bool HasChild(ACO_MissionManager mgr, string name)
    {
        foreach (ACO_PhaseModule m in mgr.GetComponentsInChildren<ACO_PhaseModule>(true)) { if (m.gameObject.name == name) { return true; } }
        return false;
    }

    private static T Create<T>(ACO_MissionManager manager, string name) where T : ACO_PhaseModule
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "ACO phase module");
        go.transform.SetParent(manager.transform, false);
        T m = UdonSharpUndo.AddComponent<T>(go);
        m.Manager = manager;
        m.Generator = manager.Generator;
        return m;
    }

    /// 공통 값: 이름·실패 글자, 최소 페이즈, 이동 시간 보너스, 무전 대사(시작·성공·실패 — 실패는 이 페이즈로 미션이 끝났을 때, 보너스면 물러났을 때).
    private static void Setup(ACO_PhaseModule m, string name, string failText, int minPhase, bool travelTime, string start, string success, string fail)
    {
        m.PhaseName = name;
        m.Description = "";   // 비우면 모듈이 기본 안내를 만든다(목표 수·보스 이름이 들어간다)
        if (failText.Length > 0) { m.FailText = failText; }
        m.MinPhase = Mathf.Max(minPhase, 1);
        m.Weight = 1f;
        m.GrantTravelTime = travelTime;
        m.StartText = start;
        m.SuccessText = success;
        m.FailChatterText = fail;
        Finish(m);
    }

    private static void Finish(ACO_PhaseModule m)
    {
        ACO_SyncModeFixer.FixHierarchy(m.gameObject, false);
        EditorUtility.SetDirty(m);
    }
}
