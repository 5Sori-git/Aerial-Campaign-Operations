using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using SaccFlightAndVehicles;
using ACO;

/// 특수무장 카탈로그: 무장 정의 프리팹(ACO_SpecialWeaponDef, Assets/ACO_Addon/SpecialWeapons) → 격납고 목록 + 기체 모듈.
///  - 예제(4AAM, UGB, LGB, RKT, LGR, 4AGM, LAGM, LASM, SCM, MMP, SASM, LAAM, QAAM, HVAA, HPAA, FLAK, CCAA, ADAM, ECM —값은 F/A-18 설정 기준, 미사일 모델 포함): 프리팹 생성 창의 "플레이어 특수무장"(폭탄·로켓 탄체와 함께 — 있는 예제도 다시 만든다).
///    메뉴 ACO → Weapons → Add Missing Special Weapon Examples는 없는 예제만 만든다(손본 예제는 그대로). 기체 셋업은 카탈로그가 비어 있으면 없는 것만 만든다.
///  - 격납고 목록: Bake마다 정의를 격납고(ACO_Loadout) 목록에 맞춘다(없는 ID는 끝에 더하고, 이름·설명·가격·아이콘은 정의 값).
///  - 기체 모듈: 기체 셋업(ACO_PlayerMissileSetup)과 셋업 검사 [고치기]가 특수무장 슬롯에 같은 ID 모듈이 없으면 정의의 모듈을 복제해 넣고
///    기체에 묶인 칸(발사 지점·소리·잔탄 글자·HUD 막대)을 채운다. 예전 SAV 폭탄/로켓 모듈(같은 ID)은 ACO 모듈로 바꾼다.
/// 새 무장: 예제 프리팹을 복제(Ctrl+D) → 루트의 Id/이름/설명/가격/아이콘, 자식 Module의 성능 값을 바꾼다 → 셋업 검사 [고치기](또는 기체 셋업).
public static class ACO_SpecialWeaponCatalog
{
    public const string Folder = "Assets/ACO_Addon/SpecialWeapons";

    private struct Example
    {
        public string Id, Name, Desc, Icon, Projectile;
        public int Price, Order;
        public int Prestige;   // 0 = 일반 무장, n = 프레스티지 n 이상이면 열림(사지 않는다)
        public System.Action<ACO_DFUNC_Missile> Preset;
        public bool Ccip;
    }

    // 미사일 모델(탄 프리팹). 없으면 비워 둔다 → 설치할 때 그 기체의 일반 미사일 모델을 쓴다.
    private const string P = "Assets/ACO_Addon/Prefabs/";

    // 격납고 설명(6-151 — 부제 \n 한두 문장, 브리핑식, 정확한 수치는 쓰지 않는다). 정의를 새로 만들 때와 Setup Check hangar-texts-1이 쓴다
    private static readonly System.Collections.Generic.Dictionary<string, string> Descriptions = new System.Collections.Generic.Dictionary<string, string>
    {
        { "4AAM", "MULTI-TARGET AAM\nLOCKS UP TO FOUR AIRCRAFT AT ONCE AND FIRES ONE MISSILE AT EACH. LONGER LOCK RANGE THAN STANDARD MISSILES." },
        { "UGB", "UNGUIDED BOMB\nFREE-FALL BOMBS. AIM WITH THE CCIP PIPPER. THE WIDEST BLAST OF ANY BOMB." },
        { "RKT", "ROCKET LAUNCHER\nUNGUIDED ROCKETS FOR GROUND TARGETS. HOLD TO FIRE - UP TO 8 ROCKETS LOADED AT A TIME." },
        { "LGB", "LASER-GUIDED BOMB\nLOCK A GROUND TARGET AND RELEASE - THE BOMB STEERS ONTO IT. NARROW BLAST, BUT THE HARDEST-HITTING SINGLE BOMB." },
        { "LGR", "LASER-GUIDED ROCKETS\nLOCKED ROCKETS CORRECT IN FLIGHT ONTO THE TARGET. RELIABLE HITS, BUT FEWER ROCKETS AND A SLOWER RELOAD." },
        { "4AGM", "MULTI-TARGET AGM\nLOCKS UP TO FOUR GROUND TARGETS AND FIRES ONE MISSILE AT EACH." },
        { "LAGM", "LONG-RANGE AGM\nHEAVY MISSILE THAT HITS GROUND TARGETS FROM OUTSIDE THEIR AIR DEFENSE RANGE. NARROW, SLOW LOCK." },
        { "LASM", "LONG-RANGE ANTI-SHIP MISSILE\nSEA-SKIMS INTO SHIPS AT HIGH SPEED WITH A HEAVY WARHEAD. SHIP CIWS CANNOT STOP IT." },
        { "SCM", "STAND-OFF CLUSTER MISSILE\nOPENS ABOVE THE TARGET AND SCATTERS BOMBLETS OVER A WIDE AREA. FEW ROUNDS, LONG RELOAD." },
        { "MMP", "MICRO-MISSILE POD\nLOCKS UP TO EIGHT AIR OR GROUND TARGETS AND SPLITS 16 MICRO-MISSILES BETWEEN THEM. LIGHT WARHEADS, SHORT REACH." },
        { "RGP", "RAIL GUN POD\nHYPERSONIC SLUG THAT HITS HARD AT VERY LONG RANGE. A NARROW INSTANT LOCK AIMS IT. LONG CHARGE BETWEEN SHOTS." },
        { "RGPD", "DUAL RAIL GUN POD (PRESTIGE ★I)\nTWO RAIL GUNS, ONE ON EACH WING, FIRE IN TURN. SAME HIT AS THE RAIL GUN POD WITH MORE SLUGS. NOT FOR SALE - UNLOCKS WITH PRESTIGE." },
        { "MSMC", "MULTI-PURPOSE SATURATION MISSILE CANISTER (PRESTIGE ★II)\nLOCKS UP TO EIGHT AIR OR GROUND TARGETS AND SPLITS 16 MISSILES BETWEEN THEM - HEAVIER WARHEADS AND 1.5X THE AMMO OF THE MICRO-MISSILE POD. NOT FOR SALE - UNLOCKS WITH PRESTIGE." },
        { "FLAK", "PROXIMITY-FUSED ROCKETS\nHOLD TO FIRE UNGUIDED ROCKETS THAT BURST NEAR ANY ENEMY AIRCRAFT." },
        { "SASM", "AERIAL SUPPRESSION AAM\nA VERY WIDE PROXIMITY FUSE - EVEN A MISSILE THAT SLIPS PAST STILL BURSTS AND DAMAGES. SHORT LOCK RANGE." },
        { "LAAM", "LONG-RANGE AAM\nLOCKS AIRCRAFT FROM BEYOND VISUAL RANGE. SLOW OFF THE RAIL, BUT THE FASTEST OF ALL AT LONG RANGE. SLOW LOCK." },
        { "QAAM", "QUICK MANEUVER AAM\nWIDE, FAST LOCK AND EXTREME TURN RATE FOR CLOSE DOGFIGHTS. SHORT RANGE." },
        { "HVAA", "HIGH-VELOCITY AAM\nHITS TOP SPEED RIGHT OFF THE RAIL - THE QUICKEST TO REACH CLOSE TARGETS. TURNS WIDE." },
        { "CCAA", "COUNTER-COUNTERMEASURE AAM\nIGNORES FLARES AND DECOYS - THE ACE HUNTER. NARROW LOCK, LONG RELOAD." },
        { "HPAA", "HIGH-POWER AAM\nHEAVY WARHEAD THAT HITS FAR HARDER THAN OTHER AAMS, WITH A WIDER BLAST AS A BONUS. LONG RELOAD." },
        { "ADAM", "AREA DENIAL AIR MUNITION\nDROPS, THEN HUNTS THE NEAREST AIRCRAFT. HUGE BLAST, FEW ROUNDS." },
        { "ECM", "ELECTRONIC WARFARE POD\nBRIEFLY JAMS THE AREA AROUND YOU. BREAKS ENEMY LOCKS AND MISSILES, THROWS OFF AA GUNS." },
        { "TLPD", "DUAL TACTICAL LASER POD (PRESTIGE ★III)\nTWO LASER PODS FIRE TWO BEAMS AT ONCE. EACH BEAM SNAPS TO ITS OWN TARGET NEAR YOUR NOSE - OR BOTH ON ONE. 1.5X THE CHARGES OF THE LASER POD. NOT FOR SALE - UNLOCKS WITH PRESTIGE." },
        { "ESM", "ELECTRONIC SUPPORT POD\nDOES NOT JAM. WHILE IT IS ON, EVERY FRIENDLY PLAYER INSIDE ITS 5 KM ZONE GETS SUPPORT: ENEMY JAMMING HAS NO EFFECT, MISSILES TURN 50% HARDER WITH 15% WIDER SEEKERS, AND WEAPONS RELOAD TWICE AS FAST." },
        { "AEWS", "ADVANCED ELECTRONIC WARFARE SYSTEM (PRESTIGE ★IV)\nJAMS LIKE THE ECM POD, AND WHILE IT IS ON, EVERY FRIENDLY PLAYER INSIDE ITS 5 KM ZONE GETS SUPPORT: ENEMY JAMMING HAS NO EFFECT, MISSILES TURN 50% HARDER WITH 15% WIDER SEEKERS, AND WEAPONS RELOAD TWICE AS FAST. NOT FOR SALE - UNLOCKS WITH PRESTIGE." },
        { "GPOD", "GUN POD\nTWO GUN PODS FIRE ALONG WITH YOUR NOSE GUN - NO NEED TO SELECT THEM ON THE DIAL. SAME ROUNDS, DAMAGE AND AMMO AS THE GUN, AND GUN UPGRADES APPLY." },
        { "TLP", "TACTICAL LASER POD\nFIRES A BEAM STRAIGHT AHEAD FOR A FEW SECONDS. KEEP IT ON AIR OR GROUND TARGETS - IT SNAPS TO A TARGET RIGHT ON YOUR NOSE. NO INTERCEPTION, NO DECOYS." },
    };

    public static string DescriptionFor(string id, string fallback) { return Descriptions.TryGetValue(id, out string d) ? d : fallback; }

    /// Setup Check hangar-texts-1: 무장 정의 프리팹의 설명을 새 문구로(정의에 없는 ID는 그대로). 고친 뒤 Bake(격납고 목록이 따라간다).
    public static void RewriteDescriptions()
    {
        int n = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ACO_SpecialWeaponDef d = root.GetComponent<ACO_SpecialWeaponDef>();
                if (d == null || !Descriptions.TryGetValue(d.Id, out string text) || d.Description == text) { continue; }
                d.Description = text;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                n++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Debug.Log($"[ACO] 특수무장 설명: 정의 {n}개를 새 문구로 바꿨습니다. Bake 하세요.");
    }

    private static Example[] Examples()
    {
        return new[]
        {
            new Example { Id = "4AAM", Name = "4AAM", Order = 10, Price = 6000, Icon = "weapon_4aam", Preset = ACO_PlayerMissileSetup.Apply4AAMPreset,
                Projectile = P + "ACO_Missile_MRAAM.prefab", Desc = "MULTI-TARGET AAM\nLOCKS UP TO 4 AIR TARGETS - ONE MISSILE EACH" },
            new Example { Id = "UGB", Name = "UGB", Order = 20, Price = 8000, Icon = "weapon_ugb", Preset = ApplyUGB,
                Projectile = P + "ACO_Bomb.prefab", Ccip = true, Desc = "UNGUIDED BOMB\nFREE-FALL BOMBS FOR GROUND TARGETS" },
            new Example { Id = "RKT", Name = "RKT", Order = 30, Price = 8000, Icon = "weapon_rkt", Preset = ACO_PlayerMissileSetup.ApplyRocketPreset,
                Projectile = P + "ACO_Rocket.prefab", Desc = "ROCKET LAUNCHER\nUNGUIDED ROCKETS FOR GROUND TARGETS" },
            new Example { Id = "LGB", Name = "LGB", Order = 110, Price = 11000, Icon = "weapon_lgb", Preset = ApplyLGB,
                Projectile = P + "ACO_Bomb.prefab", Ccip = true, Desc = "LASER-GUIDED BOMB\nLOCK A GROUND TARGET AND DROP - STEERS ONTO IT, TIGHTER BLAST" },
            new Example { Id = "LGR", Name = "LGR", Order = 120, Price = 11000, Icon = "weapon_lgr", Preset = ApplyLGR,
                Projectile = P + "ACO_Rocket.prefab", Desc = "LASER-GUIDED ROCKETS\nLOCKED ROCKETS STEER ONTO THE TARGET - SLOWER RELOAD" },
            new Example { Id = "4AGM", Name = "4AGM", Order = 40, Price = 9000, Icon = "weapon_4agm", Preset = Apply4AGM,
                Projectile = P + "ACO_Missile_AGM.prefab", Desc = "MULTI-TARGET AGM\nLOCKS UP TO 4 GROUND TARGETS - ONE MISSILE EACH" },
            new Example { Id = "LAGM", Name = "LAGM", Order = 50, Price = 10000, Icon = "weapon_lagm", Preset = ApplyLAGM,
                Projectile = P + "ACO_Missile_LAGM.prefab", Desc = "LONG-RANGE AGM\nSTRIKES GROUND TARGETS FROM STANDOFF RANGE" },
            new Example { Id = "LASM", Name = "LASM", Order = 130, Price = 12000, Icon = "weapon_lasm", Preset = ApplyLASM,
                Projectile = P + "ACO_Missile_LAGM.prefab", Desc = "LONG-RANGE ANTI-SHIP MISSILE\nSEA-SKIMS TO SHIPS - CANNOT BE INTERCEPTED BY CIWS" },
            new Example { Id = "ECM", Name = "ECM", Order = 180, Price = 15000, Icon = "weapon_ecm", Preset = ApplyECM,
                Projectile = null, Desc = "ELECTRONIC WARFARE POD\n5KM JAMMING FOR 10S - BREAKS ENEMY MISSILES AND LOCKS, DISRUPTS AA GUNS" },
            new Example { Id = "SCM", Name = "SCM", Order = 170, Price = 14000, Icon = "weapon_scm", Preset = ApplySCM,
                Projectile = P + "ACO_Missile_SCM.prefab", Desc = "STAND-OFF CLUSTER MISSILE\nBURSTS ABOVE THE TARGET - SCATTERS BOMBLETS OVER A WIDE AREA" },
            // 건 포드(2026-12-10 사용자 "3만 CR로 구매"): 바깥 파일런 양쪽 포드가 기총을 쏠 때 같이 쏜다(같은 탄 · 평행, 기총 탄약 · 강화 공유). 다이얼 선택 없음
            new Example { Id = "GPOD", Name = "GPOD", Order = 185, Price = 30000, Icon = "weapon_gpod", Preset = ApplyGPOD,
                Projectile = null, Desc = "GUN POD\nFIRES WITH YOUR NOSE GUN - SAME ROUNDS, SHARES GUN AMMO" },
            new Example { Id = "MMP", Name = "MMP", Order = 190, Price = 50000, Icon = "weapon_mmp", Preset = ApplyMMP,
                Projectile = P + "ACO_Missile_MMP.prefab", Desc = "MICRO-MISSILE POD\nLOCKS UP TO 8 AIR OR GROUND TARGETS - 16 MISSILES SPLIT AMONG THEM" },
            // 프레스티지 ★1(2026-11-26): 듀얼 레일건 — 가운데 파일런 양쪽 레일건 + 바깥 작은 파일런 양쪽 축전기, 슬롯 2(좌우 번갈아), 15발. 사지 않고 프레스티지로 열린다
            new Example { Id = "RGPD", Name = "RGP-D", Order = 205, Price = 0, Prestige = 1, Icon = "weapon_rgp", Preset = ApplyRGPD,
                Projectile = P + "ACO_Missile_RGP.prefab", Desc = "DUAL RAIL GUN POD - PRESTIGE ★I\nTWO RAIL GUNS, TWO SHOTS BEFORE RECHARGE, 15 SLUGS" },
            // 프레스티지 ★2(2026-12-01): 다용도 포화 미사일 캐니스터 — MMP 강화판(발사 방식 같음), 전방 2×2 · 하방 45° 2연장 앞뒤 셀 캐니스터 둘, 한 번에 16발 · 총 96발 · 피해 100 · 락온 5km. 사지 않고 프레스티지로 열린다
            new Example { Id = "MSMC", Name = "MSMC", Order = 195, Price = 0, Prestige = 2, Icon = "weapon_mmp", Preset = ApplyMSMC,
                Projectile = P + "ACO_Missile_MSMC.prefab", Desc = "SATURATION MISSILE CANISTER - PRESTIGE ★II\nLOCKS UP TO 8 AIR OR GROUND TARGETS - 16 MISSILES SPLIT AMONG THEM, 96 PER SORTIE" },
            // 프레스티지 ★3(2026-12-09, 6-469): 듀얼 전술 레이저 포드 — TLP 강화판. 바깥 파일런 양쪽 발사 포드, 두 빔이 락온 칸 0 · 1을 따로 겨눈다, 탄수 1.5배. 사지 않고 프레스티지로 열린다
            // 전자 지원 포드(2026-12-10, 6-472 — 사용자 "AEWS에서 ECM 효과를 뺀 ESM", ECM과 같은 가격 · 외형): 재밍 없이 아군 지원만
            new Example { Id = "ESM", Name = "ESM", Order = 181, Price = 15000, Icon = "weapon_ecm", Preset = ApplyESM,
                Projectile = null, Desc = "ELECTRONIC SUPPORT POD\nNO JAMMING - FRIENDLY SUPPORT: NO ENEMY JAMMING, BETTER GUIDANCE, 2X RELOAD" },
            // 프레스티지 ★4(2026-12-10, 6-471): 발전형 전자전 시스템 — ECM 강화판. 켜진 동안 5km 안 아군 플레이어 기체에 적 ECM 중화 · 유도 ×1.5 · 시커 ×1.15 · 장전 2배속
            new Example { Id = "AEWS", Name = "AEWS", Order = 182, Price = 0, Prestige = 4, Icon = "weapon_ecm", Preset = ApplyAEWS,
                Projectile = null, Desc = "ADVANCED EW SYSTEM - PRESTIGE ★IV\nECM JAMMING + FRIENDLY SUPPORT: NO ENEMY JAMMING, BETTER GUIDANCE, 2X RELOAD" },
            new Example { Id = "TLPD", Name = "TLP-D", Order = 212, Price = 0, Prestige = 3, Icon = "weapon_tlp", Preset = ApplyTLPD,
                Projectile = null, Desc = "DUAL TACTICAL LASER POD - PRESTIGE ★III\nTWO 5S BEAMS - EACH SNAPS TO ITS OWN TARGET ON YOUR NOSE" },
            new Example { Id = "RGP", Name = "RGP", Order = 200, Price = 50000, Icon = "weapon_rgp", Preset = ApplyRGP,
                Projectile = P + "ACO_Missile_RGP.prefab", Desc = "RAIL GUN POD\nHYPERSONIC SLUG - INSTANT NARROW LOCK AIMS IT, 10 KM, RECHARGES IN 8 S" },
            new Example { Id = "FLAK", Name = "FLAK", Order = 140, Price = 9000, Icon = "weapon_flak", Preset = ApplyFLAK,
                Projectile = P + "ACO_Rocket.prefab", Desc = "PROXIMITY-FUSED AIR-TO-AIR ROCKETS\nUNGUIDED - BURSTS NEAR ANY ENEMY AIRCRAFT" },
            new Example { Id = "SASM", Name = "SASM", Order = 70, Price = 10000, Icon = "weapon_sasm", Preset = ApplySASM,
                Projectile = P + "ACO_Missile_SRAAM.prefab", Desc = "SHORT-RANGE AERIAL SUPPRESSION AAM\nHUGE PROXIMITY BLAST - ALSO HITS NEARBY AIRCRAFT" },
            new Example { Id = "LAAM", Name = "LAAM", Order = 60, Price = 12000, Icon = "weapon_laam", Preset = ApplyLAAM,
                Projectile = P + "ACO_Missile_AAM.prefab", Desc = "LONG-RANGE AAM\nBEYOND VISUAL RANGE - SLOW START, FASTEST AT LONG RANGE" },
            new Example { Id = "QAAM", Name = "QAAM", Order = 80, Price = 15000, Icon = "weapon_qaam", Preset = ApplyQAAM,
                Projectile = P + "ACO_Missile_SRAAM.prefab", Desc = "QUICK MANEUVER AAM\nWIDE SEEKER, EXTREME TURN RATE FOR DOGFIGHTS" },
            new Example { Id = "HVAA", Name = "HVAA", Order = 90, Price = 13000, Icon = "weapon_hvaa", Preset = ApplyHVAA,
                Projectile = P + "ACO_Missile_AAM.prefab", Desc = "HIGH-VELOCITY AAM\nTOP SPEED RIGHT OFF THE RAIL - LESS AGILE" },
            new Example { Id = "CCAA", Name = "CCAA", Order = 150, Price = 16000, Icon = "weapon_ccaa", Preset = ApplyCCAA,
                Projectile = P + "ACO_Missile_AAM.prefab", Desc = "COUNTER-COUNTERMEASURE AAM\nIGNORES FLARES AND DECOYS - NARROW LOCK, LONG RELOAD" },
            new Example { Id = "HPAA", Name = "HPAA", Order = 100, Price = 14000, Icon = "weapon_hpaa", Preset = ApplyHPAA,
                Projectile = P + "ACO_Missile_AAM.prefab", Desc = "HIGH-POWER AAM\nHUGE WARHEAD AND WIDE PROXIMITY FUSE" },
            new Example { Id = "ADAM", Name = "ADAM", Order = 160, Price = 18000, Icon = "weapon_adam", Preset = ApplyADAM,
                Projectile = P + "ACO_Missile_AAM.prefab", Desc = "AREA DENIAL AIR MUNITION\nDROPS, THEN HUNTS THE NEAREST AIRCRAFT - HUGE BLAST" },
            new Example { Id = "TLP", Name = "TLP", Order = 210, Price = 50000, Icon = "weapon_tlp", Preset = ApplyTLP,
                Projectile = null, Desc = "TACTICAL LASER POD\n5S BEAM, 150/S - SNAPS TO A TARGET ON YOUR NOSE" },
        };
    }

    // ───────────── 예제 프리팹 ─────────────

    /// 예제 프리팹 경로(프리팹 생성 창의 존재 확인용).
    public static string[] ExamplePaths()
    {
        Example[] ex = Examples();
        var paths = new string[ex.Length];
        for (int i = 0; i < ex.Length; i++) { paths[i] = $"{Folder}/ACO_Special_{ex[i].Id}.prefab"; }
        return paths;
    }

    /// 카탈로그가 비었으면 예제를 모두 만들고, 아니면 '새' 예제만 만든다 — 정의 파일이 없고 씬의 어느 격납고 목록에도 없는 ID(코드에 새로 더해진 예제).
    /// 일부러 지운 예제는 격납고 목록에 ID가 남아 있어 다시 만들지 않는다. 기체 셋업·Bake 전에 부른다.
    public static void EnsureExamples()
    {
        if (LoadDefs().Count == 0) { CreateExamples(false); return; }
        CreateExamples(false, KnownLoadoutIds());
    }

    /// 씬의 격납고 목록에 있는 특수무장 ID 전부.
    private static HashSet<string> KnownLoadoutIds()
    {
        var known = new HashSet<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_Loadout l in root.GetComponentsInChildren<ACO_Loadout>(true))
            {
                if (l.SpecialIds == null) { continue; }
                foreach (string id in l.SpecialIds) { known.Add(id); }
            }
        }
        return known;
    }

    /// 셋업 검사용: 코드에 새로 더해져 아직 정의 파일이 없는 예제 ID(정의 파일도 없고 어느 격납고 목록에도 없는 것 — EnsureExamples가 만들 것).
    /// 카탈로그가 비어 있으면 빈 목록(그땐 기체 셋업이 전부 만든다).
    public static List<string> NewExampleIds()
    {
        var ids = new List<string>();
        if (LoadDefs().Count == 0) { return ids; }
        HashSet<string> known = KnownLoadoutIds();
        foreach (Example e in Examples())
        {
            if (known.Contains(e.Id)) { continue; }
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/ACO_Special_{e.Id}.prefab") != null) { continue; }
            ids.Add(e.Id);
        }
        return ids;
    }

    /// 예제 정의를 만든다. overwrite면 있는 예제도 다시 만든다(손본 값 초기화 — 복제해 만든 무장은 건드리지 않는다). skipIds의 예제는 만들지 않는다.
    /// 폭탄·로켓 탄체 프리팹이 없으면 같이 만든다.
    public static void CreateExamples(bool overwrite, HashSet<string> skipIds = null)
    {
        if (!AssetDatabase.IsValidFolder(Folder)) { AssetDatabase.CreateFolder("Assets/ACO_Addon", "SpecialWeapons"); }
        if (!ACO_PrefabBuilder.Exists("ACO_Bomb")) { ACO_PrefabBuilder.BuildBomb(); }
        if (!ACO_PrefabBuilder.Exists("ACO_Rocket")) { ACO_PrefabBuilder.BuildRocket(); }
        if (!ACO_PrefabBuilder.Exists("ACO_Missile_SCM")) { ACO_PrefabBuilder.BuildScmMissile(); }
        if (!ACO_PrefabBuilder.Exists("ACO_Missile_MMP")) { ACO_PrefabBuilder.BuildMmpMissile(); }
        if (!ACO_PrefabBuilder.Exists("ACO_Missile_MSMC") && ACO_PrefabBuilder.BuildMsmcMissile() == null)
        {
            Debug.LogWarning("[ACO] MSMC 탄체를 만들지 못해(모델 확인) MSMC 예제는 탄 없이 만들어집니다 — 모델을 고친 뒤 예제를 다시 만드세요(덮어쓰기).");
        }
        if (!ACO_PrefabBuilder.Exists("ACO_Missile_RGP")) { ACO_PrefabBuilder.BuildRgpSlug(); }
        int made = 0;
        foreach (Example e in Examples())
        {
            string path = $"{Folder}/ACO_Special_{e.Id}.prefab";
            if (skipIds != null && skipIds.Contains(e.Id)) { continue; }
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) { continue; }

            var root = new GameObject("ACO_Special_" + e.Id);
            ACO_SpecialWeaponDef def = root.AddComponent<ACO_SpecialWeaponDef>();
            def.Id = e.Id;
            def.DisplayName = e.Name;
            def.Description = DescriptionFor(e.Id, e.Desc);
            def.Price = e.Price;
            def.PrestigeRequired = e.Prestige;
            def.SortOrder = e.Order;
            def.Icon = ACO_HUDBuilder.LoadIcon(e.Icon);
            if (e.Id == "ECM" || e.Id == "MMP" || e.Id == "RGP" || e.Id == "TLP" || e.Id == "TLPD" || e.Id == "RGPD" || e.Id == "MSMC" || e.Id == "GPOD" || e.Id == "AEWS" || e.Id == "ESM") { def.Category = ACO_WeaponCategory.Other; }

            var modGo = new GameObject("Module");
            modGo.transform.SetParent(root.transform, false);
            ACO_DFUNC_Missile m = modGo.AddUdonSharpComponent<ACO_DFUNC_Missile>();
            e.Preset(m);
            m.LaunchCall = LaunchCallFor(e.Id);
            m.Missile = e.Projectile != null ? AssetDatabase.LoadAssetAtPath<GameObject>(e.Projectile) : null;   // 없으면 비움 → 기체의 일반 미사일 모델
            m.TargetIndicator = null;
            m.WeaponAnimator = null;
            if (e.Ccip) { m.CcipReticle = ACO_HUDBuilder.CreateCcipReticle(modGo.transform); }
            def.Module = m;

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            made++;
        }
        AssetDatabase.SaveAssets();
        if (made > 0) { Debug.Log($"[ACO] 특수무장 정의 프리팹 {made}개를 {Folder}에 만들었습니다. 복제해 새 무장을 만들고 셋업 검사 [고치기] 또는 기체 셋업으로 넣으세요."); }
    }

    // 예제 성능 = F/A-18(Assets/Pit-bool/FA-18E Main_ACO.prefab)에 맞춘 특수무장 모듈 값(2026-11 기준 — 기체에서 다시 맞추면 여기도 고친다).
    // 대지(AGM)는 레이어 30 + 터진 자리 범위 피해, 대공(AAM)은 레이어 29. 유도는 모두 직접 추적(0). 강화는 특수 대지/대공 탭.
    // FLAK·CCAA·ADAM은 F/A-18에 아직 없어 같은 기준(피해 200~400, 속력 900, 락온 2km·45도·1.5초)에 맞춰 정했다.
    private static void Guided(ACO_DFUNC_Missile m, bool ground, int lockTargets, int slots, int ammo, float reload,
        float range, float angle, float lockTime, float damage, float speed, float accel, float turn, float proximity)
    {
        m.UpgradeFamily = ground ? ACO_UpgradeFamily.SpecialAGM : ACO_UpgradeFamily.SpecialAAM;
        m.CrossLockIndicator = true;
        m.TargetLayers = ground ? 1 << 30 : 1 << 29;
        m.MaxLockTargets = lockTargets;
        m.OneMissilePerTarget = true;
        m.SlotCount = slots;
        m.MaxAmmo = ammo;
        m.SlotReloadTime = reload;
        m.LockRange = range;
        m.LockAngle = angle;
        m.LockTime = lockTime;
        m.Damage = damage;
        m.MaxSpeed = speed;
        m.Acceleration = accel;
        m.TurnRate = turn;
        m.ProximityRadius = proximity;
        m.GuidanceMode = 0;
        m.AllowUnguidedFire = false;
        m.AllowFiringWhenGrounded = false;
        m.InheritVelocity = true;
        m.MissileSplash = ground;
        m.SplashRadius = 10f; m.MinSplashFraction = 0.25f;
        m.MissileType = ground ? 2 : 1;
        m.NumPreInstantiated = 2;   // 풀은 모자라면 늘어난다 — 시작 비용을 줄인다
    }

    /// 4AGM: 지상 표적 4개 동시 락온, 일제 발사. 슬롯 4 / 16발 / 12초, 넓은 탐색(60도).
    private static void Apply4AGM(ACO_DFUNC_Missile m)
    {
        Guided(m, true, 4, 4, 16, 12f, 3500f, 60f, 1.5f, 400f, 900f, 250f, 90f, 6f);
        m.SplashRadius = 5f; m.MinSplashFraction = 0.3f;
    }

    /// LAGM: 먼 거리 대지(6.5km). 락온 2초, 큰 피해와 넓은 범위(100m).
    private static void ApplyLAGM(ACO_DFUNC_Missile m)
    {
        Guided(m, true, 1, 2, 12, 10f, 6500f, 30f, 2f, 400f, 900f, 300f, 90f, 6f);
        m.SplashRadius = 100f; m.MinSplashFraction = 0.6f;
    }

    /// UGB(Unguided Bomb): 가장 넓은 폭발(200m — 풀업 500m). 6-425(사용자 2026-12-07 "탄수 너프하고 반경끝데미지는 0으로 고정"): 탄수 24 → 20,
    /// 가장자리 피해 25% → 0%(중심 300에서 반경 끝 0으로 — 풀업 750 · 500m에서 SAM(200)이 한 발에 죽는 거리 약 490 → 367m). 반경 · 중심 피해 · 재장전은 그대로.
    public const float UgbDamage = 300f, UgbEdge = 0f;
    public const int UgbAmmo = 20;
    private static void ApplyUGB(ACO_DFUNC_Missile m)
    {
        ACO_PlayerMissileSetup.ApplyBombPreset(m);
        m.Damage = UgbDamage;
        m.MaxAmmo = UgbAmmo;
        m.MinSplashFraction = UgbEdge;
    }

    /// LGB(Laser-Guided Bomb): 락온한 지상 표적으로 속도 방향을 돌려 떨어진다(초당 10도, 시커 90도). 한 발이 가장 센 정밀 폭탄(6-261) —
    /// 피해 500 · 범위 50m · 12발 · 장전 10초(풀업 1250 · 125m · 24발 — 구축함 · 순양함 직격 1발). 락온 없이 떨어뜨리면 UGB처럼 자유 낙하(CCIP 표시).
    public const float LgbDamage = 500f, LgbSplash = 50f, LgbLockRange = 4000f;
    public const int LgbAmmo = 12;
    private static void ApplyLGB(ACO_DFUNC_Missile m)
    {
        ACO_PlayerMissileSetup.ApplyBombPreset(m);
        GuidedOrdnance(m, LgbLockRange, 45f, 10f, 5f);   // 6-349: 5km → 4km(폭탄 최대 거리 약 5km)
        m.SlotReloadTime = 10f;
        m.Damage = LgbDamage;
        m.SplashRadius = LgbSplash;
        m.MaxAmmo = LgbAmmo;
    }

    /// LGR(Laser-Guided Rocket): RKT와 같은 연사·피해(100)인데 락온한 지상 표적으로 휘어 날아간다(초당 30도). 누르고 있으면 락온한 한 표적에 연달아.
    /// 확실히 맞는 대신 장전이 느리고(6초, RKT 4초) 범위가 좁고(15m) 탄수가 적다(60발, RKT 72). 6-261: 유도형 짝(LGB · LGR)은 무유도형(UGB · RKT)의
    /// 약 5/6 총량, 짝 안에선 로켓이 폭탄보다 화력이 높고 총량은 같다 — 풀업 LGR 약 667/초 · 30,000(LGB 500/초 · 30,000). 락온 없이 쏘면 RKT처럼 곧게.
    public const int LgrAmmo = 60;
    public const float LgrReload = 6f;
    private static void ApplyLGR(ACO_DFUNC_Missile m)
    {
        ACO_PlayerMissileSetup.ApplyRocketPreset(m);
        GuidedOrdnance(m, 3000f, 30f, 30f, 4f);
        m.FireInterval = 0.15f;
        m.SlotReloadTime = LgrReload;
        m.SplashRadius = 15f;
        m.MaxAmmo = LgrAmmo;
    }

    /// 유도 폭탄·로켓 공통: 지상 표적(레이어 30) 락온 1초, 락온 없이도 쏜다(무유도), 표적 마커 중심 근접 폭발 반경.
    private static void GuidedOrdnance(ACO_DFUNC_Missile m, float range, float angle, float turn, float proximity)
    {
        m.TargetLayers = 1 << 30;
        m.CrossLockIndicator = true;
        m.MaxLockTargets = 1;
        m.LockRange = range;
        m.LockAngle = angle;
        m.LockTime = 1f;
        m.TurnRate = turn;
        m.ProximityRadius = proximity;
        m.ProximityAnyEnemy = false;
        m.AllowUnguidedFire = true;
    }

    /// LASM(Long-range Anti-Ship Missile): LAGM과 같은 사거리·피해, 대신 범위 피해가 작다(10m — LAGM은 100m, 지상 무리용).
    /// 함선을 노리면 해면 위 8m로 깔려 가다 500m 안에서 꽂히고, 그동안 CIWS 요격을 받지 않는다. 함선이 아니면 LAGM처럼 날아간다.
    private static void ApplyLASM(ACO_DFUNC_Missile m)
    {
        Guided(m, true, 1, 2, 12, 10f, 6500f, 30f, 2f, 400f, 900f, 300f, 90f, 6f);
        m.SplashRadius = 10f; m.MinSplashFraction = 0.3f;
        m.FullPartSplash = true;   // 함선 부위에도 범위 피해를 그대로(다른 무기는 0.2배)
        m.SeaSkim = true;
        m.SkimAltitude = 8f;
        m.SkimTerminalDistance = 500f;
    }

    /// ECM(전자전 포드): 미사일 대신 재밍. 20초 켜고(2026-11-18 10 → 20, 6-281) 20초 재충전, 반경 5km(ACO_RadarContacts.EcmRange). 슬롯 하나, 탄 없음.
    private static void ApplyECM(ACO_DFUNC_Missile m)
    {
        m.EcmMode = true;
        m.EcmDuration = ACO_PrefabTuning.EcmDuration;
        m.SlotReloadTime = 20f;
        m.SlotCount = 1;
        m.MaxAmmo = 1;
        m.UpgradeFamily = ACO_UpgradeFamily.None;
        m.TargetLayers = 0;
        m.MaxLockTargets = 1;
        m.AllowUnguidedFire = true;
        m.AllowFiringWhenGrounded = false;
        m.NumPreInstantiated = 1;
    }

    /// AEWS(발전형 전자전 시스템 — 프레스티지 ★4, 6-471): ECM과 같은 재밍(20초 켜짐 · 20초 재충전 · 5km)에 아군 지원(AewsMode — 배율은 ACO_RadarContacts).
    /// 포드 외형 · 발광 띠는 기체 쪽 외형 설치(InstallAewsPods)가 넣는다.
    private static void ApplyAEWS(ACO_DFUNC_Missile m)
    {
        ApplyECM(m);
        m.AewsMode = true;
    }

    /// ESM(전자 지원 포드, 6-472): AEWS에서 재밍을 뺀 것 — ECM과 같이 켜고(20초 · 20초 · 5km) 아군 지원만(EsmMode — IsJammed가 건너뛴다). 외형은 ECM 포드 복사(InstallEsmPods).
    private static void ApplyESM(ACO_DFUNC_Missile m)
    {
        ApplyECM(m);
        m.AewsMode = true;
        m.EsmMode = true;
    }

    /// GPOD(건 포드): 미사일 대신 기총과 같이 쏘는 포드 둘(GunPodMode). 다이얼에서 골라도 쏘지 않는다 — 잔탄 칸 LINK.
    /// 슬롯 하나 · 탄 하나(표시용 — 기총 사격 시간을 같이 쓴다), 강화 · EXTRA AMMO 없음(기총 강화가 포드 탄에도 들어간다 — Bake가 포드 탄에 ACO_GunDamageBonus).
    /// 기총 · 탄 파티클 · 총구는 기체 쪽 외형 설치(InstallGpodPods)가 넣는다(정의엔 비움).
    public static void ApplyGPOD(ACO_DFUNC_Missile m)
    {
        m.GunPodMode = true;
        m.SlotCount = 1;
        m.MaxAmmo = 1;
        m.SlotReloadTime = 1f;
        m.UpgradeFamily = ACO_UpgradeFamily.None;
        m.TakesExtraAmmo = false;
        m.TargetLayers = 0;
        m.MaxLockTargets = 1;
        m.AllowUnguidedFire = true;
        m.AllowFiringWhenGrounded = true;
        m.NumPreInstantiated = 1;
    }

    /// TLP 탄수(1회 = 5초 × 초당 150 = 750) — 4 → 8회(사용자 "레이저 8발로", 출격당 최대 6,000).
    public const int TlpAmmo = 8;
    /// TLP 초당 피해(150 → 200 — 사용자 "명중이 절반쯤일 것" — 계속 대고 있어야 하는 대신 총화력은 RGP보다 위).
    public const float TlpDps = 200f;
    /// TLP 빔 사거리(6 → 10km — 사용자). 조준 보정(락온)은 6km 그대로 — 6~10km는 기수 정면으로 곧게.
    public const float TlpRange = 10000f;
    /// TLP-D(6-469) 탄수 = TLP의 1.5배(사용자 "탄수도 1.5배") — 12회, EXTRA AMMO 18회.
    public const int TlpdAmmo = TlpAmmo * 3 / 2;
    /// TLP-D 조준 보정 각도 — 두 표적이 함께 들어올 만큼(TLP 2°로는 분할 조사가 거의 일어나지 않는다).
    public const float TlpdAimAngle = 6f;

    /// TLP-D(듀얼 전술 레이저 포드 — 프레스티지 ★3, 6-469): TLP와 같은 빔 둘. 트리거 한 번에 탄 하나 → 두 빔 5초.
    /// 락온 칸 2(즉시, TlpdAimAngle) — 왼쪽 빔(LaserBeam) = 칸 0, 오른쪽 빔(LaserBeam2) = 칸 1의 표적. 한 칸만 잡히면 두 빔 모두 그 표적(초당 2배).
    /// 빔 하나의 피해 · 사거리 · 재충전은 TLP와 같고 탄수만 1.5배. 발사 지점 · 발광판 · 소리는 기체 쪽 외형 설치(InstallTlpdPods)가 넣는다.
    public static void ApplyTLPD(ACO_DFUNC_Missile m)
    {
        ApplyTLP(m);
        m.MaxAmmo = TlpdAmmo;
        m.MaxLockTargets = 2;
        m.LockAngle = TlpdAimAngle;
        m.LaserBeam2 = BuildLaserBeam(m.transform, m.ObstacleLayers.value, "LaserBeam2");
    }

    /// TLP(전술 레이저 포드, 6-357): 트리거 한 번에 탄 하나 — 5초 동안 기수 정면 6km 빔, 초당 150(0.1초 틱마다 15). TlpAmmo(8)회, 빔이 끝난 뒤 6초 재충전.
    /// 조준 보정: 락온 2° · 즉시(락온 시간 0) — 기수 2° 안의 적에게 빔이 붙는다(HUD 락온 표시도 그대로). 공중 · 지상 모두, CIWS · 기만체 무시.
    /// 강화 없음(격납고 OTHER). 빔 연출은 ACO_NPCLaser(자식 LaserBeam — 청백색, 지형에서 끊김 · 불티). 소리는 기체 쪽 TLP 외형 설치(ACO_TlpModel)가 모듈 자식 LaserSound로 넣는다(정의엔 비움).
    public static void ApplyTLP(ACO_DFUNC_Missile m)
    {
        m.LaserMode = true;
        m.LaserDuration = 5f;
        m.LaserDps = TlpDps;
        m.LaserTick = 0.1f;
        m.LaserRange = TlpRange;
        m.LaserRadius = 4f;
        m.LaserHitLayers = (1 << 29) | (1 << 30) | (1 << 17);
        m.SlotCount = 1;
        m.MaxAmmo = TlpAmmo;
        m.SlotReloadTime = 6f;
        m.UpgradeFamily = ACO_UpgradeFamily.None;
        m.TakesExtraAmmo = true;   // EXTRA AMMO 소모품은 받는다(8 → 12회 — 사용자 "TLP도 엑스트라 아모 적용", 계속 대고 있어야 하는 대신 총화력은 RGP보다 위)
        m.TargetLayers = (1 << 29) | (1 << 30);
        m.MaxLockTargets = 1;
        m.LockRange = 6000f;
        m.LockAngle = 2f;
        m.LockTime = 0f;
        m.CrossLockIndicator = true;
        m.AllowUnguidedFire = true;
        m.AllowFiringWhenGrounded = false;
        m.HoldToFire = false;
        m.NumPreInstantiated = 1;
        m.Missile = null;
        m.LaserBeam = BuildLaserBeam(m.transform, m.ObstacleLayers.value);
    }

    /// 레이저 포드 빔(자식 LaserBeam — ACO_NPCLaser + LineRenderer + 불티). 이미 있으면 값만 맞춘다. 무장 모듈이 매 프레임 자리 · 방향 · 길이를 넣는다.
    public static ACO_NPCLaser BuildLaserBeam(Transform module, int blockLayers, string name = "LaserBeam")
    {
        Transform t = module.Find(name);
        ACO_NPCLaser laser = t != null ? t.GetComponent<ACO_NPCLaser>() : null;
        if (laser == null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(module, false);
            laser = go.AddUdonSharpComponent<ACO_NPCLaser>();
            laser.Beam = ACO_PrefabBuilder.LunaBeam(go.transform, "Beam", new Color(0.85f, 1f, 1f), new Color(0.2f, 0.85f, 1f), 1.2f);
            laser.Sparks = ACO_FxBuilder.BuildLaserSparks(go.transform);
        }
        laser.Muzzle = null;
        laser.Length = 6000f;
        laser.Width = 1.2f;
        laser.BlockLayers = blockLayers;
        EditorUtility.SetDirty(laser);
        return laser;
    }

    /// SCM(Stand-off Cluster Missile): 멀리서(6km) 락온해 쏘면 느리게(550) 날아가 표적 위로 올라갔다 내리꽂으며, 표적 420m 앞에서 터져 자탄 16발을 뿌린다(ACO_Dispenser — 탄체 프리팹 값).
    /// 자탄마다 범위 피해 110 / 30m라 한 표적에 몇 발 겹칠 수 있고, 뿌려진 넓이(약 220 × 180m)로 호송대·기지처럼 모인 표적을 친다. 단일 표적엔 LAGM이 낫다. 슬롯 2 / 8발 / 14초.
    /// 올라가는 동안 표적이 시커 밖으로 나가도 놓치지 않게 시커 180도. 강화는 특수 대지 탭(피해·폭발 범위는 자탄마다 적용).
    public const float ScmDamage = 110f;   // 자탄마다(6-422: 기체 프리팹이 80이었다 → 이 값으로 맞춤)
    public const int ScmAmmo = 16;   // 미사일 수(자탄 수 아님). 6-424에서 8로 줄였다가 같은 날 사용자 "16발로 롤백" — 게임에 쓰이던 값
    private static void ApplySCM(ACO_DFUNC_Missile m)
    {
        Guided(m, true, 1, 2, ScmAmmo, 14f, 6000f, 30f, 2f, ScmDamage, 550f, 200f, 60f, 6f);
        m.SplashRadius = 30f; m.MinSplashFraction = 0.4f;
        m.SeekerAngle = 180f;
        m.MissileLifetime = 30f;
    }

    /// MMP(Micro-Missile Pod): 공중·지상 표적을 8개까지 락온(0.8초씩, 3.5km·40도). 쏘면 장전된 16발이 0.07초 간격으로 락온한 표적들에 차례로 나뉘어 나간다
    /// (8개면 2발씩, 1개면 16발 모두). 미사일은 포드 아랫면 셀 축(발사 지점 z+ — 정면 아래 73°)을 본 채 그 방향으로 사출(14m/s)돼 0.8초 떨어지며 표적 쪽으로 기수를 돌린 뒤 점화한다(2026-12-01 ApplyMmpLaunch).
    /// 한 발은 작다(피해 60, 범위 8m) — 전투기는 2발, 무리 지은 지상 표적을 한 번에. 16슬롯 / 64발 / 15초. 락온 없이는 쏘지 않는다.
    /// 강화를 받지 않는다(UpgradeFamily None — 16발이 다 강화되면 너무 세다). 격납고 분류는 OTHER.
    /// 발사 지점은 포드 외형의 셀(셋업 검사 [고치기]) — 포드가 없으면 날개 파일런에서 나간다.
    public const float MmpDamage = 120f, MmpReload = 18f, MsmcDamage = 225f;   // 6-473(사용자 2026-12-10): 재장전 12 → 18초(MMP · MSMC 같이). 6-426: 100 · 140 → 120 · 220(사용자 2026-12-07 "MSMC는 220, MMP는 120") → MSMC 225(2발 450 = 8294 체력)
    private static void ApplyMMP(ACO_DFUNC_Missile m)
    {
        // 최고 속도 500 · 선회 120 · 근접 3m = 정의 · 기체 프리팹 값(2026-12-03 사용자 "프리펩기준으로" — 카탈로그는 800 · 140 · 8m였다)
        // 6-426(사용자 2026-12-07): 피해 60 → MmpDamage(120 — 적 하나에 2발로 베테랑 전투기 · SAM), 재장전 15 → 12초(MmpReload — 6-473에서 18초)
        Guided(m, false, 8, 16, 64, MmpReload, 3500f, 40f, 0.8f, MmpDamage, 500f, 450f, 120f, 3f);
        m.TargetLayers = (1 << 29) | (1 << 30);
        m.OneMissilePerTarget = false;
        m.MissileSplash = true;
        m.SplashRadius = 8f; m.MinSplashFraction = 0.5f;
        m.EjectSpeed = 14f;
        m.DropTurnRate = 200f;
        ACO_PrefabBuilder.ApplyMmpLaunch(m);   // 셀 축으로 사출 · 사출 0.8초(2026-12-01 사용자 — 예전 0.35초는 70°만 돌았다)
        m.SalvoInterval = 0.07f;
        m.MissileLifetime = 7f;
        m.NumPreInstantiated = 8;
        m.UpgradeFamily = ACO_UpgradeFamily.None;
        m.TakesExtraAmmo = true;   // EXTRA AMMO 소모품은 받는다(총 탄약 ×1.5 — 64 → 96발. 한 번에 쏘는 16발은 그대로)
    }

    /// MSMC(다용도 포화 미사일 캐니스터 — 프레스티지 ★2, 2026-12-01 사용자 "발수는 mmp의 1.5배 · 피해 110 · 재장전 동일 · EXTRA AMMO도 받게"
    /// → "장전 막대가 아니라 총 탄약량을 1.5배"): MMP와 같은 방식(8표적 락온 · 한 번에 16발 · 사출 뒤 점화 · 비틀거림)에 총 탄약 96(1.5배) · 한 발 피해 120(처음 110 → 2026-12-01 사용자 100 → 2026-12-03 사용자 120) · 락온 5km(MMP 3.5km) · 선회 140 · 근접 15m · 범위 20m(MMP 120 · 3m · 8m).
    /// 사출은 셀 축으로(발사 지점 앞 — 전방 셀은 앞, 하방 셀은 앞 · 아래 45°). 강화 없음(MMP처럼), EXTRA AMMO는 받는다(MMP처럼).
    private static void ApplyMSMC(ACO_DFUNC_Missile m)
    {
        ApplyMMP(m);
        m.MaxAmmo = 96;
        m.Damage = MsmcDamage;      // 110 → 100(2026-12-01 사용자) → 120(2026-12-03 사용자 "발당 120", Setup Check msmc-damage-120-1) → 220(6-426 — 2발로 에이스, 한 표적에 16발 3,520 — 보스 한 번에 못 잡음, 재장전은 MMP와 같이 12초)
        m.TurnRate = 140f;         // 정의 · 기체 프리팹 값(MMP 120보다 잘 돈다 — 2026-12-03 MMP를 프리팹 값으로 맞추며 따로 적음)
        m.ProximityRadius = 15f;   // 8 → 15m(2026-12-03 사용자 "신관이랑 범위피해 15, 20으로", Setup Check msmc-fuse-splash-1) — MMP 3m
        m.SplashRadius = 20f;      // 8 → 20m(같은 때) — 가장자리 50%는 MMP와 같다
        m.LockRange = 5000f;  // 3.5 → 5km(2026-12-01 사용자 "락온거리를 좀 늘리자" — 미사일은 14초 · 900m/s라 약 10km까지 난다)
        // 2026-12-01 사용자 "미사일 비행시간 2배, 속도 1.5배" → "최고속도는 900으로": 수명 7 → 14초, 최고 속도 800 → 900m/s
        // 가속도 450 → 506(최고 속도까지 걸리는 시간은 MMP와 같게) → 4000(2026-12-03 사용자 "가속하자마자 거의 바로 최고속도에" —
        // 점화 뒤 약 0.2초에 900m/s, Setup Check msmc-accel-1)
        m.MissileLifetime = 14f;
        m.MaxSpeed = 900f;
        m.Acceleration = 4000f;
    }

    /// RGP(레일건 포드): 초고속 단발탄(4000m/s, 10km를 2.5초). 락온은 좁고(2.5도) 즉시 — 락온하면 발사 순간 표적의 예상 자리로 겨눠 쏘고(SnapAimAtLaunch),
    /// 날아가는 동안은 약하게만 보정한다(6도/초 — 급기동하면 빗나간다). 락온이 없으면 기수 정면으로 곧게. 플레어·채프에 속지 않는다.
    /// 공중·지상 모두. 한 발 피해 370(전투기는 한 발), 범위는 작다(6m). 10발(출격당 최대 3,700 — EXTRA AMMO면 15발 · 5,550), 한 발 쏠 때마다 8초 재충전. 강화 없음, 격납고 OTHER.
    /// (처음 350 · 16발 → 기체 · 정의 프리팹에서 370 · 10발로 바뀐 값에 맞췄다.)
    /// 듀얼 레일건(프레스티지 ★1): 한 발 성능은 RGP와 같고 슬롯 2(좌우 포구 번갈아 — 각 슬롯 8초 재충전) · 탄약 1.5배(15발).
    private static void ApplyRGPD(ACO_DFUNC_Missile m)
    {
        // RGP 그대로(락 없이 발사 · 근접 폭발 피해 · 탄속에 기체 속도 안 더함 · 폭발 6m) — 슬롯 · 탄수만 바꾼다.
        // (2026-11-26 디버깅: 예전엔 Guided를 다시 불러 무유도 발사 · 폭발 피해 · InheritVelocity가 일반 미사일 값으로 덮였다)
        ApplyRGP(m);
        m.SlotCount = 2;
        m.MaxAmmo = 15;            // EXTRA AMMO 15 → 22발
    }

    private static void ApplyRGP(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 1, 10, 8f, 10000f, 2.5f, 0.05f, 370f, 4000f, 0f, 6f, 6f);
        m.TargetLayers = (1 << 29) | (1 << 30);
        m.GuidanceMode = 1;               // 예측 조준(리드)
        m.AllowUnguidedFire = true;
        m.IgnoreCountermeasures = true;
        m.ProximityAnyEnemy = true;       // 락온 없이 쏴도 곁을 지나는 적기에 터진다
        m.MissileSplash = true;
        m.SplashRadius = 6f; m.MinSplashFraction = 0.5f;
        m.SnapAimAtLaunch = true;
        m.MuzzleSpeed = 4000f;
        m.InheritVelocity = false;
        m.MissileLifetime = 3f;
        m.NumPreInstantiated = 2;
        m.UpgradeFamily = ACO_UpgradeFamily.None;
        m.TakesExtraAmmo = true;   // EXTRA AMMO 소모품은 받는다(10 → 15발)
    }

    /// Setup Check(mmp-other-1): 이미 만든 MMP를 격납고 OTHER 분류·강화 없음으로 — 정의 프리팹, 기체 프리팹의 Module_MMP, 씬에서 덮어쓴 값, 격납고 목록.
    public static void TuneMmpOther()
    {
        string defPath = $"{Folder}/ACO_Special_MMP.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(defPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(defPath);
            try
            {
                ACO_SpecialWeaponDef def = root.GetComponent<ACO_SpecialWeaponDef>();
                if (def != null)
                {
                    def.Category = ACO_WeaponCategory.Other;
                    if (def.Module != null) { def.Module.UpgradeFamily = ACO_UpgradeFamily.None; }
                    PrefabUtility.SaveAsPrefabAsset(root, defPath);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        var prefabs = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject);
                if (!string.IsNullOrEmpty(path) && !prefabs.Contains(path)) { prefabs.Add(path); }
            }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
                {
                    ACO_DFUNC_Missile m = SlotModule(special, "MMP");
                    if (m != null && m.UpgradeFamily != ACO_UpgradeFamily.None) { m.UpgradeFamily = ACO_UpgradeFamily.None; changed = true; }
                }
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        // 씬에서 값을 덮어썼거나 프리팹이 아닌 기체
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                ACO_DFUNC_Missile m = SlotModule(special, "MMP");
                if (m == null || m.UpgradeFamily == ACO_UpgradeFamily.None) { continue; }
                Undo.RecordObject(m, "ACO MMP other");
                m.UpgradeFamily = ACO_UpgradeFamily.None;
                PrefabUtility.RecordPrefabInstancePropertyModifications(m);
                EditorUtility.SetDirty(m);
            }
        }
        SyncLoadouts();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    /// Setup Check(bomb-ballistics-1, 6-349): LGB 락온 거리 5km → 4km — 정의 프리팹, 기체 프리팹의 LGB 칸, 씬에서 덮어쓴 값. 예전 값(5000)일 때만.
    public static void TuneLgbLockRange()
    {
        string defPath = $"{Folder}/ACO_Special_LGB.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(defPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(defPath);
            try
            {
                ACO_SpecialWeaponDef def = root.GetComponent<ACO_SpecialWeaponDef>();
                ACO_DFUNC_Missile dm = def != null ? def.Module as ACO_DFUNC_Missile : null;
                if (dm != null && Mathf.Approximately(dm.LockRange, 5000f))
                {
                    dm.LockRange = LgbLockRange;
                    PrefabUtility.SaveAsPrefabAsset(root, defPath);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        var prefabs = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject);
                if (!string.IsNullOrEmpty(path) && !prefabs.Contains(path)) { prefabs.Add(path); }
            }
        }
        int n = 0;
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
                {
                    ACO_DFUNC_Missile m = SlotModule(special, "LGB");
                    if (m != null && Mathf.Approximately(m.LockRange, 5000f)) { m.LockRange = LgbLockRange; changed = true; n++; }
                }
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                ACO_DFUNC_Missile m = SlotModule(special, "LGB");
                if (m == null || !Mathf.Approximately(m.LockRange, 5000f)) { continue; }
                Undo.RecordObject(m, "ACO LGB lock range");
                m.LockRange = LgbLockRange;
                PrefabUtility.RecordPrefabInstancePropertyModifications(m);
                EditorUtility.SetDirty(m);
            }
        }
        SyncLoadouts();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"[ACO] LGB 락온 거리 4km: 기체 칸 {n}곳.");
    }

    /// Setup Check(premium-price-1): 특전 무기(MMP · RGP) 정의 프리팹의 가격을 카탈로그 가격(50000)으로. 이미 산 사람은 그대로(보유만 저장). 뒤에 Bake.
    public static void TunePremiumPrices()
    {
        foreach (Example e in Examples())
        {
            if (e.Id != "MMP" && e.Id != "RGP") { continue; }
            string defPath = $"{Folder}/ACO_Special_{e.Id}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(defPath) == null) { continue; }
            GameObject root = PrefabUtility.LoadPrefabContents(defPath);
            try
            {
                ACO_SpecialWeaponDef def = root.GetComponent<ACO_SpecialWeaponDef>();
                if (def != null && def.Price != e.Price)
                {
                    def.Price = e.Price;
                    PrefabUtility.SaveAsPrefabAsset(root, defPath);
                    Debug.Log($"[ACO] 특수무장 {e.Id} 가격을 {e.Price} CR로 바꿨습니다. Bake 하세요.");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    /// Setup Check(other-extra-ammo-1): 이미 만든 MMP·RGP가 EXTRA AMMO 소모품(탄수 ×1.5)을 받게 한다 — 정의 프리팹, 기체 프리팹의 슬롯 모듈, 씬에서 덮어쓴 값.
    /// 강화 계열(None)과 다른 값은 그대로.
    public static void TuneOtherExtraAmmo() { TuneExtraAmmo(new string[] { "MMP", "RGP" }); }

    /// Setup Check(msmc-damage-120-1): MSMC 한 발 피해 100 → 120(2026-12-03 사용자 "발당 120") — 정의 프리팹 · 기체 프리팹 슬롯 모듈 · 씬 덮어쓰기.
    public static void TuneMsmcDamage120()
    {
        TuneSpecialModule("MSMC", "피해 120", m =>
        {
            if (m.Damage == 120f) { return false; }
            m.Damage = 120f;
            return true;
        });
    }

    /// Setup Check(msmc-fuse-splash-1): MSMC 근접 신관 8 → 15m · 범위 피해 8 → 20m(2026-12-03 사용자 "신관이랑 범위피해 15, 20으로").
    public static void TuneMsmcFuseSplash()
    {
        TuneSpecialModule("MSMC", "근접 15m · 범위 20m", m =>
        {
            if (m.ProximityRadius == 15f && m.SplashRadius == 20f) { return false; }
            m.ProximityRadius = 15f;
            m.SplashRadius = 20f;
            return true;
        });
    }

    /// Setup Check(msmc-accel-1): MSMC 가속도 506 → 4000(2026-12-03 사용자 "가속하자마자 거의 바로 최고속도에") — 점화 뒤 약 0.2초에 900m/s.
    public static void TuneMsmcAccel()
    {
        TuneSpecialModule("MSMC", "가속도 4000", m =>
        {
            if (m.Acceleration == 4000f) { return false; }
            m.Acceleration = 4000f;
            return true;
        });
    }

    /// 특수무장 id의 모듈 값을 바꾼다 — 정의 프리팹, 씬에 놓인 기체의 프리팹(슬롯 모듈), 씬에서 덮어쓴 값까지. set은 바꿨으면 true.
    private static void TuneSpecialModule(string id, string label, System.Func<ACO_DFUNC_Missile, bool> set)
    {
        string defPath = $"{Folder}/ACO_Special_{id}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(defPath) != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(defPath);
            try
            {
                ACO_SpecialWeaponDef def = root.GetComponent<ACO_SpecialWeaponDef>();
                if (def != null && def.Module != null && set(def.Module))
                {
                    PrefabUtility.SaveAsPrefabAsset(root, defPath);
                    Debug.Log($"[ACO] {defPath}: {id} {label}");
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        var prefabs = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject);
                if (!string.IsNullOrEmpty(path) && !prefabs.Contains(path)) { prefabs.Add(path); }
            }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
                {
                    ACO_DFUNC_Missile m = SlotModule(special, id);
                    if (m != null && set(m)) { changed = true; }
                }
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); Debug.Log($"[ACO] {path}: {id} {label}"); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        // 씬에서 값을 덮어썼거나 프리팹이 아닌 기체
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                ACO_DFUNC_Missile m = SlotModule(special, id);
                if (m == null) { continue; }
                Undo.RecordObject(m, "ACO " + id + " tune");
                if (!set(m)) { continue; }
                PrefabUtility.RecordPrefabInstancePropertyModifications(m);
                EditorUtility.SetDirty(m);
            }
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    /// Setup Check(tlp-extra-ammo-1): TLP도 EXTRA AMMO를 받게 한다(8 → 12회).
    public static void TuneTlpExtraAmmo() { TuneExtraAmmo(new string[] { "TLP" }); }

    private static void TuneExtraAmmo(string[] ids)
    {
        foreach (string id in ids)
        {
            string defPath = $"{Folder}/ACO_Special_{id}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(defPath) == null) { continue; }
            GameObject root = PrefabUtility.LoadPrefabContents(defPath);
            try
            {
                ACO_SpecialWeaponDef def = root.GetComponent<ACO_SpecialWeaponDef>();
                if (def != null && def.Module != null && !def.Module.TakesExtraAmmo)
                {
                    def.Module.TakesExtraAmmo = true;
                    PrefabUtility.SaveAsPrefabAsset(root, defPath);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        var prefabs = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject);
                if (!string.IsNullOrEmpty(path) && !prefabs.Contains(path)) { prefabs.Add(path); }
            }
        }
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
                {
                    foreach (string id in ids)
                    {
                        ACO_DFUNC_Missile m = SlotModule(special, id);
                        if (m != null && !m.TakesExtraAmmo) { m.TakesExtraAmmo = true; changed = true; }
                    }
                }
                if (changed) { PrefabUtility.SaveAsPrefabAsset(root, path); Debug.Log($"[ACO] {path}: {string.Join("·", ids)}가 EXTRA AMMO를 받게 했습니다."); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        // 씬에서 값을 덮어썼거나 프리팹이 아닌 기체
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                foreach (string id in ids)
                {
                    ACO_DFUNC_Missile m = SlotModule(special, id);
                    if (m == null || m.TakesExtraAmmo) { continue; }
                    Undo.RecordObject(m, "ACO other extra ammo");
                    m.TakesExtraAmmo = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(m);
                    EditorUtility.SetDirty(m);
                }
            }
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    /// 예제 무장의 발사 무전 코드. 대공 단거리 Fox Two, 장거리·4AAM Fox Three, 4AGM Rifle, LAGM Magnum, SCM Greyhound, LASM Bruiser,
    /// 폭탄 Pickle, 로켓 Rockets, RGP Spear, ECM Music, MMP Drive. 모르는 무장(복제해 만든 것)은 없음.
    public static ACO_LaunchCall LaunchCallFor(string id)
    {
        switch (id)
        {
            case "QAAM": case "SASM": case "HPAA": case "CCAA": return ACO_LaunchCall.FoxTwo;
            case "4AAM": case "LAAM": case "HVAA": case "ADAM": return ACO_LaunchCall.FoxThree;
            case "MMP": case "MSMC": return ACO_LaunchCall.Drive;
            case "4AGM": return ACO_LaunchCall.Rifle;
            case "LAGM": return ACO_LaunchCall.Magnum;
            case "SCM": return ACO_LaunchCall.Greyhound;
            case "LASM": return ACO_LaunchCall.Bruiser;
            case "UGB": case "LGB": return ACO_LaunchCall.Pickle;
            case "RKT": case "LGR": case "FLAK": return ACO_LaunchCall.Rockets;
            case "RGP": return ACO_LaunchCall.Spear;
            case "RGPD": return ACO_LaunchCall.Spear;
            case "ECM": case "AEWS": case "ESM": return ACO_LaunchCall.Music;
        }
        return ACO_LaunchCall.None;
    }

    /// Setup Check(launch-call-1): 발사 무전 코드를 넣는다 — 특수무장 정의 프리팹, 기체 프리팹의 슬롯 모듈(정의 Id로), 기체의 일반 미사일(Fox Two),
    /// 씬에서 덮어쓴 값. 이미 코드가 있는 무장은 그대로.
    public static void TuneLaunchCalls()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ACO_SpecialWeaponDef probe = AssetDatabase.LoadAssetAtPath<GameObject>(path)?.GetComponent<ACO_SpecialWeaponDef>();
            if (probe == null || probe.Module == null || probe.Module.LaunchCall != ACO_LaunchCall.None || LaunchCallFor(probe.Id) == ACO_LaunchCall.None) { continue; }
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ACO_SpecialWeaponDef def = root.GetComponent<ACO_SpecialWeaponDef>();
                if (def != null && def.Module != null)
                {
                    def.Module.LaunchCall = LaunchCallFor(def.Id);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        var prefabs = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject);
                if (!string.IsNullOrEmpty(path) && !prefabs.Contains(path)) { prefabs.Add(path); }
            }
        }
        int n = 0;
        foreach (string path in prefabs)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int c = ApplyLaunchCalls(root);
                if (c > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); n += c; }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        // 씬에서 값을 덮어썼거나 프리팹이 아닌 기체
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                if (m.LaunchCall != ACO_LaunchCall.None) { continue; }
                ACO_LaunchCall want = WantedLaunchCall(m);
                if (want == ACO_LaunchCall.None) { continue; }
                Undo.RecordObject(m, "ACO launch call");
                m.LaunchCall = want;
                PrefabUtility.RecordPrefabInstancePropertyModifications(m);
                EditorUtility.SetDirty(m);
                n++;
            }
        }
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"[ACO] 발사 무전: 무장 모듈 {n}개에 코드를 넣었습니다(정의 프리팹 포함 — 이미 있던 코드는 그대로).");
    }

    /// 한 기체(프리팹 내용)의 무장 모듈에 코드를 넣는다. 넣은 수.
    private static int ApplyLaunchCalls(GameObject root)
    {
        int n = 0;
        foreach (ACO_DFUNC_Missile m in root.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
        {
            if (m.LaunchCall != ACO_LaunchCall.None) { continue; }
            ACO_LaunchCall want = WantedLaunchCall(m);
            if (want == ACO_LaunchCall.None) { continue; }
            m.LaunchCall = want;
            EditorUtility.SetDirty(m);
            n++;
        }
        return n;
    }

    /// 이 모듈이 받을 코드: 특수무장 슬롯 모듈이면 그 슬롯의 정의 Id로, 아니면 일반 미사일 계열(Missile)은 Fox Two.
    private static ACO_LaunchCall WantedLaunchCall(ACO_DFUNC_Missile m)
    {
        ACO_DFUNC_Special special = m.GetComponentInParent<ACO_DFUNC_Special>(true);
        if (special != null && special.Modules != null && special.ModuleIds != null)
        {
            int k = System.Array.IndexOf(special.Modules, m);
            if (k >= 0 && k < special.ModuleIds.Length) { return LaunchCallFor(special.ModuleIds[k]); }
        }
        if (m.EcmMode) { return ACO_LaunchCall.Music; }
        return m.UpgradeFamily == ACO_UpgradeFamily.Missile ? ACO_LaunchCall.FoxTwo : ACO_LaunchCall.None;
    }

    private static ACO_DFUNC_Missile SlotModule(ACO_DFUNC_Special special, string id)
    {
        int k = special.ModuleIds != null ? System.Array.IndexOf(special.ModuleIds, id) : -1;
        return k >= 0 && special.Modules != null && k < special.Modules.Length ? special.Modules[k] as ACO_DFUNC_Missile : null;
    }

    /// SASM(Short-range Aerial Suppression Missile): 근거리 대공. 근접 신관이 매우 커서(45m) 스치기만 해도 터지고,
    /// 범위 피해(50m)로 편대의 옆 기체까지 친다. 강화는 특수 대공 탭(폭발 범위 강화는 없다).
    private static void ApplySASM(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 16, 9f, 2000f, 45f, 1.5f, 200f, 900f, 350f, 90f, 45f);
        m.MissileSplash = true;
        m.SplashRadius = 50f; m.MinSplashFraction = 0.6f;
    }

    /// LAAM: 장거리 요격 대공. 락온 7km(락온 거리 풀업 17.5km) · 2초. 6-262: 느리게 출발해(가속 200) 멀리 갈수록 가장 빨라진다(최고 2400 — HVAA 1900보다 빠름).
    /// 7km 약 6.9초, 17.5km 약 11.8초(기체 250m/s 발사, 멈춘 표적). 선회 110 — 최고 속도에서 반경 약 1.25km라 직진하는 폭격기·수송기 요격용.
    public const float LaamSpeed = 2400f, LaamAccel = 200f, LaamTurn = 110f;
    private static void ApplyLAAM(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 16, 10f, 7000f, 45f, 2f, 200f, LaamSpeed, LaamAccel, LaamTurn, 12f);
    }

    /// QAAM: 근접전. 넓은 탐색(60도), 빠른 락온(0.5초), 매우 큰 선회율(360).
    private static void ApplyQAAM(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 16, 8f, 2000f, 60f, 0.5f, 200f, 900f, 400f, 360f, 9f);
    }

    /// HVAA: 고속(1900). 6-262: 가속 1500 — 약 1초 만에 최고 속도, 단거리(2km)에서 가장 빨리 꽂힌다(1km 약 1.0초). 덜 돈다(70).
    public const float HvaaAccel = 1500f;
    private static void ApplyHVAA(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 24, 10f, 2000f, 45f, 1.5f, 200f, 1900f, HvaaAccel, 70f, 10f);
    }

    /// HPAA: 고위력(400). 넓은 근접 신관(20m), 장전이 느리다.
    private static void ApplyHPAA(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 12, 14f, 2000f, 45f, 1.5f, 400f, 800f, 300f, 90f, 20f);
    }

    /// FLAK: 무유도 대공 로켓. 누르고 있으면 0.12초마다 연사, 적 항공기 마커 중심이 100m 안에 드는 순간 터져 범위(150m)로 맞힌다.
    /// 락온이 없어 기총처럼 앞을 겨눠 쏜다 — 편대·폭격기·헬기 상대, 플레어와 무관. 강화는 특수 대공 탭(피해·탄수·장전).
    /// 6-263: 피해 30 → 50. 신관이 거의 늘 범위 가장자리(약 95m)에서 터져 실제 약 절반(25)이 들어간다 — 전투기 8발, 에이스(600) 24발,
    /// 총 약 1,350(ADAM 1,200과 비슷). 풀업 약 62/발 · 250/초(무유도라 에이스엔 실제로 절반쯤 — CCAA 167/초 근처, 대에이스는 CCAA).
    public const float FlakDamage = 50f;
    private static void ApplyFLAK(ACO_DFUNC_Missile m)
    {
        m.UpgradeFamily = ACO_UpgradeFamily.SpecialAAM;
        m.TargetLayers = 0;
        m.MaxLockTargets = 1;
        m.AllowUnguidedFire = true;
        m.HoldToFire = true;
        m.FireInterval = 0.12f;
        m.SlotCount = 6;
        m.MaxAmmo = 54;
        m.SlotReloadTime = 3f;
        m.Damage = FlakDamage;
        m.SplashRadius = 150f;
        m.MinSplashFraction = 0.2f;
        m.MaxSpeed = 900f;
        m.Acceleration = 900f;
        m.GuidanceMode = 0;
        m.CrossLockIndicator = true;
        m.ProximityRadius = 100f;
        m.ProximityAnyEnemy = true;
        m.InheritVelocity = true;
        m.AllowFiringWhenGrounded = false;
        m.NumPreInstantiated = 8;
    }

    /// CCAA(Counter-Countermeasure AAM): 대응책 대응 시커라 플레어·채프·노칭(에이스 태양·코브라 미끼 포함)이 통하지 않는 대에이스 무장.
    /// 6-262 상향: 락온 2.5 → 1.5초, 선회 70 → 90. 대가는 좁은 락온 각도(30도)와 긴 장전(CcaaReload). 유도는 직접 추적(비례항법은 동기화 탓에 오히려 덜 맞는다).
    /// 6-473(사용자 2026-12-10): 장전 12 → 16초 — 풀업 · 2발 연사 기준 보스 7종 합계 시간이 QAAM보다 약 15% 빠르게(12초는 약 35% 빨랐다).
    public const float CcaaLockTime = 1.5f, CcaaTurn = 90f, CcaaReload = 18f;   // 6-473 16초 → 18초(사용자 2026-12-10)
    private static void ApplyCCAA(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 20, CcaaReload, 2000f, 30f, CcaaLockTime, 200f, 900f, 300f, CcaaTurn, 9f);
        m.IgnoreCountermeasures = true;
    }

    /// ADAM(Area Denial Air Munition): 투하(1초) 뒤 점화해 느리게(최고 250m/s) 가장 가까운 적을 쫓는다(락온했으면 그 표적, 전방위 시커).
    /// 표적이 아니어도 적 항공기가 300m 안을 지나면 터지고, 범위 피해 400m로 편대를 한꺼번에 친다. 표적이 먼저 격추되면 가장 가까운 다른 적으로 옮긴다.
    /// 플레어에 속아도 근접 신관이 원래 표적에도 반응하므로 범위 안이면 맞는다. 슬롯 2 / 8발 / 18초, 피해 150.
    /// 값은 기체 프리팹 기준(2026-12-10 — 예전 카탈로그는 400 · 300m/s · 범위 120m · 신관 35m · 슬롯 1 · 6발 · 투하 0.8초였다).
    /// 6-474(사용자 2026-12-10): 가장자리 피해 0.5 → AdamEdge(0.25) — 속았을 때(약 290m) 피해 64% → 46%, 플레어가 베테랑부터 다시 의미를 갖게.
    public const float AdamEdge = 0.25f;
    private static void ApplyADAM(ACO_DFUNC_Missile m)
    {
        Guided(m, false, 1, 2, 8, 18f, 4000f, 45f, 1.5f, 150f, 250f, 80f, 60f, 300f);
        m.MissileSplash = true;
        m.SplashRadius = 400f; m.MinSplashFraction = AdamEdge;
        m.ProximityAnyEnemy = true;
        m.AutoTargetNearest = true;
        m.DropTime = 1f;
        m.SeekerAngle = 180f;
        m.MissileLifetime = 35f;
    }

    /// 없는 예제만 만든다(이미 있는 예제·복제한 무장은 건드리지 않는다). 새 예제 무장을 기존 카탈로그에 더할 때.
    [MenuItem("ACO/Weapons/Add Missing Special Weapon Examples")]
    public static void AddMissingExamples()
    {
        CreateExamples(false);
        Debug.Log($"[ACO] 없는 특수무장 예제를 {Folder}에 만들었습니다(있던 것은 그대로). 셋업 검사 [고치기] 또는 기체 셋업으로 기체에 넣으세요.");
    }

    // ───────────── 설치 ─────────────

    /// 폴더의 무장 정의(목록 순서 → ID 순).
    public static List<ACO_SpecialWeaponDef> LoadDefs()
    {
        var defs = new List<ACO_SpecialWeaponDef>();
        if (!AssetDatabase.IsValidFolder(Folder)) { return defs; }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { Folder }))
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            ACO_SpecialWeaponDef def = go != null ? go.GetComponent<ACO_SpecialWeaponDef>() : null;
            if (def != null) { defs.Add(def); }
        }
        defs.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder) : string.CompareOrdinal(a.Id, b.Id));
        return defs;
    }

    /// 쓸 수 있는 정의(ID 빈칸·중복·모듈 없음은 오류를 남기고 뺀다).
    public static List<ACO_SpecialWeaponDef> LoadValidDefs()
    {
        var seen = new HashSet<string>();
        var valid = new List<ACO_SpecialWeaponDef>();
        foreach (ACO_SpecialWeaponDef d in LoadDefs())
        {
            if (string.IsNullOrEmpty(d.Id)) { Debug.LogError($"[ACO] 특수무장 정의 '{d.name}'의 Id가 비어 있어 건너뜁니다.", d); continue; }
            if (!seen.Add(d.Id)) { Debug.LogError($"[ACO] 특수무장 ID '{d.Id}'가 둘 이상입니다('{d.name}') — 건너뜁니다.", d); continue; }
            if (d.Module == null) { Debug.LogError($"[ACO] 특수무장 정의 '{d.name}'에 Module(자식의 ACO_DFUNC_Missile)이 없어 건너뜁니다.", d); continue; }
            valid.Add(d);
        }
        return valid;
    }

    /// 셋업 검사 [고치기]: 씬의 모든 특수무장 슬롯에 없는 모듈을 넣고 격납고 목록을 맞춘 뒤 Bake.
    [MenuItem("ACO/Weapons/Install Special Weapons")]
    public static void Install()
    {
        int modules = InstallModules();
        InstallEcm();
        ACO_SceneBaker.BakeNeighbors();   // Bake가 격납고 목록도 맞춘다(SyncLoadouts)
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"[ACO] 특수무장 카탈로그: 기체 모듈 {modules}개를 넣고 격납고 목록을 맞췄습니다.");
    }

    private const string EcmLoopPath = "Assets/ACO_Addon/Audio/Generated/ACO_Ecm_Loop.wav";

    private static ACO_RadarContacts FindEcmHub()
    {
        foreach (ACO_DFUNC_Missile m in Object.FindObjectsOfType<ACO_DFUNC_Missile>(true))
        {
            if (m.EcmMode) { return Object.FindObjectOfType<ACO_RadarContacts>(true); }
        }
        return null;
    }

    /// ECM 모듈이 있는데 구역 소리가 없는가.
    public static bool EcmSoundMissing()
    {
        ACO_RadarContacts contacts = FindEcmHub();
        return contacts != null && (contacts.transform.Find("EcmSound") == null || contacts.transform.Find("EnemyJamSound") == null);
    }

    /// ECM 설치: 먼저 들어간 모듈의 미사일을 비우고, 구역 안에서 들리는 2D 루프를 만든다. 연결은 Bake가 한다.
    private static void InstallEcm()
    {
        ACO_RadarContacts contacts = FindEcmHub();
        if (contacts == null) { return; }
        foreach (ACO_DFUNC_Missile m in Object.FindObjectsOfType<ACO_DFUNC_Missile>(true))
        {
            if (!m.EcmMode || m.Missile == null) { continue; }
            Undo.RecordObject(m, "ACO ECM");
            m.Missile = null;
            PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            EditorUtility.SetDirty(m);
        }
        Transform soundObj = contacts.transform.Find("EcmSound");
        if (soundObj == null)
        {
            soundObj = new GameObject("EcmSound").transform;
            soundObj.SetParent(contacts.transform, false);
            Undo.RegisterCreatedObjectUndo(soundObj.gameObject, "ACO ECM sound");
        }
        EnsureEnemyJamSound(contacts);
        AudioSource sound = soundObj.GetComponent<AudioSource>();
        if (sound == null) { sound = soundObj.gameObject.AddComponent<AudioSource>(); }
        if (sound.clip != null) { return; }
        sound.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(EcmLoopPath);
        sound.loop = true;
        sound.playOnAwake = false;
        sound.spatialBlend = 0f;
        sound.volume = 0.45f;
        EditorUtility.SetDirty(sound);
    }


    /// 적 재밍 구역 소리(6-332): ECM 루프를 낮은 음 · 작게 — 아군 ECM(ECM SUPPORT)과 귀로 구분된다. 연결은 Bake가 한다.
    private static void EnsureEnemyJamSound(ACO_RadarContacts contacts)
    {
        Transform t = contacts.transform.Find("EnemyJamSound");
        if (t == null)
        {
            t = new GameObject("EnemyJamSound").transform;
            t.SetParent(contacts.transform, false);
            Undo.RegisterCreatedObjectUndo(t.gameObject, "ACO enemy jam sound");
        }
        AudioSource a = t.GetComponent<AudioSource>();
        if (a == null) { a = t.gameObject.AddComponent<AudioSource>(); }
        if (a.clip != null) { return; }
        a.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(EcmLoopPath);
        a.loop = true;
        a.playOnAwake = false;
        a.spatialBlend = 0f;
        a.volume = 0.35f;
        a.pitch = 0.62f;
        EditorUtility.SetDirty(a);
    }

    /// 씬의 모든 특수무장 슬롯에 없는 모듈을 넣는다(새 예제 정의부터 만든다). 넣은 수.
    /// 기체가 프리팹이면 기체 프리팹 파일에 넣는다 — 씬의 기체는 프리팹을 따라간다(슬롯 배열을 씬에서 덮어쓴 기체는 되돌린다: SyncSceneSlots).
    /// 프리팹이 아닌 씬 기체만 씬에 넣는다.
    private static int InstallModules()
    {
        EnsureExamples();
        int modules = 0;
        var prefabs = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                SaccEntity entity = special.GetComponentInParent<SaccEntity>(true);
                string path = entity != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(entity.gameObject) : null;
                if (!string.IsNullOrEmpty(path))
                {
                    if (!prefabs.Contains(path)) { prefabs.Add(path); }
                    continue;
                }
                ACO_DFUNC_Missile primary = FindPrimary(entity);
                if (entity == null || primary == null)
                {
                    Debug.LogWarning($"[ACO] 특수무장 슬롯 '{special.name}': 기체 또는 일반 미사일(ACO_DFUNC_Missile)을 찾지 못해 모듈을 넣지 못했습니다.", special);
                    continue;
                }
                modules += InstallVehicle(entity, special, primary, null);
            }
        }
        foreach (string path in prefabs)
        {
            modules += InstallInPrefab(path);
            SyncSceneSlots(path);
        }
        return modules;
    }

    /// 기체 프리팹 파일 하나의 특수무장 슬롯에 없는 모듈을 넣고 저장한다. 넣은 수.
    private static int InstallInPrefab(string path)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            int n = 0;
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                SaccEntity entity = special.GetComponentInParent<SaccEntity>(true);
                ACO_DFUNC_Missile primary = FindPrimary(entity);
                if (entity == null || primary == null)
                {
                    Debug.LogWarning($"[ACO] {path}의 특수무장 슬롯 '{special.name}': 기체 또는 일반 미사일을 찾지 못해 모듈을 넣지 못했습니다.");
                    continue;
                }
                n += InstallVehicle(entity, special, primary, null);
            }
            if (n > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log($"[ACO] 특수무장 모듈 {n}개를 기체 프리팹에 넣었습니다: {path}");
            }
            return n;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static readonly string[] SlotArrays = { "Modules", "ModuleIds", "ModuleVisuals", "ModuleHudLabels", "ModuleMfdLabels", "ModuleDialIcons" };

    /// 씬의 이 프리팹 기체들: 특수무장 슬롯 배열을 씬에서 덮어쓴 것(예전에 씬에 설치하던 때 남은 것)은 프리팹 값으로 되돌린다 —
    /// 그대로 두면 덮어쓴 배열 길이에 막혀 프리팹에 새로 넣은 모듈이 씬 기체에 안 나온다. 되돌려 슬롯에서 빠진 씬 전용 모듈(같은 ID가 프리팹에 있는 중복)은 끈다.
    public static void SyncSceneSlots(string path)
    {
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject) != path) { continue; }
                var so = new SerializedObject(special);
                bool reverted = false;
                foreach (string name in SlotArrays)
                {
                    SerializedProperty p = so.FindProperty(name);
                    if (p == null || !p.prefabOverride) { continue; }
                    PrefabUtility.RevertPropertyOverride(p, InteractionMode.UserAction);
                    reverted = true;
                }
                if (!reverted) { continue; }
                SaccEntity entity = special.GetComponentInParent<SaccEntity>(true);
                Debug.Log($"[ACO] '{(entity != null ? entity.name : special.name)}': 씬에서 덮어쓴 특수무장 슬롯 배열을 프리팹 값으로 되돌렸습니다.", special);
                foreach (ACO_DFUNC_Missile m in special.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
                {
                    if (!PrefabUtility.IsAddedGameObjectOverride(m.gameObject) || !m.gameObject.activeSelf) { continue; }
                    if (special.Modules != null && System.Array.IndexOf(special.Modules, (UdonSharpBehaviour)m) >= 0) { continue; }
                    Undo.RecordObject(m.gameObject, "ACO special slot sync");
                    m.gameObject.SetActive(false);
                    Debug.Log($"[ACO] '{m.name}': 슬롯에 없는 씬 전용 중복 모듈이라 껐습니다(지우지 않음 — 필요 없으면 직접 지우세요).", m);
                }
            }
        }
    }

    /// 셋업 검사용: 이 씬에서 특수무장 슬롯 배열을 덮어쓴 프리팹 기체 수.
    public static int CountSceneSlotOverrides()
    {
        int n = 0;
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(special)) { continue; }
                var so = new SerializedObject(special);
                foreach (string name in SlotArrays)
                {
                    SerializedProperty p = so.FindProperty(name);
                    if (p != null && p.prefabOverride) { n++; break; }
                }
            }
        }
        return n;
    }

    /// 셋업 검사 [고치기]: 씬 기체의 슬롯 배열 덮어쓰기를 프리팹 값으로 되돌린다(Bake로 다시 잇는다).
    public static void RevertSceneSlotOverrides()
    {
        var paths = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special special in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(special.gameObject);
                if (!string.IsNullOrEmpty(path) && !paths.Contains(path)) { paths.Add(path); }
            }
        }
        foreach (string path in paths) { SyncSceneSlots(path); }
        ACO_SceneBaker.BakeNeighbors();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    /// Bake가 부른다: 씬의 격납고 목록을 정의에 맞춘다(바뀐 게 있을 때만 기록). 정의가 없으면 아무것도 안 한다.
    public static void SyncLoadouts()
    {
        List<ACO_SpecialWeaponDef> defs = LoadValidDefs();
        if (defs.Count == 0) { return; }
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_Loadout loadout in root.GetComponentsInChildren<ACO_Loadout>(true))
            {
                int added = AddToLoadout(loadout, defs);
                if (added > 0) { Debug.Log($"[ACO] 격납고 '{loadout.name}' 목록에 특수무장 {added}개를 더했습니다.", loadout); }
            }
        }
    }

    /// 기체 하나: 정의마다 슬롯에 같은 ID 모듈이 없으면 넣는다. 같은 ID가 SAV 기능 모듈(예전 방식)이면 빼고 ACO 모듈로 바꾼다. 넣은 수.
    public static int InstallVehicle(SaccEntity entity, ACO_DFUNC_Special special, ACO_DFUNC_Missile primary, Text fallbackAmmo)
    {
        int n = 0;
        foreach (ACO_SpecialWeaponDef d in LoadValidDefs())
        {
            int existing = special.ModuleIds != null ? System.Array.IndexOf(special.ModuleIds, d.Id) : -1;
            DFUNC_Bomb savSource = null;
            if (existing >= 0)
            {
                UdonSharpBehaviour old = special.Modules != null && existing < special.Modules.Length ? special.Modules[existing] : null;
                if (old is ACO_DFUNC_Missile) { continue; }
                Undo.RecordObject(special, "ACO special module");
                special.Modules = ACO_PlayerMissileSetup.RemoveAt(special.Modules, existing);
                special.ModuleIds = ACO_PlayerMissileSetup.RemoveAt(special.ModuleIds, existing);
                if (special.ModuleVisuals != null && existing < special.ModuleVisuals.Length) { special.ModuleVisuals = ACO_PlayerMissileSetup.RemoveAt(special.ModuleVisuals, existing); }
                if (special.ModuleHudLabels != null && existing < special.ModuleHudLabels.Length) { special.ModuleHudLabels = ACO_PlayerMissileSetup.RemoveAt(special.ModuleHudLabels, existing); }
                if (special.ModuleMfdLabels != null && existing < special.ModuleMfdLabels.Length) { special.ModuleMfdLabels = ACO_PlayerMissileSetup.RemoveAt(special.ModuleMfdLabels, existing); }
                if (special.ModuleDialIcons != null && existing < special.ModuleDialIcons.Length) { special.ModuleDialIcons = ACO_PlayerMissileSetup.RemoveAt(special.ModuleDialIcons, existing); }
                savSource = old as DFUNC_Bomb;
                if (old != null) { ACO_PlayerMissileSetup.UdonBehaviourEnabled(old, false); }
                Debug.Log($"[ACO] '{entity.name}': 예전 SAV 모듈 {d.Id}('{(old != null ? old.name : "-")}')을 ACO 모듈로 바꿉니다.", special);
            }
            if (InstallModule(entity, special, primary, d, fallbackAmmo, savSource)) { n++; }
        }
        return n;
    }

    /// 격납고 목록: 없는 ID는 더하고, 있는 ID는 이름·설명·가격·아이콘을 정의 값으로 맞춘 뒤 정의 순서(SortOrder)로 정렬한다. 새로 더한 수. 그대로면 기록하지 않는다.
    private static int AddToLoadout(ACO_Loadout loadout, List<ACO_SpecialWeaponDef> defs)
    {
        var ids = new List<string>(loadout.SpecialIds ?? new string[0]);
        int n = ids.Count;
        var names = Pad(loadout.SpecialNames, n, i => ids[i]);
        var descs = Pad(loadout.SpecialDescriptions, n, i => "");
        var prices = Pad(loadout.SpecialPrices, n, i => 0);
        var icons = Pad(loadout.SpecialIcons, n, i => ACO_HUDBuilder.SpecialIcon(ids[i]));
        var cats = Pad(loadout.SpecialCategories, n, i => ACO_Loadout.CAT_OTHER);
        bool hasPreview = loadout.PreviewVisuals != null && loadout.PreviewVisuals.Length > 0;
        var previews = Pad(loadout.PreviewVisuals, n, i => (GameObject)null);
        int added = 0;
        foreach (ACO_SpecialWeaponDef d in defs)
        {
            int k = ids.IndexOf(d.Id);
            if (k < 0)
            {
                ids.Add(d.Id); names.Add(""); descs.Add(""); prices.Add(0); icons.Add(null); cats.Add(ACO_Loadout.CAT_OTHER); previews.Add(null);
                k = ids.Count - 1;
                added++;
            }
            names[k] = string.IsNullOrEmpty(d.DisplayName) ? d.Id : d.DisplayName;
            descs[k] = d.Description;
            prices[k] = Mathf.Max(d.Price, 0);
            icons[k] = d.Icon != null ? d.Icon : ACO_HUDBuilder.SpecialIcon(d.Id);
            cats[k] = CategoryOf(d);
        }
        // 순서: 정의 순서(SortOrder — 격납고 패널 기준)로 맞춘다 — 예전엔 패널마다 없는 ID를 끝에 따로 붙여 격납고 · 브리핑실 순서가 달라졌다. 정의에 없는 ID는 끝에 원래 순서로
        var order = new List<int>();
        for (int i = 0; i < ids.Count; i++) { order.Add(i); }
        order.Sort((x, y) =>
        {
            int dx = defs.FindIndex(d => d.Id == ids[x]);
            int dy = defs.FindIndex(d => d.Id == ids[y]);
            if (dx < 0) { dx = 100000 + x; }
            if (dy < 0) { dy = 100000 + y; }
            return dx.CompareTo(dy);
        });
        ids = order.ConvertAll(i => ids[i]);
        names = order.ConvertAll(i => names[i]);
        descs = order.ConvertAll(i => descs[i]);
        prices = order.ConvertAll(i => prices[i]);
        icons = order.ConvertAll(i => icons[i]);
        cats = order.ConvertAll(i => cats[i]);
        previews = order.ConvertAll(i => previews[i]);
        bool statsChanged = SyncLoadoutStats(loadout, ids, defs);
        if (hasPreview && AlignPreviewVisuals(loadout, ids, previews))
        {
            Undo.RecordObject(loadout, "ACO special preview");
            loadout.PreviewVisuals = previews.ToArray();
            statsChanged = true;
            ACO_F35BStudio.LinkLoadouts();   // F-35B 무장 미리보기도 같은 순서로(6-376 4e)
            ACO_F14Studio.LinkLoadouts();    // F-14도(6-413)
        }
        // 프레스티지 무장: 목록 순서대로 필요한 횟수(정의에 없는 ID = 0)
        var prest = ids.ConvertAll(id => { ACO_SpecialWeaponDef d = defs.Find(x => x.Id == id); return d != null ? Mathf.Max(d.PrestigeRequired, 0) : 0; });
        if (!Same(loadout.SpecialPrestige, prest))
        {
            Undo.RecordObject(loadout, "ACO special prestige");
            loadout.SpecialPrestige = prest.ToArray();
            statsChanged = true;
        }
        if (Same(loadout.SpecialIds, ids) && Same(loadout.SpecialNames, names) && Same(loadout.SpecialDescriptions, descs)
            && Same(loadout.SpecialPrices, prices) && Same(loadout.SpecialIcons, icons) && Same(loadout.SpecialCategories, cats))
        {
            if (statsChanged) { PrefabUtility.RecordPrefabInstancePropertyModifications(loadout); EditorUtility.SetDirty(loadout); }
            return 0;
        }
        Undo.RecordObject(loadout, "ACO special catalog");
        loadout.SpecialIds = ids.ToArray();
        loadout.SpecialNames = names.ToArray();
        loadout.SpecialDescriptions = descs.ToArray();
        loadout.SpecialPrices = prices.ToArray();
        loadout.SpecialIcons = icons.ToArray();
        loadout.SpecialCategories = cats.ToArray();
        PrefabUtility.RecordPrefabInstancePropertyModifications(loadout);
        EditorUtility.SetDirty(loadout);
        return added;
    }

    /// 미리보기 무장 이름이 ID와 다른 묶음(예전 씬 이름).
    private static readonly Dictionary<string, string> PreviewAlias = new Dictionary<string, string> { { "RKT", "Rocket" } };

    /// 격납고 미리보기 목록(PreviewVisuals — 전시 기체 WeaponVis 아래 무장 묶음)을 목록 순서에 맞춘다(2026-11-26: RGP-D가 TLP 앞에 끼면서 손으로 맞춘 목록이 한 칸 밀렸다).
    /// 칸마다 WeaponVis 아래 이름(앞뒤 공백 무시)이 ID(또는 별칭)인 묶음. 없으면 원래 칸을 두되, 그 묶음 이름이 다른 무장 ID면 비운다(경고). previews를 고치고 바뀌었으면 true.
    private static bool AlignPreviewVisuals(ACO_Loadout loadout, List<string> ids, List<GameObject> previews)
    {
        Transform vis = null;
        foreach (GameObject g in loadout.PreviewVisuals) { if (g != null && g.transform.parent != null) { vis = g.transform.parent; break; } }
        if (vis == null) { return false; }
        var byName = new Dictionary<string, GameObject>();
        foreach (Transform c in vis) { string key = c.name.Trim(); if (!byName.ContainsKey(key)) { byName[key] = c.gameObject; } }
        for (int i = 0; i < ids.Count; i++)
        {
            string want = PreviewAlias.TryGetValue(ids[i], out string alias) ? alias : ids[i];
            if (byName.TryGetValue(want, out GameObject g)) { previews[i] = g; continue; }
            GameObject cur = previews[i];
            if (cur != null && ids.Contains(cur.name.Trim()) && cur.name.Trim() != ids[i])
            {
                Debug.LogWarning($"[ACO] 격납고 '{loadout.name}' 미리보기: {ids[i]} 칸에 다른 무장 묶음 '{cur.name}'이 있어 비웁니다 — '{vis.name}' 아래에 '{ids[i]}' 묶음을 두세요.", loadout);
                previews[i] = null;
            }
            else if (cur == null) { Debug.LogWarning($"[ACO] 격납고 '{loadout.name}' 미리보기: '{vis.name}' 아래에 '{ids[i]}' 묶음이 없습니다.", loadout); }
        }
        return !Same(loadout.PreviewVisuals, previews);
    }

    /// 무장 상세 수치(6-353): 정의 모듈 · 탄 프리팹에서 읽어 격납고 배열(ids 순서)에 넣는다. 바뀌었으면 true(기록은 부른 쪽).
    private static bool SyncLoadoutStats(ACO_Loadout loadout, List<string> ids, List<ACO_SpecialWeaponDef> defs)
    {
        int n = ids.Count;
        var dmg = new float[n]; var salvo = new int[n]; var splash = new float[n]; var ammo = new int[n]; var reload = new float[n];
        var lockR = new float[n]; var maxR = new float[n]; var turn = new float[n]; var fam = new int[n]; var flags = new int[n];
        var speed = new float[n]; var accel = new float[n];
        for (int i = 0; i < n; i++)
        {
            fam[i] = -1;
            ACO_SpecialWeaponDef d = defs.Find(x => x.Id == ids[i]);
            ACO_DFUNC_Missile m = d != null ? d.Module : null;
            if (m == null) { flags[i] = ACO_Loadout.STAT_F_NOSTATS; continue; }
            if (m.EcmMode)
            {
                // 재밍 포드: 범위(레이더 허브 EcmRange — 없으면 5km) · 가동 시간 · 재충전. 강화 없음
                ACO_RadarContacts hub = Object.FindObjectOfType<ACO_RadarContacts>(true);
                maxR[i] = hub != null ? hub.EcmRange : 5000f;
                dmg[i] = m.EcmDuration;
                reload[i] = m.SlotReloadTime;
                flags[i] = m.EsmMode ? ACO_Loadout.STAT_F_ECM | ACO_Loadout.STAT_F_ESM : ACO_Loadout.STAT_F_ECM;
                continue;
            }
            if (m.GunPodMode)
            {
                // 건 포드: 포드 수(StatSalvo — 기체 설치 전 정의엔 총구가 없어 2) 한 줄 + 기총과 같다는 한 줄
                salvo[i] = m.LaunchPoints != null && m.LaunchPoints.Length > 0 ? m.LaunchPoints.Length : 2;
                flags[i] = ACO_Loadout.STAT_F_GUNPOD;
                continue;
            }
            if (m.LaserMode)
            {
                // 레이저 포드(6-357): 초당 피해 · 조사 시간(StatSplash 자리 — 범위 피해가 없다) · 탄수 · 재충전 · 사거리. 강화 없음, CIWS · 기만체 무시
                dmg[i] = m.LaserDps;
                splash[i] = m.LaserDuration;
                ammo[i] = m.MaxAmmo;
                reload[i] = m.SlotReloadTime;
                maxR[i] = m.LaserRange;
                lockR[i] = m.LockRange;   // 조준 보정(락온) 거리
                salvo[i] = m.LaserBeam2 != null ? 2 : 1;   // 빔 수(TLP-D 2 — 6-469)
                flags[i] = ACO_Loadout.STAT_F_LASER | ACO_Loadout.STAT_F_NO_CIWS | ACO_Loadout.STAT_F_DECOY_IMMUNE;
                continue;
            }
            dmg[i] = m.Damage;
            salvo[i] = m.OneMissilePerTarget ? Mathf.Max(m.MaxLockTargets, 1) : 1;
            splash[i] = m.SplashRadius;
            ammo[i] = m.MaxAmmo;
            reload[i] = m.SlotReloadTime;
            turn[i] = m.TurnRate;
            switch (m.UpgradeFamily)
            {
                case ACO_UpgradeFamily.SpecialAAM: fam[i] = ACO_PlayerProgress.FAMILY_SP_AAM; break;
                case ACO_UpgradeFamily.SpecialAGM: fam[i] = ACO_PlayerProgress.FAMILY_SP_AGM; break;
                case ACO_UpgradeFamily.SpecialBomb: fam[i] = ACO_PlayerProgress.FAMILY_SP_BOMB; break;
                case ACO_UpgradeFamily.Missile: fam[i] = ACO_PlayerProgress.FAMILY_MISSILE; break;
            }
            bool guided = m.TargetLayers.value != 0;
            bool air = guided && (m.TargetLayers.value & (1 << 30)) == 0;
            int f = 0;
            if (guided) { f |= ACO_Loadout.STAT_F_LOCK; lockR[i] = m.LockRange; }
            if (guided && m.AllowUnguidedFire) { f |= ACO_Loadout.STAT_F_UNGUIDED; }
            if (air) { f |= ACO_Loadout.STAT_F_AIR; }
            ACO_Ordnance o = m.Missile != null ? m.Missile.GetComponent<ACO_Ordnance>() : null;
            // 탄 최고 속도 · 가속도: 미사일 = 모듈 값(초기 속도가 더 크면 그것 — RGP), 로켓 = 모듈 · 탄 중 큰 최고 속도, 폭탄 = 없음(물려받는 속도로 떨어진다)
            if (o == null) { speed[i] = Mathf.Max(m.MaxSpeed, m.MuzzleSpeed); accel[i] = m.Acceleration; }
            else if (o.Acceleration > 0f || m.Acceleration > 0f) { speed[i] = Mathf.Max(m.MaxSpeed, o.MaxSpeed); accel[i] = m.Acceleration > 0f ? m.Acceleration : o.Acceleration; }
            else if (o.MaxInheritSpeed > 0f) { speed[i] = o.MaxInheritSpeed; f |= ACO_Loadout.STAT_F_DROP; }   // 폭탄: 투하 때 물려받는 속도 상한(6-349 — 마하 1.5)
            if (o != null)
            {
                f |= ACO_Loadout.STAT_F_NO_CIWS;
                if (o.Acceleration <= 0f)
                {
                    // 폭탄: 물려받는 속도 상한 / 저항 — 수명 안에서 날아가는 수평 거리 상한
                    float v = o.MaxInheritSpeed > 0f ? o.MaxInheritSpeed : 340f;
                    maxR[i] = o.Drag > 0f ? v / o.Drag * (1f - Mathf.Exp(-o.Drag * Mathf.Max(o.MaxLifetime, 1f))) : v * Mathf.Max(o.MaxLifetime, 1f);
                }
                else { maxR[i] = Mathf.Max(m.MaxSpeed, o.MaxSpeed) * Mathf.Max(o.MaxLifetime, 1f); }
            }
            else
            {
                // 유도 미사일(ACO_Missile): 적 CIWS는 적 항공기 · 지상(29, 30)을 노린 미사일을 막는다 — 공대공도 함선 근처 표적이면 요격된다. LASM은 함선 상대로는 안 된다
                f |= m.SeaSkim ? ACO_Loadout.STAT_F_CIWS_IMMUNE : ACO_Loadout.STAT_F_CIWS;
                // 기만체: 유도 미사일은 플레어 · 연막에 속는다(ACO_FlareDispenser — 전투기 플레어, 호위 유닛 연막). IgnoreCountermeasures면 무시
                if (guided) { f |= m.IgnoreCountermeasures ? ACO_Loadout.STAT_F_DECOY_IMMUNE : ACO_Loadout.STAT_F_DECOY; }
            }
            flags[i] = f;
        }
        bool changed = !SameArr(loadout.StatDamage, dmg) || !SameArr(loadout.StatSalvo, salvo) || !SameArr(loadout.StatSplash, splash) || !SameArr(loadout.StatAmmo, ammo)
            || !SameArr(loadout.StatReload, reload) || !SameArr(loadout.StatLockRange, lockR) || !SameArr(loadout.StatMaxRange, maxR) || !SameArr(loadout.StatTurn, turn)
            || !SameArr(loadout.StatFamily, fam) || !SameArr(loadout.StatFlags, flags) || !SameArr(loadout.StatSpeed, speed) || !SameArr(loadout.StatAccel, accel);
        if (!changed) { return false; }
        Undo.RecordObject(loadout, "ACO special stats");
        loadout.StatDamage = dmg; loadout.StatSalvo = salvo; loadout.StatSplash = splash; loadout.StatAmmo = ammo; loadout.StatReload = reload;
        loadout.StatLockRange = lockR; loadout.StatMaxRange = maxR; loadout.StatTurn = turn; loadout.StatFamily = fam; loadout.StatFlags = flags; loadout.StatSpeed = speed; loadout.StatAccel = accel;
        return true;
    }

    private static bool SameArr<T>(T[] a, T[] b)
    {
        if (a == null || b == null || a.Length != b.Length) { return false; }
        for (int i = 0; i < a.Length; i++) { if (!Equals(a[i], b[i])) { return false; } }
        return true;
    }

    /// 정의의 격납고 분류(ACO_Loadout.CAT_*). Auto면 모듈의 강화 계열로.
    public static int CategoryOf(ACO_SpecialWeaponDef d)
    {
        switch (d.Category)
        {
            case ACO_WeaponCategory.AirToAir: return ACO_Loadout.CAT_AAM;
            case ACO_WeaponCategory.AirToGround: return ACO_Loadout.CAT_AGM;
            case ACO_WeaponCategory.Bomb: return ACO_Loadout.CAT_BOMB;
            case ACO_WeaponCategory.Other: return ACO_Loadout.CAT_OTHER;
        }
        if (d.Module == null) { return ACO_Loadout.CAT_OTHER; }
        switch (d.Module.UpgradeFamily)
        {
            case ACO_UpgradeFamily.SpecialAAM: return ACO_Loadout.CAT_AAM;
            case ACO_UpgradeFamily.SpecialAGM: return ACO_Loadout.CAT_AGM;
            case ACO_UpgradeFamily.SpecialBomb: return ACO_Loadout.CAT_BOMB;
        }
        return ACO_Loadout.CAT_OTHER;
    }

    private static bool Same<T>(T[] a, List<T> b)
    {
        if (a == null || a.Length != b.Count) { return false; }
        for (int i = 0; i < a.Length; i++) { if (!Equals(a[i], b[i])) { return false; } }
        return true;
    }

    private static List<T> Pad<T>(T[] array, int n, System.Func<int, T> fill)
    {
        var list = new List<T>();
        for (int i = 0; i < n; i++) { list.Add(array != null && i < array.Length ? array[i] : fill(i)); }
        return list;
    }

    /// 기체의 일반 미사일(특수무장 슬롯 밖의 ACO_DFUNC_Missile).
    private static ACO_DFUNC_Missile FindPrimary(SaccEntity entity)
    {
        if (entity == null) { return null; }
        foreach (ACO_DFUNC_Missile m in entity.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
        {
            if (m.GetComponentInParent<ACO_DFUNC_Special>(true) == null && !m.HeadAim) { return m; }   // 후방석 미사일(6-362, HeadAim)은 일반 미사일이 아니다
        }
        return null;
    }

    /// 정의의 모듈을 슬롯 아래에 복제하고 기체에 묶인 칸을 채운다.
    private static bool InstallModule(SaccEntity entity, ACO_DFUNC_Special special, ACO_DFUNC_Missile primary, ACO_SpecialWeaponDef def,
        Text fallbackAmmo, DFUNC_Bomb savSource)
    {
        GameObject go = Object.Instantiate(def.Module.gameObject, special.transform, false);
        go.name = "Module_" + def.Id;
        Undo.RegisterCreatedObjectUndo(go, "ACO special module");
        ACO_DFUNC_Missile m = go.GetComponent<ACO_DFUNC_Missile>();
        if (m == null) { Object.DestroyImmediate(go); return false; }

        bool ordnance = m.Missile != null && m.Missile.GetComponent<ACO_Ordnance>() != null;
        if (m.Missile == null && !m.EcmMode && !m.LaserMode && !m.GunPodMode) { m.Missile = primary.Missile; }   // ECM · 레이저는 쏠 것이 없다
        m.SAVControl = primary.SAVControl;
        m.HUDControl = primary.HUDControl;
        m.TargetingTransform = primary.TargetingTransform;
        m.FireKey = primary.FireKey;
        m.ObstacleLayers = primary.ObstacleLayers;
        m.WorldParent = primary.WorldParent;
        m.TargetIndicator = null;   // 락온 표시는 표적 마커가 한다
        m.WeaponAnimator = null;

        // 같은 슬롯의 다른 모듈: 폭탄·로켓이면 그 발사 지점·소리, 잔탄 글자는 슬롯 모듈끼리 같이 쓴다(장착된 하나만 쓴다).
        ACO_DFUNC_Missile ordnanceSource = null;
        ACO_DFUNC_Missile textSource = null;
        if (special.Modules != null)
        {
            foreach (UdonSharpBehaviour b in special.Modules)
            {
                var other = b as ACO_DFUNC_Missile;
                if (other == null) { continue; }
                if (textSource == null && (other.AmmoText != null || other.AmmoTextTMP != null || other.AmmoTextTMPUGUI != null)) { textSource = other; }
                if (ordnanceSource == null && other.Missile != null && other.Missile.GetComponent<ACO_Ordnance>() != null
                    && other.LaunchPoints != null && other.LaunchPoints.Length > 0) { ordnanceSource = other; }
            }
        }
        // 폭탄·로켓인데 슬롯에 ACO 폭탄/로켓이 없으면 기체의 SAV 폭탄/로켓(DFUNC_Bomb — 로켓은 이름에 rocket)에서 가져오고, 그 SAV 기능은 다이얼에서 빼고 끈다.
        if (ordnance && ordnanceSource == null)
        {
            DFUNC_Bomb sav = savSource != null ? savSource : FindSavOrdnance(entity, m.Acceleration > 0f);
            if (sav != null)
            {
                if (sav.BombLaunchPoints != null && sav.BombLaunchPoints.Length > 0) { m.LaunchPoints = sav.BombLaunchPoints; }
                if (sav.LaunchSound != null) { m.LaunchSound = sav.LaunchSound; }
                if (sav.WorldParent != null) { m.WorldParent = sav.WorldParent; }
                if (fallbackAmmo == null) { fallbackAmmo = sav.HUDText_Bomb_ammo; }
                Undo.RecordObject(entity, "ACO special module");
                ACO_PlayerMissileSetup.ClearFrom(entity.Dial_Functions_L, sav);
                ACO_PlayerMissileSetup.ClearFrom(entity.Dial_Functions_R, sav);
                PrefabUtility.RecordPrefabInstancePropertyModifications(entity);
                EditorUtility.SetDirty(entity);
                ACO_PlayerMissileSetup.UdonBehaviourEnabled(sav, false);
            }
        }
        if (ordnance && ordnanceSource != null)
        {
            m.LaunchPoints = ordnanceSource.LaunchPoints;
            m.LaunchSound = ordnanceSource.LaunchSound;
        }
        else if (ordnance && m.LaunchPoints != null && m.LaunchPoints.Length > 0) { }   // SAV 폭탄/로켓에서 가져왔다
        else
        {
            m.LaunchPoints = primary.LaunchPoints;
            m.LaunchSound = primary.LaunchSound;
        }
        bool guided = m.TargetLayers.value != 0;
        m.IdleSound = guided ? primary.IdleSound : null;
        m.LockingSound = guided ? primary.LockingSound : null;
        m.LockedSound = guided ? primary.LockedSound : null;
        if (textSource != null)
        {
            m.AmmoText = textSource.AmmoText;
            m.AmmoTextTMP = textSource.AmmoTextTMP;
            m.AmmoTextTMPUGUI = textSource.AmmoTextTMPUGUI;
        }
        else if (fallbackAmmo != null) { m.AmmoText = fallbackAmmo; }
        else { Debug.LogWarning($"[ACO] '{entity.name}': {def.Id} 모듈의 잔탄 글자를 찾지 못했습니다(슬롯에 다른 모듈이 없음). 모듈의 AmmoText를 직접 넣으세요.", m); }

        Undo.RecordObject(special, "ACO special module");
        special.Modules = Append(special.Modules, (UdonSharpBehaviour)m);
        special.ModuleIds = Append(special.ModuleIds, def.Id);
        // 표시 배열은 모듈 수에 맞춰 늘린다(새 칸은 비움 — 인스펙터에서 채운다)
        special.ModuleVisuals = ACO_DFUNC_SpecialEditor.Fit(special.ModuleVisuals, special.Modules.Length);
        special.ModuleHudLabels = ACO_DFUNC_SpecialEditor.Fit(special.ModuleHudLabels, special.Modules.Length);
        special.ModuleMfdLabels = ACO_DFUNC_SpecialEditor.Fit(special.ModuleMfdLabels, special.Modules.Length);
        special.ModuleDialIcons = ACO_DFUNC_SpecialEditor.Fit(special.ModuleDialIcons, special.Modules.Length);
        PrefabUtility.RecordPrefabInstancePropertyModifications(special);
        EditorUtility.SetDirty(special);
        EditorUtility.SetDirty(m);
        if (m.AmmoText != null || m.AmmoTextTMPUGUI != null) { ACO_PlayerMissileSetup.BuildSlotBars(m); }
        // HUD · MFD 탄종 글자(원본 'SP.W' · 'MFD_SP.W' 복제 — 예전엔 비워 두어 새 무장(RGP-D)을 고르면 글자가 안 바뀌었다, 2026-11-26)
        GameObject hudT = ACO_DFUNC_SpecialEditor.FindInVehicle(special, ACO_DFUNC_SpecialEditor.HudTemplateName);
        GameObject mfdT = ACO_DFUNC_SpecialEditor.FindInVehicle(special, ACO_DFUNC_SpecialEditor.MfdTemplateName);
        if (hudT != null || mfdT != null) { ACO_DFUNC_SpecialEditor.BuildLabels(special, hudT, mfdT, true); }
        Debug.Log($"[ACO] '{entity.name}': 특수무장 모듈 {def.Id}를 넣었습니다(정의 '{def.name}').", m);
        return true;
    }

    private static DFUNC_Bomb FindSavOrdnance(SaccEntity entity, bool rocket)
    {
        foreach (DFUNC_Bomb b in entity.GetComponentsInChildren<DFUNC_Bomb>(true))
        {
            if (b.name.ToLowerInvariant().Contains("rocket") == rocket) { return b; }
        }
        return null;
    }

    private static T[] Append<T>(T[] array, T item)
    {
        var list = new List<T>(array ?? new T[0]) { item };
        return list.ToArray();
    }

    /// 셋업 검사: 씬 기체 슬롯에서 HUD · MFD 탄종 글자가 빠진 모듈 수.
    public static int CountMissingLabels()
    {
        int n = 0;
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special s in root.GetComponentsInChildren<ACO_DFUNC_Special>(true)) { n += ACO_DFUNC_SpecialEditor.CountMissingLabels(s); }
        }
        return n;
    }

    /// [고치기]: 글자가 빠진 슬롯의 기체 프리팹마다 HUD · MFD 탄종 글자를 만든다(있는 글자는 이름만 다시 맞춘다).
    public static void BuildMissingLabels()
    {
        var paths = new List<string>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (ACO_DFUNC_Special s in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
            {
                if (ACO_DFUNC_SpecialEditor.CountMissingLabels(s) == 0) { continue; }
                SaccEntity e = s.GetComponentInParent<SaccEntity>(true);
                string p = e != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(e.gameObject) : null;
                if (string.IsNullOrEmpty(p))
                {
                    Debug.Log("[ACO] " + ACO_DFUNC_SpecialEditor.BuildLabels(s, ACO_DFUNC_SpecialEditor.FindInVehicle(s, ACO_DFUNC_SpecialEditor.HudTemplateName),
                        ACO_DFUNC_SpecialEditor.FindInVehicle(s, ACO_DFUNC_SpecialEditor.MfdTemplateName), true));
                    continue;
                }
                if (!paths.Contains(p)) { paths.Add(p); }
            }
        }
        foreach (string p in paths)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(p);
            try
            {
                var log = new System.Text.StringBuilder();
                foreach (ACO_DFUNC_Special s in root.GetComponentsInChildren<ACO_DFUNC_Special>(true))
                {
                    log.Append(ACO_DFUNC_SpecialEditor.BuildLabels(s, ACO_DFUNC_SpecialEditor.FindInVehicle(s, ACO_DFUNC_SpecialEditor.HudTemplateName),
                        ACO_DFUNC_SpecialEditor.FindInVehicle(s, ACO_DFUNC_SpecialEditor.MfdTemplateName), true)).Append(' ');
                }
                PrefabUtility.SaveAsPrefabAsset(root, p);
                Debug.Log($"[ACO] 특수무장 HUD · MFD 글자: {p} — {log}");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    /// 셋업 검사용: 설치가 필요한 정의 수(격납고 목록이나 어떤 기체 슬롯에 없는 ID).
    public static int CountNotInstalled()
    {
        List<ACO_SpecialWeaponDef> defs = LoadDefs();
        if (defs.Count == 0) { return 0; }
        var loadouts = new List<ACO_Loadout>();
        var specials = new List<ACO_DFUNC_Special>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            loadouts.AddRange(root.GetComponentsInChildren<ACO_Loadout>(true));
            specials.AddRange(root.GetComponentsInChildren<ACO_DFUNC_Special>(true));
        }
        int missing = 0;
        foreach (ACO_SpecialWeaponDef d in defs)
        {
            bool ok = true;
            foreach (ACO_Loadout l in loadouts) { if (l.SpecialIds == null || System.Array.IndexOf(l.SpecialIds, d.Id) < 0) { ok = false; } }
            foreach (ACO_DFUNC_Special s in specials) { if (s.ModuleIds == null || System.Array.IndexOf(s.ModuleIds, d.Id) < 0) { ok = false; } }
            if (!ok) { missing++; }
        }
        return missing;
    }
}
