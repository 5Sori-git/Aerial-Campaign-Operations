using System.Collections.Generic;
using System.Linq;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// F-35B 데칼(6-376 4c — 2026-11-28 승인): 격납고 데칼 스튜디오 미리보기에 F-35B를 더하고, 데칼 자리를 기종별 키로 나눈다.
///  - 미리보기 모델: E형 프리팹의 F-35B를 바퀴 내린 전시 자세로 두고 모델 전부(타고 있을 때만 보이는 것 · 글자 제외 — 2026-11-28 사용자 "모델은 모두 사용")를 기체 기준점 좌표의 정적 메시로 굽는다
///    (앞바퀴 다리는 게임의 기수 들림만큼 줄인다 — NoseStrut). 도장 마스크(색 · UV2 · UV3 · UV4)도 옮겨 도장 탭 미리보기가 된다. 몸체에 데칼 건 조준용 충돌체(레이어 17).
///  - 샘플(SampleRoot) 아래 'F35B(preview)'(꺼 둠) — 스튜디오 PreviewF35Objects. F-35B 미리보기일 때 F/A-18 미리보기 묶음 · 라운델 판은 끈다(PreviewNotF35Objects).
///  - 데칼 자리 키: E/F = 스튜디오 DecalKey(default), F-35B = "f35b" — 스튜디오 PreviewDecalKeys · 실기체 ACO_VehicleDecal.TypeDecalKeys. F-35B 프로필 DecalSupported = true.
///  - 4d 표시(2026-11-28 승인): 실기체 F-35B 표시 판(Marks.F35B 글자 묶음 · 플랩 헐넘버 · 라운델 .F35B)을 샘플에 복사 — 글자 묶음은 샘플 ACO_Marks의 TypeRoots[2],
///    플랩 · 라운델은 미리보기 묶음 아래 'Marks'. 스튜디오가 미리보기 형식을 샘플 표시에 알린다(PreviewMarks).
///  - 4e 무장(2026-11-28 승인): 실기체처럼 무장창 문을 다 열고 레일을 다 내린 자세에서 무장 모형 묶음(ACO_DFUNC_Special.ModuleVisuals)마다 보이는 것을 복사해
///    미리보기 묶음 아래 'Weapons/<묶음>'에 둔다(꺼 둠). 열린 문 메시 'Bay_Open'. 격납고 ACO_Loadout.PreviewVisualsF35 · PreviewBayOpen/Closed로 잇는다.
///  - 메시는 HHI 파생이라 Assets/HHI/Generated/StudioPreview(git에서 빠짐). F-35B 설치 → 표시 → 이것 → 도장 순으로 이어 돈다(도장 설치가 샘플 빌드 지킴이를 다시 만든다).
public static class ACO_F35BStudio
{
    public const string Prefix = "F35BPreview_";
    public const string HolderName = "F35B(preview)";
    public const string Key = "f35b";
    public const string WeaponsName = "Weapons";
    public const string MarksName = "Marks";
    public const string BayOpenName = Prefix + "Bay_Open";
    private const string Dir = "Assets/HHI/Generated/StudioPreview";
    private const int AimLayer = 17;
    private static readonly string[] BayDoorClips = { "AAM ON f35 B", "AGM ON f35 B" };

    [MenuItem("ACO/Airframe Variant/Install F-35B Decal Studio Preview")]
    public static void Install()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (studio == null || studio.SampleRoot == null || asset == null || ACO_F35BPaint.Profile(asset.transform) == null)
        {
            Debug.LogWarning("[ACO] F-35B 스튜디오: 데칼 스튜디오 샘플 기체 또는 F-35B 프로필이 없습니다.");
            return;
        }
        ACO_PaintInstaller.EnsureFolderPublic(Dir);
        string bayName;
        var parts = Bake(asset, out bayName);
        if (parts.Count == 0) { return; }
        Part bayOpen;
        List<Part> interior;
        var weapons = BakeOpen(asset, out bayOpen, out interior);

        // 씬: 샘플 아래 미리보기 묶음
        Transform sample = studio.SampleRoot;
        Transform old = sample.Find(HolderName);
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); }
        var holder = new GameObject(HolderName);
        Undo.RegisterCreatedObjectUndo(holder, "ACO F-35B preview");
        holder.transform.SetParent(sample, false);
        int tris = 0;
        foreach (var p in parts)
        {
            var go = AddMesh(holder.transform, Prefix + p.Name, p.Mesh, p.Materials, Matrix4x4.identity);
            tris += p.Mesh.triangles.Length / 3;
            if (p.Aim)
            {
                go.layer = AimLayer;
                go.AddComponent<MeshCollider>().sharedMesh = p.Mesh;
            }
        }
        // 열린 무장창 문(무장을 볼 때만 — 격납고가 닫힌 문과 바꾼다)
        GameObject closedBay = bayName != null ? holder.transform.Find(Prefix + bayName)?.gameObject : null;
        GameObject openBay = null;
        if (bayOpen.Mesh != null && closedBay != null)
        {
            openBay = AddMesh(holder.transform, BayOpenName, bayOpen.Mesh, bayOpen.Materials, Matrix4x4.identity);
            foreach (Part ip in interior) { AddMesh(openBay.transform, Prefix + ip.Name, ip.Mesh, ip.Materials, Matrix4x4.identity); }   // 문과 함께 켜진다
            openBay.SetActive(false);
        }
        // 무장 묶음
        var wHolder = new GameObject(WeaponsName).transform;
        wHolder.SetParent(holder.transform, false);
        int pieces = 0;
        foreach (var kv in weapons)
        {
            var g = new GameObject(kv.Key).transform;
            g.SetParent(wHolder, false);
            int k = 0;
            foreach (Piece pc in kv.Value) { AddMesh(g, pc.Name + "_" + (k++), pc.Mesh, pc.Materials, pc.M); }
            pieces += kv.Value.Count;
            g.gameObject.SetActive(false);
        }
        holder.SetActive(false);
        var notF35 = new List<GameObject>();
        foreach (Transform c in sample)
        {
            // 표시(ACO_Marks)는 켜 둔다 — 형식별 글자 묶음을 스스로 고른다(4d)
            if (c == holder.transform || c.name == ACO_PaintInstaller.MeshKeepName || c.name == "ACO_Marks" || c.name == ACO_F14Paint.HolderName) { continue; }   // F-14 미리보기는 스튜디오가 따로 켠다(6-412)
            notF35.Add(c.gameObject);   // F/A-18 미리보기 · 라운델(ACO_Roundels)
        }
        Undo.RecordObject(studio, "ACO F-35B preview");
        studio.PreviewF35Objects = new[] { holder };
        studio.PreviewNotF35Objects = notF35.ToArray();
        studio.PreviewDecalKeys = new[] { "", "", Key };
        PrefabUtility.RecordPrefabInstancePropertyModifications(studio);
        UdonSharpEditorUtility.CopyProxyToUdon(studio);
        EditorUtility.SetDirty(studio);
        EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);

        // 프리팹: 실기체 데칼 키 · F-35B 데칼 지원
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        try
        {
            ACO_VehicleDecal vd = root.GetComponentInChildren<ACO_VehicleDecal>(true);
            if (vd != null)
            {
                vd.TypeDecalKeys = new[] { "", "", Key };
                UdonSharpEditorUtility.CopyProxyToUdon(vd);
            }
            ACO_AirframeProfile prof = ACO_F35BPaint.Profile(root.transform).GetComponent<ACO_AirframeProfile>();
            prof.DecalSupported = true;
            UdonSharpEditorUtility.CopyProxyToUdon(prof);
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();

        asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        string marksLog = InstallMarks(studio, holder.transform, asset);
        string linkLog = LinkLoadouts();
        linkLog += " " + ACO_F14Studio.InstallExtras();   // 위에서 데칼 키 · 형식 묶음을 3칸으로 다시 썼다 — F-14 칸을 다시(6-413)
        Debug.Log($"[ACO] F-35B 데칼 스튜디오 미리보기를 넣었습니다: 부품 {parts.Count}개 · {tris}삼각형, 끄는 묶음 {notF35.Count}개, 데칼 키 '{Key}'. "
            + $"무장 묶음 {weapons.Count}개(조각 {pieces}) · 열린 문 {(openBay != null ? "있음" : "없음")}. {marksLog} {linkLog} 도장 설치(샘플 빌드 지킴이) · Bake 하세요.");
    }

    private struct Part { public string Name; public Mesh Mesh; public Material[] Materials; public bool Aim; }
    private struct Piece { public string Name; public Mesh Mesh; public Material[] Materials; public Matrix4x4 M; }

    private static GameObject AddMesh(Transform parent, string name, Mesh mesh, Material[] mats, Matrix4x4 local)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        SetLocal(go.transform, local);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        return go;
    }

    /// 행렬(이동 · 회전 · 크기, 뒤집힘 포함)을 부모 기준 자리로.
    private static void SetLocal(Transform t, Matrix4x4 m)
    {
        Vector3 cx = m.GetColumn(0), cy = m.GetColumn(1), cz = m.GetColumn(2);
        float sx = cx.magnitude, sy = cy.magnitude, sz = cz.magnitude;
        if (sx < 1e-8f || sy < 1e-8f || sz < 1e-8f) { t.localPosition = m.GetColumn(3); return; }
        if (m.determinant < 0f) { sx = -sx; }
        t.localPosition = m.GetColumn(3);
        t.localRotation = Quaternion.LookRotation(cz / sz, cy / sy);
        t.localScale = new Vector3(sx, sy, sz);
    }

    /// 미리보기 씬에서 F-35B 겉면을 기체 기준점 좌표의 정적 메시로 굽는다. bayName = 무장창 문 부품 이름(열린 문과 바꿀 것).
    private static List<Part> Bake(GameObject asset, out string bayName)
    {
        var list = new List<Part>();
        bayName = null;
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, 2);
            Transform prof = ACO_F35BPaint.Profile(go.transform);
            PoseGearDown(prof);
            Transform veh = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true).transform;
            // 모델 전부(2026-11-28 사용자 "노즈기어 안쪽 · 콕핏 · 엔진부 등 모델 없음 — 모델은 모두 사용"): 켜진 렌더러를 다 굽는다.
            // 빼는 것: 타고 있을 때만 보이는 것(InVehicleOnly) · 글자(TMP — 표시 판은 따로 복사) · 파티클 · 선.
            var rends = new List<Renderer>();
            foreach (Renderer r in prof.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) { continue; }
                if (r.GetComponent<TMP_Text>() != null || UnderGroup(r.transform, prof, "InVehicleOnly")) { continue; }
                rends.Add(r);
            }
            var used = new HashSet<string>();
            foreach (Renderer r in rends)
            {
                string nm = Name(r);
                for (int n = 2; used.Contains(nm); n++) { nm = Name(r) + "_" + n; }
                Mesh outMesh = BakeRenderer(r, veh, Prefix + nm);
                if (outMesh == null) { continue; }
                if (r.name == "ギア") { NoseStrut(outMesh); }
                used.Add(nm);
                if (IsBayDoor(r)) { bayName = nm; }
                list.Add(new Part { Name = nm, Mesh = Save(outMesh), Materials = r.sharedMaterials, Aim = r.name == "本体" });
            }
            return list;
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    /// 전시 자세(2026-11-28 사용자 — 기어를 내린 채): 바퀴 내림 · 캐노피 닫힘 · 사다리 · STOVL 문 닫힘(도장 굽기의 바퀴 올림 자세에서 바퀴만 내린다).
    private static void PoseGearDown(Transform prof)
    {
        ACO_F35BPaint.PoseGearUp(prof);
        Animator an = prof.GetComponentsInChildren<Animator>(true).FirstOrDefault(a => a.runtimeAnimatorController != null);
        if (an == null) { return; }
        foreach (AnimationClip c in an.runtimeAnimatorController.animationClips) { if (c.name == "GearUp f35 B") { c.SampleAnimation(an.gameObject, 0f); } }
    }

    /// 앞바퀴 다리(전시 자세): 게임에서는 앞바퀴 콜라이더를 NoseWheelDrop 더 내려 기수가 들리며 앞바퀴가 닿는다 — 정적 미리보기는 기체를 기울이지 않고
    /// 앞바퀴 다리를 그만큼 줄여(아래로 갈수록 많이) 바퀴가 갑판에 닿게 한다(표시 · 데칼 자리가 실기체 좌표 그대로 남게).
    private static void NoseStrut(Mesh m)
    {
        Vector3[] v = m.vertices;
        float yb = float.MaxValue;
        for (int i = 0; i < v.Length; i++) { if (v[i].z > NoseZ) { yb = Mathf.Min(yb, v[i].y); } }
        if (yb == float.MaxValue) { return; }
        float yTop = yb + NoseStrutLen;
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i].z <= NoseZ || v[i].y >= yTop) { continue; }
            v[i].y += ACO_F35BInstaller.NoseWheelDrop * Mathf.Clamp01((yTop - v[i].y) / NoseStrutLen);
        }
        m.vertices = v;
        m.RecalculateBounds();
    }
    private const float NoseZ = 2.0f, NoseStrutLen = 1.0f;   // 기체 기준: 앞바퀴 쪽(z > 2) · 바퀴 아래에서 1m 위까지 다리

    private static bool UnderGroup(Transform t, Transform stop, string group)
    {
        for (Transform p = t; p != null && p != stop; p = p.parent) { if (p.name == group) { return true; } }
        return false;
    }

    /// 무장창 문 · 조종면 렌더러(STOVL 문은 따로).
    private static bool IsBayDoor(Renderer r)
    {
        string n = r.name.Replace('　', ' ').Trim();
        return n.StartsWith("ウェポンベイ") && !n.EndsWith(".STOVL");
    }

    /// 렌더러의 지금 모양(스킨 포함)을 기체 기준 좌표의 메시로 — 도장 마스크(색 · UV2 · UV3)도 옮긴다.
    internal static Mesh BakeRenderer(Renderer r, Transform veh, string meshName)
    {
        MeshFilter srcMf = r.GetComponent<MeshFilter>();
        Mesh src = r is SkinnedMeshRenderer s0 ? s0.sharedMesh : (srcMf != null ? srcMf.sharedMesh : null);
        if (src == null) { return null; }
        Mesh m;
        Matrix4x4 toWorld;
        if (r is SkinnedMeshRenderer s)
        {
            m = new Mesh();
            s.BakeMesh(m, true);
            toWorld = s.transform.localToWorldMatrix; // useScale: true = 축척 뺀 로컬 좌표 (F-14 모델 1.2)
        }
        else
        {
            m = Object.Instantiate(src);
            toWorld = r.transform.localToWorldMatrix;
        }
        Matrix4x4 toV = veh.worldToLocalMatrix * toWorld;
        var outMesh = new Mesh { name = meshName };
        outMesh.indexFormat = src.vertexCount > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        Vector3[] vs = m.vertices;
        Vector3[] ns = m.normals;
        for (int i = 0; i < vs.Length; i++) { vs[i] = toV.MultiplyPoint3x4(vs[i]); }
        if (ns != null) { for (int i = 0; i < ns.Length; i++) { ns[i] = toV.MultiplyVector(ns[i]).normalized; } }
        outMesh.vertices = vs;
        if (ns != null && ns.Length == vs.Length) { outMesh.normals = ns; }
        var uv0 = new List<Vector2>(); src.GetUVs(0, uv0); if (uv0.Count == vs.Length) { outMesh.SetUVs(0, uv0); }
        // 도장 마스크(색 = 칠함 · 법선, UV2 = F/A-18 좌표 — ACO_F35BPaint가 구운 것)
        Color[] cols = src.colors; if (cols != null && cols.Length == vs.Length) { outMesh.colors = cols; }
        var uv2 = new List<Vector3>(); src.GetUVs(2, uv2); if (uv2.Count == vs.Length) { outMesh.SetUVs(2, uv2); }
        var uv3 = new List<Vector4>(); src.GetUVs(3, uv3); if (uv3.Count == vs.Length) { outMesh.SetUVs(3, uv3); }   // 꼬리 별 격자 좌표
        var uv4 = new List<Vector3>(); src.GetUVs(4, uv4); if (uv4.Count == vs.Length) { outMesh.SetUVs(4, uv4); }   // 실제 좌표(반복 무늬 모양)
        outMesh.subMeshCount = m.subMeshCount;
        for (int sm = 0; sm < m.subMeshCount; sm++) { outMesh.SetTriangles(m.GetTriangles(sm), sm); }
        outMesh.RecalculateTangents();
        outMesh.RecalculateBounds();
        Object.DestroyImmediate(m);
        return outMesh;
    }

    /// 무장 미리보기(4e): 실기체가 무장을 고른 자세(문 다 열림 · 레일 다 내림)를 만들어 열린 문 메시와 모형 묶음마다 보이는 조각을 굽는다.
    /// 묶음 이름 → 조각(기체 기준 자리). 보이는 조각이 없는 묶음(ECM 같은 내장 장비)은 빠진다.
    private static Dictionary<string, List<Piece>> BakeOpen(GameObject asset, out Part bayOpen, out List<Part> interior)
    {
        var result = new Dictionary<string, List<Piece>>();
        bayOpen = default;
        interior = new List<Part>();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            Transform prof = ACO_F35BPaint.Profile(go.transform);
            ACO_AnimatorMirror mir = go.GetComponentInChildren<ACO_AnimatorMirror>(true);
            ACO_DFUNC_Special sp = go.GetComponentInChildren<ACO_DFUNC_Special>(true);
            Transform veh = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true).transform;
            if (v == null || prof == null || mir == null || sp == null || sp.ModuleVisuals == null) { Debug.LogWarning("[ACO] F-35B 스튜디오: 무장 미리보기에 필요한 것(형식 스위치 · 애니메이터 복사 · 특수무장)이 없습니다."); return result; }
            PoseOpen(v, prof, mir);
            Renderer bay = ACO_F35BPaint.Targets(prof).Select(kv => kv.Key).FirstOrDefault(r => r.gameObject.activeInHierarchy && IsBayDoor(r));
            if (bay != null)
            {
                Mesh m = BakeRenderer(bay, veh, BayOpenName);
                if (m != null) { bayOpen = new Part { Name = "Bay_Open", Mesh = Save(m), Materials = bay.sharedMaterials }; }   // 무장창 안(内部)은 겉면 굽기에 들어 있다
            }
            // F-35B 전용 무장 모형(프로필 SpecialVisuals — E 묶음 복사본, 6-380). 예전 판 설치면 E 묶음
            ACO_AirframeProfile fp = v.ProfileAt(2);
            GameObject[] vis = fp != null && fp.SpecialVisuals != null && fp.SpecialVisuals.Length > 0 ? fp.SpecialVisuals : sp.ModuleVisuals;
            var groups = vis.Where(g => g != null).Distinct().ToList();
            // 묶음 밖에 따로 놓인 것(무장창 문 · 레일에 붙은 파일런 · 무장, 레일 팔)도 그 묶음 것으로
            var att = new Dictionary<GameObject, List<GameObject>>();
            GameObject[] ex = fp != null && vis == fp.SpecialVisuals ? fp.SpecialExtra : null;
            int[] exOf = fp != null && vis == fp.SpecialVisuals ? fp.SpecialExtraOf : null;
            int na = ex != null && exOf != null ? Mathf.Min(ex.Length, exOf.Length) : 0;
            for (int i = 0; i < na; i++)
            {
                int mi = exOf[i];
                GameObject g = mi >= 0 && mi < vis.Length ? vis[mi] : null;
                if (g == null || ex[i] == null) { continue; }
                if (!att.TryGetValue(g, out var al)) { al = new List<GameObject>(); att[g] = al; }
                if (!al.Contains(ex[i])) { al.Add(ex[i]); }
            }
            var allAtt = att.Values.SelectMany(x => x).Distinct().ToList();
            foreach (GameObject g in groups) { g.SetActive(false); }
            foreach (GameObject o in allAtt) { o.SetActive(false); }
            foreach (GameObject g in groups)
            {
                string key = g.name.Trim();
                if (result.ContainsKey(key)) { continue; }
                g.SetActive(true);
                var mineAtt = att.TryGetValue(g, out var ga) ? ga : new List<GameObject>();
                foreach (GameObject o in mineAtt) { o.SetActive(true); }
                var list = new List<Piece>();
                int skinned = 0;
                var rends = g.GetComponentsInChildren<Renderer>(false).Concat(mineAtt.SelectMany(o => o.GetComponentsInChildren<Renderer>(false))).Where(r => r.gameObject.activeInHierarchy).Distinct().ToList();
                foreach (Renderer r in rends)
                {
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) { continue; }
                    if (r is SkinnedMeshRenderer)
                    {
                        Mesh bm = BakeRenderer(r, veh, Prefix + "W_" + key + "_" + (skinned++));
                        if (bm != null) { list.Add(new Piece { Name = r.name, Mesh = Save(bm), Materials = r.sharedMaterials, M = Matrix4x4.identity }); }
                        continue;
                    }
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) { continue; }
                    list.Add(new Piece { Name = r.name, Mesh = mf.sharedMesh, Materials = r.sharedMaterials, M = veh.worldToLocalMatrix * r.transform.localToWorldMatrix });
                }
                g.SetActive(false);
                foreach (GameObject o in mineAtt) { o.SetActive(false); }
                if (list.Count > 0) { result[key] = list; }
            }
            return result;
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    /// 실기체 F-35B가 특수무장을 고른 자세: 형식 부품 · 렌더러 · 공용 부품 자리(ACO_AirframeVariant), 바퀴 올림, 무장창 문 다 열림,
    /// 무장 모형(F-35B 전용 복사본)은 문 뼈 · 레일 받침 밑에 있어 문 클립 · 레일 층 클립 끝으로 같이 움직인다(6-380).
    private static void PoseOpen(ACO_AirframeVariant v, Transform prof, ACO_AnimatorMirror mir)
    {
        const int T = 2;
        ACO_PaintInstaller.ShowAirframe(v, T);
        Renderer[] mine = v.ProfileAt(T).Renderers ?? new Renderer[0];
        for (int i = 0; i < v.ProfileCount(); i++)
        {
            if (i == T || v.ProfileAt(i) == null || v.ProfileAt(i).Renderers == null) { continue; }
            foreach (Renderer r in v.ProfileAt(i).Renderers) { if (r != null && !mine.Contains(r)) { r.enabled = false; } }
        }
        Transform[] anchors = v.ProfileAt(T).Anchors ?? new Transform[0];
        for (int i = 0; v.SharedParts != null && i < v.SharedParts.Length; i++)
        {
            Transform part = v.SharedParts[i];
            Transform a = i < anchors.Length ? anchors[i] : null;
            if (part == null || a == null) { continue; }
            Vector3 home = part.localScale;
            part.SetPositionAndRotation(a.position, a.rotation);
            part.localScale = Vector3.Scale(home, a.localScale);
        }
        PoseGearDown(prof);
        Animator an = prof.GetComponentsInChildren<Animator>(true).FirstOrDefault(x => x.runtimeAnimatorController != null);
        if (an != null)
        {
            foreach (AnimationClip c in an.runtimeAnimatorController.animationClips) { if (BayDoorClips.Contains(c.name)) { c.SampleAnimation(an.gameObject, c.length); } }
            // 스윙 레일 다 내림(레일 층 클립 끝)
            foreach (AnimationClip c in an.runtimeAnimatorController.animationClips) { if (c.name + ".anim" == ACO_F35BInstaller.RailClipFile) { c.SampleAnimation(an.gameObject, c.length); break; } }
        }
    }

    /// 4d: 실기체 F-35B 표시 판을 샘플에 복사하고 샘플 표시 · 스튜디오 라운델 목록에 잇는다.
    private static string InstallMarks(ACO_DecalStudio studio, Transform holder, GameObject asset)
    {
        Transform sample = studio.SampleRoot;
        Transform smT = sample.Find("ACO_Marks");
        ACO_VehicleMarks sm = smT != null ? smT.GetComponent<ACO_VehicleMarks>() : null;
        ACO_VehicleMarks vm = asset.GetComponentInChildren<ACO_VehicleMarks>(true);
        ACO_VehicleDecal vd = asset.GetComponentInChildren<ACO_VehicleDecal>(true);
        Transform src = vm != null ? vm.transform.Find("Marks.F35B") : null;
        if (sm == null || src == null || sm.Root == null)
        {
            return "표시: 샘플 표시 또는 실기체 Marks.F35B가 없어 건너뜀.";
        }
        Transform veh = vm.GetComponentInParent<SaccFlightAndVehicles.SaccEntity>(true).transform;
        string suffix = ACO_F35BMarks.Suffix;

        // 글자 묶음
        Transform oldRoot = sm.transform.Find("Marks.F35B");
        if (oldRoot != null) { Undo.DestroyObjectImmediate(oldRoot.gameObject); }
        GameObject root = Object.Instantiate(src.gameObject, sm.transform, false);
        root.name = "Marks.F35B";
        Undo.RegisterCreatedObjectUndo(root, "ACO F-35B preview marks");
        root.SetActive(false);   // 표시 스크립트가 지금 형식 묶음만 켠다
        TextMeshPro[] Pick(TextMeshPro[] vehList)
        {
            var outList = new List<TextMeshPro>();
            if (vehList == null) { return outList.ToArray(); }
            foreach (TextMeshPro t in vehList)
            {
                if (t == null || !t.name.EndsWith(suffix)) { continue; }
                Transform c = root.transform.Find(t.name);
                TextMeshPro ct = c != null ? c.GetComponent<TextMeshPro>() : null;
                if (ct != null) { outList.Add(ct); }
            }
            return outList.ToArray();
        }
        TextMeshPro[] hull = Pick(vm.HullTexts), names = Pick(vm.NameTexts), fins = Pick(vm.FinTexts);
        var kills = new List<MeshFilter>();
        if (vm.KillFilters != null)
        {
            foreach (MeshFilter k in vm.KillFilters)
            {
                if (k == null || !k.name.EndsWith(suffix)) { continue; }
                Transform c = root.transform.Find(k.name);
                if (c != null && c.GetComponent<MeshFilter>() != null) { kills.Add(c.GetComponent<MeshFilter>()); }
            }
        }

        // 플랩 헐넘버 · 라운델: 미리보기 묶음 아래(F-35B일 때만 보인다) — 실기체에서 기체 기준 자리를 그대로
        var mHolder = new GameObject(MarksName).transform;
        mHolder.SetParent(holder, false);
        var flaps = new List<TextMeshPro>();
        if (vm.FlapTexts != null)
        {
            foreach (TextMeshPro t in vm.FlapTexts)
            {
                if (t == null || !t.name.EndsWith(suffix)) { continue; }
                GameObject c = Object.Instantiate(t.gameObject, mHolder, false);
                c.name = t.name;
                SetLocal(c.transform, veh.worldToLocalMatrix * t.transform.localToWorldMatrix);
                flaps.Add(c.GetComponent<TextMeshPro>());
            }
        }
        var rnd = new List<Renderer>(); var rndBits = new List<int>();
        if (vd != null && vd.Roundels != null)
        {
            for (int i = 0; i < vd.Roundels.Length; i++)
            {
                Renderer r = vd.Roundels[i];
                if (r == null || !r.name.EndsWith(suffix)) { continue; }
                GameObject c = Object.Instantiate(r.gameObject, mHolder, false);
                c.name = r.name;
                SetLocal(c.transform, veh.worldToLocalMatrix * r.transform.localToWorldMatrix);
                rnd.Add(c.GetComponent<Renderer>());
                rndBits.Add(vd.RoundelBits != null && i < vd.RoundelBits.Length ? vd.RoundelBits[i] : 0);
            }
        }

        // 샘플 표시: E 판 + F-35B 판, 형식별 묶음
        Undo.RecordObject(sm, "ACO F-35B preview marks");
        sm.HullTexts = Own(sm.HullTexts, suffix).Concat(hull).ToArray();
        sm.NameTexts = Own(sm.NameTexts, suffix).Concat(names).ToArray();
        sm.FinTexts = Own(sm.FinTexts, suffix).Concat(fins).ToArray();
        sm.KillFilters = Own(sm.KillFilters, suffix).Concat(kills).ToArray();
        TextMeshPro[] eFlaps = Own(sm.FlapTexts, suffix).ToArray();
        sm.FlapTexts = eFlaps.Concat(flaps).ToArray();
        sm.FlapTypeMasks = eFlaps.Select(x => ACO_F35BMarks.EfMask).Concat(flaps.Select(x => ACO_F35BMarks.F35Mask)).ToArray();
        sm.TypeRoots = new[] { sm.Root, sm.Root, root };
        PrefabUtility.RecordPrefabInstancePropertyModifications(sm);
        UdonSharpEditorUtility.CopyProxyToUdon(sm);
        EditorUtility.SetDirty(sm);

        // 스튜디오: 라운델 판 목록 · 샘플 표시
        Undo.RecordObject(studio, "ACO F-35B preview marks");
        var eR = new List<Renderer>(); var eB = new List<int>();
        for (int i = 0; studio.PreviewRoundels != null && i < studio.PreviewRoundels.Length; i++)
        {
            Renderer r = studio.PreviewRoundels[i];
            if (r == null || r.name.EndsWith(suffix)) { continue; }
            eR.Add(r);
            eB.Add(studio.PreviewRoundelBits != null && i < studio.PreviewRoundelBits.Length ? studio.PreviewRoundelBits[i] : 0);
        }
        studio.PreviewRoundels = eR.Concat(rnd).ToArray();
        studio.PreviewRoundelBits = eB.Concat(rndBits).ToArray();
        studio.PreviewMarks = sm;
        PrefabUtility.RecordPrefabInstancePropertyModifications(studio);
        UdonSharpEditorUtility.CopyProxyToUdon(studio);
        EditorUtility.SetDirty(studio);
        EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);
        return $"표시: 글자 {hull.Length + names.Length + fins.Length}장 · 킬마크 {kills.Count} · 플랩 {flaps.Count} · 라운델 {rnd.Count}.";
    }

    private static IEnumerable<T> Own<T>(T[] list, string suffix) where T : Component
    {
        return list == null ? Enumerable.Empty<T>() : list.Where(x => x != null && !x.name.EndsWith(suffix));
    }

    /// 4e: 격납고 무장 고르기(ACO_Loadout)의 미리보기 목록마다 F-35B 무장 묶음을 잇는다 — 무장 ID → 특수무장 모형 묶음(ModuleIds · ModuleVisuals) → 'Weapons/<묶음>'.
    /// 무장 목록 순서가 바뀌면 다시 부른다(ACO_SpecialWeaponCatalog). 바뀐 것이 없으면 아무것도 하지 않는다.
    public static string LinkLoadouts()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        Transform holder = studio != null && studio.SampleRoot != null ? studio.SampleRoot.Find(HolderName) : null;
        Transform weap = holder != null ? holder.Find(WeaponsName) : null;
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_DFUNC_Special sp = asset != null ? asset.GetComponentInChildren<ACO_DFUNC_Special>(true) : null;
        if (weap == null || sp == null || sp.ModuleIds == null || sp.ModuleVisuals == null) { return "격납고 무장 미리보기: F-35B 무장 묶음이 없어 건너뜀."; }
        Transform openT = holder.Find(BayOpenName);
        GameObject open = openT != null ? openT.gameObject : null;
        GameObject closed = null;
        foreach (Transform c in holder)
        {
            MeshRenderer mr = c.GetComponent<MeshRenderer>();
            if (c != openT && mr != null && c.name.Contains("ウェポンベイ") && !c.name.EndsWith("STOVL")) { closed = c.gameObject; break; }
        }
        int linked = 0, loadouts = 0;
        foreach (ACO_Loadout lo in Object.FindObjectsOfType<ACO_Loadout>(true))
        {
            if (lo.PreviewVisuals == null || !lo.PreviewVisuals.Any(g => g != null && g.transform.IsChildOf(studio.SampleRoot))) { continue; }
            loadouts++;
            var f = new GameObject[lo.PreviewVisuals.Length];
            for (int i = 0; i < f.Length; i++)
            {
                GameObject g = lo.PreviewVisuals[i];
                if (g == null) { continue; }
                string id = g.name.Trim();
                if (id == "Rocket") { id = "RKT"; }   // 격납고 묶음 옛 이름(ACO_SpecialWeaponCatalog.PreviewAlias)
                int k = System.Array.IndexOf(sp.ModuleIds, id);
                GameObject vis = k >= 0 && k < sp.ModuleVisuals.Length ? sp.ModuleVisuals[k] : null;
                Transform t = vis != null ? weap.Find(vis.name.Trim()) : null;
                if (t != null) { f[i] = t.gameObject; linked++; }
            }
            GameObject[] openArr = open != null && closed != null ? new[] { open } : new GameObject[0];
            GameObject[] closedArr = open != null && closed != null ? new[] { closed } : new GameObject[0];
            if (Same(lo.PreviewVisualsF35, f) && Same(lo.PreviewBayOpen, openArr) && Same(lo.PreviewBayClosed, closedArr)) { continue; }
            Undo.RecordObject(lo, "ACO F-35B weapon preview");
            lo.PreviewVisualsF35 = f;
            lo.PreviewBayOpen = openArr;
            lo.PreviewBayClosed = closedArr;
            PrefabUtility.RecordPrefabInstancePropertyModifications(lo);
            UdonSharpEditorUtility.CopyProxyToUdon(lo);
            EditorUtility.SetDirty(lo);
            EditorSceneManager.MarkSceneDirty(lo.gameObject.scene);
        }
        return $"격납고 무장 미리보기: 무장 고르기 {loadouts}곳 · F-35B 칸 {linked}개 연결.";
    }

    private static bool Same(GameObject[] a, GameObject[] b)
    {
        if (a == null || a.Length != b.Length) { return false; }
        for (int i = 0; i < a.Length; i++) { if (a[i] != b[i]) { return false; } }
        return true;
    }

    private static string Name(Renderer r) { return r.name.Replace('　', '_').Replace(' ', '_').Replace('.', '_'); }

    private static Mesh Save(Mesh mesh)
    {
        string path = $"{Dir}/{mesh.name}.asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
        EditorUtility.CopySerialized(mesh, old);
        old.vertices = mesh.vertices;   // GPU 쪽도 다시 올린다(6-376)
        if (mesh.colors != null && mesh.colors.Length == mesh.vertexCount) { old.colors = mesh.colors; }
        var u2 = new List<Vector3>(); mesh.GetUVs(2, u2); if (u2.Count == mesh.vertexCount) { old.SetUVs(2, u2); }
        var u3 = new List<Vector4>(); mesh.GetUVs(3, u3); if (u3.Count == mesh.vertexCount) { old.SetUVs(3, u3); }
        var u4 = new List<Vector3>(); mesh.GetUVs(4, u4); if (u4.Count == mesh.vertexCount) { old.SetUVs(4, u4); }
        old.RecalculateBounds();
        Object.DestroyImmediate(mesh);
        EditorUtility.SetDirty(old);
        AssetDatabase.SaveAssetIfDirty(old);
        return old;
    }

    /// 샘플의 F-35B 미리보기에서 도장하는 렌더러(몸체 재질 칸) — 도장 고르기 · 빌드 지킴이가 쓴다. 열린 무장창 문 포함(무장 미리보기).
    public static void SampleTargets(Transform sampleRoot, List<Renderer> rs, List<int> slots, List<Material> mats)
    {
        Material paint = AssetDatabase.LoadAssetAtPath<Material>(ACO_F35BPaint.MatPath);
        if (sampleRoot == null || paint == null) { return; }
        Transform holder = sampleRoot.Find(HolderName);
        if (holder == null) { return; }
        foreach (MeshRenderer mr in holder.GetComponentsInChildren<MeshRenderer>(true))
        {
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || mf.sharedMesh.colors == null || mf.sharedMesh.colors.Length == 0) { continue; }
            int slot = System.Array.FindIndex(mr.sharedMaterials, m => m != null && m.name == "本体");
            if (slot < 0) { continue; }
            rs.Add(mr);
            if (slots != null) { slots.Add(slot); }
            mats.Add(paint);
        }
    }
}
