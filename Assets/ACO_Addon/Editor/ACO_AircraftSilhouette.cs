using System.Collections.Generic;
using System.IO;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ACO;

/// 기종 탭 실루엣(2026-11-28): E 프리팹을 형식마다 위에서 직교로 찍어 흰 실루엣(알파) PNG를 만들고 프로필 Silhouette에 넣는다.
/// 배경을 검정 · 흰색으로 두 번 찍어 차이로 가린다(조명 · 재질과 무관). 기수가 위.
/// E · F(Pit-bool 모델 파생)는 Generated/Silhouettes(gitignore), F-35B(HHI 유료 모델 파생)는 Assets/HHI/Generated/Silhouettes.
public static class ACO_AircraftSilhouette
{
    private const string OwnDir = "Assets/ACO_Addon/Generated/Silhouettes";
    private const string HhiDir = "Assets/HHI/Generated/Silhouettes";
    private const string SsyDir = "Assets/studio_symphony/Generated/Silhouettes";   // F-14(studio symphony 유료 모델 파생 — gitignore, 6-411)
    private const int Size = 512;

    [MenuItem("ACO/Airframe Variant/Build Aircraft Silhouettes")]
    public static void Build()
    {
        if (!File.Exists(ACO_AirframeInstaller.EPath)) { Debug.LogWarning("[ACO] 실루엣: E 프리팹이 없습니다 — " + ACO_AirframeInstaller.EPath); return; }
        var paths = new List<string>();
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(ACO_AirframeInstaller.EPath);
        ACO_AirframeVariant av = asset.GetComponentInChildren<ACO_AirframeVariant>(true);
        if (av == null || av.Profiles == null) { Debug.LogWarning("[ACO] 실루엣: 기체 형식(ACO_AirframeVariant)이 없습니다."); return; }
        for (int t = 0; t < av.Profiles.Length; t++)
        {
            if (av.Profiles[t] == null) { paths.Add(null); continue; }
            // 프리팹 편집 장면(LoadPrefabContents)에서는 카메라가 아무것도 그리지 않는다 — 사본을 미리보기 장면에 두고 찍는다
            Scene sc = EditorSceneManager.NewPreviewScene();
            GameObject copy = (GameObject)Object.Instantiate(asset);
            SceneManager.MoveGameObjectToScene(copy, sc);
            Texture2D tex = null;
            try
            {
                ACO_AirframeVariant v = copy.GetComponentInChildren<ACO_AirframeVariant>(true);
                var sav = copy.GetComponentInChildren<SaccFlightAndVehicles.SaccAirVehicle>(true);
                tex = Shoot(copy, sc, v, t, sav != null ? sav.transform : copy.transform);
            }
            finally
            {
                Object.DestroyImmediate(copy);
                EditorSceneManager.ClosePreviewScene(sc);
            }
            if (tex == null) { paths.Add(null); continue; }
            string dir = t == 2 ? HhiDir : (t >= 3 ? SsyDir : OwnDir);
            string path = $"{dir}/ACO_Silhouette_{t}.png";
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            paths.Add(path);
        }

        // 스프라이트로 가져와 프로필에 넣는다
        var sprites = new Sprite[paths.Count];
        for (int t = 0; t < paths.Count; t++)
        {
            if (paths[t] == null) { continue; }
            AssetDatabase.ImportAsset(paths[t], ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(paths[t]);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.maxTextureSize = Size;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            sprites[t] = AssetDatabase.LoadAssetAtPath<Sprite>(paths[t]);
        }
        GameObject root = PrefabUtility.LoadPrefabContents(ACO_AirframeInstaller.EPath);
        try
        {
            ACO_AirframeVariant v = root.GetComponentInChildren<ACO_AirframeVariant>(true);
            for (int t = 0; t < sprites.Length && t < v.Profiles.Length; t++)
            {
                ACO_AirframeProfile p = v.Profiles[t];
                if (p == null || p.Silhouette == sprites[t]) { continue; }
                p.Silhouette = sprites[t];
                UdonSharpEditorUtility.CopyProxyToUdon(p);
            }
            PrefabUtility.SaveAsPrefabAsset(root, ACO_AirframeInstaller.EPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 기종 실루엣 {System.Linq.Enumerable.Count(sprites, s => s != null)}장을 만들었습니다: " + string.Join(", ", paths));
    }

    /// 형식 t만 보이게 하고 위에서 찍는다. 나머지 형식의 Objects는 끄고, F-35B(공용 부품이 앵커로 옮겨 가는 형식)는 자기 Objects 아래 렌더러만 쓴다.
    private static Texture2D Shoot(GameObject root, Scene scene, ACO_AirframeVariant v, int type, Transform basis)
    {
        var restoreActive = new List<KeyValuePair<GameObject, bool>>();
        var restoreEnabled = new List<Renderer>();
        GameObject camGo = null;
        RenderTexture rt = null;
        try
        {
            // 형식마다 Objects를 켜고 끈다(E · F가 같이 쓰는 물건은 둘 중 하나라도 이 형식이면 켠다)
            var want = new Dictionary<GameObject, bool>();
            for (int k = 0; k < v.Profiles.Length; k++)
            {
                ACO_AirframeProfile p = v.Profiles[k];
                if (p == null || p.Objects == null) { continue; }
                foreach (GameObject o in p.Objects)
                {
                    if (o == null) { continue; }
                    want.TryGetValue(o, out bool on);
                    want[o] = on || k == type;
                }
            }
            foreach (var kv in want) { kv.Key.SetActive(kv.Value); }
            bool ownOnly = type >= 2;
            var own = new HashSet<Renderer>();
            ACO_AirframeProfile tp = v.Profiles[type];
            if (ownOnly && tp.Objects != null) { foreach (GameObject o in tp.Objects) { if (o != null) { own.UnionWith(o.GetComponentsInChildren<Renderer>(true)); } } }

            bool any = false;
            Bounds b = new Bounds();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                var smr = r as SkinnedMeshRenderer;
                Bounds lb = new Bounds();
                bool keep = r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || smr != null) && (!ownOnly || own.Contains(r));
                // 상자: 스킨 메시는 지금 자세로 구운 정점(렌더러 bounds는 뼈 기준이라 수십 m), 일반 메시는 bounds — 20 m 넘는 것(HUD 판 등)은 뺀다
                if (keep)
                {
                    lb = smr != null ? BakedBounds(smr, basis) : LocalBounds(r, basis);
                    keep = lb.size.sqrMagnitude > 1e-8f && lb.extents.magnitude < 20f;
                }
                if (!keep)
                {
                    if (r.enabled) { r.enabled = false; restoreEnabled.Add(r); }
                    continue;
                }
                if (!any) { b = lb; any = true; } else { b.Encapsulate(lb); }
            }
            if (!any) { return null; }

            float half = Mathf.Max(b.extents.x, b.extents.z) * 1.04f;
            camGo = new GameObject("ACO_SilhouetteCam");
            SceneManager.MoveGameObjectToScene(camGo, scene);
            Camera cam = camGo.AddComponent<Camera>();
            cam.scene = scene;
            cam.orthographic = true;
            cam.orthographicSize = half;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.cullingMask = ~0;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            Vector3 center = basis.TransformPoint(b.center);
            camGo.transform.position = center + basis.up * 100f;
            camGo.transform.rotation = Quaternion.LookRotation(-basis.up, basis.forward);   // 기수가 그림 위, 오른쪽 날개가 오른쪽
            rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            cam.targetTexture = rt;
            Color[] px = ShootAlpha(cam, rt);
            // 그림이 테두리에 닿으면(상자가 실제 모양보다 작음 — F-14 스킨 메시, 2026-12-07 "포트레이트가 잘린거같은데") 넓혀 다시 찍고,
            // 다 들어오면 보이는 모양에 맞춰 가운데 · 크기를 다시 잡는다. 처음부터 다 들어온 형식은 예전 그대로
            bool refit = false;
            for (int pass = 0; pass < 6; pass++)
            {
                if (!AlphaBox(px, out int x0, out int y0, out int x1, out int y1)) { break; }
                bool edge = x0 <= 0 || y0 <= 0 || x1 >= Size - 1 || y1 >= Size - 1;
                if (edge)
                {
                    refit = true;
                    half *= 1.5f;
                    cam.orthographicSize = half;
                    px = ShootAlpha(cam, rt);
                    continue;
                }
                if (!refit) { break; }
                float wpp = 2f * half / Size;   // 화소당 m
                Vector3 shift = camGo.transform.right * (((x0 + x1 + 1) * 0.5f - Size * 0.5f) * wpp)
                              + camGo.transform.up * (((y0 + y1 + 1) * 0.5f - Size * 0.5f) * wpp);
                camGo.transform.position += shift;
                half = Mathf.Max(x1 - x0 + 1, y1 - y0 + 1) * 0.5f * wpp * 1.04f;
                cam.orthographicSize = half;
                px = ShootAlpha(cam, rt);
                break;
            }
            var outTex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            outTex.SetPixels(px);
            outTex.Apply();
            return outTex;
        }
        finally
        {
            if (camGo != null) { Object.DestroyImmediate(camGo); }
            if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            foreach (Renderer r in restoreEnabled) { if (r != null) { r.enabled = true; } }
            foreach (var kv in restoreActive) { if (kv.Key != null) { kv.Key.SetActive(kv.Value); } }
        }
    }

    /// 검정 · 흰 배경 두 번 찍은 차이로 흰 실루엣(알파)을 만든다
    private static Color[] ShootAlpha(Camera cam, RenderTexture rt)
    {
        Color[] black = Grab(cam, rt, Color.black);
        Color[] white = Grab(cam, rt, Color.white);
        var px = new Color[black.Length];
        for (int i = 0; i < px.Length; i++)
        {
            float d = ((white[i].r - black[i].r) + (white[i].g - black[i].g) + (white[i].b - black[i].b)) / 3f;
            px[i] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d));
        }
        return px;
    }

    /// 보이는 화소(알파 > 0.02)의 상자. 화소 순서는 아래 줄부터(ReadPixels)
    private static bool AlphaBox(Color[] px, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = Size; y0 = Size; x1 = -1; y1 = -1;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (px[y * Size + x].a <= 0.02f) { continue; }
                if (x < x0) { x0 = x; }
                if (x > x1) { x1 = x; }
                if (y < y0) { y0 = y; }
                if (y > y1) { y1 = y; }
            }
        }
        return x1 >= 0;
    }

    private static Color[] Grab(Camera cam, RenderTexture rt, Color bg)
    {
        cam.backgroundColor = bg;
        cam.Render();
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        Color[] c = tex.GetPixels();
        Object.DestroyImmediate(tex);
        return c;
    }

    private static Bounds BakedBounds(SkinnedMeshRenderer smr, Transform basis)
    {
        if (smr.sharedMesh == null) { return new Bounds(); }
        var m = new Mesh();
        smr.BakeMesh(m, true);
        Vector3[] vs = m.vertices;
        Object.DestroyImmediate(m);
        if (vs.Length == 0) { return new Bounds(); }
        // BakeMesh(useScale) 정점은 렌더러 기준(크기 포함) — 위치 · 회전만 붙인다
        Matrix4x4 w = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
        Bounds b = new Bounds(basis.InverseTransformPoint(w.MultiplyPoint3x4(vs[0])), Vector3.zero);
        for (int i = 1; i < vs.Length; i++) { b.Encapsulate(basis.InverseTransformPoint(w.MultiplyPoint3x4(vs[i]))); }
        return b;
    }

    private static Bounds LocalBounds(Renderer r, Transform basis)
    {
        Bounds wb = r.bounds;
        Bounds lb = new Bounds(basis.InverseTransformPoint(wb.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            lb.Encapsulate(basis.InverseTransformPoint(c));
        }
        return lb;
    }
}
