using System.Collections.Generic;
using System.Linq;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ACO;

/// F-14 꾸미기 스튜디오 · 데칼(6-413 — 2026-12-06 승인 "데칼은 일단 꼬리랑 동체위주로 찍을수있게하자"):
///  - 데칼 조준면: 도장 미리보기(F14(preview)) 몸체 메시에서 동체 · 수직꼬리 삼각형만 골라(도장 마스크 UV3 부위 코드 — 가변익 · 수평꼬리 제외)
///    레이어 17 충돌체 하나(F14Preview_Aim). 날개에 찍으면 날개가 접힐 때 데칼(기체 기준 프로젝터)이 허공에 남는다.
///  - 데칼 자리 키: F-14 = "f14"(스튜디오 PreviewDecalKeys · 실기체 ACO_VehicleDecal.TypeDecalKeys [3]). F-14 프로필 DecalSupported = true.
///  - 표시 미리보기: 실기체 Marks.F14를 샘플 ACO_Marks 아래에 복사(TypeRoots[3]), 플랩 헐넘버 · 라운델 .F14 판은 미리보기 자세(바퀴 내림 · 날개 폄)의
///    기체 기준 자리로 F14(preview)/Marks 아래에(F-14일 때만 보임).
///  - F-14 도장 미리보기 설치(ACO_F14Paint.InstallStudio — 묶음을 새로 만든다) · F-35B 스튜디오 설치(키 · 형식 묶음을 3칸으로 다시 씀) 끝에 부른다.
public static class ACO_F14Studio
{
    public const string Key = "f14";
    private const int AimLayer = 17;
    private const string AimName = ACO_F14Paint.Prefix + "Aim";
    private const string MarksName = "Marks";
    private const string StudioDir = "Assets/studio_symphony/B-F14ADverRE1/ACO/StudioPreview";

    public static string InstallExtras()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        if (studio == null || studio.SampleRoot == null || asset == null || ACO_F14Paint.ExpectedCount(asset) == 0) { return "F-14 스튜디오 추가: 건너뜀"; }
        Transform holder = studio.SampleRoot.Find(ACO_F14Paint.HolderName);
        if (holder == null) { return "F-14 스튜디오 추가: 미리보기 없음"; }
        string aim = BuildAim(holder);
        string keys = SetKeys(studio);
        asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        string marks = InstallMarks(studio, holder, asset);
        string weap = BakeWeapons(holder, asset);
        string link = LinkLoadouts();
        EditorSceneManager.MarkSceneDirty(studio.gameObject.scene);
        return $"{aim} · {keys} · {marks} · {weap} · {link}";
    }

    // ── 격납고 무장 미리보기(6-413 3단계) ──
    public const string WeaponsName = "Weapons";

    /// 실기체 F-14 특수무장 모형 묶음(프로필 SpecialVisuals — WeaponVis_F14)을 미리보기 자세(바퀴 내림 · 날개 폄)로 구워 F14(preview)/Weapons/<묶음>에 둔다(꺼 둠).
    /// 설치가 숨긴 포드 · 파일런(렌더러 꺼짐)은 빠진다. 보이는 조각이 없는 묶음(ECM 같은 내장 장비)은 만들지 않는다.
    private static string BakeWeapons(Transform holder, GameObject asset)
    {
        Transform old = holder.Find(WeaponsName);
        if (old != null) { Undo.DestroyObjectImmediate(old.gameObject); }
        var result = new Dictionary<string, List<(string name, Mesh mesh, Material[] mats, Matrix4x4 m)>>();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            var v = go.GetComponentInChildren<ACO_AirframeVariant>(true);
            ACO_PaintInstaller.ShowAirframe(v, ACO_F14Marks.F14Type);
            Transform prof = ACO_F14Paint.Profile(go.transform);
            ACO_F14Paint.Pose(prof, true);
            Transform veh = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true).transform;
            ACO_AirframeProfile fp = v != null ? v.ProfileAt(ACO_F14Marks.F14Type) : null;
            if (fp == null || fp.SpecialVisuals == null) { return "무장 미리보기: F-14 무장 묶음 없음"; }
            var groups = fp.SpecialVisuals.Where(g => g != null).Distinct().ToList();
            foreach (GameObject g in groups) { g.SetActive(false); }
            // RIO 피닉스(6-415): 묶음마다 특수무장이 비운 자리의 AIM-54(동체 아래 특수무장 → 글러브 2발, 아니면 동체 아래 4발)도 함께 굽는다
            ACO_PhoenixScope phx = go.GetComponentInChildren<ACO_PhoenixScope>(true);
            ACO_DFUNC_Special special = go.GetComponentInChildren<ACO_DFUNC_Special>(true);
            GameObject PhxFor(GameObject g)
            {
                if (phx == null || special == null || special.ModuleIds == null) { return null; }
                int mi = System.Array.IndexOf(fp.SpecialVisuals, g);
                string id = mi >= 0 && mi < special.ModuleIds.Length ? special.ModuleIds[mi] : "";
                bool taken = phx.BellyModuleIds != null && phx.BellyModuleIds.Contains(id);
                return taken ? phx.GloveGroup : phx.BellyGroup;
            }
            foreach (GameObject g in groups)
            {
                string key = g.name.Trim();
                if (result.ContainsKey(key)) { continue; }
                g.SetActive(true);
                GameObject pg = PhxFor(g);
                if (pg != null) { pg.SetActive(true); }
                var list = new List<(string, Mesh, Material[], Matrix4x4)>();
                int skinned = 0;
                var rends = g.GetComponentsInChildren<Renderer>(false).ToList();
                if (pg != null) { rends.AddRange(pg.GetComponentsInChildren<Renderer>(false)); }
                foreach (Renderer r in rends)
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy || !(r is MeshRenderer || r is SkinnedMeshRenderer)) { continue; }
                    if (r is SkinnedMeshRenderer)
                    {
                        Mesh bm = ACO_F35BStudio.BakeRenderer(r, veh, WeaponPrefix + key + "_" + (skinned++));
                        if (bm != null) { list.Add((r.name, SaveMesh(bm), r.sharedMaterials, Matrix4x4.identity)); }
                        continue;
                    }
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) { continue; }
                    list.Add((r.name, mf.sharedMesh, r.sharedMaterials, veh.worldToLocalMatrix * r.transform.localToWorldMatrix));
                }
                g.SetActive(false);
                if (pg != null) { pg.SetActive(false); }
                if (list.Count > 0) { result[key] = list; }
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }

        var wHolder = new GameObject(WeaponsName).transform;
        Undo.RegisterCreatedObjectUndo(wHolder.gameObject, "ACO F-14 weapon preview");
        wHolder.SetParent(holder, false);
        int pieces = 0;
        foreach (var kv in result)
        {
            var g = new GameObject(kv.Key).transform;
            g.SetParent(wHolder, false);
            int k = 0;
            foreach (var pc in kv.Value)
            {
                var o = new GameObject(pc.name + "_" + (k++));
                o.transform.SetParent(g, false);
                SetLocal(o.transform, pc.m);
                o.AddComponent<MeshFilter>().sharedMesh = pc.mesh;
                o.AddComponent<MeshRenderer>().sharedMaterials = pc.mats;
            }
            pieces += kv.Value.Count;
            g.gameObject.SetActive(false);
        }
        return $"무장 미리보기: 묶음 {result.Count}개(조각 {pieces})";
    }

    private const string WeaponPrefix = "F14W_";

    private static Mesh SaveMesh(Mesh mesh)
    {
        string path = $"{StudioDir}/{mesh.name}.asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
        EditorUtility.CopySerialized(mesh, old);
        old.vertices = mesh.vertices;   // GPU 쪽도 다시 올린다(6-376)
        old.RecalculateBounds();
        Object.DestroyImmediate(mesh);
        EditorUtility.SetDirty(old);
        AssetDatabase.SaveAssetIfDirty(old);
        return old;
    }

    /// 격납고 무장 고르기(ACO_Loadout)의 미리보기 목록마다 F-14 무장 묶음을 잇는다 — 무장 ID → 특수무장 ModuleIds 칸 → F-14 프로필 SpecialVisuals → 'Weapons/<묶음>'.
    /// F-14 모형이 없는 무장은 빈 칸(아무것도 안 보임). 무장 목록 순서가 바뀌면 다시 부른다(ACO_SpecialWeaponCatalog). 바뀐 것이 없으면 아무것도 하지 않는다.
    public static string LinkLoadouts()
    {
        ACO_DecalStudio studio = Object.FindObjectOfType<ACO_DecalStudio>(true);
        Transform holder = studio != null && studio.SampleRoot != null ? studio.SampleRoot.Find(ACO_F14Paint.HolderName) : null;
        Transform weap = holder != null ? holder.Find(WeaponsName) : null;
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_DFUNC_Special sp = asset != null ? asset.GetComponentInChildren<ACO_DFUNC_Special>(true) : null;
        ACO_AirframeVariant v = asset != null ? asset.GetComponentInChildren<ACO_AirframeVariant>(true) : null;
        ACO_AirframeProfile fp = v != null ? v.ProfileAt(ACO_F14Marks.F14Type) : null;
        bool ok = weap != null && sp != null && sp.ModuleIds != null && fp != null && fp.SpecialVisuals != null;
        int linked = 0, loadouts = 0;
        foreach (ACO_Loadout lo in Object.FindObjectsOfType<ACO_Loadout>(true))
        {
            if (studio == null || studio.SampleRoot == null || lo.PreviewVisuals == null || !lo.PreviewVisuals.Any(g => g != null && g.transform.IsChildOf(studio.SampleRoot))) { continue; }
            loadouts++;
            var f = new GameObject[ok ? lo.PreviewVisuals.Length : 0];
            for (int i = 0; i < f.Length; i++)
            {
                GameObject g = lo.PreviewVisuals[i];
                if (g == null) { continue; }
                string id = g.name.Trim();
                if (id == "Rocket") { id = "RKT"; }   // 격납고 묶음 옛 이름(ACO_SpecialWeaponCatalog.PreviewAlias)
                int k = System.Array.IndexOf(sp.ModuleIds, id);
                GameObject vis = k >= 0 && k < fp.SpecialVisuals.Length ? fp.SpecialVisuals[k] : null;
                Transform t = vis != null ? weap.Find(vis.name.Trim()) : null;
                if (t != null) { f[i] = t.gameObject; linked++; }
            }
            if (lo.PreviewVisualsF14 != null && lo.PreviewVisualsF14.Length == f.Length && lo.PreviewVisualsF14.Select((x, i) => x == f[i]).All(b => b)) { continue; }
            Undo.RecordObject(lo, "ACO F-14 weapon preview");
            lo.PreviewVisualsF14 = f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(lo);
            UdonSharpEditorUtility.CopyProxyToUdon(lo);
            EditorUtility.SetDirty(lo);
            EditorSceneManager.MarkSceneDirty(lo.gameObject.scene);
        }
        return ok ? $"격납고 무장 미리보기: 무장 고르기 {loadouts}곳 · F-14 칸 {linked}개 연결" : "격납고 무장 미리보기: F-14 무장 묶음이 없어 비움";
    }

    // ── 데칼 조준면 ──
    private static string BuildAim(Transform holder)
    {
        Transform body = holder.Find(ACO_F14Paint.Prefix + "1_001");
        MeshFilter mf = body != null ? body.GetComponent<MeshFilter>() : null;
        if (mf == null || mf.sharedMesh == null) { return "조준면: 몸체 미리보기 없음"; }
        Mesh src = mf.sharedMesh;
        var uv3 = new List<Vector4>();
        src.GetUVs(3, uv3);
        if (uv3.Count != src.vertexCount) { return "조준면: 부위 코드(UV3) 없음"; }
        Vector3[] v = src.vertices;
        int[] t = src.triangles;
        System.Func<int, bool> ok = i => uv3[i].z == 3f || (uv3[i].z == 4f && uv3[i].x == 0f);   // 수직꼬리 · 동체
        var tris = new List<int>();
        for (int i = 0; i < t.Length; i += 3)
        {
            if (ok(t[i]) && ok(t[i + 1]) && ok(t[i + 2])) { tris.Add(t[i]); tris.Add(t[i + 1]); tris.Add(t[i + 2]); }
        }
        var m = new Mesh { name = AimName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.vertices = v;
        m.triangles = tris.ToArray();
        m.RecalculateBounds();
        string path = $"{StudioDir}/{AimName}.asset";
        Mesh old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old == null) { AssetDatabase.CreateAsset(m, path); old = m; }
        else { old.Clear(); old.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; old.vertices = v; old.triangles = m.triangles; old.RecalculateBounds(); EditorUtility.SetDirty(old); Object.DestroyImmediate(m); }
        AssetDatabase.SaveAssetIfDirty(old);
        Transform at = holder.Find(AimName);
        if (at == null)
        {
            at = new GameObject(AimName).transform;
            Undo.RegisterCreatedObjectUndo(at.gameObject, "ACO F-14 aim");
            at.SetParent(holder, false);
        }
        at.SetLocalPositionAndRotation(body.localPosition, body.localRotation);
        at.localScale = body.localScale;
        at.gameObject.layer = AimLayer;
        MeshCollider mc = at.GetComponent<MeshCollider>();
        if (mc == null) { mc = at.gameObject.AddComponent<MeshCollider>(); }
        mc.sharedMesh = null;
        mc.sharedMesh = old;
        return $"조준면 {tris.Count / 3}삼각형(몸체 {t.Length / 3} 중 동체 · 수직꼬리)";
    }

    // ── 데칼 자리 키 · 데칼 지원 ──
    private static string[] WithKey(string[] keys)
    {
        int n = Mathf.Max(keys != null ? keys.Length : 0, ACO_F14Marks.F14Type + 1);
        var o = new string[n];
        for (int i = 0; i < n; i++) { o[i] = keys != null && i < keys.Length && keys[i] != null ? keys[i] : ""; }
        o[ACO_F14Marks.F14Type] = Key;
        return o;
    }

    private static string SetKeys(ACO_DecalStudio studio)
    {
        string[] want = WithKey(studio.PreviewDecalKeys);
        if (studio.PreviewDecalKeys == null || !want.SequenceEqual(studio.PreviewDecalKeys))
        {
            Undo.RecordObject(studio, "ACO F-14 decal key");
            studio.PreviewDecalKeys = want;
            PrefabUtility.RecordPrefabInstancePropertyModifications(studio);
            UdonSharpEditorUtility.CopyProxyToUdon(studio);
            EditorUtility.SetDirty(studio);
        }
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_VehicleDecal avd = asset.GetComponentInChildren<ACO_VehicleDecal>(true);
        Transform ap = ACO_F14Paint.Profile(asset.transform);
        ACO_AirframeProfile app = ap != null ? ap.GetComponent<ACO_AirframeProfile>() : null;
        bool same = avd != null && avd.TypeDecalKeys != null && WithKey(avd.TypeDecalKeys).SequenceEqual(avd.TypeDecalKeys) && app != null && app.DecalSupported;
        if (same) { return $"데칼 키 '{Key}'(그대로)"; }
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        try
        {
            ACO_VehicleDecal vd = root.GetComponentInChildren<ACO_VehicleDecal>(true);
            if (vd != null)
            {
                vd.TypeDecalKeys = WithKey(vd.TypeDecalKeys);
                UdonSharpEditorUtility.CopyProxyToUdon(vd);
            }
            ACO_AirframeProfile p = ACO_F14Paint.Profile(root.transform).GetComponent<ACO_AirframeProfile>();
            p.DecalSupported = true;
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        return $"데칼 키 '{Key}' · 데칼 지원 켬";
    }

    // ── 표시 미리보기 ──
    private static string InstallMarks(ACO_DecalStudio studio, Transform holder, GameObject asset)
    {
        string suffix = ACO_F14Marks.Suffix;
        Transform sample = studio.SampleRoot;
        Transform smT = sample.Find("ACO_Marks");
        ACO_VehicleMarks sm = smT != null ? smT.GetComponent<ACO_VehicleMarks>() : null;
        ACO_VehicleMarks vm = asset.GetComponentInChildren<ACO_VehicleMarks>(true);
        Transform src = vm != null ? vm.transform.Find(ACO_F14Marks.RootName) : null;
        if (sm == null || src == null || sm.Root == null) { return "표시: 샘플 표시 또는 실기체 Marks.F14가 없어 건너뜀"; }

        Transform oldRoot = sm.transform.Find(ACO_F14Marks.RootName);
        if (oldRoot != null) { Undo.DestroyObjectImmediate(oldRoot.gameObject); }
        GameObject root = Object.Instantiate(src.gameObject, sm.transform, false);
        root.name = ACO_F14Marks.RootName;
        Undo.RegisterCreatedObjectUndo(root, "ACO F-14 preview marks");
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
        foreach (MeshFilter k in vm.KillFilters ?? new MeshFilter[0])
        {
            if (k == null || !k.name.EndsWith(suffix)) { continue; }
            Transform c = root.transform.Find(k.name);
            if (c != null && c.GetComponent<MeshFilter>() != null) { kills.Add(c.GetComponent<MeshFilter>()); }
        }

        // 플랩 헐넘버 · 라운델: 뼈 아래 판이라 미리보기 자세(바퀴 내림 · 날개 폄)에서 기체 기준 자리를 재 둔다
        var flapM = new List<KeyValuePair<string, Matrix4x4>>();
        var rndM = new List<KeyValuePair<string, Matrix4x4>>();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            ACO_PaintInstaller.ShowAirframe(go.GetComponentInChildren<ACO_AirframeVariant>(true), ACO_F14Marks.F14Type);
            ACO_F14Paint.Pose(ACO_F14Paint.Profile(go.transform), true);
            Transform veh = go.GetComponentInChildren<SaccFlightAndVehicles.SaccEntity>(true).transform;
            ACO_VehicleMarks gm = go.GetComponentInChildren<ACO_VehicleMarks>(true);
            ACO_VehicleDecal gd = go.GetComponentInChildren<ACO_VehicleDecal>(true);
            foreach (TextMeshPro t in gm.FlapTexts ?? new TextMeshPro[0]) { if (t != null && t.name.EndsWith(suffix)) { flapM.Add(new KeyValuePair<string, Matrix4x4>(t.name + "|" + Side(t.transform, veh), veh.worldToLocalMatrix * t.transform.localToWorldMatrix)); } }
            foreach (Renderer r in gd.Roundels ?? new Renderer[0]) { if (r != null && r.name.EndsWith(suffix)) { rndM.Add(new KeyValuePair<string, Matrix4x4>(r.name, veh.worldToLocalMatrix * r.transform.localToWorldMatrix)); } }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }

        ACO_VehicleDecal vd = asset.GetComponentInChildren<ACO_VehicleDecal>(true);
        Transform oldM = holder.Find(MarksName);
        if (oldM != null) { Undo.DestroyObjectImmediate(oldM.gameObject); }
        var mHolder = new GameObject(MarksName).transform;
        Undo.RegisterCreatedObjectUndo(mHolder.gameObject, "ACO F-14 preview marks");
        mHolder.SetParent(holder, false);
        var flaps = new List<TextMeshPro>();
        foreach (TextMeshPro t in vm.FlapTexts ?? new TextMeshPro[0])
        {
            if (t == null || !t.name.EndsWith(suffix)) { continue; }
            var kv = flapM.FirstOrDefault(x => x.Key.StartsWith(t.name + "|") && x.Key.EndsWith(SideTag(t.transform)));
            if (kv.Key == null) { continue; }
            GameObject c = Object.Instantiate(t.gameObject, mHolder, false);
            c.name = t.name;
            SetLocal(c.transform, kv.Value);
            flaps.Add(c.GetComponent<TextMeshPro>());
        }
        var rnd = new List<Renderer>(); var rndBits = new List<int>();
        for (int i = 0; vd != null && vd.Roundels != null && i < vd.Roundels.Length; i++)
        {
            Renderer r = vd.Roundels[i];
            if (r == null || !r.name.EndsWith(suffix)) { continue; }
            var kv = rndM.FirstOrDefault(x => x.Key == r.name);
            if (kv.Key == null) { continue; }
            GameObject c = Object.Instantiate(r.gameObject, mHolder, false);
            c.name = r.name;
            SetLocal(c.transform, kv.Value);
            rnd.Add(c.GetComponent<Renderer>());
            rndBits.Add(vd.RoundelBits != null && i < vd.RoundelBits.Length ? vd.RoundelBits[i] : 0);
        }

        // 샘플 표시: 다른 형식 판 + F-14 판, 형식별 묶음
        Undo.RecordObject(sm, "ACO F-14 preview marks");
        sm.HullTexts = Others(sm.HullTexts).Concat(hull).ToArray();
        sm.NameTexts = Others(sm.NameTexts).Concat(names).ToArray();
        sm.FinTexts = Others(sm.FinTexts).Concat(fins).ToArray();
        sm.KillFilters = Others(sm.KillFilters).Concat(kills).ToArray();
        var fKeep = new List<TextMeshPro>(); var fMask = new List<int>();
        for (int i = 0; sm.FlapTexts != null && i < sm.FlapTexts.Length; i++)
        {
            TextMeshPro t = sm.FlapTexts[i];
            if (t == null || t.name.EndsWith(suffix)) { continue; }
            fKeep.Add(t);
            fMask.Add(sm.FlapTypeMasks != null && i < sm.FlapTypeMasks.Length ? sm.FlapTypeMasks[i] : 0);
        }
        sm.FlapTexts = fKeep.Concat(flaps).ToArray();
        sm.FlapTypeMasks = fMask.Concat(flaps.Select(_ => ACO_F14Marks.F14Mask)).ToArray();
        int n0 = Mathf.Max(sm.TypeRoots != null ? sm.TypeRoots.Length : 0, ACO_F14Marks.F14Type + 1);
        var roots = new GameObject[n0];
        for (int i = 0; i < n0; i++) { roots[i] = sm.TypeRoots != null && i < sm.TypeRoots.Length && sm.TypeRoots[i] ? sm.TypeRoots[i] : sm.Root; }
        roots[ACO_F14Marks.F14Type] = root;
        sm.TypeRoots = roots;
        PrefabUtility.RecordPrefabInstancePropertyModifications(sm);
        UdonSharpEditorUtility.CopyProxyToUdon(sm);
        EditorUtility.SetDirty(sm);

        Undo.RecordObject(studio, "ACO F-14 preview marks");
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
        return $"표시: 글자 {hull.Length + names.Length + fins.Length}장 · 킬마크 {kills.Count} · 플랩 {flaps.Count} · 라운델 {rnd.Count}";
    }

    private static string Side(Transform t, Transform veh) { return veh.InverseTransformPoint(t.position).x < 0f ? "L" : "R"; }
    private static string SideTag(Transform t)
    {
        Transform veh = t.GetComponentInParent<SaccFlightAndVehicles.SaccEntity>(true).transform;
        return "|" + Side(t, veh);
    }

    private static IEnumerable<T> Others<T>(T[] list) where T : Component
    {
        return list == null ? Enumerable.Empty<T>() : list.Where(x => x != null && !x.name.EndsWith(ACO_F14Marks.Suffix));
    }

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
}
