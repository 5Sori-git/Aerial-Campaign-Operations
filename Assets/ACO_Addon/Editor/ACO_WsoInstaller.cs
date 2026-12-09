using System.Collections.Generic;
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using SaccFlightAndVehicles;
using ACO;

/// F형 후방석 미사일(6-362) 설치: E형 프리팹(ACO_AirframeInstaller.EPath — 기체 편집은 프리팹에서)에
///  - 후방석 모듈 "WSO_MSL": 일반 미사일(DFUNC_MSL)의 사본 — 탄 · 슬롯 · 락온 · 성능 · 발사 지점(LaunchPoints)이 같다. 조종사 다이얼에는 넣지 않고
///    SaccEntity 확장 목록에 넣어 보급 · 재무장 · 리셋 · 폭발 이벤트만 받는다. HeadAim(시선 락온) 켬, 시커 무시 1초, 조종사 HUD 참조(표적 표시 · 슬롯 막대 ·
///    잔탄 글자 · 날개 미사일 애니메이터 · CCIP · HUD 기준점)는 비운다 — 날개에 보이는 미사일은 조종사 탄 기준 그대로.
///  - 뒷좌석 화면(ACO_RearCockpit) 아래 "WSO_Weapon"(ACO_WsoWeapon): 뒷자리에 앉은 화면에서 모듈을 켜고 뒷자리 사람 강화를 적용한다.
/// 기체 형식 설치(ACO_AirframeInstaller.Install)가 뒷좌석 화면을 다시 만들 때도 부른다. 표적 · 진행도 연결은 Bake.
public static class ACO_WsoInstaller
{
    public const string ModuleName = "WSO_MSL";
    public const string WeaponName = "WSO_Weapon";
    public const float SeekerFreeTime = 2f;   // 6-435: 1 → 2초(사용자 2026-12-07 "후방석 미사일 2초까지 시커각외 표적 안놓지게")

    [MenuItem("ACO/Airframe Variant/Install Rear Seat Missile In E Prefab")]
    public static void InstallInEPrefab()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        try
        {
            if (!Ensure(root)) { return; }
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
            Debug.Log("[ACO] 후방석 미사일(6-362)을 E형 프리팹에 넣었습니다(WSO_MSL · WSO_Weapon). Bake 하세요.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
    }

    /// E형 프리팹에 설치돼 있는가(Setup Check).
    public static bool IsInstalled()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (asset == null) { return true; }   // 기체 프리팹이 없으면 검사하지 않는다
        ACO_RearCockpit rc = asset.GetComponentInChildren<ACO_RearCockpit>(true);
        if (rc == null) { return true; }      // 기체 형식(F)이 아직 없으면 해당 없음
        ACO_DFUNC_Missile m = FindModule(asset);
        ACO_WsoWeapon w = rc.GetComponentInChildren<ACO_WsoWeapon>(true);
        ACO_DFUNC_Missile msl = asset.GetComponentsInChildren<ACO_DFUNC_Missile>(true).FirstOrDefault(x => x.name == "DFUNC_MSL");
        return m != null && w != null && w.Module == m && w.Airframe != null && Mathf.Approximately(m.SeekerFreeTime, SeekerFreeTime) && SameAsBasic(m, msl)
            && BackingsSeparate(m, msl) && (msl == null || !msl.HeadAim);
    }

    /// 일반 미사일과 성능 · 탄이 같은가(일반 미사일을 나중에 조정하면 [고치기]로 다시 복사하게).
    private static bool SameAsBasic(ACO_DFUNC_Missile w, ACO_DFUNC_Missile b)
    {
        if (b == null) { return true; }
        return w.Missile == b.Missile && w.MaxAmmo == b.MaxAmmo && w.SlotCount == b.SlotCount && Mathf.Approximately(w.SlotReloadTime, b.SlotReloadTime)
            && Mathf.Approximately(w.Damage, b.Damage) && Mathf.Approximately(w.LockAngle, b.LockAngle) && Mathf.Approximately(w.LockTime, b.LockTime)
            && Mathf.Approximately(w.LockRange, b.LockRange) && Mathf.Approximately(w.MaxSpeed, b.MaxSpeed) && Mathf.Approximately(w.TurnRate, b.TurnRate)
            && w.UpgradeFamily == b.UpgradeFamily;
    }

    /// 무장 필드만 복사한다(Unity 내장 m_* · U# 숨은 필드 제외).
    private static void CopyWeaponFields(ACO_DFUNC_Missile src, ACO_DFUNC_Missile dst)
    {
        var s = new SerializedObject(src);
        var d = new SerializedObject(dst);
        SerializedProperty it = s.GetIterator();
        bool enter = true;
        while (it.Next(enter))
        {
            enter = false;
            if (it.name.StartsWith("m_") || it.name.StartsWith("_udonSharp")) { continue; }
            d.CopyFromSerializedProperty(it);
        }
        d.ApplyModifiedPropertiesWithoutUndo();
    }

    /// 후방석 프록시와 일반 미사일 프록시가 각자 자기 UdonBehaviour를 쓰는가(위 복사 사고 검사).
    public static bool BackingsSeparate(ACO_DFUNC_Missile wso, ACO_DFUNC_Missile msl)
    {
        if (wso == null || msl == null) { return true; }
        VRC.Udon.UdonBehaviour a = UdonSharpEditorUtility.GetBackingUdonBehaviour(wso);
        VRC.Udon.UdonBehaviour b = UdonSharpEditorUtility.GetBackingUdonBehaviour(msl);
        return a != null && b != null && a != b && a.gameObject == wso.gameObject && b.gameObject == msl.gameObject;
    }

    /// 후방석 모듈: 이름(WSO_MSL)으로 찾고, 없으면 일반 미사일이 아닌 HeadAim 모듈.
    private static ACO_DFUNC_Missile FindModule(GameObject root)
    {
        ACO_DFUNC_Missile[] all = root.GetComponentsInChildren<ACO_DFUNC_Missile>(true);
        foreach (ACO_DFUNC_Missile m in all) { if (m.name == ModuleName) { return m; } }
        foreach (ACO_DFUNC_Missile m in all) { if (m.HeadAim && !m.RadarDesignate && m.name != "DFUNC_MSL") { return m; } }   // F-14 RIO 피닉스(6-415)는 따로
        return null;
    }

    /// 프리팹 내용(LoadPrefabContents 루트)에 모듈 · 입력을 넣고 맞춘다. 실패하면 false.
    public static bool Ensure(GameObject root)
    {
        SaccEntity entity = root.GetComponentInChildren<SaccEntity>(true);
        ACO_RearCockpit rc = root.GetComponentInChildren<ACO_RearCockpit>(true);
        ACO_AirframeVariant variant = root.GetComponentInChildren<ACO_AirframeVariant>(true);
        // 일반 미사일은 이름으로 찾는다(HeadAim으로 거르면, 복사 사고로 HeadAim이 켜진 DFUNC_MSL을 못 찾아 고치지 못했다)
        ACO_DFUNC_Missile msl = root.GetComponentsInChildren<ACO_DFUNC_Missile>(true).FirstOrDefault(x => x.name == "DFUNC_MSL");
        if (entity == null || rc == null || variant == null || msl == null)
        {
            Debug.LogError("[ACO] 후방석 미사일: 기체(SaccEntity) · 뒷좌석 화면(ACO_RearCockpit — 기체 형식 설치) · 기체 형식 스위치 · 일반 미사일(DFUNC_MSL) 중 없는 것이 있습니다.");
            return false;
        }

        // 복사 사고 복구(2026-11-24): 후방석 프록시가 DFUNC_MSL의 UdonBehaviour를 함께 쓰면 그 모듈은 버리고 새로 복제,
        // 일반 미사일은 HeadAim을 끄고 자기 UdonBehaviour에 다시 쓴다 — 그대로 값만 맞추면 CopyProxyToUdon이 조종사 미사일을 또 덮어쓴다
        ACO_DFUNC_Missile wso = FindModule(root);
        if (wso != null && !BackingsSeparate(wso, msl))
        {
            Debug.LogWarning("[ACO] 후방석 미사일: WSO_MSL이 일반 미사일(DFUNC_MSL)의 UdonBehaviour를 함께 씁니다 — WSO_MSL을 새로 만들고 일반 미사일 값을 되돌립니다.");
            Object.DestroyImmediate(wso.gameObject);
            wso = null;
        }
        if (msl.HeadAim)
        {
            msl.HeadAim = false;
            msl.SeekerFreeTime = 0f;
        }
        UdonSharpEditorUtility.CopyProxyToUdon(msl);

        // ① 모듈: DFUNC_MSL 옆에 사본(이미 있으면 그대로 두고 값만 맞춘다)
        if (wso == null)
        {
            GameObject copy = Object.Instantiate(msl.gameObject, msl.transform.parent);
            copy.name = ModuleName;
            wso = copy.GetComponent<ACO_DFUNC_Missile>();
        }
        else
        {
            // 이미 있으면 일반 미사일의 지금 값을 다시 복사한다(나중에 일반 미사일을 조정해도 같게 — 아래에서 후방석 값만 다시 넣는다).
            // CopySerialized는 쓰지 않는다: U# 숨은 필드(_udonSharpBackingUdonBehaviour)까지 복사해 후방석 프록시가 DFUNC_MSL의 UdonBehaviour를 가리키고,
            // CopyProxyToUdon이 조종사 일반 미사일 데이터를 후방석 값(HeadAim)으로 덮어썼다(2026-11-24 검토).
            CopyWeaponFields(msl, wso);
        }
        wso.HeadAim = true;
        wso.SeekerFreeTime = SeekerFreeTime;
        wso.FireKey = KeyCode.Space;
        wso.HUDControl = null;          // 락온 기준 = 이 화면 머리(HeadAim)
        wso.TargetIndicator = null;     // 조종사 HUD 표적 표시
        wso.SlotBarTemplate = null;     // 조종사 HUD 슬롯 막대
        wso.SlotReadyIndicators = null;
        wso.SelectedObjects = null;
        wso.CcipReticle = null;
        wso.AmmoText = null;            // 조종사 잔탄 글자
        wso.AmmoTextTMP = null;
        wso.AmmoTextTMPUGUI = null;
        wso.WeaponAnimator = null;      // 날개 미사일 모형(조종사 탄 기준) — 후방석 발사가 바꾸지 않게
        wso.LaunchPoints = msl.LaunchPoints;   // 일반 미사일과 같은 발사 지점(사용자)
        UdonSharpEditorUtility.CopyProxyToUdon(wso);

        // SAV 확장 목록(보급 · 재무장 · 리셋 · 폭발 · 탑승 이벤트). 다이얼에는 넣지 않는다(조종사가 고를 수 없다).
        var ext = new List<UdonSharpBehaviour>(entity.ExtensionUdonBehaviours ?? new UdonSharpBehaviour[0]);
        ext.RemoveAll(x => x == null);   // 위에서 버린 모듈 자리
        if (!ext.Contains(wso)) { ext.Add(wso); }
        entity.ExtensionUdonBehaviours = ext.ToArray();
        if (entity.Dial_Functions_R != null && entity.Dial_Functions_R.Contains(wso)) { entity.Dial_Functions_R = entity.Dial_Functions_R.Where(x => x != wso).ToArray(); }
        if (entity.Dial_Functions_L != null && entity.Dial_Functions_L.Contains(wso)) { entity.Dial_Functions_L = entity.Dial_Functions_L.Where(x => x != wso).ToArray(); }
        UdonSharpEditorUtility.CopyProxyToUdon(entity);

        // ② 입력 · 강화(뒷좌석 화면 아래 — F형 부품 묶음이라 E형이면 꺼짐)
        Transform wt = rc.transform.Find(WeaponName);
        if (wt == null)
        {
            wt = new GameObject(WeaponName).transform;
            wt.SetParent(rc.transform, false);
        }
        ACO_WsoWeapon w = wt.GetComponent<ACO_WsoWeapon>();
        if (w == null) { w = wt.gameObject.AddUdonSharpComponent<ACO_WsoWeapon>(); }
        w.Airframe = variant;
        w.Module = wso;
        UdonSharpEditorUtility.CopyProxyToUdon(w);
        ACO_SyncModeFixer.FixHierarchy(root, false);
        return true;
    }
}
