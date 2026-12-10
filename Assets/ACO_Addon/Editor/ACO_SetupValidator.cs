using System;
using System.Collections.Generic;
using UdonSharp;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SaccFlightAndVehicles;
using ACO;
using Object = UnityEngine.Object;

/// 셋업 검사 창(메뉴 ACO → Setup Check...). 씬을 훑어 ACO 셋업에서 빠진 것을 목록으로 보여 준다 — 오류(빨강: 이대로면 동작 안 함),
/// 경고(노랑: 일부 기능이 꺼짐), 정보(회색: 선택 기능). 자동으로 고칠 수 있는 항목은 [고치기], 직접 손봐야 하는 항목은 [선택]으로 그 오브젝트를 고른다.
/// 고치기는 기존 메뉴(Create ..., Add Upgrade Extension, 프리팹 다시 만들기 등)를 그대로 부르고, 끝나면 Bake와 다시 검사를 한다.
public partial class ACO_SetupValidator : EditorWindow
{
    private const int OK = 0;
    private const int INFO = 1;
    private const int WARN = 2;
    private const int ERROR = 3;

    private const string PrefabDir = "Assets/ACO_Addon/Prefabs";

    private class Item
    {
        public string Group;
        public int Severity;
        public string Text;
        public Object Target;
        public Action Fix;
        public bool Manual;      // 자동 수정 모두에서 뺀다(끄기처럼 직접 보고 눌러야 하는 것)
        public string IgnoreId;  // 있으면 무시 버튼을 보여 준다(ACO_PrefabTuning 항목 ID)
    }

    private readonly List<Item> _items = new List<Item>();
    private Vector2 _scroll;
    private bool _showOk;

    [MenuItem("ACO/Setup Check...", false, 1)]
    public static void Open()
    {
        var w = GetWindow<ACO_SetupValidator>("ACO Setup Check");
        w.minSize = new Vector2(520f, 400f);
        w.Run();
    }

    private void OnFocus() { Run(); }

    // ───────────── 화면 ─────────────

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (GUILayout.Button("다시 검사", EditorStyles.toolbarButton, GUILayout.Width(80f))) { Run(); }
            if (GUILayout.Button("Bake", EditorStyles.toolbarButton, GUILayout.Width(60f))) { ACO_SceneBaker.BakeNeighbors(); Run(); }
            int fixable = 0;
            foreach (Item it in _items) { if (it.Fix != null && !it.Manual && it.Severity > OK) { fixable++; } }
            using (new EditorGUI.DisabledScope(fixable == 0))
            {
                if (GUILayout.Button($"자동 수정 {fixable}개 모두", EditorStyles.toolbarButton, GUILayout.Width(130f))) { FixAll(); }
            }
            GUILayout.FlexibleSpace();
            _showOk = GUILayout.Toggle(_showOk, "통과 항목 보기", EditorStyles.toolbarButton);
        }

        int errors = 0, warns = 0;
        foreach (Item it in _items) { if (it.Severity == ERROR) { errors++; } else if (it.Severity == WARN) { warns++; } }
        EditorGUILayout.HelpBox(errors == 0 && warns == 0 ? "필수 셋업이 모두 갖춰졌습니다."
            : $"오류 {errors}개(이대로면 동작 안 함), 경고 {warns}개(일부 기능이 꺼짐).", errors > 0 ? MessageType.Error : (warns > 0 ? MessageType.Warning : MessageType.Info));

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        string group = null;
        foreach (Item it in _items)
        {
            if (it.Severity == OK && !_showOk) { continue; }
            if (it.Group != group)
            {
                group = it.Group;
                EditorGUILayout.Space(6f);
                EditorGUILayout.LabelField(group, EditorStyles.boldLabel);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Icon(it.Severity), GUILayout.Width(20f), GUILayout.Height(18f));
                EditorGUILayout.LabelField(it.Text, EditorStyles.wordWrappedLabel);
                using (new EditorGUI.DisabledScope(it.Target == null))
                {
                    if (GUILayout.Button("선택", GUILayout.Width(44f))) { Selection.activeObject = it.Target; EditorGUIUtility.PingObject(it.Target); }
                }
                using (new EditorGUI.DisabledScope(it.Fix == null || it.Severity == OK))
                {
                    if (GUILayout.Button("고치기", GUILayout.Width(52f))) { ApplyFix(it); GUIUtility.ExitGUI(); }
                }
                if (it.IgnoreId != null && GUILayout.Button("무시", GUILayout.Width(44f)))
                {
                    ACO_PrefabTuning.MarkApplied(it.IgnoreId);
                    Run();
                    GUIUtility.ExitGUI();
                }
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private static GUIContent Icon(int severity)
    {
        if (severity == ERROR) { return EditorGUIUtility.IconContent("console.erroricon.sml"); }
        if (severity == WARN) { return EditorGUIUtility.IconContent("console.warnicon.sml"); }
        if (severity == INFO) { return EditorGUIUtility.IconContent("console.infoicon.sml"); }
        return EditorGUIUtility.IconContent("TestPassed");
    }

    private void ApplyFix(Item it)
    {
        // 프로그램 에셋이 없는 U# 스크립트를 고치기가 붙이면 프로그램 없이(None) 붙는다 — 먼저 만들고, 끝나면 다시 잇는다
        try { ACO_UdonPrograms.CreateMissing(); }
        catch (Exception e) { Debug.LogException(e); }
        try { it.Fix(); }
        catch (Exception e) { Debug.LogException(e); }
        try { ACO_UdonPrograms.RelinkAll(); }
        catch (Exception e) { Debug.LogException(e); }
        ACO_SceneBaker.BakeNeighbors();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Run();
    }

    private void FixAll()
    {
        // 고치기가 다른 항목을 바꿀 수 있으므로 한 번에 하나씩 하고 다시 검사한다(최대 40번).
        for (int guard = 0; guard < 40; guard++)
        {
            Item next = null;
            foreach (Item it in _items) { if (it.Fix != null && !it.Manual && it.Severity > OK) { next = it; break; } }
            if (next == null) { break; }
            Action fix = next.Fix;
            try { fix(); }
            catch (Exception e) { Debug.LogException(e); }
            Run();
            // 같은 항목이 그대로 남으면(고칠 수 없음) 멈춘다.
            bool same = false;
            foreach (Item it in _items) { if (it.Text == next.Text && it.Fix != null && it.Severity > OK) { same = true; break; } }
            if (same) { break; }
        }
        ACO_SceneBaker.BakeNeighbors();
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Run();
    }

    // ───────────── 검사 ─────────────

    private void Add(string group, int severity, string text, Object target = null, Action fix = null)
    {
        _items.Add(new Item { Group = group, Severity = severity, Text = text, Target = target, Fix = fix });
    }

    /// 전투기의 보스 에이스 — AI의 Ace 칸(Bake가 넣는다)이 아직 비어 있어도(Bake 전) 자식 컴포넌트로 찾는다. 칸만 보면 Bake 전에 "풀에 에이스가 없다"로 잘못 보여 [고치기]가 에이스를 또 놓는다.
    private static ACO_AceBase AceOf(ACO_NPCFighterAI f)
    {
        if (f == null) { return null; }
        return f.Ace != null ? f.Ace : f.GetComponentInChildren<ACO_AceBase>(true);
    }

    private static List<T> FindAll<T>() where T : Component
    {
        var list = new List<T>();
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            list.AddRange(root.GetComponentsInChildren<T>(true));
        }
        return list;
    }

    private static T FindOne<T>() where T : Component
    {
        List<T> all = FindAll<T>();
        return all.Count > 0 ? all[0] : null;
    }

    private void Run()
    {
        _items.Clear();
        CheckPrograms();
        CheckCore();
        CheckFlow();
        CheckPanels();
        CheckInterior();
        CheckAircraft();
        CheckSceneParts();
        CheckPool();
        CheckCrew();
        CheckBoard();
        CheckSky();
        CheckPrefabVersions();
        CheckTuning();
        Repaint();
    }

    private void CheckPrograms()
    {
        const string g = "U# 프로그램";
        List<MonoScript> missing = ACO_UdonPrograms.MissingPrograms();
        List<UdonSharpBehaviour> broken = ACO_UdonPrograms.BrokenInScene();
        List<string> brokenPrefabs = ACO_UdonPrograms.BrokenPrefabs();
        if (missing.Count == 0 && broken.Count == 0 && brokenPrefabs.Count == 0) { return; }
        var parts = new List<string>();
        if (missing.Count > 0) { parts.Add($"프로그램 에셋이 없는 스크립트 {missing.Count}개(예: {missing[0].name})"); }
        if (broken.Count > 0) { parts.Add($"프로그램 없이 붙은 씬 컴포넌트 {broken.Count}개(예: '{broken[0].name}')"); }
        if (brokenPrefabs.Count > 0) { parts.Add($"그런 컴포넌트가 있는 프리팹 {brokenPrefabs.Count}개(예: {System.IO.Path.GetFileNameWithoutExtension(brokenPrefabs[0])})"); }
        Add(g, ERROR, string.Join(", ", parts) + " — 이대로면 그 스크립트가 돌지 않습니다. [고치기] = 에셋을 만들고(U# 컴파일) 다시 잇기(넣어 둔 값은 그대로). 다른 항목보다 먼저 고치세요.",
            broken.Count > 0 ? broken[0] : null, ACO_UdonPrograms.Fix);
    }

    private void CheckCore()
    {
        const string g = "핵심";
        Single<ACO_MissionManager>(g, "미션 관리자", ERROR, ACO_SceneBaker.CreateMissionManager);
        ACO_MissionGenerator gen = Single<ACO_MissionGenerator>(g, "미션 생성기", ERROR, ACO_SceneBaker.CreateMissionGenerator);
        if (gen != null)
        {
            int units = (gen.Fighters != null ? gen.Fighters.Length : 0) + (gen.GroundUnits != null ? gen.GroundUnits.Length : 0);
            if (units == 0) { Add(g, WARN, "생성기 풀에 NPC가 없습니다 — 생성기(또는 UnitPoolRoot) 아래에 NPC 프리팹을 두고 Bake하세요.", gen, ACO_SceneBaker.BakeNeighbors); }
            else { Add(g, OK, $"생성기 풀: 전투기 {(gen.Fighters != null ? gen.Fighters.Length : 0)}, 지상 {(gen.GroundUnits != null ? gen.GroundUnits.Length : 0)}", gen); }
            if (gen.HexTerrain == null) { Add(g, INFO, "육각 지형이 없습니다(선택) — 리롤·작전 테이블 지형이 꺼집니다. ACO → Create Hex Terrain.", gen, ACO_SceneBaker.CreateHexTerrain); }
            else if (!ACO_TerrainLook.IsApplied())
            {
                Add(g, INFO, "육각 지형이 예전 높이대 머티리얼(단색)이거나 나무가 없습니다(선택) — [고치기] = 자연 지형 머티리얼(높이·경사·숲·절벽 지층, 육각 경계가 덜 보임) + 나무 적용.", gen.HexTerrain, ACO_TerrainLook.Apply);
            }

            // NPC 전투기 플레어 장치(예전 프리팹은 AI 안에 플레어가 있었다 — 지금은 ACO_FlareDispenser)
            var noFlares = new List<ACO_NPCFighterAI>();
            if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && f.Flares == null) { noFlares.Add(f); } } }
            if (noFlares.Count > 0)
            {
                Add(g, WARN, $"NPC 전투기 {noFlares.Count}기에 플레어 장치(ACO_FlareDispenser)가 없어 플레어를 못 뿌립니다 — 프리팹을 다시 만들거나 [고치기](장치를 붙이고 'Flare' 파티클을 잇는다).", noFlares[0], () =>
                {
                    foreach (ACO_NPCFighterAI f in noFlares) { AddFlareDispenser(f); }
                });
            }

            // 폭격기 요격 페이즈
            int bombers = 0;
            if (gen.EscortUnits != null) { foreach (ACO_EscortUnit u in gen.EscortUnits) { if (u != null && u.Hostile) { bombers++; } } }
            if (bombers > 0) { Add(g, OK, $"적 폭격기 {bombers}대(요격 페이즈)", gen); }
            else
            {
                ACO_MissionGenerator genB = gen;
                Add(g, INFO, "생성기 풀에 적 폭격기가 없어 요격 페이즈가 나오지 않습니다(선택) — [고치기]는 NPC_Bomber 4대를 풀 아래에 놓는다.", gen, () =>
                {
                    if (!ACO_PrefabBuilder.Exists("NPC_Bomber")) { ACO_PrefabBuilder.BuildBomber(); }
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf("NPC_Bomber"));
                    if (prefab == null) { return; }
                    Transform parent = genB.UnitPoolRoot != null ? genB.UnitPoolRoot : genB.transform;
                    for (int k = 0; k < 4; k++)
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                        go.transform.localPosition = new Vector3(k * 60f, 0f, 0f);
                        Undo.RegisterCreatedObjectUndo(go, "ACO bomber");
                    }
                    ACO_SceneBaker.BakeNeighbors();
                });
            }

            // 페이즈 모듈 — 기본 페이즈 코드가 없어 모듈이 없으면 페이즈가 나오지 않는다
            ACO_MissionManager mgrModules = FindOne<ACO_MissionManager>();
            if (mgrModules != null)
            {
                ACO_PhaseModule[] mods = mgrModules.GetComponentsInChildren<ACO_PhaseModule>(true);
                int normal = 0;
                int bonus = 0;
                foreach (ACO_PhaseModule m in mods) { if (m.Enabled) { if (m.BonusOnly) { bonus++; } else { normal++; } } }
                if (normal == 0) { Add(g, WARN, "미션 관리자 아래에 켜진 페이즈 모듈이 없습니다 — 페이즈가 나오지 않습니다. [고치기] = 기본 모듈 10개 만들기.", mgrModules, ACO_PhaseModuleSetup.CreateDefaults); }
                else { Add(g, OK, $"페이즈 모듈 {normal}개, 보너스 모듈 {bonus}개", mgrModules); }
            }

            // 분신 에이스 형제(슈퍼에이스 HEADS·TAILS — 풀에 하나씩)
            bool hasHeads = false, hasTails = false;
            string names = "";
            if (gen.Fighters != null)
            {
                foreach (ACO_NPCFighterAI f in gen.Fighters)
                {
                    ACO_AceBase twin = f != null ? AceOf(f) : null;
                    if (twin == null || twin.GetAceKind() != ACO_AceBase.KIND_TWIN) { continue; }
                    if (twin.GetAceName() == "TAILS") { hasTails = true; } else { hasHeads = true; }
                    names += (names.Length > 0 ? ", " : "") + twin.GetAceName();
                }
            }
            // SHADE 편대(풀에 4기)
            int shades = 0;
            if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && AceOf(f) != null && AceOf(f).GetAceKind() == ACO_AceBase.KIND_SHADE) { shades++; } } }
            if (shades >= ACO_PrefabBuilder.ShadePoolSize) { Add(g, OK, $"SHADE 편대 {shades}기", gen); }
            else
            {
                ACO_MissionGenerator genRef2 = gen;
                int need = ACO_PrefabBuilder.ShadePoolSize - shades;
                Add(g, WARN, $"생성기 풀의 SHADE가 {shades}기입니다 — SHADE 편대 페이즈가 {(shades > 0 ? $"{shades}기로" : "나오지 않는다")}{(shades > 0 ? " 나온다" : "")}. [고치기]는 NPC_Shade {need}기를 풀 아래에 놓는다.", gen, () =>
                {
                    Transform parent = genRef2.UnitPoolRoot != null ? genRef2.UnitPoolRoot : genRef2.transform;
                    if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.ShadePrefab)) { ACO_PrefabBuilder.BuildShade(); }
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.ShadePrefab));
                    if (prefab == null) { return; }
                    for (int k = 0; k < need; k++)
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                        Undo.RegisterCreatedObjectUndo(go, "ACO shade");
                    }
                    Debug.Log($"[ACO] NPC_Shade {need}기를 생성기 풀에 넣었습니다.");
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
            // 8294SQ(6-382 — 풀에 8기, 모델은 gitignore F-15S/MTD)
            if (Object.FindObjectOfType<ACO_Phase8294>(true) != null)
            {
                int n8294 = 0;
                if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && AceOf(f) != null && AceOf(f).GetAceKind() == ACO_AceBase.KIND_8294) { n8294++; } } }
                if (n8294 >= ACO_PrefabBuilder.Pool8294) { Add(g, OK, $"8294SQ {n8294}기", gen); }
                else
                {
                    ACO_MissionGenerator genRef3 = gen;
                    int need = ACO_PrefabBuilder.Pool8294 - n8294;
                    Add(g, WARN, $"생성기 풀의 8294SQ가 {n8294}기입니다 — 8294SQ 페이즈가 {(n8294 > 0 ? $"{n8294}기로 나온다" : "나오지 않는다")}. [고치기]는 NPC_8294 {need}기를 풀 아래에 놓는다(프리팹이 없으면 만든다 — 모델 {ACO_PrefabBuilder.Fbx8294}).", gen, () =>
                    {
                        Transform parent = genRef3.UnitPoolRoot != null ? genRef3.UnitPoolRoot : genRef3.transform;
                        if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.Prefab8294)) { ACO_PrefabBuilder.Build8294(); }
                        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.Prefab8294));
                        if (prefab == null) { return; }
                        for (int k = 0; k < need; k++)
                        {
                            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                            Undo.RegisterCreatedObjectUndo(go, "ACO 8294");
                        }
                        Debug.Log($"[ACO] NPC_8294 {need}기를 생성기 풀에 넣었습니다.");
                        ACO_SceneBaker.BakeNeighbors();
                    });
                }
            }
            // 잠수함 사출 무인기(6-217 — 풀에 SubDronePoolSize기)
            if (Object.FindObjectOfType<ACO_PhaseSubmarine>(true) != null)
            {
                int drones = 0;
                if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && f.Drone) { drones++; } } }
                if (drones >= ACO_PrefabBuilder.SubDronePoolSize) { Add(g, OK, $"잠수함 무인기 {drones}기", gen); }
                else
                {
                    ACO_MissionGenerator genRef3 = gen;
                    int needDrones = ACO_PrefabBuilder.SubDronePoolSize - drones;
                    Add(g, WARN, $"생성기 풀의 잠수함 무인기가 {drones}기입니다 — 잠수함이 부상할 때 무인기를 {(drones > 0 ? "적게" : "")} 사출{(drones > 0 ? "한다" : "하지 못한다")}. [고치기]는 NPC_SubDrone {needDrones}기를 풀 아래에 놓는다(없으면 NPC_Fighter 변형으로 만든다).", gen, () =>
                    {
                        Transform parent = genRef3.UnitPoolRoot != null ? genRef3.UnitPoolRoot : genRef3.transform;
                        if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.SubDronePrefab)) { ACO_PrefabBuilder.BuildSubDrone(); }
                        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.SubDronePrefab));
                        if (prefab == null) { return; }
                        for (int k = 0; k < needDrones; k++)
                        {
                            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                            go.SetActive(false);
                            Undo.RegisterCreatedObjectUndo(go, "ACO sub drone");
                        }
                        Debug.Log($"[ACO] NPC_SubDrone {needDrones}기를 생성기 풀에 넣었습니다.");
                        ACO_SceneBaker.BakeNeighbors();
                    });
                }
            }

            if (hasHeads && hasTails) { Add(g, OK, $"분신 에이스 형제: {names}", gen); }
            else
            {
                ACO_MissionGenerator genRef = gen;
                bool needHeads = !hasHeads, needTails = !hasTails;
                Add(g, WARN, $"생성기 풀의 분신 에이스 형제가 모자랍니다({(names.Length > 0 ? names : "없음")}) — 분신 에이스 페이즈가 {(hasHeads || hasTails ? "1기만 나온다" : "나오지 않는다")}. "
                    + "[고치기]는 빠진 형제(NPC_Heads 형 HEADS / NPC_Tails 동생 TAILS)를 풀 아래에 놓는다.", gen, () =>
                {
                    Transform parent = genRef.UnitPoolRoot != null ? genRef.UnitPoolRoot : genRef.transform;
                    if (needHeads) { PlaceTwins(parent, "NPC_Heads"); }
                    if (needTails) { PlaceTwins(parent, ACO_PrefabBuilder.TwinsTailsPrefab); }
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
        }
        if (gen != null)
        {
            // 레이저 에이스 페이즈
            ACO_NPCFighterAI laser = null;
            if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && AceOf(f) != null && AceOf(f).GetAceKind() == ACO_AceBase.KIND_BORDERLESS) { laser = f; break; } } }
            if (laser != null) { Add(g, OK, $"레이저 에이스 '{AceOf(laser).GetAceName()}'", laser); }
            else if (Object.FindObjectOfType<ACO_PhaseBorderless>(true) != null)
            {
                ACO_MissionGenerator genRef = gen;
                Add(g, WARN, "생성기 풀에 레이저 에이스가 없어 레이저 에이스 페이즈가 나오지 않습니다 — [고치기]는 NPC_Borderless를 풀 아래에 놓는다.", gen, () =>
                {
                    if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.BorderlessPrefab)) { ACO_PrefabBuilder.BuildBorderless(); }
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.BorderlessPrefab));
                    if (prefab == null) { return; }
                    Transform parent = genRef.UnitPoolRoot != null ? genRef.UnitPoolRoot : genRef.transform;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    Undo.RegisterCreatedObjectUndo(go, "ACO laser ace");
                    Selection.activeGameObject = go;
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
        }
        if (gen != null)
        {
            // LUNA 페이즈
            ACO_NPCFighterAI luna = null;
            if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && AceOf(f) != null && AceOf(f).GetAceKind() == ACO_AceBase.KIND_LUNA) { luna = f; break; } } }
            if (luna != null) { Add(g, OK, $"UAV 에이스 '{AceOf(luna).GetAceName()}'", luna); }
            else if (Object.FindObjectOfType<ACO_PhaseLuna>(true) != null)
            {
                ACO_MissionGenerator genRef = gen;
                Add(g, WARN, "생성기 풀에 LUNA가 없어 LUNA 페이즈가 나오지 않습니다 — [고치기]는 NPC_Luna를 풀 아래에 놓는다.", gen, () =>
                {
                    if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.LunaPrefab)) { ACO_PrefabBuilder.BuildLuna(); }
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.LunaPrefab));
                    if (prefab == null) { return; }
                    Transform parent = genRef.UnitPoolRoot != null ? genRef.UnitPoolRoot : genRef.transform;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    Undo.RegisterCreatedObjectUndo(go, "ACO luna");
                    Selection.activeGameObject = go;
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
            // MR. S 페이즈
            ACO_NPCFighterAI mrs = null;
            if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && AceOf(f) != null && AceOf(f).GetAceKind() == ACO_AceBase.KIND_MRS) { mrs = f; break; } } }
            if (mrs != null) { Add(g, OK, $"태양 에이스 '{AceOf(mrs).GetAceName()}'", mrs); }
            else if (Object.FindObjectOfType<ACO_PhaseMrS>(true) != null)
            {
                ACO_MissionGenerator genRef = gen;
                Add(g, WARN, "생성기 풀에 MR. S가 없어 MR. S 페이즈가 나오지 않습니다 — [고치기]는 NPC_MrS를 풀 아래에 놓는다.", gen, () =>
                {
                    if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.MrSPrefab)) { ACO_PrefabBuilder.BuildMrS(); }
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.MrSPrefab));
                    if (prefab == null) { return; }
                    Transform parent = genRef.UnitPoolRoot != null ? genRef.UnitPoolRoot : genRef.transform;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    Undo.RegisterCreatedObjectUndo(go, "ACO mr s");
                    Selection.activeGameObject = go;
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
            // 스칼렛1 페이즈(6-407)
            ACO_NPCFighterAI scarlet = null;
            if (gen.Fighters != null) { foreach (ACO_NPCFighterAI f in gen.Fighters) { if (f != null && AceOf(f) != null && AceOf(f).GetAceKind() == ACO_AceBase.KIND_SCARLET) { scarlet = f; break; } } }
            if (scarlet != null) { Add(g, OK, $"붉은 폭풍 에이스 '{AceOf(scarlet).GetAceName()}'", scarlet); }
            else if (Object.FindObjectOfType<ACO_PhaseScarlet>(true) != null)
            {
                ACO_MissionGenerator genRef = gen;
                Add(g, WARN, "생성기 풀에 스칼렛1이 없어 스칼렛1 페이즈가 나오지 않습니다 — [고치기]는 NPC_Scarlet을 풀 아래에 놓는다.", gen, () =>
                {
                    if (!ACO_PrefabBuilder.Exists(ACO_PrefabBuilder.ScarletPrefab)) { ACO_PrefabBuilder.BuildScarlet(); }
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.ScarletPrefab));
                    if (prefab == null) { return; }
                    Transform parent = genRef.UnitPoolRoot != null ? genRef.UnitPoolRoot : genRef.transform;
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    Undo.RegisterCreatedObjectUndo(go, "ACO scarlet");
                    Selection.activeGameObject = go;
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
            // LUNA 모델(Tools/aco_luna_model.py): 프리팹이 아직 상자 모델이면 다시 만든다 — 풀 검사와 따로(예전엔 else로 묶여 모델이 정상이면 풀에 있어도 "없음"이 떴다)
            GameObject lunaAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(ACO_PrefabBuilder.LunaPrefab));
            Transform lunaModel = lunaAsset != null ? lunaAsset.transform.Find("Model") : null;
            MeshFilter lunaMf = lunaModel != null ? lunaModel.GetComponent<MeshFilter>() : null;
            if (lunaMf != null && AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.LunaFbx) != null && (lunaMf.sharedMesh == null || lunaMf.sharedMesh.name != "Luna_Body"))
            {
                Add(g, WARN, "LUNA 프리팹(NPC_Luna)이 아직 상자 모델입니다 — [고치기]는 프리팹을 새 모델(Models/Luna/ACO_Luna.fbx — 기체·날개 밑 UAV·전개 UAV)로 다시 만든다(프리팹을 손으로 고쳤다면 그 수정은 사라진다). 고친 뒤 Bake.", lunaAsset, () =>
                {
                    ACO_PrefabBuilder.BuildLuna();
                    ACO_SceneBaker.BakeNeighbors();
                });
            }
        }
        Single<ACO_CombatDirector>(g, "전투 디렉터(공격 정원)", INFO, ACO_SceneBaker.CreateCombatDirector);
        // 숨은 빌드 고아(6-360): 하이어라키에 안 보이고 빌드에서 빠지는데 표적 목록에 들어가 VRChat에서 빈 칸이 된다(기총 멈춤)
        int orphanCount = ACO_HiddenOrphanCleaner.FindOrphans().Count;
        if (orphanCount > 0)
        {
            Add(g, ERROR, $"숨은 빌드 고아 {orphanCount}개가 씬 맨 위에 있습니다(프리팹 빌드 중 남은 부품 — 하이어라키에 안 보임). 표적 목록의 빈 칸이 되어 VRChat에서 기총 등이 멈춥니다. [고치기] = 지우고 Bake(빌드 때도 자동으로 지운다).", null, () =>
            {
                ACO_HiddenOrphanCleaner.Clean();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 루프 경계 격자 벽(6-170)
        int wall = ACO_BoundaryBuilder.Status();
        if (wall == 0) { Add(g, OK, "루프 경계 격자 벽(" + ACO_BoundaryBuilder.ObjectName + ")", ACO_BoundaryBuilder.Find()); }
        else
        {
            Add(g, WARN, wall == 1 ? "루프 경계 격자 벽이 없습니다 — [고치기]는 플레이어 기체 루프 경계(±RepeatingWorldDistance 정사각형)에 격자 벽을 세운다."
                                   : "루프 경계 격자 벽의 크기가 기체 루프 거리와 다릅니다 — [고치기]는 다시 만든다.", ACO_BoundaryBuilder.Find(), ACO_BoundaryBuilder.Build);
        }
        Single<ACO_VoiceWarning>(g, "조종석 음성 경고(PULL UP·ALTITUDE·STALL·RAILGUN·LASER·DAMAGE·FLARES·BINGO·AMMO)", WARN, ACO_SceneBaker.CreateVoiceWarning);
        Single<ACO_Bgm>(g, "상황별 BGM(영상 플레이어 스트리밍 — URL은 직접 넣는다)", INFO, ACO_SceneBaker.CreateBgm);
        if (FindOne<ACO_Bgm>() != null && FindOne<ACO_BgmPanel>() == null) { Add(g, INFO, "BGM 패널(볼륨·켜기)이 없습니다(선택).", null, ACO_SceneBaker.CreateBgmPanel); }
        // 6-220: BGM 패널을 브리핑실 모니터 화면 크기로 · 선원실 영상 플레이어 소리 토글
        ACO_BgmPanel bgmPanel = FindOne<ACO_BgmPanel>();
        if (bgmPanel != null && !ACO_SceneBaker.BgmPanelFitsMonitor(bgmPanel)) { Add(g, WARN, "BGM 패널이 브리핑실 모니터 화면(0.57 × 0.33m)과 크기 · 자리가 다릅니다 — [고치기]는 화면 크기 · 자리에 맞춰 놓는다(판 4 패널 기준).", bgmPanel, () => ACO_SceneBaker.FitBgmPanelToMonitor(bgmPanel)); }
        if (ACO_SceneBaker.FindYamaAudio() != null && FindOne<ACO_VideoAudioToggle>() == null) { Add(g, WARN, "선원실 영상 플레이어(YamaPlayer) 소리 범위 토글이 없습니다 — [고치기]는 TV 아래 셋톱박스 앞면에 놓고 YamaPlayer 소리를 근처(NEAR) 3D로 맞춘다.", null, ACO_SceneBaker.CreateVideoAudioToggle); }
        if (FindOne<ACO_Bgm>() != null && !ACO_SceneBaker.BgmGainsFit())
        {
            Add(g, INFO, "BGM 곡별 배율(6-176) 칸 수가 곡 수와 다릅니다(빈 칸은 1로 친다). [고치기] = 빈 칸을 1.0으로 채워 맞추기(넣은 값은 그대로).", FindOne<ACO_Bgm>(), ACO_SceneBaker.FitBgmGains);
        }

        ACO_PlayerProgress progress = Single<ACO_PlayerProgress>(g, "진행도(재화·강화·해금)", ERROR, ACO_SceneBaker.CreatePlayerProgress);
        if (progress != null)
        {
            if (progress.SafeZones == null || progress.SafeZones.Length == 0)
            {
                Add(g, WARN, "진행도 SafeZones가 비어 있습니다 — 어디서 내려도 격추 페널티가 없습니다. 항모 갑판을 덮는 콜라이더를 넣으세요.", progress);
            }
            else { Add(g, OK, $"안전지대 {progress.SafeZones.Length}개", progress); }
        }
        Single<ACO_ScreenFader>(g, "화면 암전", WARN, ACO_SceneBaker.CreateScreenFader);
        Single<ACO_UrlStore>(g, "URL 저장소(데칼 이미지 URL 영구 저장 — Player Object)", WARN, ACO_SceneBaker.CreateUrlStore);
        Single<ACO_Chatter>(g, "무전 채터", INFO, ACO_SceneBaker.CreateChatter);
        ACO_Chatter subtitleChatter = FindOne<ACO_Chatter>();
        if (subtitleChatter != null && !ACO_SceneBaker.SubtitleWidthOk(subtitleChatter)) { Add(g, WARN, "무전 자막 폭이 넓어 긴 대사가 한 줄로 길게 나옵니다 — [고치기]는 줄바꿈 폭으로 맞춘다(6-236).", subtitleChatter, () => ACO_SceneBaker.FitSubtitleWidth(subtitleChatter)); }
    }

    private void CheckFlow()
    {
        const string g = "게임 진행";
        ACO_GameFlow flow = Single<ACO_GameFlow>(g, "게임 진행(명단·준비·출격)", ERROR, ACO_SceneBaker.CreateGameFlow);
        if (flow == null) { return; }

        int slots = flow.Aircraft != null ? flow.Aircraft.Length : 0;
        if (slots == 0) { Add(g, ERROR, "참가자 기체(Aircraft)가 없습니다 — 강화 확장이 있는 기체가 있으면 Bake가 채웁니다.", flow, ACO_SceneBaker.BakeNeighbors); }
        else { Add(g, OK, $"참가자 기체 {slots}대", flow); }

        int decks = 0;
        if (flow.DeckPoints != null) { foreach (Transform t in flow.DeckPoints) { if (t != null) { decks++; } } }
        if (decks < slots) { Add(g, ERROR, $"갑판 출격 위치(DeckPoints) {decks}개 < 기체 {slots}대 — 위치가 없는 칸은 출격할 수 없습니다.", flow, () => AddPoints(flow, slots)); }

        // 기체 형식 스위치(6-343): 게임 진행 연결이 없으면 승객 강제 하차가 브리핑실로 보내지 못한다
        if (flow.Airframes != null)
        {
            foreach (ACO_AirframeVariant v in flow.Airframes)
            {
                if (v != null && (v.Flow != flow || v.Entity == null)) { Add(g, ERROR, $"기체 형식 스위치 '{v.transform.parent.name}'에 게임 진행 · 기체 연결이 없습니다 — Bake 하세요.", v, ACO_SceneBaker.BakeNeighbors); }
            }
        }
        // 기체 형식 N종 틀(6-373): E/F 두 묶음 → 형식 프로필. 옮겨도 겉으로 바뀌는 것 없음
        if (!ACO_AirframeInstaller.ProfilesInstalled())
        {
            Add(g, WARN, "기체 형식 스위치가 옛 방식(E/F 두 묶음)입니다 — [고치기]는 E형 프리팹의 형식을 프로필(Profile_E · Profile_F)로 옮기고 Bake 한다(겉으로 바뀌는 것 없음).", null, () =>
            {
                ACO_AirframeInstaller.MigrateToProfiles();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        foreach (string pr in ACO_AirframeInstaller.ProfileProblems()) { Add(g, ERROR, "기체 형식 프로필: " + pr, null); }
        if (ACO_AirframeInstaller.InheritingProfiles() > 0)
        {
            Add(g, WARN, "E · F 프로필이 아직 SAV 값을 물려받습니다 — [고치기]는 지금 SAV 값을 E · F 프로필에 옮기고(F는 추력 × " + ACO_AirframeInstaller.FThrustMul + " · 기동 × " + ACO_AirframeInstaller.FManeuverMul + ") Bake 한다.", null, () =>
            {
                ACO_AirframeInstaller.MigrateToProfiles();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        foreach (string dw in ACO_AirframeInstaller.PerfDriftWarnings()) { Add(g, WARN, "기체 형식 프로필: " + dw + " — SAV를 직접 고쳤다면 형식을 바꿀 때 프로필 값으로 덮입니다. E 성능은 Profile_E에서 고치세요.", null); }
        if (!ACO_F35BInstaller.Installed())
        {
            Add(g, WARN, "F-35B 모델(Assets/HHI)이 있는데 E형 프리팹에 F-35B 형식(6-374)이 없습니다 — [고치기]는 F-35B 프로필을 넣고 Bake 한다.", null, () =>
            {
                ACO_F35BInstaller.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        else if (!ACO_F35BInstaller.WeaponVisCurrent())
        {
            Add(g, WARN, "F-35B 전용 무장 모형(WeaponVis_F35B — E 특수무장 모형 복사본, 6-380)이 지금 E 무장 모형과 다릅니다(무장 모형을 다시 만들었거나 예전 판 설치) — [고치기]는 F-35B 설치를 다시 하고 Bake 한다.", null, () =>
            {
                ACO_F35BInstaller.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        else if (!ACO_F35BInstaller.LaunchPointsOk())
        {
            Add(g, WARN, "F-35B 무장 발사 지점(무장 모형 아래)이 비었습니다 — 무장 모형을 다시 만들면 지워집니다(지금은 예전 공용 지점에서 쏜다). [고치기]는 F-35B 설치를 다시 하고 Bake 한다.", null, () =>
            {
                ACO_F35BInstaller.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // F-14(6-411): studio symphony 모델이 있을 때만(유료 · 커밋 안 함)
        if (!ACO_F14Installer.Installed())
        {
            Add(g, WARN, "F-14 모델(Assets/studio_symphony)이 있는데 E형 프리팹에 F-14 형식(6-411)이 없습니다 — [고치기]는 F-14 프로필을 넣고 Bake 한다.", null, () =>
            {
                ACO_F14Installer.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        else if (!ACO_F14Installer.WeaponVisCurrent() || !ACO_F14Installer.LaunchPointsOk() || !ACO_F14Installer.MissilesOk() || !ACO_F14Installer.PanelOk() || !ACO_PhoenixInstaller.Installed() || !ACO_F14Installer.GearDefaultOk() || !ACO_F14Installer.LightsOk() || !ACO_F14Installer.ProbeLayerOk() || !ACO_F14Installer.GaugesOk())
        {
            Add(g, WARN, "F-14 무장 모형 · 발사 지점 · AIM-54 탄 프리팹 · 앞 계기판 메시(왼쪽 MFD) · RIO 피닉스(6-415 — 무장 · 스코프 45° · 유도 원 · 커서 속도, 6-443 속도) · 기어 처음 자세 · 충돌방지등(6-416) · 엔진 RPM · 연료계(6-440) 중 하나가 예전 판이거나 비었습니다(E 무장 모형을 다시 만들었거나 예전 설치) — [고치기]는 F-14 설치를 다시 하고 Bake 한다.", null, () =>
            {
                ACO_F14Installer.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 위치등 · 충돌방지 섬광 모양(6-419): 모든 형식 공용 등이 SAV star 재질 · 크기 2/4인가
        if (!ACO_AirframeInstaller.NavLightsUnified())
        {
            Add(g, WARN, "E형 프리팹의 위치등 · 충돌방지 섬광이 예전 모양(Default-Particle)입니다(6-419) — [고치기]는 star 재질 · 크기로 맞추고 F-14 섬광을 다시 만든 뒤 Bake 한다.", null, () =>
            {
                GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
                try
                {
                    var ent = root.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
                    if (ent != null) { ACO_AirframeInstaller.UnifyNavLights(ent.transform); PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath); }
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                if (ACO_F14Installer.ModelAvailable() && ACO_F14Installer.HasProfile()) { ACO_F14Installer.Install(); }
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 대지 카메라 화면(SAV AtGScreen · AtGCam): ACO에는 쓰는 무장이 없다 — 켜진 카메라가 조종석에서 계속 그리기만 한다(2026-12-06 지움)
        if (ACO_AirframeInstaller.HasAtG())
        {
            Add(g, WARN, "E형 프리팹에 쓰지 않는 대지 카메라 화면(AtGScreen · AtGCam)이 남아 있습니다 — [고치기]는 지우고 공용 부품 목록에서 빼고 Bake 한다.", null, () =>
            {
                ACO_AirframeInstaller.RemoveAtGFromPrefab();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 뒷좌석 전방 카메라(6-363): 위 작은 화면 = 기수 위 카메라(예전 비행 정보 글자는 뒷자리 시선 HUD로)
        if (!ACO_AirframeInstaller.RearCockpitCurrent())
        {
            Add(g, WARN, "F형 뒷좌석 화면이 예전 판입니다(위 작은 화면이 비행 정보 글자, 또는 글자가 자동 크기 맞춤이라 커졌다 작아졌다 함) — [고치기]는 E형 프리팹의 뒷좌석 화면을 다시 만들고(전방 카메라 · 고정 글자 크기) Bake 한다.", null, () =>
            {
                ACO_AirframeInstaller.RebuildRearCockpit();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 기체 도장(6-367): 몸통 · 캐노피 마스크 메시 + ACO_Paint
        if (!ACO_PaintInstaller.IsCurrent())
        {
            Add(g, WARN, "기체 도장(마스크 메시 · ACO_Paint)이 E형 프리팹에 없거나 예전 판입니다 — [고치기]는 마스크를 굽고(1분쯤) 프리팹에 넣은 뒤 Bake 한다.", null, () =>
            {
                ACO_PaintInstaller.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // Optimize Mesh Data가 켜져 있으면 빌드에서 마스크 메시의 정점 색(마스크 · 기체 좌표 법선)이 지워진다 — 기본 머티리얼(Standard)이 안 써서.
        // 도장 머티리얼은 실행 중에 바꿔 끼우므로 빌드가 모른다 → 인게임에서만 법선을 쓰는 무늬(별 띠 · 투톤 등)가 사라졌다(2026-11-26).
        // 도장 설치가 메시마다 도장 머티리얼 렌더러(지킴이 ACO_PaintMeshKeep — 시작할 때 꺼진다)를 둬서 그 메시만 데이터를 남긴다. 설정을 끈 프로젝트면 지킴이 없이도 된다
        if (PlayerSettings.stripUnusedMeshComponents && !ACO_PaintInstaller.MeshKeepCurrent())
        {
            Add(g, ERROR, "Optimize Mesh Data가 켜져 있는데 기체 도장 메시 지킴이(ACO_PaintMeshKeep)가 없거나 모자랍니다 — 업로드한 월드에서 일부 무늬(별 띠 · 투톤 등)가 안 보입니다(에디터 · ClientSim에선 멀쩡). [고치기] = 도장 설치(1분쯤) + Bake.", null, () =>
            {
                ACO_PaintInstaller.Install();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 보급 상자(6-367 — 도장 가챠): 씬에 놓기 · 미니 기체(도장 마스크가 있어야 한다)
        if (ACO_SupplyCrateInstaller.Find() == null)
        {
            Add(g, WARN, "격납고 보급 상자(도장 가챠)가 씬에 없습니다 — [고치기]는 데칼 스튜디오 옆에 놓고 미니 기체를 넣은 뒤 Bake 한다(자리는 옮겨도 된다).", null, () =>
            {
                ACO_SupplyCrateInstaller.Place();
                if (ACO_PaintInstaller.IsCurrent()) { ACO_SupplyCrateInstaller.InstallModel(); }
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        else if (ACO_PaintInstaller.IsCurrent() && !ACO_SupplyCrateInstaller.ModelCurrent())
        {
            Add(g, WARN, "보급 상자의 미니 기체(연출용 — 도장 마스크 메시를 구운 것)가 없거나 예전 판입니다 — [고치기]는 다시 굽는다.", ACO_SupplyCrateInstaller.Find(), () =>
            {
                ACO_SupplyCrateInstaller.InstallModel();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        // 후방석 미사일(6-362): F형 뒷자리 전용 일반 미사일
        if (!ACO_WsoInstaller.IsInstalled())
        {
            Add(g, WARN, "F형 후방석 미사일(WSO_MSL · 시선 락온)이 기체 프리팹에 없거나 설정이 다릅니다 — [고치기]는 E형 프리팹에 일반 미사일 사본과 뒷자리 입력을 넣고 Bake 한다.", null, () =>
            {
                ACO_WsoInstaller.InstallInEPrefab();
                ACO_SceneBaker.BakeNeighbors();
            });
        }
        PointCheck(g, flow, flow.BriefingPoint, "BriefingPoint(미션 뒤 귀환할 브리핑실)", "BriefingPoint");
        if (flow.HangarPoint != null) { Add(g, OK, "HangarPoint(격추·탈출 뒤 돌아올 곳 — 따로 둔 격납고)", flow.HangarPoint); }
        else { Add(g, OK, "HangarPoint 없음 — 격추·탈출하면 BriefingPoint(대기실)로 돌아온다", flow); }
        PointCheck(g, flow, flow.SpectatePoint, "SpectatePoint(관전자가 갈 갑판 위치)", "SpectatePoint");

        // 기체 원래 위치 = 보관 장소여야 한다(갑판 위에 있으면 보관이 아니다).
        if (flow.Aircraft != null && flow.DeckPoints != null)
        {
            foreach (SaccEntity e in flow.Aircraft)
            {
                if (e == null) { continue; }
                foreach (Transform d in flow.DeckPoints)
                {
                    if (d == null || Vector3.Distance(e.transform.position, d.position) > 150f) { continue; }
                    Add(g, WARN, $"'{e.name}'의 원래 위치가 갑판 출격 위치 근처입니다 — 기체 원래 위치는 안 보이는 보관 장소(바닥 콜라이더 위)로 옮기세요.", e);
                    break;
                }
            }
        }

        List<ACO_Teleporter> teleporters = FindAll<ACO_Teleporter>();
        if (teleporters.Count == 0) { Add(g, WARN, "장소 이동 버튼(ACO_Teleporter)이 없습니다 — 로비·격납고·항모 사이를 오갈 버튼을 두세요."); }
        foreach (ACO_Teleporter t in teleporters)
        {
            if (t.Target == null) { Add(g, ERROR, $"장소 이동 버튼 '{t.name}'의 Target(도착 지점)이 비어 있습니다.", t); }
        }
        if (teleporters.Count > 0) { Add(g, OK, $"장소 이동 버튼 {teleporters.Count}개"); }
    }

    /// 함내 격실의 바깥 문. 격실이 없으면 묻지 않는다. 문 위치는 함선 모델에 맞춰 손으로 정한다.
    private void CheckInterior()
    {
        const string g = "함내 격실";
        if (FindOne<ACO_InteriorZone>() == null) { return; }
        List<ACO_Teleporter> teleporters = FindAll<ACO_Teleporter>();
        string[] names = { ACO_InteriorBuilder.ShipHatchHangar, ACO_InteriorBuilder.ShipHatchDeck };
        foreach (string name in names)
        {
            if (teleporters.Exists(t => t.name.StartsWith(name, StringComparison.Ordinal))) { Add(g, OK, $"바깥 문 {name}"); }
            else
            {
                string missing = name;
                Add(g, WARN, $"바깥 문({name})이 없습니다. 복도 문이 어디로도 가지 않고, 돌아올 문이 없습니다. [고치기]로 놓은 뒤 벽으로 옮기고 Bake 하세요.", null, () => PlacePrefab(missing, ACO_InteriorBuilder.UpdateSystems));
            }
        }
    }

    private void CheckPanels()
    {
        const string g = "패널 / HUD";
        ACO_TargetMarkers markers = FindOne<ACO_TargetMarkers>();
        if (markers == null) { Add(g, ERROR, "HUD(ACO_HUD — 점수 패널·표적 마커)가 씬에 없습니다.", null, () => PlacePrefab("ACO_HUD", ACO_HUDBuilder.CreateHUDPrefab)); }
        else
        {
            Add(g, OK, "HUD", markers);
            if (markers.Crosshair == null) { Add(g, WARN, "HUD에 크로스헤어가 없습니다.", markers, () => ACO_HUDBuilder.EnsureCrosshair(markers)); }
        }

        List<ACO_MissionStartButton> phaseButtons = FindAll<ACO_MissionStartButton>();
        ACO_FlowButton primary = null;
        foreach (ACO_FlowButton b in FindAll<ACO_FlowButton>()) { if (b.Action == ACO_GameFlow.ACTION_PRIMARY) { primary = b; break; } }
        if (phaseButtons.Count == 0 && primary == null) { Add(g, ERROR, "작전 콘솔(ACO_MissionConsole — 상태 배너·작전 카드·명단 칸·JOIN/READY)이 씬에 없습니다.", null, () => PlacePrefab("ACO_MissionConsole", ACO_HUDBuilder.CreateMissionConsolePrefab)); }
        else if (primary == null)
        {
            Add(g, WARN, "작전 콘솔이 옛 버전입니다(페이즈 1~5 버튼 + 글자 명단) — 프리팹을 다시 만들면 상태 배너·작전 카드(페이즈 −/+·지형)·명단 칸 카드·내 행동 버튼으로 바뀝니다(그 뒤 Bake).", phaseButtons[0], () => ACO_HUDBuilder.CreateMissionConsolePrefab());
        }
        else { Add(g, OK, "작전 콘솔", primary); }

        ACO_Loadout hangar = FindOne<ACO_Loadout>();
        if (hangar == null) { Add(g, ERROR, "격납고(ACO_Hangar — 특수무장·강화 상점·READY/LAUNCH)가 씬에 없습니다.", null, () => PlacePrefab("ACO_Hangar", ACO_HUDBuilder.CreateHangarPrefab)); }
        else if (FindOne<ACO_Shop>() == null || !HasFlowButton(ACO_GameFlow.ACTION_TOGGLE_READY) || !HasFlowButton(ACO_GameFlow.ACTION_LAUNCH))
        {
            Add(g, WARN, "격납고가 옛 버전입니다(상점 또는 READY/LAUNCH 없음) — 프리팹을 다시 만들면 씬의 격납고도 바뀝니다.", hangar, () => ACO_HUDBuilder.CreateHangarPrefab());
        }
        else if (FindOne<ACO_Shop>().RowIcons == null || FindOne<ACO_Shop>().RowIcons.Length == 0 || hangar.LockIcons == null || hangar.LockIcons.Length == 0
            || hangar.PagerObjects == null || hangar.PagerObjects.Length == 0 || hangar.EmptyText == null
            || FindOne<ACO_Shop>().RowObjects == null || FindOne<ACO_Shop>().RowObjects.Length < ACO_PlayerProgress.MAX_CATEGORY_LENGTH)
        {
            Add(g, WARN, "격납고가 옛 버전입니다(아이콘·특수무장 페이지 버튼이 없거나 강화 줄이 모자람) — 프리팹을 다시 만들면 아이콘·자물쇠·PREV/NEXT·강화 7줄이 붙습니다.", hangar, () => ACO_HUDBuilder.CreateHangarPrefab());
        }
        else if (FindOne<ACO_Shop>().TabImages == null || FindOne<ACO_Shop>().TabImages.Length <= ACO_Shop.TAB_SUPPLY
            || FindOne<ACO_Shop>().ConsumableIcons == null || FindOne<ACO_Shop>().ConsumableIcons.Length == 0)
        {
            Add(g, WARN, "격납고가 옛 버전입니다(상점에 소모품 SUPPLY 탭이 없음) — 프리팹을 다시 만들면 6번째 탭(장갑판·대응탄 포드·탄약 증량·연료탱크)이 붙습니다.", hangar, () => ACO_HUDBuilder.CreateHangarPrefab());
        }
        else { Add(g, OK, "격납고", hangar); }

        if (ACO_SpecialWeaponCatalog.EcmSoundMissing())
        {
            Add(g, WARN, "ECM 구역 소리가 없습니다 — [고치기]로 설치합니다.", null, ACO_SpecialWeaponCatalog.Install);
        }

        // 특수무장 카탈로그(무장 정의 프리팹 → 격납고 목록 + 기체 모듈)
        int slotOverrides = ACO_SpecialWeaponCatalog.CountSceneSlotOverrides();
        if (slotOverrides > 0)
        {
            Add(g, WARN, $"씬의 기체 {slotOverrides}대가 특수무장 슬롯 배열(Modules 등)을 씬에서 덮어쓰고 있습니다 — 프리팹에 새로 넣은 무장이 그 기체엔 안 나옵니다. "
                + "[고치기]로 프리팹 값으로 되돌리고, 슬롯에서 빠지는 씬 전용 중복 모듈은 끕니다(지우지 않음).", null, ACO_SpecialWeaponCatalog.RevertSceneSlotOverrides);
        }
        List<string> newExamples = ACO_SpecialWeaponCatalog.NewExampleIds();
        if (newExamples.Count > 0)
        {
            Add(g, WARN, $"새 특수무장 예제 {string.Join(", ", newExamples)}의 정의 프리팹이 없습니다 — [고치기]로 SpecialWeapons에 만들고 격납고 목록·기체 슬롯에 넣습니다.", null, ACO_SpecialWeaponCatalog.Install);
        }
        int notInstalled = ACO_SpecialWeaponCatalog.CountNotInstalled();
        if (notInstalled > 0)
        {
            Add(g, WARN, $"특수무장 정의 {notInstalled}개가 격납고 목록이나 기체의 특수무장 슬롯에 없습니다 — [고치기]로 설치합니다.", null, ACO_SpecialWeaponCatalog.Install);
        }
        else if (ACO_SpecialWeaponCatalog.LoadDefs().Count > 0) { Add(g, OK, $"특수무장 카탈로그 {ACO_SpecialWeaponCatalog.LoadDefs().Count}종 설치됨", hangar); }
        int mmpMissing = ACO_PrefabBuilder.MmpLaunchPointsMissing();
        if (mmpMissing > 0)
        {
            Add(g, WARN, $"MMP 모듈 {mmpMissing}개의 발사 지점이 포드 셀이 아닙니다 — [고치기]로 포드마다 셀 발사 지점 8개를 만들어 넣습니다.", null, ACO_PrefabBuilder.InstallMmpLaunchPoints);
        }
        string mmpNoPods = ACO_PrefabBuilder.MmpVehiclesWithoutPods();
        if (mmpNoPods.Length > 0)
        {
            Add(g, INFO, $"MMP 포드 외형이 없는 기체: {mmpNoPods} — 날개 파일런에서 쏩니다. Models/MMP/ACO_MMP.fbx를 파일런 아래 Transform 0으로 놓고 [고치기]하면 셀에서 나갑니다.", null);
        }
        int rgpMissing = ACO_PrefabBuilder.RgpLaunchPointsMissing();
        if (rgpMissing > 0)
        {
            Add(g, WARN, $"RGP 모듈 {rgpMissing}개의 포구 발사 지점이나 포드 재질이 비어 있습니다 — [고치기]로 레일건 포드 포구에 발사 지점(발사음·섬광)을 만들고 재질을 넣습니다.", null, ACO_PrefabBuilder.InstallRgpLaunchPoints);
        }
        int msmcMissing = ACO_PrefabBuilder.MsmcCanistersMissing();
        if (msmcMissing > 0)
        {
            Add(g, WARN, $"MSMC(다용도 포화 미사일 캐니스터 — 프레스티지 ★2) 모듈 {msmcMissing}개에 캐니스터 외형 · 셀 발사 지점이 없습니다 — [고치기]로 MMP 자리 파일런 양쪽에 캐니스터와 셀 발사 지점 16개를 기체 프리팹에 넣고 격납고 미리보기 기체에도 묶음을 만듭니다(그 뒤 기체 도장 [고치기] · F-35B 다시 설치 · Bake).", null, ACO_PrefabBuilder.InstallMsmcCanisters);
        }
        int rgpdMissing = ACO_PrefabBuilder.RgpdPodsMissing();
        if (rgpdMissing > 0)
        {
            Add(g, WARN, $"RGP-D(듀얼 레일건 — 프레스티지 ★1) 모듈 {rgpdMissing}개에 포드 외형 · 포구가 없습니다 — [고치기]로 가운데 파일런 양쪽 레일건 · 바깥 작은 파일런 양쪽 축전기 포드와 포구 둘을 기체 프리팹에 넣습니다(그 뒤 기체 도장 [고치기]로 새 파일런도 칠하게).", null, ACO_PrefabBuilder.InstallRgpdPods);
        }
        // 프레스티지 무장(가격 0)은 격납고 SpecialPrestige 칸이 없으면 모두에게 공짜로 열린다 — Bake가 채운다
        int prestigeShort = 0;
        foreach (ACO_Loadout lo in FindAll<ACO_Loadout>())
        {
            if (lo.SpecialIds != null && (lo.SpecialPrestige == null || lo.SpecialPrestige.Length != lo.SpecialIds.Length)) { prestigeShort++; }
        }
        if (prestigeShort > 0)
        {
            Add(g, ERROR, $"격납고 패널 {prestigeShort}개의 프레스티지 칸(SpecialPrestige)이 무장 목록과 길이가 다릅니다 — 이대로면 프레스티지 무장(RGP-D)이 모두에게 열립니다. [고치기] = Bake.", null, ACO_SceneBaker.BakeNeighbors);
        }
        int labelsMissing = ACO_SpecialWeaponCatalog.CountMissingLabels();
        if (labelsMissing > 0)
        {
            Add(g, WARN, $"특수무장 모듈 {labelsMissing}개에 HUD · MFD 탄종 글자가 없거나 빈 슬롯 표시 \"N/A\"가 남아 있습니다(고르면 HUD · MFD 무장 이름이 안 바뀌거나 MFD에 N/A가 보인다) — [고치기]로 기체 프리팹에 글자를 다시 만듭니다.", null, ACO_SpecialWeaponCatalog.BuildMissingLabels);
        }
        int tlpMissing = ACO_PrefabBuilder.TlpPodsMissing();
        if (tlpMissing > 0)
        {
            Add(g, WARN, $"TLP(전술 레이저 포드) 모듈 {tlpMissing}개에 포드 외형 · 렌즈 발사 지점 · 발광판이 없습니다(6-358) — 빔이 날개 파일런에서 나갑니다. "
                + "[고치기]로 RGP와 같은 바깥 파일런에 발사 포드(오른쪽) · 전원 · 냉각 포드(왼쪽)를 기체 프리팹에 넣습니다.", null, ACO_PrefabBuilder.InstallTlpPods);
        }
        int tlpdMissing = ACO_PrefabBuilder.TlpdPodsMissing();
        if (tlpdMissing > 0)
        {
            Add(g, WARN, $"TLP-D(듀얼 전술 레이저 포드 — 프레스티지 ★3, 6-469) 모듈 {tlpdMissing}개에 포드 외형 · 렌즈 발사 지점 둘 · 발광판 · 두 번째 빔이 없습니다 — "
                + "[고치기]로 RGP와 같은 바깥 파일런 양쪽에 발사 포드를 기체 프리팹에 넣습니다(그 뒤 기체 도장 [고치기] · F-35B 다시 설치 · Bake).", null, ACO_PrefabBuilder.InstallTlpdPods);
        }
        int gpodMissing = ACO_PrefabBuilder.GpodPodsMissing();
        if (gpodMissing > 0 || ACO_PrefabBuilder.GpodPreviewMissing())
        {
            Add(g, WARN, $"GPOD(건 포드, 6-470) 모듈 {gpodMissing}개에 포드 외형 · 총구 둘 · 기총 탄 복사본이 없거나 격납고 미리보기 기체에 포드가 없습니다 — "
                + "[고치기]로 RGP와 같은 바깥 파일런 양쪽에 건 포드를 기체 프리팹에 넣습니다(그 뒤 기체 도장 [고치기] · F-35B · F-14 다시 설치 · Bake).", null, ACO_PrefabBuilder.InstallGpodPods);
        }
        int aewsMissing = ACO_PrefabBuilder.AewsPodsMissing();
        if (aewsMissing > 0 || ACO_PrefabBuilder.AewsPreviewMissing())
        {
            Add(g, WARN, $"AEWS(발전형 전자전 — 프레스티지 ★4, 6-471) 모듈 {aewsMissing}개에 포드 외형 · 발광 띠 목록이 없거나(어긋났거나) 격납고 미리보기 기체에 포드가 없습니다 — "
                + "[고치기]로 RGP와 같은 바깥 파일런 양쪽에 전자전 포드를 기체 프리팹에 넣습니다(그 뒤 기체 도장 [고치기] · F-35B · F-14 다시 설치 · Bake — F-14 설치 뒤 한 번 더 [고치기]).", null, ACO_PrefabBuilder.InstallAewsPods);
        }
        int esmMissing = ACO_PrefabBuilder.EsmPodsMissing();
        if (esmMissing > 0 || ACO_PrefabBuilder.EsmPreviewMissing())
        {
            Add(g, WARN, $"ESM(전자 지원 포드, 6-472) 모듈 {esmMissing}개에 포드 외형(ECM 포드 복사)이 없거나 격납고 미리보기 기체에 포드가 없습니다 — "
                + "[고치기]로 ECM 외형 묶음을 복사해 기체 프리팹에 넣습니다(그 뒤 F-35B · F-14 다시 설치 · Bake).", null, ACO_PrefabBuilder.InstallEsmPods);
        }
        string rgpNoPods = ACO_PrefabBuilder.RgpVehiclesWithoutPods();
        if (rgpNoPods.Length > 0)
        {
            Add(g, INFO, $"RGP 포드 외형이 없는 기체: {rgpNoPods} — 날개 파일런에서 쏩니다. 기체 프리팹의 왼쪽 파일런에 Models/RGP/ACO_RGP_Cap.fbx, 오른쪽 파일런에 ACO_RGP_Rail.fbx를 Transform 0으로 놓고 [고치기]하면 포구에서 나갑니다.", null);
        }
        foreach (ACO_SpecialWeaponDef d in Object.FindObjectsOfType<ACO_SpecialWeaponDef>(true))
        {
            Add(g, ERROR, $"'{d.name}': 특수무장 정의(ACO_SpecialWeaponDef)가 씬에 있습니다 — 일반 스크립트라 VRChat에 올릴 수 없습니다. 프리팹 파일로만 두고 씬에서는 지우세요.", d);
        }

        if (FindOne<ACO_MissionLog>() == null) { Add(g, WARN, "작전판(ACO_MissionBoard — 격추 기록·디브리핑·개인 점수)이 없습니다 — 개인 점수 보상이 0이 됩니다.", null, () => PlacePrefab("ACO_MissionBoard", ACO_HUDBuilder.CreateMissionBoardPrefab)); }

        ACO_TacticalMap map = FindOne<ACO_TacticalMap>();
        if (map == null) { Add(g, INFO, "작전 테이블(3D 미니맵)이 없습니다(선택).", null, ACO_SceneBaker.CreateTacticalMap); }
        else if (map.HomeBase == null) { Add(g, WARN, "작전 테이블의 HomeBase(항모)가 비어 있습니다.", map); }
        else { Add(g, OK, "작전 테이블", map); }
        foreach (ACO_HexTerrain terrain in Object.FindObjectsOfType<ACO_HexTerrain>(true))
        {
            int missing = 0;
            if (terrain.ExcludeZones != null) { foreach (Collider c in terrain.ExcludeZones) { if (c == null) { missing++; } } }
            if (terrain.ExcludeZones == null || terrain.ExcludeZones.Length == 0 || missing > 0)
            {
                Add(g, WARN, $"지형 '{terrain.name}'의 제외 구역(ExcludeZones — 스폰 지점)이 " + (missing > 0 ? $"{missing}칸 끊겨" : "비어") + " 있습니다 — 항모 둘레가 바다로 비지 않고 바닷길도 안 생겨 스폰 지점이 땅에 묻힐 수 있습니다. Bake가 작전 테이블의 HomeBase 콜라이더로 채웁니다.", terrain);
            }
        }
        ACO_FlightHud flightHud = FindOne<ACO_FlightHud>();
        if (flightHud != null && flightHud.IlsAim == null)
        {
            Add(g, WARN, "비행 HUD의 ILS 목표점(착함 와이어)이 비어 있어 착함 유도(ICLS)가 나오지 않습니다 — Bake가 이름이 ArrestingCable로 시작하는 와이어로 채웁니다.", flightHud);
        }
        ACO_CarrierDefense carrierDefense = FindOne<ACO_CarrierDefense>();
        if (carrierDefense == null || carrierDefense.CarrierFire == null || carrierDefense.CarrierFire.Length == 0)
        {
            Add(g, WARN, "모항 방어 공용 부품(CarrierDefense — 항모 화재 · 순양함 CIWS의 SLCM 붙잡기, 6-359)이 없습니다. [고치기] 뒤 Bake.", null, ACO_PrefabBuilder.EnsureCarrierDefense);
        }
        else if (carrierDefense.HomeBase == null || carrierDefense.InterceptSites == null || carrierDefense.InterceptSites.Length == 0 || carrierDefense.Slcms == null || carrierDefense.Slcms.Length == 0)
        {
            Add(g, WARN, "모항 방어 공용 부품(CarrierDefense)의 연결(모항 · 순양함 CIWS · SLCM)이 비어 있습니다 — Bake 하세요.", carrierDefense);
        }
        ACO_PhaseSubmarine subPhase = FindOne<ACO_PhaseSubmarine>();
        if (subPhase != null && (subPhase.HomeBase == null || subPhase.Generator == null || subPhase.Generator.Submarine == null || subPhase.Generator.Submarine.Phase != subPhase || subPhase.Generator.Submarine.Defense == null))
        {
            Add(g, WARN, "잠수함 페이즈(6-202)의 연결이 비어 있습니다(모항 · 생성기의 잠수함 · 잠수함 ↔ 모듈) — 유닛 풀에 NPC_Submarine이 있는지 보고 Bake 하세요.", subPhase);
        }
        ACO_PhaseHydra hydraPhase = FindOne<ACO_PhaseHydra>();
        if (hydraPhase != null)
        {
            ACO_MissionGenerator hg = hydraPhase.Generator;
            if (hydraPhase.Slcms == null || hydraPhase.Slcms.Length < ACO_PrefabBuilder.HydraSlcmCount || hydraPhase.FxBlasts == null || hydraPhase.FxBlasts.Length == 0
                || hydraPhase.Sync == null)
            {
                ACO_PhaseHydra hp = hydraPhase;
                Add(g, WARN, "HYDRA 페이즈(6-359)에 대함 미사일 풀 · 폭발 · 동기화 보관함(ACO_HydraSync)이 없습니다 — 보관함이 없으면 다른 화면에 폭격기가 안 나온다. [고치기]가 모듈 아래 · 옆에 만듭니다. 고친 뒤 Bake.", hydraPhase, () => ACO_PrefabBuilder.EnsureHydraModuleParts(hp));
            }
            else if (hydraPhase.Defense == null || hydraPhase.Flow == null || hg == null || hg.Hydras == null || hg.Hydras.Length < 2 || hg.HydraSlcms == null || hg.HydraSlcms.Length == 0)
            {
                Add(g, WARN, "HYDRA 페이즈(6-359)의 연결이 비어 있습니다(모항 방어 · 게임 진행 · 생성기의 폭격기 2기 · 미사일 풀) — 유닛 풀에 NPC_Hydra 2기가 있는지 보고 Bake 하세요.", hydraPhase);
            }
            if (!ACO_PhaseModuleSetup.HydraStartOk(hydraPhase))
            {
                ACO_PhaseHydra hs = hydraPhase;
                Add(g, WARN, "HYDRA 페이즈 시작 대사가 비어 있어 공통 기본 대사가 먼저 나옵니다(6-446) — [고치기]가 AWACS 등장 대사(음성 Hydra_L01)를 시작 대사로 옮기고 대사 표의 같은 줄을 끕니다. 고친 뒤 씬 저장.", hydraPhase, () => ACO_PhaseModuleSetup.ApplyHydraStart(hs));
            }
        }
        if (map != null && map.MapRoot != null && map.MapRoot.Find(ACO_RadarBuilder.TacticalNorthName) == null)
        {
            Add(g, WARN, "작전 테이블에 북쪽 표시가 없습니다.", map, () => ACO_RadarBuilder.EnsureTacticalNorthMark(map));
        }
        if (map != null && map.MapRoot != null && (map.GridFilter == null || map.GridLabels == null || map.GridLabels.Length == 0))
        {
            Add(g, WARN, "작전 테이블에 좌표 격자가 없습니다(6-301 — 작전 기록판 좌표와 같은 격자). [고치기] 뒤 Bake.", map, () => ACO_RadarBuilder.EnsureTacticalGrid(map));
        }

        // 크레딧 · 업데이트 노트는 같은 스크립트라 언어별 파일 유무로 가른다(6-251)
        bool hasCredits = false;
        bool hasUpdates = false;
        foreach (ACO_CreditBoard cb in Object.FindObjectsOfType<ACO_CreditBoard>(true))
        {
            if (cb.LanguageSources != null && cb.LanguageSources.Length > 0) { hasUpdates = true; } else { hasCredits = true; }
        }
        if (!hasCredits) { Add(g, WARN, "크레딧 보드가 없습니다 — 사용한 에셋 출처 표기. [고치기]는 선원실 가운데 사물함 앞에 기대 세운다(6-228).", null, ACO_SceneBaker.CreateCreditBoard); }
        if (!hasUpdates) { Add(g, WARN, "업데이트 노트 보드가 없습니다. [고치기]는 선원실 크레딧 보드 옆 사물함 앞에 기대 세운다(6-251) — 그 뒤 Bake.", null, ACO_SceneBaker.CreateUpdateBoard); }

        // 튜토리얼(6-160): 브리핑실 책장 위 표식 + 팝업, 함내 사진
        if (!ACO_HUDBuilder.PanelFontsReady())
        {
            Add(g, WARN, "범용 패널 폰트(Pretendard 한글 + 일본어 보조, 동적 TMP)가 없거나 덜 맞춰졌습니다 — 튜토리얼 한글이 네모로 나옵니다. [고치기] = Fonts/Pretendard-Medium.ttf · PretendardJP-Medium.ttf로 만들기. 만든 뒤 튜토리얼 프리팹을 다시 만드세요.", null, ACO_HUDBuilder.EnsureTutorialFonts);
        }
        if (!ACO_HUDBuilder.TutorialPhotosExist())
        {
            Add(g, INFO, "튜토리얼 사진(Textures/Tutorial — 함내 6곳 + 표지)이 없습니다. [고치기] = 씬에서 찍기(표지는 있으면 그대로 둠). 찍은 뒤 튜토리얼 프리팹을 다시 만드세요.", null, ACO_HUDBuilder.CaptureTutorialPhotos);
        }
        // 패널 번역(6-166): 패널 글꼴에 한글 · 일본어 보조 글꼴, 번역 장치 + 문장 표
        if (!ACO_LocalizationSetup.PanelFallbackReady())
        {
            Add(g, WARN, "패널 글꼴(LiberationSans)에 한글 · 일본어 보조 글꼴이 없습니다 — 한국어 · 일본어 패널 글자가 네모로 나옵니다. [고치기] = Pretendard를 보조 글꼴로 붙이기(영어 모양은 그대로).", null, ACO_LocalizationSetup.EnsurePanelFallback);
        }
        ACO_Localization locManager = ACO_LocalizationSetup.FindManager();
        if (locManager == null)
        {
            Add(g, WARN, "번역 장치(ACO_Localization)가 없습니다 — 패널이 영어로만 나옵니다. [고치기] = 만들고 번역 표(Localization/ACO_Strings.tsv) 넣기 → 그 뒤 Bake.", null, ACO_LocalizationSetup.ApplyTable);
        }
        else if (!ACO_LocalizationSetup.ManagerUpToDate(locManager))
        {
            Add(g, WARN, "번역 표(Localization/ACO_Strings.tsv)가 바뀌었는데 씬에 아직 안 들어갔습니다. [고치기] = 표 넣기 → 그 뒤 Bake(새 라벨 연결).", locManager, ACO_LocalizationSetup.ApplyTable);
        }
        // 무전 자막(6-175): 인스펙터 영어 대사가 표의 영어 칸과 다르면 그 줄만 영어로 나온다
        int radioMissing = ACO_LocalizationSetup.MissingRadioLines().Count;
        if (radioMissing > 0)
        {
            Add(g, INFO, $"번역 없는 무전 대사가 {radioMissing}줄 있습니다(새 대사이거나 인스펙터에서 영어를 고친 줄) — 한국어 · 일본어 자막에서 그 줄만 영어로 나옵니다. [고치기] = 콘솔에 목록 적기(번역 표에 radio.* 줄로 더하세요).", null, ACO_LocalizationSetup.LogMissingRadioLines);
        }

        ACO_TutorialPopup tutorial = FindOne<ACO_TutorialPopup>();
        if (tutorial == null)
        {
            Add(g, INFO, "튜토리얼(브리핑 판 머리줄 버튼 · 홀로그램 화살표 · 판을 덮는 팝업 5페이지)이 없습니다. [고치기] = 브리핑 판 자리에 놓기.", null, PlaceTutorial);
        }
        else if (TutorialBoardAnchor(out Vector3 tutPos, out Quaternion tutRot)
            && ((tutorial.transform.position - tutPos).sqrMagnitude > 0.0004f || Quaternion.Angle(tutorial.transform.rotation, tutRot) > 1f))
        {
            Add(g, WARN, "튜토리얼이 브리핑 판(작전 콘솔) 자리에 있지 않습니다 — 6-164에서 책장에서 판으로 옮겼습니다. [고치기] = 판 자리로 옮기기.", tutorial, MoveTutorialToBoard);
        }

        ACO_VersionGuard versionGuard = FindOne<ACO_VersionGuard>();
        if (versionGuard == null)
        {
            Add(g, WARN, "버전 확인(6-296 — 이전 버전 인스턴스에 들어오면 작전판 위에 알림)이 없습니다. [고치기] = 작전판 자리에 놓기.", null, PlaceVersionGuard);
        }
        else if (TutorialBoardAnchor(out Vector3 verPos, out Quaternion verRot)
            && ((versionGuard.transform.position - verPos).sqrMagnitude > 0.0004f || Quaternion.Angle(versionGuard.transform.rotation, verRot) > 1f))
        {
            Add(g, WARN, "버전 확인 알림이 작전판 자리에 있지 않습니다. [고치기] = 판 자리로 옮기기.", versionGuard, PlaceVersionGuard);
        }

        List<TMPro.TMP_FontAsset> brokenFonts = ACO_FontAtlasGuard.FindBroken();
        if (brokenFonts.Count > 0)
        {
            Add(g, ERROR, $"동적 폰트 아틀라스가 깨져 있습니다({brokenFonts.Count}개, 예: {brokenFonts[0].name} — 지금 쓰는 장이 비어 있음, 6-356). 이대로 올리면 새 글자(예: 일본어 이름)가 나오는 순간 "
                + "모든 TMP 글자 갱신이 멈춥니다(HUD 글자 섞임 · 점수 멈춤). 업로드할 때 자동으로도 고칩니다. [고치기] = 동적 글자 데이터 비우기(게임 중에 다시 만들어짐).", brokenFonts[0], ACO_FontAtlasGuard.RepairMenu);
        }

        if (FindOne<ACO_MirrorToggle>() == null)
        {
            Add(g, WARN, "선원실 거울(6-352 — 끄기 · 사람만 · 전체, 로컬)이 없습니다. [고치기] = 선원실 북쪽(문쪽) 벽 TV 앞에 대략 놓기(자리는 씬에서 맞추고 Bake).", null, ACO_SceneBaker.CreateCrewMirror);
        }
        if (FindOne<ACO_PilotRecord>() == null)
        {
            Add(g, WARN, "조종사 기록판(6-341 — 내 기록 · 칭호 장착 · 칭호 목록)이 없습니다. [고치기] = 선원실 업데이트 노트 보드 옆 사물함에 놓기(뒤에 Bake).", null, PlacePilotRecord);
        }
        if (FindOne<ACO_SupporterBoard>() == null)
        {
            Add(g, WARN, "후원 자판기 화면(6-451 — 후원자 목록 · 수 · 빨간 버튼 = 스토어)이 없습니다. [고치기] = 복도 자판기 자리에 놓기(뒤에 Bake).", null, ACO_SceneBaker.CreateSupporterBoard);
        }
        else if (ACO_SceneBaker.SupporterBoardMisplaced(FindOne<ACO_SupporterBoard>()))
        {
            Add(g, WARN, "후원 자판기 화면이 복도 자판기 자리(함내 레이아웃)에서 벗어났습니다. [고치기] = 자판기 화면 자리로 옮기기.", FindOne<ACO_SupporterBoard>(), () =>
            {
                ACO_SupporterBoard sb = FindOne<ACO_SupporterBoard>();
                Transform interior = null;
                foreach (Transform t in Object.FindObjectsOfType<Transform>(true)) { if (t.name == ACO_InteriorBuilder.PrefabName) { interior = t; break; } }
                if (sb != null && interior != null) { ACO_SceneBaker.PlaceSupporterBoard(sb.transform, interior); EditorSceneManager.MarkSceneDirty(sb.gameObject.scene); }
            });
        }
        if (FindOne<ACO_PilotTag>() == null)
        {
            Add(g, WARN, "조종사 이름표(6-340 — 다른 플레이어 머리 위 칭호 · 레벨)가 없습니다. [고치기] = 씬에 놓기(뒤에 Bake).", null, PlacePilotTags);
        }

        ACO_HudSettings hudSettings = FindOne<ACO_HudSettings>();
        if (hudSettings == null) { Add(g, INFO, "HUD 설정 패널이 없습니다(선택).", null, ACO_SceneBaker.CreateHudSettingsPanel); }
        else if (hudSettings.ValueTexts == null || hudSettings.ValueTexts.Length < ACO_HudSettings.ITEM_COUNT)
        {
            Add(g, WARN, $"HUD 설정 패널이 예전 버전입니다(항목 {(hudSettings.ValueTexts != null ? hudSettings.ValueTexts.Length : 0)}/{ACO_HudSettings.ITEM_COUNT} — RWR 요소별 크기·분류 카드 배치 등이 없음). "
                + "[고치기] = 프리팹 다시 만들기(씬의 패널이 프리팹 인스턴스가 아니면 새로 놓으세요).", hudSettings, ACO_HUDBuilder.CreateHudSettingsPrefab);
        }
    }

    private void CheckAircraft()
    {
        const string g = "플레이어 기체";
        var entities = new List<SaccEntity>();
        ACO_GameFlow flow = FindOne<ACO_GameFlow>();
        if (flow != null && flow.Aircraft != null) { foreach (SaccEntity e in flow.Aircraft) { if (e != null && !entities.Contains(e)) { entities.Add(e); } } }
        foreach (SaccEntity e in FindAll<SaccEntity>())
        {
            if (entities.Contains(e)) { continue; }
            if (e.GetComponentInChildren<ACO_DFUNC_Missile>(true) != null || e.GetComponentInChildren<DFUNC_AAM>(true) != null) { entities.Add(e); }
        }
        if (entities.Count == 0) { Add(g, WARN, "플레이어 기체(SAV)가 없습니다."); return; }

        // CIC 도구(6-275): 콘솔(CIC 테이블 옆) + 정찰 드론
        if (ACO_CicSetup.Missing())
        {
            Add(g, WARN, "CIC 도구(6-275 — 웨이포인트 · 지역 편대 · 정찰 드론 · 1인칭 고글)가 씬에 없거나 자리가 다릅니다 — [고치기]가 도구 패널을 전술 테이블 동쪽 테두리에, 고글 자리를 남쪽 동쪽 책상 모니터 위에, 정찰 드론을 씬 루트에 놓습니다(프리팹이 없으면 만든다). 뒤에 Bake.", null, ACO_CicSetup.Install);
        }

        // 지원 호출(6-142): 씬에 관리자 하나(폭격기·벙커버스터·레이저·대폭발 풀 + 급유 드론 풀)
        ACO_SupportManager supportManager = FindOne<ACO_SupportManager>();
        if (supportManager == null)
        {
            Add(g, WARN, "지원 관리자(벙커버스터·급유 드론)가 없어 SUPPORT 다이얼로 불러도 아무 일도 없습니다 — [고치기]가 씬에 만듭니다(급유 드론 프리팹이 없으면 먼저 만든다).", null, ACO_PrefabBuilder.EnsureSupportManager);
        }
        else if (supportManager.Bombers == null || supportManager.Bombers.Length == 0 || supportManager.Drones == null || supportManager.Drones.Length == 0
            || supportManager.Guardians == null || supportManager.Guardians.Length == 0
            || System.Array.IndexOf(supportManager.Bombers, null) >= 0 || System.Array.IndexOf(supportManager.Drones, null) >= 0 || System.Array.IndexOf(supportManager.Guardians, null) >= 0)
        {
            Add(g, WARN, "지원 관리자의 풀(폭격기·급유 드론·가디언 드론)이 비었습니다 — [고치기]가 채웁니다.", supportManager, ACO_PrefabBuilder.EnsureSupportManager);
        }
        else if (supportManager.Wingmen == null || supportManager.Wingmen.Length < ACO_PrefabBuilder.WingmanPool || System.Array.IndexOf(supportManager.Wingmen, null) >= 0)
        {
            Add(g, WARN, $"지원 관리자에 아군 편대(6-273 — 지원 호출 WINGMEN) 풀이 없습니다 — [고치기]가 NPC_Wingman 프리팹(없으면 NPC_Fighter를 복사해 만든다)으로 {ACO_PrefabBuilder.WingmanPool}기를 만듭니다. 뒤에 Bake.", supportManager, () => ACO_PrefabBuilder.EnsureWingmenPool(supportManager));
        }
        else if (ACO_PrefabBuilder.SupportPoolsNotPrefab(supportManager) > 0)
        {
            Add(g, WARN, $"지원 관리자의 폭격기·가디언 드론 {ACO_PrefabBuilder.SupportPoolsNotPrefab(supportManager)}칸이 프리팹이 아닌 씬 오브젝트입니다 — [고치기]가 프리팹(ACO_SupportBomber·ACO_GuardianDrone, 없으면 만든다)의 인스턴스로 바꿉니다(같은 자리·이름). 뒤에 Bake.", supportManager, ACO_PrefabBuilder.ConvertSupportPoolsToPrefabs);
        }
        else if (ACO_PrefabBuilder.GuardianPrefabHasEntity())
        {
            Add(g, WARN, "가디언 드론 프리팹(ACO_GuardianDrone)에 표적용 SaccEntity·SaccTarget이 남아 있습니다 — 무적·락온 불가라 필요 없습니다. [고치기]가 빼고(Animator 포함, 몸체 모델은 그대로) 뒤에 Bake.", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ACO_Addon/Prefabs/ACO_GuardianDrone.prefab"), ACO_PrefabBuilder.StripGuardianPrefab);
        }
        else { Add(g, OK, "지원 관리자", supportManager); }

        // 프로그램이 빠진 UdonBehaviour(기체 모델에 딸려 왔지만 스크립트가 없는 것 등): 아무 일도 안 하지만,
        // 다른 스크립트가 GetComponent(s)InChildren<U# 타입>으로 훑다 닿으면 예외로 그 스크립트가 멈춘다(로스터 JOIN 거절 등).
        // U# 컴포넌트 뒤의 것은 빼고(지우면 안 된다 — 맨 위 "U# 프로그램" 항목이 다시 잇는다)
        var broken = new List<VRC.Udon.UdonBehaviour>();
        HashSet<VRC.Udon.UdonBehaviour> backings = ACO_UdonPrograms.SceneBackings();
        foreach (VRC.Udon.UdonBehaviour ub in FindAll<VRC.Udon.UdonBehaviour>()) { if (ub.programSource == null && !backings.Contains(ub)) { broken.Add(ub); } }
        if (broken.Count > 0)
        {
            Add(g, WARN, $"프로그램이 빠진 UdonBehaviour가 {broken.Count}개 있습니다(예: '{broken[0].name}') — 아무 일도 안 하지만 다른 스크립트를 멈추게 할 수 있습니다. [고치기] = 그 컴포넌트만 제거.", broken[0], () =>
            {
                foreach (VRC.Udon.UdonBehaviour ub in broken)
                {
                    if (ub == null) { continue; }
                    GameObject go = ub.gameObject;
                    Undo.DestroyObjectImmediate(ub);
                    // 지워진 U# 스크립트(예: 예전 페이즈 음성)는 스크립트가 빠진 컴포넌트도 함께 남는다 — 같이 지운다
                    Undo.RegisterCompleteObjectUndo(go, "ACO remove missing scripts");
                    GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
                }
            });
        }

        foreach (SaccEntity e in entities)
        {
            string n = e.name;
            bool hasAco = e.GetComponentInChildren<ACO_DFUNC_Missile>(true) != null;
            if (!hasAco)
            {
                bool hasAam = e.GetComponentInChildren<DFUNC_AAM>(true) != null;
                Add(g, hasAam ? WARN : INFO, $"'{n}': ACO 미사일이 없습니다" + (hasAam ? " — DFUNC_AAM을 바꾸세요(강화·락온 HUD·슬롯 장전)." : "."), e,
                    hasAam ? (Action)(() => { ACO_SpecialWeaponCatalog.EnsureExamples(); ACO_PlayerMissileSetup.SetupVehicle(e); ACO_SpecialWeaponCatalog.SyncLoadouts(); ACO_SceneBaker.BakeNeighbors(); }) : null);
            }
            if (e.GetComponentInChildren<ACO_DFUNC_Special>(true) == null)
            {
                Add(g, INFO, $"'{n}': 특수무장 슬롯이 없습니다(선택) — [고치기]는 기체 셋업을 한 번에 한다.", e,
                    () => { ACO_SpecialWeaponCatalog.EnsureExamples(); ACO_PlayerMissileSetup.SetupVehicle(e); ACO_SpecialWeaponCatalog.SyncLoadouts(); ACO_SceneBaker.BakeNeighbors(); });
            }

            // 지원 호출(6-142): SUPPORT 다이얼(오른쪽 다이얼 4번째)과 자리(포드 레이저·프로브 끝)
            ACO_DFUNC_Support sup = e.GetComponentInChildren<ACO_DFUNC_Support>(true);
            if (sup == null)
            {
                Add(g, WARN, $"'{n}': SUPPORT 다이얼(지원 호출 — 오른쪽 다이얼 4번째, 키 4)이 없습니다 — [고치기]가 기체 프리팹에 넣습니다.", e, ACO_PrefabBuilder.InstallSupportSlots);
            }
            else if (sup.LaserOrigin == null || sup.ProbeTip == null || sup.AimLaser == null || sup.AimRing == null || sup.AirVehicle == null || sup.MfdText == null)
            {
                Add(g, WARN, $"'{n}': SUPPORT 다이얼의 자리가 비었습니다(포드 레이저 TGP_Laser·프로브 끝 ProbeTip·조준 선·MFD 글자 MFD_Support) — [고치기]가 채웁니다.", sup, ACO_PrefabBuilder.InstallSupportSlots);
            }
            else { Add(g, OK, $"'{n}': SUPPORT 다이얼", sup); }

            int staleKeys = ACO_PlayerMissileSetup.CountStaleKeyboardBindings(e);
            if (staleKeys > 0)
            {
                Add(g, WARN, $"'{n}': 키보드 단축키 {staleKeys}개가 꺼진 옛 기능(DFUNC_AAM·특수무장 자리의 옛 기능)을 가리킵니다 — 데스크톱에서 키로 무기를 못 고릅니다.", e,
                    () => ACO_PlayerMissileSetup.FixKeyboardBindings(e));
            }

            if (ACO_SceneBaker.VehiclePartsMissing(e))
            {
                Add(g, WARN, $"'{n}': 기체 표시, 데칼, 기총 강화 중 빠진 것이 있습니다 — [고치기]는 기체 셋업을 한 번에 한다.", e,
                    () => { ACO_SpecialWeaponCatalog.EnsureExamples(); ACO_PlayerMissileSetup.SetupVehicle(e); ACO_SpecialWeaponCatalog.SyncLoadouts(); });
            }

            ACO_VehicleUpgrades up = e.GetComponentInChildren<ACO_VehicleUpgrades>(true);
            if (up == null)
            {
                Add(g, ERROR, $"'{n}': 강화 확장이 없습니다 — 강화가 적용되지 않고 출격·격추가 보상에 반영되지 않습니다.", e, () => ACO_PlayerMissileSetup.EnsureUpgradeExtension(e));
            }
            else
            {
                bool registered = false;
                if (e.ExtensionUdonBehaviours != null) { foreach (UdonSharpBehaviour x in e.ExtensionUdonBehaviours) { if (x == up) { registered = true; break; } } }
                if (!registered) { Add(g, ERROR, $"'{n}': 강화 확장이 ExtensionUdonBehaviours에 없습니다(탑승·폭발 이벤트를 못 받음).", e, () => ACO_PlayerMissileSetup.RegisterExtension(e, up)); }
                else { Add(g, OK, $"'{n}': 강화 확장", up); }
            }

            ACO_SeatRecenter rc = e.GetComponentInChildren<ACO_SeatRecenter>(true);
            bool rcRegistered = false;
            if (rc != null && e.ExtensionUdonBehaviours != null) { foreach (UdonSharpBehaviour x in e.ExtensionUdonBehaviours) { if (x == rc) { rcRegistered = true; break; } } }
            if (rc == null || !rcRegistered || !e.DoubleTapToExit)
            {
                Add(g, WARN, $"'{n}': 좌석 재조정(VR 점프 한 번)·더블탭 내리기가 설정되지 않았습니다.", e, () => ACO_PlayerMissileSetup.EnsureSeatRecenter(e));
            }
            else { Add(g, OK, $"'{n}': 좌석 재조정 / 더블탭 내리기", rc); }

            foreach (ACO_DFUNC_Missile m in e.GetComponentsInChildren<ACO_DFUNC_Missile>(true))
            {
                // ECM은 슬롯만 빌려 쓰는 재밍 포드 — 탄체·표적 레이어가 없는 것이 정상이다
                if (m.EcmMode)
                {
                    if (m.EcmHub == null) { Add(g, WARN, $"'{n}/{m.name}': ECM이 레이더에 연결되지 않았습니다 — Bake하세요.", m); }
                    continue;
                }
                // 건 포드(6-470)도 탄체가 없다 — 기총 탄 복사본을 쏜다(외형 · 탄은 위 GPOD 항목이 본다)
                if (m.GunPodMode) { continue; }
                // 레이저 포드(6-357)도 탄체가 없다 — 빔 연출(LaserBeam)이 있어야 한다
                if (m.LaserMode)
                {
                    if (m.LaserBeam == null || !m.LaserBeam.transform.IsChildOf(m.transform))
                    {
                        Add(g, ERROR, $"'{n}/{m.name}': 레이저 포드에 빔 연출(LaserBeam)이 없거나 다른 모듈 것입니다 — 이대로면 빔이 안 보입니다. 무장 정의를 다시 설치하세요.", m);
                    }
                    continue;
                }
                bool ordnance = m.Missile != null && m.Missile.GetComponent<ACO_Ordnance>() != null;
                if (m.Missile == null) { Add(g, ERROR, $"'{n}/{m.name}': 탄체 프리팹(Missile)이 비어 있습니다.", m); }
                if (!ordnance && m.TargetLayers.value == 0) { Add(g, WARN, $"'{n}/{m.name}': 유도 미사일인데 TargetLayers가 비어 락온할 표적이 없습니다.", m); }
                if (!ordnance && m.UpgradeFamily == ACO_UpgradeFamily.SpecialAGM && !m.MissileSplash)
                {
                    Add(g, WARN, $"'{n}/{m.name}': 강화 계열이 SpecialAGM인데 MissileSplash가 꺼져 있습니다(범위 피해·폭발 반경 강화 없음).", m,
                        () => { Undo.RecordObject(m, "ACO MissileSplash"); m.MissileSplash = true; PrefabUtility.RecordPrefabInstancePropertyModifications(m); EditorUtility.SetDirty(m); });
                }
            }
        }
    }

    // ───────────── 도우미 ─────────────

    /// 씬에 하나만 있어야 하는 컴포넌트. 없으면 missingSeverity, 여러 개면 경고.
    private T Single<T>(string group, string label, int missingSeverity, Action create) where T : Component
    {
        List<T> all = FindAll<T>();
        if (all.Count == 0)
        {
            Add(group, missingSeverity, $"{label}가(이) 씬에 없습니다.", null, create);
            return null;
        }
        if (all.Count > 1) { Add(group, WARN, $"{label}가(이) {all.Count}개 있습니다 — 첫 번째('{all[0].name}')만 연결됩니다. 나머지는 지우세요.", all[1]); }
        else { Add(group, OK, label, all[0]); }
        return all[0];
    }

    private void PointCheck(string group, ACO_GameFlow flow, Transform point, string label, string childName)
    {
        if (point != null) { Add(group, OK, label, point); return; }
        Add(group, WARN, $"{label}가(이) 비어 있습니다 — [고치기]는 빈 지점을 만들어 넣습니다(위치는 직접 옮기세요).", flow, () =>
        {
            var go = new GameObject(childName);
            Undo.RegisterCreatedObjectUndo(go, "ACO point");
            go.transform.SetParent(flow.transform, false);
            Undo.RecordObject(flow, "ACO point");
            if (childName == "BriefingPoint") { flow.BriefingPoint = go.transform; }
            else if (childName == "HangarPoint") { flow.HangarPoint = go.transform; }
            else { flow.SpectatePoint = go.transform; }
            PrefabUtility.RecordPrefabInstancePropertyModifications(flow);
            EditorUtility.SetDirty(flow);
            Selection.activeGameObject = go;
        });
    }

    /// 갑판 출격 위치를 기체 수만큼 채운다(빈 칸에 새 지점, 위치는 직접 옮긴다).
    private static void AddPoints(ACO_GameFlow flow, int count)
    {
        Undo.RecordObject(flow, "ACO deck points");
        var list = new List<Transform>();
        if (flow.DeckPoints != null) { list.AddRange(flow.DeckPoints); }
        while (list.Count < count) { list.Add(null); }
        for (int i = 0; i < count; i++)
        {
            if (list[i] != null) { continue; }
            var d = new GameObject($"DeckPoint_{i + 1}");
            Undo.RegisterCreatedObjectUndo(d, "ACO deck point");
            d.transform.SetParent(flow.transform, false);
            d.transform.localPosition = new Vector3(i * 20f, 0f, 0f);
            list[i] = d.transform;
        }
        flow.DeckPoints = list.ToArray();
        PrefabUtility.RecordPrefabInstancePropertyModifications(flow);
        EditorUtility.SetDirty(flow);
    }

    private static bool HasFlowButton(int action)
    {
        foreach (ACO_FlowButton b in FindAll<ACO_FlowButton>()) { if (b.Action == action) { return true; } }
        return false;
    }

    /// 프리팹이 없으면 만들고 씬에 하나 놓는다.
    /// NPC 전투기에 플레어 장치를 붙인다: 체력·비행을 잇고, 이름에 'flare'가 들어간 자식 파티클을 연출로 쓴다.
    private static void AddFlareDispenser(ACO_NPCFighterAI ai)
    {
        ACO_FlareDispenser d = ai.GetComponent<ACO_FlareDispenser>();
        if (d == null) { d = UdonSharpEditor.UdonSharpUndo.AddComponent<ACO_FlareDispenser>(ai.gameObject); }
        Undo.RecordObject(d, "ACO flares");
        d.TargetHealth = ai.TargetHealth;
        d.Flight = ai.Flight;
        if (d.FlareParticles == null)
        {
            foreach (ParticleSystem ps in ai.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.name.ToLowerInvariant().Contains("flare")) { d.FlareParticles = ps; break; }
            }
        }
        PrefabUtility.RecordPrefabInstancePropertyModifications(d);
        EditorUtility.SetDirty(d);
        Undo.RecordObject(ai, "ACO flares");
        ai.Flares = d;
        PrefabUtility.RecordPrefabInstancePropertyModifications(ai);
        EditorUtility.SetDirty(ai);
    }

    /// 튜토리얼 자리(6-164) = 브리핑실 작전 콘솔(ACO_MissionConsole) 화면 가운데, +Z = 방 쪽(캔버스 앞면).
    private static bool TutorialBoardAnchor(out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero;
        rot = Quaternion.identity;
        foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (Transform t in r.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "ACO_MissionConsole") { continue; }
                Canvas c = t.GetComponentInChildren<Canvas>(true);
                if (c == null) { continue; }
                var rt = (RectTransform)c.transform;
                var corners = new Vector3[4];
                rt.GetWorldCorners(corners);
                pos = (corners[0] + corners[2]) * 0.5f;
                rot = Quaternion.LookRotation(-rt.forward, Vector3.up);
                return true;
            }
        }
        return false;
    }

    /// 조종사 기록판(6-341)을 선원실 크레딧 보드 옆 사물함에 놓는다(ACO_SceneBaker.CreatePilotRecordBoard).
    private static void PlacePilotRecord()
    {
        if (FindOne<ACO_PilotRecord>() != null) { return; }
        ACO_SceneBaker.CreatePilotRecordBoard();
    }

    /// 조종사 이름표(6-340)를 씬 루트에 놓는다(없으면 프리팹을 만든다). 위치는 스크립트가 정한다.
    private static void PlacePilotTags()
    {
        if (FindOne<ACO_PilotTag>() != null) { return; }
        string path = $"{PrefabDir}/{ACO_HUDBuilder.PilotTagsPrefabName}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { ACO_HUDBuilder.CreatePilotTagsPrefab(); }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogError($"[ACO] 프리팹을 만들지 못했습니다: {path}"); return; }
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "ACO place pilot tags");
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        Debug.Log("[ACO] 조종사 이름표를 씬에 놓았습니다. Bake 하세요.", go);
    }

    /// 버전 확인(6-296)을 작전판 자리에 놓는다(없으면 프리팹을 만든다). 이미 있으면 그 자리로 옮긴다.
    private static void PlaceVersionGuard()
    {
        ACO_VersionGuard existing = FindOne<ACO_VersionGuard>();
        GameObject go;
        if (existing != null) { go = existing.gameObject; Undo.RecordObject(go.transform, "ACO move version guard"); }
        else
        {
            string path = $"{PrefabDir}/{ACO_HUDBuilder.VersionGuardPrefabName}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { ACO_HUDBuilder.CreateVersionGuardPrefab(); }
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { Debug.LogError($"[ACO] 프리팹을 만들지 못했습니다: {path}"); return; }
            GameObject board = GameObject.Find("BOARD==============");
            go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, board != null ? board.transform : null);
            Undo.RegisterCreatedObjectUndo(go, "ACO place version guard");
        }
        bool found = TutorialBoardAnchor(out Vector3 pos, out Quaternion rot);
        if (found) { go.transform.SetPositionAndRotation(pos, rot); }
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        Debug.Log(found ? "[ACO] 버전 확인 알림을 작전판(작전 콘솔) 자리에 놓았습니다. Bake 하세요." : "[ACO] 작전 콘솔(ACO_MissionConsole)을 찾지 못해 버전 확인 알림을 원점에 놓았습니다 — 판 화면 가운데로 옮기세요(+Z = 방 쪽).", go);
    }

    /// 튜토리얼을 브리핑 판 자리에 놓는다(없으면 프리팹을 만든다).
    private static void PlaceTutorial()
    {
        string path = $"{PrefabDir}/{ACO_HUDBuilder.TutorialPrefabName}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { ACO_HUDBuilder.CreateTutorialPrefab(); }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogError($"[ACO] 프리팹을 만들지 못했습니다: {path}"); return; }
        GameObject board = GameObject.Find("BOARD==============");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, board != null ? board.transform : null);
        bool found = TutorialBoardAnchor(out Vector3 pos, out Quaternion rot);
        if (found) { go.transform.SetPositionAndRotation(pos, rot); }
        Undo.RegisterCreatedObjectUndo(go, "ACO place tutorial");
        Selection.activeGameObject = go;
        Debug.Log(found ? "[ACO] 튜토리얼을 브리핑 판(작전 콘솔) 자리에 놓았습니다." : "[ACO] 작전 콘솔(ACO_MissionConsole)을 찾지 못해 튜토리얼을 원점에 놓았습니다 — 판 화면 가운데로 옮기세요(+Z = 방 쪽).", go);
    }

    /// 이미 놓인 튜토리얼(예전 책장 자리)을 브리핑 판 자리로 옮긴다.
    private static void MoveTutorialToBoard()
    {
        ACO_TutorialPopup tutorial = FindOne<ACO_TutorialPopup>();
        if (tutorial == null || !TutorialBoardAnchor(out Vector3 pos, out Quaternion rot)) { return; }
        Undo.RecordObject(tutorial.transform, "ACO move tutorial");
        tutorial.transform.SetPositionAndRotation(pos, rot);
        EditorSceneManager.MarkSceneDirty(tutorial.gameObject.scene);
        Debug.Log("[ACO] 튜토리얼을 브리핑 판 자리로 옮겼습니다.", tutorial);
    }

    private static void PlacePrefab(string name, Action build)
    {
        string path = $"{PrefabDir}/{name}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { build(); }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) { Debug.LogError($"[ACO] 프리팹을 만들지 못했습니다: {path}"); return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
        Undo.RegisterCreatedObjectUndo(go, $"ACO place {name}");
        Selection.activeGameObject = go;
        Debug.Log($"[ACO] '{name}'을(를) 씬에 놓았습니다 — 알맞은 곳으로 옮기세요.", go);
    }

    /// 분신 에이스 형제 한 기를 생성기 풀 아래에 놓는다(프리팹이 없으면 만든다).
    private static void PlaceTwins(Transform parent, string prefabName)
    {
        bool tails = prefabName == ACO_PrefabBuilder.TwinsTailsPrefab;
        if (!ACO_PrefabBuilder.Exists(prefabName)) { if (tails) { ACO_PrefabBuilder.BuildTwinsTails(); } else { ACO_PrefabBuilder.BuildTwins(); } }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_PrefabBuilder.PathOf(prefabName));
        if (prefab == null) { return; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        Undo.RegisterCreatedObjectUndo(go, "ACO super ace");
        Selection.activeGameObject = go;
        Debug.Log($"[ACO] {prefabName}을 생성기 풀에 넣었습니다.", go);
    }
}
