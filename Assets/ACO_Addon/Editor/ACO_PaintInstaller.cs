using System.Collections.Generic;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// 기체 도장 설치(6-367): E형 프리팹(F 부품 포함)의 몸통 · 캐노피(Main · Canopy의 E · F)에 도장용 마스크 메시를 넣고 ACO_VehiclePaint를 단다. 여러 번 눌러도 같은 결과.
///  - 마스크 메시 = 원래 메시 사본 + 정점 데이터(ACO/AircraftPaint 셰이더가 읽는다): COLOR.r 칠함(바깥 노출) · COLOR.gba 기체 좌표 법선 · UV2 기체 좌표(Main.E 로컬).
///    바퀴 올림 · 캐노피 닫힘 자세에서 굽는다. 바깥 노출 = 면마다 법선 쪽 반구로 광선 약 80개, 10% 넘게 빠져나가면 칠함(가림막 = 몸통 · 캐노피 · 조종석, 바퀴 제외).
///    엔진 노즐은 칠하지 않는다(사용자 결정 — 기체 좌표 상자).
///  - 마스크 메시는 유료 모델(Pit-bool)에서 나온 데이터라 git에서 빠지는 폴더(MaskDir)에 둔다. 원래 메시는 .meta userData(src=GlobalObjectId)에 적어 두고
///    다시 설치할 때 원래 메시에서 다시 굽는다(기체 형식 설치가 F 메시를 새로 만들어도 따라간다).
///  - 도장 머티리얼(Generated/ACO_Paint_E · F — 텍스처는 참조만)은 원래 기체 머티리얼(E · ACO F)의 텍스처 · 값을 옮긴다. 원래 머티리얼은 그대로(도장이 없으면 그것).
///  - 기체 확장(ACO_VehicleUpgrades.Paint)에 잇는다. 도장 목록 · 진행도 연결은 Bake.
///  - 고르기 화면(데칼 스튜디오 [도장] 탭, ACO_PaintPicker): 격납고 샘플 기체(씬)의 몸통 · 캐노피에도 같은 마스크 메시를 넣고,
///    카드 셰이더(ACO/PaintCard)가 읽는 평면도 지도(위 · 아래 — 위치 · 법선, MaskDir — 유료 모델 파생)와 도장 값 표(Generated — 목록에서 만든다),
///    카드 머티리얼(Generated/ACO_PaintCard)을 만든다. 샘플 렌더러 · 고르기 연결은 Bake.
public static class ACO_PaintInstaller
{
    public const string MaskDir = "Assets/_ACO_Local/PaintMasks";
    public const string PaintMatE = "Assets/ACO_Addon/Generated/ACO_Paint_E.mat";
    public const string PaintMatF = "Assets/ACO_Addon/Generated/ACO_Paint_F.mat";
    private const string ShaderPath = "Assets/ACO_Addon/Shaders/ACO_AircraftPaint.shader";
    private const string EBodyMat = "Assets/Pit-bool/FA-18/material/E/FA-18E.mat";
    private const string AcoFBodyMat = "Assets/ACO_Addon/Generated/ACO_FA-18F.mat";
    /// 마스크 굽는 방식이 바뀌면 올린다(Setup Check가 다시 굽게 알린다)
    public const int MaskVersion = 4;   // 2: UV3(꼬리 좌표) 0을 넣음(6-376), 3: F-35B UV4(실제 좌표) · 뿌리 이음(6-376), 4: F-14 흡입구 안쪽 제외 · 엔진 덮개 이음매 메움(2026-12-07)
    private const int RayCount = 160;          // 구 전체 방향 수(법선 쪽 반구 ≈ 80)
    private const float EscapeRatio = 0.10f;   // 이만큼 넘게 빠져나가면 바깥
    private const float RayLength = 60f;

    private static readonly string[] Types = { "E", "F" };
    public const string PlanPosPath = MaskDir + "/PaintPlanPos.asset";
    public const string PlanNrmPath = MaskDir + "/PaintPlanNrm.asset";
    public const string ParamPath = "Assets/ACO_Addon/Generated/ACO_PaintParams.asset";
    public const string CardMatPath = "Assets/ACO_Addon/Generated/ACO_PaintCard.mat";
    private const string CardShaderPath = "Assets/ACO_Addon/Shaders/ACO_PaintCard.shader";
    private const int PlanW = 384, PlanH = 240;   // 왼쪽 반 = 위에서, 오른쪽 반 = 아래에서(기수 위)
    // 선택한 도장 칸의 옆모습(사용자 "선택창에 옆모습도 있으면 좋겠는데"): 기체 왼쪽(+X, 조종사 왼쪽)에서 찍은 지도 · 머티리얼
    public const string SidePosPath = MaskDir + "/PaintSidePos.asset";
    public const string SideNrmPath = MaskDir + "/PaintSideNrm.asset";
    public const string CardSideMatPath = "Assets/ACO_Addon/Generated/ACO_PaintCardSide.mat";
    private const int SideW = 384, SideH = 128;
    // 파일런 · 장갑판(2026-11-25 사용자 "파일런도 같이 칠할 수 없어?" · "파일런이랑 장갑판" → 색 규칙 "A로 해줘" — 기체 무늬를 그 자리에서 이어서):
    // 부품 메시마다, 붙은 자리(Main.E 기준)별로 기체 좌표 · 법선을 넣은 사본(PaintPart_*, MaskDir — 파일런은 유료 모델 파생)을 만들고
    // 원래 머티리얼마다 도장 머티리얼(Generated/ACO_Paint_Part_<머티리얼 이름>)을 둔다. 발사 레일 · 어댑터 · 무장 · 포드는 칠하지 않는다.
    public const int PartVersion = 2;   // 2: UV3 0(6-376)
    private static readonly string[] PartMeshNames = { "pyron", "pyron.002", "Tank_Pilon", "ACO_ArmorKit_FA18E" };
    private const string PartPrefix = "PaintPart_";

    [MenuItem("ACO/Airframe Variant/Install Paint In E Prefab")]
    public static void Install()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        Material eBody = AssetDatabase.LoadAssetAtPath<Material>(EBodyMat);
        Material fBody = AssetDatabase.LoadAssetAtPath<Material>(AcoFBodyMat);
        if (asset == null || shader == null || eBody == null || fBody == null)
        {
            Debug.LogError($"[ACO] 기체 도장: E형 프리팹 · 셰이더 · 기체 머티리얼(E · ACO F)을 찾지 못했습니다 — 기체 형식 설치(Install In E Prefab)를 먼저 하세요.");
            return;
        }
        if (asset.GetComponentInChildren<ACO_AirframeVariant>(true) == null)
        {
            Debug.LogError("[ACO] 기체 도장: E형 프리팹에 기체 형식 스위치가 없습니다 — 먼저 기체 형식 설치(Install In E Prefab).");
            return;
        }
        EnsureFolder(MaskDir);

        // 1) 마스크 메시(형식마다 미리보기 씬에서 굽는다)
        var masks = new Dictionary<string, Mesh>();
        var log = new List<string>();
        foreach (string type in Types)
        {
            if (!BakeMasks(asset, type, masks, log)) { return; }
        }

        ACO_F35BRoundelErase.Apply();   // F-35B 몸체 텍스처 라운델 지운 복사본(도장 머티리얼이 복사해 간다)
        var f35Masks = ACO_F35BPaint.Bake(asset, log);   // F-35B(6-376 — 있으면)
        var f14Masks = ACO_F14Paint.Bake(asset, log);    // F-14(6-412 — 있으면, 파일런 좌표 옮기기도 여기서 준비)

        // 2) 도장 머티리얼
        Material pe = PaintMaterial(PaintMatE, shader, eBody);
        Material pf = PaintMaterial(PaintMatF, shader, fBody);

        // 3) 프리팹
        var partCache = new Dictionary<string, Mesh>();
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        try
        {
            var entity = root.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true);
            if (entity == null) { Debug.LogError("[ACO] 기체 도장: SaccEntity를 찾지 못했습니다."); return; }
            var renderers = new List<Renderer>();
            var slots = new List<int>();
            var mats = new List<Material>();
            foreach (string type in Types)
            {
                Material body = type == "E" ? eBody : fBody;
                foreach (string part in new[] { "Main", "Canopy" })
                {
                    string name = part + "." + type;
                    SkinnedMeshRenderer smr = FindSmr(entity.transform, name);
                    if (smr == null) { Debug.LogError($"[ACO] 기체 도장: '{name}'을 찾지 못했습니다."); return; }
                    smr.sharedMesh = masks[name];
                    int slot = System.Array.IndexOf(smr.sharedMaterials, body);
                    if (slot < 0) { Debug.LogError($"[ACO] 기체 도장: '{name}'에 기체 머티리얼({body.name}) 칸이 없습니다."); return; }
                    if (smr.sharedMaterials.Count(m => m == body) > 1) { Debug.LogWarning($"[ACO] 기체 도장: '{name}'에 기체 머티리얼 칸이 여럿입니다 — 첫 칸만 칠합니다.", smr); }
                    renderers.Add(smr);
                    slots.Add(slot);
                    mats.Add(type == "E" ? pe : pf);
                }
            }
            // 파일런 · 장갑판(무장 세트마다 있는 복사본까지 — 꺼져 있어도)
            SkinnedMeshRenderer eMainSmr = FindSmr(entity.transform, "Main.E");
            int partN = AddParts(entity.transform, eMainSmr.transform, partCache, shader, renderers, slots, mats);
            log.Add($"파일런 · 장갑판: 렌더러 {partN}개 · 자리별 메시 {partCache.Count}개");
            int f35N = ACO_F35BPaint.Attach(root.transform, f35Masks, shader, renderers, slots, mats);
            if (f35N > 0) { log.Add($"F-35B: 렌더러 {f35N}개"); }
            int f14N = ACO_F14Paint.Attach(root.transform, f14Masks, shader, renderers, slots, mats);
            if (f14N > 0) { log.Add($"F-14: 렌더러 {f14N}개"); }
            Transform holder = entity.transform.Find("ACO_Paint");
            if (holder == null) { holder = new GameObject("ACO_Paint").transform; holder.SetParent(entity.transform, false); }
            ACO_VehiclePaint vp = holder.GetComponent<ACO_VehiclePaint>();
            if (vp == null) { vp = holder.gameObject.AddUdonSharpComponent<ACO_VehiclePaint>(); }
            vp.Entity = entity;
            vp.Renderers = renderers.ToArray();
            vp.Slots = slots.ToArray();
            vp.PaintMaterials = mats.ToArray();
            vp.MeshKeep = BuildMeshKeep(holder, renderers, mats, false);
            UdonSharpEditorUtility.CopyProxyToUdon(vp);
            // AddUdonSharpComponent는 Continuous로 붙는다 — 수동 동기화(탈 때 한 번 보낸다)
            VRC.Udon.UdonBehaviour vub = UdonSharpEditorUtility.GetBackingUdonBehaviour(vp);
            if (vub != null && vub.SyncMethod != VRC.SDKBase.Networking.SyncType.Manual) { vub.SyncMethod = VRC.SDKBase.Networking.SyncType.Manual; EditorUtility.SetDirty(vub); }
            foreach (ACO_VehicleUpgrades up in root.GetComponentsInChildren<ACO_VehicleUpgrades>(true))
            {
                up.Paint = vp;
                UdonSharpEditorUtility.CopyProxyToUdon(up);
            }
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        // 4) 고르기 화면: 평면도 지도 · 값 표 · 카드 머티리얼 · 샘플 기체 마스크
        BakePlanMaps(asset);
        CardMaterial();
        InstallSample(masks);
        InstallSampleParts(partCache, shader);
        log.Add(ACO_F14Paint.InstallStudio());   // 꾸미기 스튜디오 F-14 미리보기(6-412 — 마스크를 옮겨 굽는다)
        InstallSampleKeep();
        AssetDatabase.SaveAssets();
        Debug.Log("[ACO] 기체 도장을 E형 프리팹에 넣었습니다(마스크 메시 4개 · 파일런 · 장갑판 · 도장 머티리얼 · ACO_Paint · 고르기 카드 지도 · 샘플 기체). Bake 하세요.\n" + string.Join("\n", log));
    }

    /// 도장 값 표 · 카드 머티리얼만 다시(도장 목록을 바꿨을 때 — 마스크는 그대로).
    [MenuItem("ACO/Airframe Variant/Rebuild Paint Card Table")]
    public static void RebuildCardTable()
    {
        CardMaterial();
        AssetDatabase.SaveAssets();
        Debug.Log("[ACO] 기체 도장: 고르기 카드 값 표를 다시 만들었습니다.");
    }

    /// 미리보기 복사본에서 형식 t의 부품만 켠다(6-373 — 프로필이든 옛 E/F 묶음이든).
    public static void ShowAirframe(ACO_AirframeVariant v, int t)
    {
        if (v == null) { return; }
        int n = Mathf.Max(v.ProfileCount(), 2);
        for (int i = 0; i < n; i++) { if (i != t) { SetObjs(v.ObjectsOf(i), false); } }
        SetObjs(v.ObjectsOf(t), true);
    }

    private static void SetObjs(GameObject[] list, bool on)
    {
        if (list == null) { return; }
        foreach (GameObject o in list) { if (o) { o.SetActive(on); } }
    }

    /// E형 프리팹의 도장 설치가 지금 것인가(Setup Check): ACO_Paint가 있고, 칠하는 렌더러 4개의 메시가 지금 판 마스크다.
    public static bool IsCurrent()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (asset == null || asset.GetComponentInChildren<ACO_AirframeVariant>(true) == null) { return true; }   // 기체 형식이 없으면 해당 없음
        ACO_VehiclePaint vp = asset.GetComponentInChildren<ACO_VehiclePaint>(true);
        // 몸통 · 캐노피 4 + 프리팹 안의 파일런 · 장갑판 전부
        int parts = 0;
        foreach (MeshFilter mf in asset.GetComponentsInChildren<MeshFilter>(true)) { if (IsPartMesh(mf.sharedMesh) && !InMeshKeep(mf.transform) && !UnderUnpaintedProfile(mf.transform)) { parts++; } }
        int f35 = ACO_F35BPaint.ExpectedCount(asset);   // F-35B 몸체 · 문 · 조종면(6-376)
        int f14 = ACO_F14Paint.ExpectedCount(asset);    // F-14 몸체(6-412)
        int want = 4 + parts + f35 + f14;
        if (vp == null || vp.Renderers == null || vp.Renderers.Length != want || vp.PaintMaterials == null || vp.PaintMaterials.Length != want) { return false; }
        VRC.Udon.UdonBehaviour vub = UdonSharpEditorUtility.GetBackingUdonBehaviour(vp);
        if (vub == null || vub.programSource == null || vub.SyncMethod != VRC.SDKBase.Networking.SyncType.Manual) { return false; }
        int smrN = 0;
        foreach (Renderer r in vp.Renderers)
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr) { mesh = smr.sharedMesh; smrN++; }
            else if (r != null) { MeshFilter mf = r.GetComponent<MeshFilter>(); mesh = mf != null ? mf.sharedMesh : null; }
            if (mesh == null) { return false; }
            string path = AssetDatabase.GetAssetPath(mesh);
            if (!path.StartsWith(MaskDir) && !path.StartsWith(ACO_F35BPaint.Dir) && !path.StartsWith(ACO_F14Paint.Dir)) { return false; }
            if (ReadUserData(path, "v") != (r is SkinnedMeshRenderer ? MaskVersion : PartVersion).ToString()) { return false; }
        }
        if (smrN < 4) { return false; }
        if (!KeepCovers(vp.MeshKeep, vp.Renderers)) { return false; }
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(PlanPosPath) == null || AssetDatabase.LoadAssetAtPath<Texture2D>(PlanNrmPath) == null) { return false; }
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(SidePosPath) == null || AssetDatabase.LoadAssetAtPath<Texture2D>(SideNrmPath) == null) { return false; }
        if (!CardTableCurrent()) { return false; }
        return SampleCurrent();
    }

    // ───────────── 마스크 ─────────────

    private static bool BakeMasks(GameObject asset, string type, Dictionary<string, Mesh> masks, List<string> log)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        bool hb = Physics.queriesHitBackfaces;
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ShowAirframe(v, type == "F" ? ACO_AirframeVariant.TYPE_F : ACO_AirframeVariant.TYPE_E);
            GearUpCanopyClosed(go);
            Transform eModelMain = FindSmr(go.transform, "Main.E") != null ? FindSmr(go.transform, "Main.E").transform : null;
            if (eModelMain == null) { Debug.LogError("[ACO] 기체 도장: Main.E를 찾지 못했습니다."); return false; }
            string mainN = "Main." + type, canN = "Canopy." + type, ckN = "cockpit." + type;
            // 원래 메시로 되돌려 굽는다(이미 마스크면 적어 둔 원래 메시)
            var source = new Dictionary<string, Mesh>();
            foreach (string n in new[] { mainN, canN })
            {
                SkinnedMeshRenderer s = FindSmr(go.transform, n);
                if (s == null || s.sharedMesh == null) { Debug.LogError($"[ACO] 기체 도장: '{n}' 메시가 없습니다."); return false; }
                Mesh src = SourceOf(s.sharedMesh);
                if (src == null) { Debug.LogError($"[ACO] 기체 도장: '{n}'의 원래 메시를 찾지 못했습니다(마스크 .meta의 src) — 기체 형식 설치를 다시 한 뒤 다시 하세요."); return false; }
                s.sharedMesh = src;
                source[n] = src;
            }
            // 가림막: 몸통 · 캐노피 · 조종석(구운 메시 충돌체)
            var baked = new Dictionary<string, Mesh>();
            foreach (string n in new[] { mainN, canN, ckN })
            {
                SkinnedMeshRenderer s = FindSmr(go.transform, n);
                if (s == null || s.sharedMesh == null) { continue; }
                var m = new Mesh();
                s.BakeMesh(m, true);
                baked[n] = m;
                var c = new GameObject("occ_" + n);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(c, scene);
                c.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation);
                c.AddComponent<MeshCollider>().sharedMesh = m;
            }
            Physics.SyncTransforms();
            Physics.queriesHitBackfaces = true;
            PhysicsScene ps = scene.GetPhysicsScene();
            Vector3[] dirs = Dirs(RayCount);
            foreach (string n in new[] { mainN, canN })
            {
                SkinnedMeshRenderer s = FindSmr(go.transform, n);
                Mesh m = baked[n];
                Vector3[] vw = m.vertices;
                Vector3[] nw = m.normals;
                Transform tr = s.transform;
                int nv = vw.Length;
                var sum = new float[nv];
                var cnt = new int[nv];
                int ext = 0, inn = 0, noz = 0;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    int[] tris = m.GetTriangles(sub);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 la = vw[tris[t]], lb = vw[tris[t + 1]], lc = vw[tris[t + 2]];
                        Vector3 a = tr.position + tr.rotation * la, b = tr.position + tr.rotation * lb, c = tr.position + tr.rotation * lc;
                        Vector3 fn = Vector3.Cross(b - a, c - a);
                        if (fn.sqrMagnitude < 1e-12f) { continue; }
                        fn.Normalize();
                        bool e;
                        Vector3 centre = (a + b + c) / 3f;
                        if (Nozzle(eModelMain.InverseTransformPoint(centre))) { e = false; noz++; }
                        else
                        {
                            Vector3 o = centre + fn * 0.02f;
                            int esc = 0, tot = 0;
                            foreach (Vector3 d in dirs)
                            {
                                if (Vector3.Dot(d, fn) < 0.05f) { continue; }
                                tot++;
                                if (!ps.Raycast(o, d, RayLength)) { esc++; }
                            }
                            e = tot > 0 && (float)esc / tot >= EscapeRatio;
                        }
                        if (e) { ext++; } else { inn++; }
                        for (int k = 0; k < 3; k++) { sum[tris[t + k]] += e ? 1f : 0f; cnt[tris[t + k]]++; }
                    }
                }
                // 정점: 마스크 · 기체 좌표 법선(색) + 기체 좌표(UV2)
                var cols = new Color[nv];
                var pos = new List<Vector3>(nv);
                for (int i = 0; i < nv; i++)
                {
                    float mask = cnt[i] > 0 ? sum[i] / cnt[i] : 0f;
                    Vector3 wp = tr.position + tr.rotation * vw[i];
                    Vector3 wn = tr.rotation * (nw != null && i < nw.Length ? nw[i] : Vector3.up);
                    Vector3 ln = eModelMain.InverseTransformDirection(wn).normalized;
                    cols[i] = new Color(mask, ln.x * 0.5f + 0.5f, ln.y * 0.5f + 0.5f, ln.z * 0.5f + 0.5f);
                    pos.Add(eModelMain.InverseTransformPoint(wp));
                }
                Mesh copy = Object.Instantiate(source[n]);
                copy.name = "PaintMask_" + n;
                copy.colors = cols;
                copy.SetUVs(2, pos);
                copy.SetUVs(3, new List<Vector4>(new Vector4[pos.Count]));   // 꼬리 좌표 없음(0) — 비워 두면 셰이더가 다른 값을 읽어 F-35B 별 격자로 빠졌다(6-376)
                masks[n] = SaveMask(copy, source[n], n);
                log.Add($"{n}: 칠함 {ext}면 · 안쪽 {inn}면(노즐 {noz})");
            }
            foreach (Mesh m in baked.Values) { Object.DestroyImmediate(m); }
            return true;
        }
        finally
        {
            Physics.queriesHitBackfaces = hb;
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// 마스크 메시를 저장한다. 이미 있으면 내용만 바꿔 GUID를 지킨다(프리팹 참조 유지). .meta userData에 원래 메시 · 판 번호.
    private static Mesh SaveMask(Mesh copy, Mesh source, string name)
    {
        string path = $"{MaskDir}/PaintMask_{name}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        Mesh result;
        if (existing != null)
        {
            EditorUtility.CopySerialized(copy, existing);
            existing.name = "PaintMask_" + name;
            ReuploadPaintData(existing, copy);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            Object.DestroyImmediate(copy);
            result = existing;
        }
        else
        {
            AssetDatabase.CreateAsset(copy, path);
            result = copy;
        }
        AssetImporter imp = AssetImporter.GetAtPath(path);
        string ud = "src=" + GlobalObjectId.GetGlobalObjectIdSlow(source) + ";v=" + MaskVersion;
        if (imp != null && imp.userData != ud) { imp.userData = ud; imp.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Mesh>(path) ?? result;
    }

    /// 마스크 메시면 적어 둔 원래 메시, 아니면 그대로.
    private static Mesh SourceOf(Mesh m)
    {
        string path = AssetDatabase.GetAssetPath(m);
        if (!path.StartsWith(MaskDir)) { return m; }
        string src = ReadUserData(path, "src");
        if (string.IsNullOrEmpty(src) || !GlobalObjectId.TryParse(src, out GlobalObjectId id)) { return null; }
        return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as Mesh;
    }

    private static string ReadUserData(string path, string key)
    {
        AssetImporter imp = AssetImporter.GetAtPath(path);
        if (imp == null || string.IsNullOrEmpty(imp.userData)) { return ""; }
        foreach (string part in imp.userData.Split(';'))
        {
            int i = part.IndexOf('=');
            if (i > 0 && part.Substring(0, i) == key) { return part.Substring(i + 1); }
        }
        return "";
    }

    /// 엔진 노즐(기체 좌표 상자) — 칠하지 않는다.
    private static bool Nozzle(Vector3 p) { return p.y > 7.45f && Mathf.Abs(p.x) < 1.0f && p.z < -0.1f; }

    /// 바퀴 올림 · 캐노피 닫힘 · 후크 · 급유봉 접음 자세(기체 애니메이터의 클립을 직접 샘플).
    private static void GearUpCanopyClosed(GameObject go)
    {
        Animator an = go.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
        if (an == null) { Debug.LogWarning("[ACO] 기체 도장: 애니메이터가 없어 지금 자세로 굽습니다."); return; }
        foreach (AnimationClip c in an.runtimeAnimatorController.animationClips)
        {
            if (c.name == "FA-18F_GearUp") { c.SampleAnimation(an.gameObject, c.length); }
            if (c.name == "FA-18F_CanopyOpen" || c.name == "FA-18F_TailHook" || c.name == "FA-18F_PROBE") { c.SampleAnimation(an.gameObject, 0f); }
        }
    }

    private static Vector3[] Dirs(int n)
    {
        var d = new Vector3[n];
        float ga = Mathf.PI * (3f - Mathf.Sqrt(5f));
        for (int i = 0; i < n; i++)
        {
            float y = 1f - (i + 0.5f) * 2f / n;
            float r = Mathf.Sqrt(1f - y * y);
            float t = ga * i;
            d[i] = new Vector3(Mathf.Cos(t) * r, y, Mathf.Sin(t) * r);
        }
        return d;
    }

    private static SkinnedMeshRenderer FindSmr(Transform root, string name)
    {
        foreach (SkinnedMeshRenderer s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (s.name == name) { return s; } }
        return null;
    }

    /// 격납고 샘플 기체(데칼 스튜디오 SampleRoot)의 몸통 · 캐노피가 마스크 메시인가. 스튜디오가 없으면 해당 없음.
    public static bool SampleCurrent()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return true; }
        foreach (string n in new[] { "Main.E", "Canopy.E", "Main.F", "Canopy.F" })
        {
            SkinnedMeshRenderer s = FindSmr(studio.SampleRoot, n);
            if (s == null) { continue; }
            if (s.sharedMesh == null || !AssetDatabase.GetAssetPath(s.sharedMesh).StartsWith(MaskDir)) { return false; }
        }
        // 샘플 기체의 파일런 · 장갑판도 칠하는 사본이어야 한다
        foreach (MeshFilter mf in studio.SampleRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (IsPartMesh(mf.sharedMesh) && !IsPaintPart(mf.sharedMesh)) { return false; }
        }
        if (!ACO_F14Paint.StudioCurrent(studio.SampleRoot)) { return false; }   // 스튜디오 F-14 미리보기(6-412)
        SampleTargets(studio.SampleRoot, out List<Renderer> rs, out List<Material> _);
        Transform keep = studio.SampleRoot.Find(MeshKeepName);
        return rs.Count == 0 || KeepCovers(keep != null ? keep.gameObject : null, rs.ToArray());
    }

    // ───────────── 빌드 메시 데이터 지킴이(2026-11-26) ─────────────
    // Player Settings의 Optimize Mesh Data는 빌드 때 메시마다 "그 메시를 쓰는 렌더러의 머티리얼"이 안 쓰는 정점 데이터를 지운다.
    // 기체 몸통 · 파일런은 평소 Standard이고 도장 머티리얼은 실행 중에 바꿔 끼우므로, 빌드가 마스크 메시의 정점 색(마스크 · 기체 좌표 법선)을 지워
    // 업로드한 월드에서만 법선을 쓰는 무늬(별 띠 등)가 사라졌다. → 도장 메시마다 도장 머티리얼을 단 렌더러를 하나씩 둔다(빌드가 이것을 보고 데이터를 남긴다).
    // 게임이 시작되면 ACO_VehiclePaint · ACO_PaintPicker가 끈다(화면 · 비용 없음). 에디터에서 겹쳐 보이지 않게 아주 작게 줄여 둔다.
    public const string MeshKeepName = "ACO_PaintMeshKeep";

    /// 지킴이 안의 오브젝트인가(부품 찾기 · 고르기 연결에서 뺀다).
    public static bool InMeshKeep(Transform t)
    {
        for (; t != null; t = t.parent) { if (t.name == MeshKeepName) { return true; } }
        return false;
    }

    /// 도장을 지원하지 않는 형식의 프로필 아래: 도장 부품으로 세지 않는다(F-14 무장 모형의 E 파일런 복사본은 6-412부터 F-14 좌표로 칠한다 — BakePart).
    public static bool UnderUnpaintedProfile(Transform t)
    {
        for (; t != null; t = t.parent)
        {
            ACO_AirframeProfile p = t.GetComponent<ACO_AirframeProfile>();
            if (p != null) { return !p.PaintSupported; }
        }
        return false;
    }

    private static Mesh MeshOf(Renderer r)
    {
        if (r is SkinnedMeshRenderer s) { return s.sharedMesh; }
        MeshFilter mf = r != null ? r.GetComponent<MeshFilter>() : null;
        return mf != null ? mf.sharedMesh : null;
    }

    /// parent 아래 지킴이를 새로 만든다(있던 것은 지운다). 렌더러마다 메시 하나에 렌더러 하나(같은 메시는 한 번).
    private static GameObject BuildMeshKeep(Transform parent, List<Renderer> rs, List<Material> ms, bool inScene)
    {
        Transform old = parent.Find(MeshKeepName);
        if (old != null)
        {
            if (inScene) { Undo.DestroyObjectImmediate(old.gameObject); } else { Object.DestroyImmediate(old.gameObject); }
        }
        var keep = new GameObject(MeshKeepName);
        if (inScene) { Undo.RegisterCreatedObjectUndo(keep, "ACO paint mesh keep"); }
        keep.transform.SetParent(parent, false);
        keep.transform.localScale = Vector3.one * 0.001f;
        var done = new HashSet<Mesh>();
        for (int i = 0; i < rs.Count && i < ms.Count; i++)
        {
            Mesh m = MeshOf(rs[i]);
            if (m == null || ms[i] == null || !done.Add(m)) { continue; }
            var g = new GameObject(m.name);
            g.transform.SetParent(keep.transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { ms[i] };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }
        return keep;
    }

    /// 지킴이가 렌더러들의 메시를 모두 도장 셰이더 렌더러(켜짐)로 덮는가.
    private static bool KeepCovers(GameObject keep, Renderer[] rs)
    {
        if (keep == null || rs == null) { return false; }
        var have = new HashSet<Mesh>();
        foreach (MeshRenderer mr in keep.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!mr.enabled || mr.sharedMaterial == null || mr.sharedMaterial.shader == null || !mr.sharedMaterial.shader.name.Contains("AircraftPaint")) { continue; }
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) { have.Add(mf.sharedMesh); }
        }
        foreach (Renderer r in rs)
        {
            Mesh m = MeshOf(r);
            if (m != null && !have.Contains(m)) { return false; }
        }
        return true;
    }

    /// 샘플 기체에서 칠하는 렌더러와 그 도장 머티리얼(Bake의 고르기 연결과 같은 규칙).
    private static void SampleTargets(Transform sampleRoot, out List<Renderer> rs, out List<Material> ms)
    {
        rs = new List<Renderer>();
        ms = new List<Material>();
        Material pe = AssetDatabase.LoadAssetAtPath<Material>(PaintMatE), pf = AssetDatabase.LoadAssetAtPath<Material>(PaintMatF);
        foreach (SkinnedMeshRenderer s in sampleRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            bool e = s.name == "Main.E" || s.name == "Canopy.E";
            bool f = s.name == "Main.F" || s.name == "Canopy.F";
            if ((!e && !f) || s.sharedMesh == null || !AssetDatabase.GetAssetPath(s.sharedMesh).StartsWith(MaskDir)) { continue; }
            rs.Add(s);
            ms.Add(e ? pe : pf);
        }
        foreach (MeshFilter mf in sampleRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!IsPaintPart(mf.sharedMesh) || InMeshKeep(mf.transform)) { continue; }
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            int slot = mr != null ? FirstMaterialSlot(mr) : -1;
            Material pm = slot >= 0 ? PartPaintMaterialFor(mr.sharedMaterials[slot]) : null;
            if (pm == null) { continue; }
            rs.Add(mr);
            ms.Add(pm);
        }
        ACO_F35BStudio.SampleTargets(sampleRoot, rs, null, ms);   // 스튜디오 F-35B 미리보기(6-376 4c)
        ACO_F14Paint.SampleTargets(sampleRoot, rs, null, ms);     // 스튜디오 F-14 미리보기(6-412)
    }

    /// 격납고 샘플 기체(씬)에도 지킴이(고르기 화면이 끈다 — 연결은 Bake).
    private static void InstallSampleKeep()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return; }
        SampleTargets(studio.SampleRoot, out List<Renderer> rs, out List<Material> ms);
        if (rs.Count == 0) { return; }
        BuildMeshKeep(studio.SampleRoot, rs, ms, true);
        EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);
    }

    /// 빌드 메시 데이터 지킴이가 E형 프리팹 · 샘플 기체 모두에 있나(Setup Check — Optimize Mesh Data가 켜져 있을 때 필수).
    public static bool MeshKeepCurrent()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_VehiclePaint vp = asset != null ? asset.GetComponentInChildren<ACO_VehiclePaint>(true) : null;
        if (vp != null && !KeepCovers(vp.MeshKeep, vp.Renderers)) { return false; }
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return true; }
        SampleTargets(studio.SampleRoot, out List<Renderer> rs, out List<Material> _);
        Transform keep = studio.SampleRoot.Find(MeshKeepName);
        return rs.Count == 0 || KeepCovers(keep != null ? keep.gameObject : null, rs.ToArray());
    }

    // ───────────── 파일런 · 장갑판 ─────────────

    /// 칠하는 부품 메시인가(원래 메시 이름이거나 이미 만든 사본).
    public static bool IsPartMesh(Mesh m)
    {
        if (m == null) { return false; }
        return IsPaintPart(m) || System.Array.IndexOf(PartMeshNames, m.name) >= 0;
    }

    public static bool IsPaintPart(Mesh m)
    {
        return m != null && AssetDatabase.GetAssetPath(m).StartsWith(MaskDir + "/" + PartPrefix);
    }

    /// 부품의 원래 머티리얼에 맞는 도장 머티리얼(만들지 않는다 — Bake용). 없으면 null.
    public static Material PartPaintMaterialFor(Material body)
    {
        return body == null ? null : AssetDatabase.LoadAssetAtPath<Material>(PartMatPath(body));
    }

    private static string PartMatPath(Material body)
    {
        string n = body.name;
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) { n = n.Replace(c, '_'); }
        return "Assets/ACO_Addon/Generated/ACO_Paint_Part_" + n + ".mat";
    }

    /// root 아래 칠하는 부품의 메시를 자리별 사본으로 바꾸고 렌더러 · 칸 · 도장 머티리얼을 목록에 더한다. 더한 렌더러 수.
    private static int AddParts(Transform root, Transform eMain, Dictionary<string, Mesh> cache, Shader shader,
        List<Renderer> renderers, List<int> slots, List<Material> mats)
    {
        int n = 0;
        var paintMats = new Dictionary<Material, Material>();
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!IsPartMesh(mf.sharedMesh) || InMeshKeep(mf.transform) || UnderUnpaintedProfile(mf.transform)) { continue; }
            if (ACO_F14Paint.UnderProfile(mf.transform) && !ACO_F14Paint.Ready()) { continue; }   // F-14 좌표를 못 구웠다(6-412)
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr == null) { continue; }
            int slot = FirstMaterialSlot(mr);
            if (slot < 0) { continue; }
            Material body = mr.sharedMaterials[slot];
            if (!paintMats.TryGetValue(body, out Material pm)) { pm = PaintMaterial(PartMatPath(body), shader, body); paintMats[body] = pm; }
            Mesh baked = BakePart(mf, eMain, cache);
            if (baked == null) { continue; }
            mf.sharedMesh = baked;
            renderers.Add(mr);
            slots.Add(slot);
            mats.Add(pm);
            n++;
        }
        return n;
    }

    private static int FirstMaterialSlot(Renderer r)
    {
        Material[] ms = r.sharedMaterials;
        for (int i = 0; i < ms.Length; i++) { if (ms[i] != null) { return i; } }
        return -1;
    }

    /// 부품 하나의 칠하는 사본(같은 원래 메시 · 같은 자리면 하나를 같이 쓴다): COLOR.r 1(전부 칠함) · COLOR.gba 기체 좌표 법선 · UV2 기체 좌표.
    private static Mesh BakePart(MeshFilter mf, Transform eMain, Dictionary<string, Mesh> cache)
    {
        Mesh src = SourceOf(mf.sharedMesh);
        if (src == null) { Debug.LogWarning($"[ACO] 기체 도장: '{mf.name}' 부품의 원래 메시를 찾지 못했습니다(사본 .meta의 src).", mf); return null; }
        Transform t = mf.transform;
        Vector3 lp = eMain.InverseTransformPoint(t.position);
        Vector3 lf = eMain.InverseTransformDirection(t.forward), lu = eMain.InverseTransformDirection(t.up);
        Vector3 ls = new Vector3(t.lossyScale.x / eMain.lossyScale.x, t.lossyScale.y / eMain.lossyScale.y, t.lossyScale.z / eMain.lossyScale.z);
        // F-14 무장 모형의 파일런(6-412): 매달린 자리의 F-14 부위 좌표를 F/A-18 좌표로 옮겨 칠한다 — 날개 아래면 날개, 안쪽이면 글러브 · 동체
        bool f14 = ACO_F14Paint.UnderProfile(t);
        bool f14Wing = f14 && Mathf.Abs(lp.x) > ACO_F14Paint.WingSideX;
        string key = src.name + "|" + V3(lp, 1000f) + "|" + V3(lf, 1000f) + "|" + V3(lu, 1000f) + "|" + V3(ls, 1000f) + (f14 ? (f14Wing ? "|f14w" : "|f14") : "");
        if (cache.TryGetValue(key, out Mesh done)) { return done; }
        Vector3[] v = src.vertices;
        Vector3[] nr = src.normals;
        var cols = new Color[v.Length];
        var pos = new List<Vector3>(v.Length);
        var real = new List<Vector3>(v.Length);
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 wn = t.rotation * (nr != null && i < nr.Length ? nr[i] : Vector3.up);
            Vector3 ln = eMain.InverseTransformDirection(wn).normalized;
            cols[i] = new Color(1f, ln.x * 0.5f + 0.5f, ln.y * 0.5f + 0.5f, ln.z * 0.5f + 0.5f);
            Vector3 lv = eMain.InverseTransformPoint(t.TransformPoint(v[i]));
            real.Add(lv);
            pos.Add(f14 ? ACO_F14Paint.PartToE(lv, f14Wing) : lv);
        }
        Mesh copy = Object.Instantiate(src);
        string file = PartPrefix + Safe(src.name) + "_" + Fnv(key).ToString("x8");
        copy.name = file;
        copy.colors = cols;
        copy.SetUVs(2, pos);
        if (f14)
        {
            // F-14 그 밖(4) + 부위(날개 아래 1 — 날개 무늬를 따른다) · 실제 좌표(6-412)
            copy.SetUVs(3, Enumerable.Repeat(new Vector4(f14Wing ? 1f : 0f, 0f, 4f, 0f), pos.Count).ToList());
            copy.SetUVs(4, real);
        }
        else { copy.SetUVs(3, new List<Vector4>(new Vector4[pos.Count])); }   // 꼬리 좌표 없음(0 — 6-376)
        Mesh saved = SavePart(copy, src, file);
        cache[key] = saved;
        return saved;
    }

    private static string V3(Vector3 v, float k) { return Mathf.RoundToInt(v.x * k) + "," + Mathf.RoundToInt(v.y * k) + "," + Mathf.RoundToInt(v.z * k); }

    private static string Safe(string s)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) { s = s.Replace(c, '_'); }
        return s.Replace('.', '_').Replace(' ', '_');
    }

    private static uint Fnv(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) { h ^= c; h *= 16777619; }
        return h;
    }

    /// 부품 사본 저장(있으면 내용만 바꿔 GUID를 지킨다). .meta userData에 원래 메시 · 판 번호.
    private static Mesh SavePart(Mesh copy, Mesh source, string file)
    {
        string path = $"{MaskDir}/{file}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        Mesh result;
        if (existing != null)
        {
            EditorUtility.CopySerialized(copy, existing);
            existing.name = file;
            ReuploadPaintData(existing, copy);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            Object.DestroyImmediate(copy);
            result = existing;
        }
        else
        {
            AssetDatabase.CreateAsset(copy, path);
            result = copy;
        }
        AssetImporter imp = AssetImporter.GetAtPath(path);
        string ud = "src=" + GlobalObjectId.GetGlobalObjectIdSlow(source) + ";v=" + PartVersion;
        if (imp != null && imp.userData != ud) { imp.userData = ud; imp.SaveAndReimport(); }
        return AssetDatabase.LoadAssetAtPath<Mesh>(path) ?? result;
    }

    /// 격납고 샘플 기체(씬)의 파일런 · 장갑판에도 칠하는 사본을 넣는다(고르기 연결은 Bake).
    private static void InstallSampleParts(Dictionary<string, Mesh> cache, Shader shader)
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return; }
        SkinnedMeshRenderer eMain = FindSmr(studio.SampleRoot, "Main.E");
        if (eMain == null) { return; }
        int n = 0;
        foreach (MeshFilter mf in studio.SampleRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!IsPartMesh(mf.sharedMesh) || InMeshKeep(mf.transform)) { continue; }
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            int slot = mr != null ? FirstMaterialSlot(mr) : -1;
            if (slot < 0) { continue; }
            Material body = mr.sharedMaterials[slot];
            if (PartPaintMaterialFor(body) == null) { PaintMaterial(PartMatPath(body), shader, body); }
            Mesh baked = BakePart(mf, eMain.transform, cache);
            if (baked == null || mf.sharedMesh == baked) { continue; }
            Undo.RecordObject(mf, "ACO paint sample part");
            mf.sharedMesh = baked;
            EditorUtility.SetDirty(mf);
            n++;
        }
        if (n > 0) { EditorSceneManager.MarkSceneDirty(studio.gameObject.scene); }
    }

    /// 도장 값 표가 지금 목록과 같은가(목록 · 색을 바꾸면 다시 만들어야 한다).
    public static bool CardTableCurrent()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(CardMatPath);
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ParamPath);
        if (mat == null || tex == null || mat.GetTexture("_ParamTex") != tex) { return false; }
        if (mat.GetTexture("_PosTex") == null || mat.GetTexture("_NrmTex") == null) { return false; }
        Material side = AssetDatabase.LoadAssetAtPath<Material>(CardSideMatPath);
        if (side == null || side.GetTexture("_ParamTex") != tex || side.GetTexture("_PosTex") == null || side.GetTexture("_NrmTex") == null) { return false; }
        Color[] want = ParamPixels(out int w);
        if (tex.width != w || tex.height != 4) { return false; }
        Color[] have = tex.GetPixels();
        for (int i = 0; i < want.Length; i++)
        {
            Color a = want[i], b = have[i];
            if (Mathf.Abs(a.r - b.r) > 0.002f || Mathf.Abs(a.g - b.g) > 0.002f || Mathf.Abs(a.b - b.b) > 0.002f || Mathf.Abs(a.a - b.a) > 0.002f) { return false; }
        }
        return true;
    }

    // ───────────── 고르기 화면 ─────────────

    /// 도장 값 표 픽셀(가로 = 도장 번호, 세로 0 = 무늬 · 크기, 1~3 = 색 A~C 선형). 폭 = 256 이상 2의 거듭제곱.
    private static Color[] ParamPixels(out int width)
    {
        var go = new GameObject("ACO_PaintCatalogTmp") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            ACO_PaintCatalog cat = go.AddComponent<ACO_PaintCatalog>();
            int n = cat.Count();
            width = Mathf.Max(256, Mathf.NextPowerOfTwo(n));
            var px = new Color[width * 4];
            for (int i = 0; i < n; i++)
            {
                px[i] = new Color(cat.GetMode(i), cat.GetScale(i), 0f, 1f);
                px[width + i] = cat.GetColorA(i).linear;
                px[width * 2 + i] = cat.GetColorB(i).linear;
                px[width * 3 + i] = cat.GetColorC(i).linear;
            }
            return px;
        }
        finally { Object.DestroyImmediate(go); }
    }

    /// 값 표(Generated — 목록에서 만든다, 유료 모델과 무관) + 카드 머티리얼(지도 · 표 연결).
    private static Material CardMaterial()
    {
        Color[] px = ParamPixels(out int w);
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(ParamPath);
        if (tex == null || tex.width != w || tex.height != 4 || tex.format != TextureFormat.RGBAFloat)
        {
            if (tex != null) { AssetDatabase.DeleteAsset(ParamPath); }
            tex = new Texture2D(w, 4, TextureFormat.RGBAFloat, false, true) { name = "ACO_PaintParams" };
            tex.SetPixels(px);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            AssetDatabase.CreateAsset(tex, ParamPath);
        }
        else
        {
            tex.SetPixels(px);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            EditorUtility.SetDirty(tex);
        }
        Shader sh = AssetDatabase.LoadAssetAtPath<Shader>(CardShaderPath);
        Material m = AssetDatabase.LoadAssetAtPath<Material>(CardMatPath);
        if (m == null)
        {
            m = new Material(sh) { name = "ACO_PaintCard" };
            AssetDatabase.CreateAsset(m, CardMatPath);
        }
        m.shader = sh;
        m.SetTexture("_ParamTex", tex);
        m.SetFloat("_ParamWidth", w);
        Texture2D pos = AssetDatabase.LoadAssetAtPath<Texture2D>(PlanPosPath);
        Texture2D nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(PlanNrmPath);
        if (pos != null) { m.SetTexture("_PosTex", pos); }
        if (nrm != null) { m.SetTexture("_NrmTex", nrm); }
        m.SetVector("_ShadeAxis", new Vector4(0f, 0f, 1f, 0f));
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        // 옆모습 머티리얼: 같은 셰이더 · 값 표, 지도만 옆에서 찍은 것, 옆을 본 면이 밝게
        Material sm = AssetDatabase.LoadAssetAtPath<Material>(CardSideMatPath);
        if (sm == null)
        {
            sm = new Material(sh) { name = "ACO_PaintCardSide" };
            AssetDatabase.CreateAsset(sm, CardSideMatPath);
        }
        sm.shader = sh;
        sm.SetTexture("_ParamTex", tex);
        sm.SetFloat("_ParamWidth", w);
        Texture2D spos = AssetDatabase.LoadAssetAtPath<Texture2D>(SidePosPath);
        Texture2D snrm = AssetDatabase.LoadAssetAtPath<Texture2D>(SideNrmPath);
        if (spos != null) { sm.SetTexture("_PosTex", spos); }
        if (snrm != null) { sm.SetTexture("_NrmTex", snrm); }
        sm.SetVector("_ShadeAxis", new Vector4(1f, 0f, 0f, 0f));
        EditorUtility.SetDirty(sm);
        AssetDatabase.SaveAssetIfDirty(sm);
        AssetDatabase.SaveAssetIfDirty(tex);
        return m;
    }

    /// 옆모습 머티리얼(프리팹 빌더가 부른다 — 없으면 카드 머티리얼과 같이 만든다).
    public static Material EnsureCardSideMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(CardSideMatPath);
        if (m != null) { return m; }
        CardMaterial();
        return AssetDatabase.LoadAssetAtPath<Material>(CardSideMatPath);
    }

    /// 카드 머티리얼(프리팹 빌더가 부른다 — 없으면 셰이더만으로 만들고, 지도 · 표는 설치가 채운다).
    public static Material EnsureCardMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(CardMatPath);
        if (m != null) { return m; }
        return CardMaterial();
    }

    private const string PlanDumpShader =
        "Shader \"Hidden/ACOPaintPlanDump\" { Properties { _Kind (\"k\", Float) = 0 _Other (\"o\", Float) = 0 } SubShader { Pass { Cull Off CGPROGRAM\n" +
        "#pragma vertex vert\n#pragma fragment frag\n#include \"UnityCG.cginc\"\nfloat _Kind; float _Other;\n" +
        "struct a2v { float4 v : POSITION; float4 c : COLOR; float4 t2 : TEXCOORD2; };\n" +
        "struct v2f { float4 pos : SV_POSITION; float4 c : TEXCOORD0; float3 p : TEXCOORD1; };\n" +
        "v2f vert(a2v i) { v2f o; o.pos = UnityObjectToClipPos(i.v); o.c = i.c; o.p = i.t2.xyz; return o; }\n" +
        "float4 frag(v2f i) : SV_Target { if (_Other > 0.5) return float4(0.5, 0.5, 1, 0.3); float al = i.c.r > 0.5 ? 1.0 : 0.6; return _Kind > 0.5 ? float4(i.c.gba, al) : float4(i.p, al); }\n" +
        "ENDCG } } }";

    /// 평면도 지도: E형(바퀴 올림 · 캐노피 닫힘)을 위 · 아래에서 정사영으로 찍어 칸마다 기체 좌표(위치 지도)와 법선(법선 지도)을 적는다.
    /// A = 1 칠하는 면 / 0.6 안 칠하는 몸통 면 / 0.3 다른 부품(유리 · 조종석 등) / 0 빈칸. 유료 모델에서 나온 데이터라 MaskDir(git 제외).
    private static void BakePlanMaps(GameObject asset)
    {
        Shader dump = ShaderUtil.CreateShaderAsset(PlanDumpShader, false);
        var mPos = new Material(dump);
        var mNrm = new Material(dump);
        mNrm.SetFloat("_Kind", 1f);
        var mOther = new Material(dump);
        mOther.SetFloat("_Other", 1f);
        var scene = EditorSceneManager.NewPreviewScene();
        var posRT = new RenderTexture(PlanW, PlanH, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        var nrmRT = new RenderTexture(PlanW, PlanH, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
        RenderTexture sidePosRT = null, sideNrmRT = null;
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ShowAirframe(v, ACO_AirframeVariant.TYPE_E);
            GearUpCanopyClosed(go);
            ACO_VehiclePaint vp = go.GetComponentInChildren<ACO_VehiclePaint>(true);
            Transform mt = FindSmr(go.transform, "Main.E").transform;
            var paintR = new List<MeshRenderer>();
            foreach (SkinnedMeshRenderer s in go.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (s.sharedMesh == null || s.name.ToLower().Contains("gear")) { continue; }
                var m = new Mesh();
                s.BakeMesh(m, true);
                var g = new GameObject("plan_" + s.name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, scene);
                g.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = g.AddComponent<MeshRenderer>();
                int k = vp != null ? System.Array.IndexOf(vp.Renderers, s) : -1;
                var mats = new Material[m.subMeshCount];
                for (int q = 0; q < mats.Length; q++) { mats[q] = k >= 0 && q == vp.Slots[k] ? mPos : mOther; }
                mr.sharedMaterials = mats;
                if (k >= 0) { paintR.Add(mr); }
            }
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; }
            var cg = new GameObject("planCam");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cg, scene);
            var cam = cg.AddComponent<Camera>();
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = 9.6f;
            cam.clearFlags = CameraClearFlags.Nothing;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            Vector3 noseUp = mt.TransformDirection(Vector3.down);
            Vector3 centre = mt.TransformPoint(new Vector3(0f, -0.1f, 0f));
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (MeshRenderer mr in paintR)
                {
                    Material[] ms = mr.sharedMaterials;
                    for (int q = 0; q < ms.Length; q++) { if (ms[q] != mOther) { ms[q] = pass == 0 ? mPos : mNrm; } }
                    mr.sharedMaterials = ms;
                }
                RenderTexture rt = pass == 0 ? posRT : nrmRT;
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                RenderTexture.active = null;
                cam.targetTexture = rt;
                for (int side = 0; side < 2; side++)
                {
                    Vector3 dirUp = mt.TransformDirection(Vector3.forward) * (side == 0 ? 1f : -1f);
                    cam.transform.SetPositionAndRotation(centre + dirUp * 60f, Quaternion.LookRotation(-dirUp, noseUp));
                    cam.rect = new Rect(side * 0.5f, 0f, 0.5f, 1f);
                    cam.Render();
                }
                cam.targetTexture = null;
            }
            SaveMap(posRT, PlanPosPath, TextureFormat.RGBAHalf, "ACO_PaintPlanPos");
            SaveMap(nrmRT, PlanNrmPath, TextureFormat.RGBA32, "ACO_PaintPlanNrm");
            // 옆모습: 기체 왼쪽(+X)에서 정사영, 위 = 기체 위(+Z), 기수 왼쪽 — 기체 길이(약 18m)가 가로 384칸에 들어가게
            sidePosRT = new RenderTexture(SideW, SideH, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            sideNrmRT = new RenderTexture(SideW, SideH, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            cam.orthographicSize = 3.15f;
            cam.rect = new Rect(0f, 0f, 1f, 1f);
            Vector3 left = mt.TransformDirection(Vector3.right);
            Vector3 sideCentre = mt.TransformPoint(new Vector3(0f, -0.35f, 0.55f));
            cam.transform.SetPositionAndRotation(sideCentre + left * 60f, Quaternion.LookRotation(-left, mt.TransformDirection(Vector3.forward)));
            float halfH = cam.orthographicSize, halfW = halfH * SideW / (float)SideH;
            cam.projectionMatrix = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f)) * Matrix4x4.Ortho(-halfW, halfW, -halfH, halfH, cam.nearClipPlane, cam.farClipPlane);   // 좌우 뒤집어 기수가 왼쪽(보통 측면도처럼) — 지도 셰이더는 Cull Off
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (MeshRenderer mr in paintR)
                {
                    Material[] ms = mr.sharedMaterials;
                    for (int q = 0; q < ms.Length; q++) { if (ms[q] != mOther) { ms[q] = pass == 0 ? mPos : mNrm; } }
                    mr.sharedMaterials = ms;
                }
                RenderTexture rt = pass == 0 ? sidePosRT : sideNrmRT;
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                RenderTexture.active = null;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
            }
            SaveMap(sidePosRT, SidePosPath, TextureFormat.RGBAHalf, "ACO_PaintSidePos");
            SaveMap(sideNrmRT, SideNrmPath, TextureFormat.RGBA32, "ACO_PaintSideNrm");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            posRT.Release();
            nrmRT.Release();
            if (sidePosRT != null) { sidePosRT.Release(); }
            if (sideNrmRT != null) { sideNrmRT.Release(); }
            Object.DestroyImmediate(mPos);
            Object.DestroyImmediate(mNrm);
            Object.DestroyImmediate(mOther);
            Object.DestroyImmediate(dump);
        }
    }

    private static void SaveMap(RenderTexture rt, string path, TextureFormat fmt, string name)
    {
        var tex = new Texture2D(rt.width, rt.height, fmt, false, true) { name = name };
        RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
        RenderTexture.active = null;
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.Apply(false, false);
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(tex, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
            Object.DestroyImmediate(tex);
        }
        else { AssetDatabase.CreateAsset(tex, path); }
    }

    /// 격납고 샘플 기체(씬 — 데칼 스튜디오 SampleRoot)의 몸통 · 캐노피에 같은 마스크 메시를 넣는다(실기체와 같은 원래 메시일 때만).
    private static void InstallSample(Dictionary<string, Mesh> masks)
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        if (studio == null || studio.SampleRoot == null) { return; }
        int n = 0;
        foreach (var kv in masks)
        {
            SkinnedMeshRenderer s = FindSmr(studio.SampleRoot, kv.Key);
            if (s == null || s.sharedMesh == kv.Value) { continue; }
            if (SourceOf(s.sharedMesh) != SourceOf(kv.Value))
            {
                Debug.LogWarning($"[ACO] 기체 도장: 샘플 기체 '{kv.Key}'의 메시가 실기체와 달라 마스크를 넣지 않았습니다({(s.sharedMesh ? s.sharedMesh.name : "없음")}).", s);
                continue;
            }
            Undo.RecordObject(s, "ACO paint sample mask");
            s.sharedMesh = kv.Value;
            EditorUtility.SetDirty(s);
            n++;
        }
        if (n > 0) { EditorSceneManager.MarkSceneDirty(studio.gameObject.scene); }
    }

    // ───────────── 머티리얼 ─────────────

    /// 도장 머티리얼(있으면 값만 다시 맞춘다): 원래 기체 머티리얼(Standard)의 텍스처 · 값.
    private static Material PaintMaterial(string path, Shader shader, Material body)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = shader;
        foreach (string tex in new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
        {
            if (!body.HasProperty(tex)) { continue; }
            m.SetTexture(tex, body.GetTexture(tex));
            m.SetTextureScale(tex, body.GetTextureScale(tex));
            m.SetTextureOffset(tex, body.GetTextureOffset(tex));
        }
        foreach (string f in new[] { "_BumpScale", "_GlossMapScale", "_Metallic", "_Glossiness", "_OcclusionStrength" })
        {
            if (body.HasProperty(f)) { m.SetFloat(f, body.GetFloat(f)); }
        }
        if (body.HasProperty("_Color")) { m.SetColor("_Color", body.GetColor("_Color")); }
        // Standard는 _EMISSION 키워드가 꺼져 있으면 발광하지 않는다
        bool emission = body.IsKeywordEnabled("_EMISSION") && body.HasProperty("_EmissionColor");
        m.SetColor("_EmissionColor", emission ? body.GetColor("_EmissionColor") : Color.black);
        m.SetFloat("_UseMetallicMap", body.HasProperty("_MetallicGlossMap") && body.GetTexture("_MetallicGlossMap") != null ? 1f : 0f);
        m.SetFloat("_Mode", 0f);
        m.enableInstancing = false;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    /// 샘플 빌드 지킴이만 다시(F-35B 스튜디오 미리보기를 새로 구운 뒤 — 6-376).
    public static void RefreshSampleKeep() { InstallSampleKeep(); AssetDatabase.SaveAssets(); }

    /// CopySerialized는 에디터 GPU 데이터를 다시 올리지 않는다(옛 마스크가 그려졌다 — 6-376) — 칠 데이터(색 · UV2 · UV3)를 다시 넣어 올린다.
    private static void ReuploadPaintData(Mesh dst, Mesh src)
    {
        dst.colors = src.colors;
        var u2 = new List<Vector3>(); src.GetUVs(2, u2); if (u2.Count == dst.vertexCount) { dst.SetUVs(2, u2); }
        var u3 = new List<Vector4>(); src.GetUVs(3, u3); if (u3.Count == dst.vertexCount) { dst.SetUVs(3, u3); }
        var u4 = new List<Vector3>(); src.GetUVs(4, u4); if (u4.Count == dst.vertexCount) { dst.SetUVs(4, u4); }   // F-14 파일런 실제 좌표(6-412)
    }

    // F-35B 도장(ACO_F35BPaint)이 같이 쓴다
    public static void EnsureFolderPublic(string path) { EnsureFolder(path); }
    public static Mesh MeshOfPublic(Renderer r) { return MeshOf(r); }
    public static Material PaintMaterialPublic(string path, Shader shader, Material body) { return PaintMaterial(path, shader, body); }
    public static string ReadUserDataPublic(string path, string key) { return ReadUserData(path, key); }

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) { AssetDatabase.CreateFolder(cur, parts[i]); }
            cur = next;
        }
    }
}
