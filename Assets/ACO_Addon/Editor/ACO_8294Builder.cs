using UnityEditor;
using UnityEngine;
using SaccFlightAndVehicles;
using UdonSharpEditor;
using ACO;

/// IFF 위장 에이스 편대 8294SQ(NPC_8294) — 설계 6-382.
/// 모델: 사용자가 넣어 둔 F-15S/MTD(Assets/F-15S_MTD[8492X] — gitignore, 커밋하지 않는다). FBX 노드가 X축 기수 · 비균일 배율이라
/// 기수 +Z · 길이 19.43m(F-15)로 구운 메시와 재질을 같은 폴더(gitignore)에 만든다 — 저장소에는 프리팹만 들어가고 메시 · 재질 · 텍스처는 안 들어간다.
///  - NPC_8294: 일반 NPC 전투기 + 체력 450(배율 없음) · 플레어 4번 + 호전적 수치(탐지 6km · 미사일 사거리 3km = 공개 거리 · 발사 원뿔 25도 · 락온 1.2초 ·
///    재장전 14초 · 이탈 6초) + 락온 마커 이름 AceLockMarker(SAV 애니메이터가 건드리지 않게 — 위장 동안 ACO_Ace8294가 끈다) + ECM(적 재머 자식, 위장 동안 꺼 둔다).
///  - 풀에 8기(Setup Check — 번호 · 페이즈 연결은 Bake).
public static partial class ACO_PrefabBuilder
{
    public const string Prefab8294 = "NPC_8294";
    public const int Pool8294 = 8;
    public const string Fbx8294 = "Assets/F-15S_MTD[8492X]/F-15S_MTD[8492X].fbx";
    private const string Folder8294 = "Assets/F-15S_MTD[8492X]";
    private const string Mesh8294 = "Assets/F-15S_MTD[8492X]/ACO_8294_Body.asset";
    private const string Mat8294 = "Assets/F-15S_MTD[8492X]/ACO_8294_Body.mat";
    private const string Tex8294 = "Assets/F-15S_MTD[8492X]/立方体.png";
    private const float Length8294 = 19.43f;   // F-15 전장(m)

    public static GameObject Build8294()
    {
        EnsurePrefabFolder();
        GameObject root = CreateFighterObject(Prefab8294, LoadOrBuildMissile());
        ACO_NPCFighterAI ai = root.GetComponent<ACO_NPCFighterAI>();
        SaccTarget health = root.GetComponent<SaccTarget>();
        health.Health = 450f;
        ai.BaseHealth = 450f;   // 배율을 받지 않는다(편대 8기)
        ai.Flares.FlareSalvos = 4;   // 10 → 6(사용자 2026-12-02) → 4(사용자 2026-12-03 "8294 플레어갯수좀 낮추자")
        ai.AceFlareChance = 0.6f;   // 6-423(사용자 2026-12-07): 보스 0.6 통일
        // 호전적 수치(전용 기동 없음 — 사용자 2026-12-02)
        ai.DetectRange = 6000f;
        ai.LoseTargetRange = 8000f;
        ai.RetargetInterval = 0.3f;
        ai.MissileMaxRange = 3000f;      // = 공개 거리(ACO_Phase8294.GetRevealDistance)
        ai.MissileMinRange = 250f;
        ai.MissileFireConeAngle = 25f;
        ai.BreakOffDistance = 300f;
        ai.ReEngageDistance = 1000f;
        ai.MaxExtendDuration = 6f;
        if (ai.Flight != null) { ai.Flight.MaxSpeed = 280f; }
        if (ai.MissileLauncher != null)
        {
            ai.MissileLauncher.LockTime = 1.2f;
            ai.MissileLauncher.FireInterval = 1.2f;
            ai.MissileLauncher.ReloadTime = 14f;
        }

        // 기체 모델(구운 메시 하나 · 재질 하나)
        Transform model = root.transform.Find("Model");
        Mesh mesh = Load8294Mesh();
        Bounds mb = mesh != null ? mesh.bounds : new Bounds(Vector3.zero, new Vector3(13f, 4.5f, Length8294));
        if (mesh == null) { Debug.LogError($"[ACO] {Fbx8294}가 없습니다 — F-15S/MTD 모델을 그 자리에 넣으세요. 상자 모델로 만듭니다."); }
        if (model != null && mesh != null)
        {
            model.localScale = Vector3.one;
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterial = Body8294Material();
        }
        float len = mb.size.z;
        float span = mb.size.x;
        // 판정: 동체 상자 + 주익 상자(메시 높이는 꼬리날개 끝 · 날개 밑 무장까지라 동체 · 주익은 가운데보다 아래 — 2026-12-02 렌더로 맞춤)
        float h = mb.size.y;
        BoxCollider bodyBox = root.GetComponent<BoxCollider>();
        bodyBox.size = new Vector3(span * 0.32f, h * 0.55f, len * 0.96f);
        bodyBox.center = new Vector3(0f, mb.center.y - h * 0.17f, mb.center.z);
        BoxCollider wingBox = root.AddComponent<BoxCollider>();
        wingBox.size = new Vector3(span * 0.96f, h * 0.16f, len * 0.3f);
        wingBox.center = new Vector3(0f, mb.center.y - h * 0.22f, mb.center.z - len * 0.12f);
        ai.DisableCollidersOnDeath = new Collider[] { bodyBox, wingBox };
        Transform gun = root.transform.Find("Gun");
        if (gun != null) { gun.localPosition = new Vector3(span * 0.1f, mb.center.y - h * 0.07f, len * 0.22f); }
        Transform lpL = root.transform.Find("MissileLauncher/LaunchPoint_L");
        Transform lpR = root.transform.Find("MissileLauncher/LaunchPoint_R");
        if (lpL != null) { lpL.localPosition = new Vector3(-span * 0.25f, mb.center.y - h * 0.3f, -len * 0.05f); }
        if (lpR != null) { lpR.localPosition = new Vector3(span * 0.25f, mb.center.y - h * 0.3f, -len * 0.05f); }

        // 락온 마커: 이름을 바꿔 SAV 애니메이터(TargetExplode — AAMTarget를 켜고 끈다)가 건드리지 않게 — ACO_Ace8294가 위장 · 격추에 맞춰 켜고 끈다
        Transform marker = root.transform.Find("AAMTarget");
        GameObject markerGo = null;
        if (marker != null)
        {
            marker.name = "AceLockMarker";
            SphereCollider mc = marker.GetComponent<SphereCollider>();
            if (mc != null) { mc.radius = 6f; }
            markerGo = marker.gameObject;
        }

        CopyAceFlareStyle(ai, new Vector3(0f, mb.center.y - h * 0.2f, -len * 0.42f));

        // ECM: 적 재머(반경 4km · 락온 0.5배 — 기본값), 위장 동안 꺼 둔다
        var ecmGo = new GameObject("ECM");
        ecmGo.transform.SetParent(root.transform, false);
        ACO_EnemyJammer jammer = ecmGo.AddUdonSharpComponent<ACO_EnemyJammer>();
        jammer.Health = health;

        var aceGo = new GameObject("ACO_Ace8294");
        aceGo.transform.SetParent(root.transform, false);
        ACO_Ace8294 ace = aceGo.AddUdonSharpComponent<ACO_Ace8294>();
        ace.AI = ai;
        ace.TargetHealth = health;
        ace.LockMarker = markerGo;
        ace.Ecm = ecmGo;
        ai.Ace = ace;

        ACO_AceWreck.Build(root, Prefab8294);   // 격추 추락(6-145)
        GameObject saved = SaveAndCleanup(root, $"{PrefabDir}/{Prefab8294}.prefab");
        ACO_EngineSounds.EnsureOnPrefab(saved);
        return saved;
    }

    /// FBX 메시를 기수 +Z · 가운데 원점 · 전장 19.43m로 구운 메시(Folder8294 — gitignore). FBX가 없으면 이미 구운 메시(없으면 null).
    /// 노드 변환(X축 기수 · 비균일 배율)을 정점에 넣고, 법선은 역전치로 돌린다.
    private static Mesh Load8294Mesh()
    {
        Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(Mesh8294);
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx8294);
        MeshFilter mf = fbx != null ? fbx.GetComponentInChildren<MeshFilter>(true) : null;
        if (mf == null || mf.sharedMesh == null) { return saved; }
        Mesh src = mf.sharedMesh;
        Matrix4x4 m = Matrix4x4.Rotate(Quaternion.Euler(0f, -90f, 0f)) * mf.transform.localToWorldMatrix;   // FBX는 +X가 기수 → +Z로
        Matrix4x4 nm = m.inverse.transpose;
        Vector3[] v = src.vertices;
        Vector3[] n = src.normals;
        var outV = new Vector3[v.Length];
        var outN = new Vector3[v.Length];
        Bounds b = new Bounds(m.MultiplyPoint3x4(v[0]), Vector3.zero);
        for (int i = 0; i < v.Length; i++)
        {
            outV[i] = m.MultiplyPoint3x4(v[i]);
            b.Encapsulate(outV[i]);
            outN[i] = i < n.Length ? nm.MultiplyVector(n[i]).normalized : Vector3.up;
        }
        float scale = b.size.z > 0.001f ? Length8294 / b.size.z : 1f;
        for (int i = 0; i < outV.Length; i++) { outV[i] = (outV[i] - b.center) * scale; }

        Mesh mesh = saved != null ? saved : new Mesh();
        mesh.Clear();
        mesh.name = "ACO_8294_Body";
        mesh.indexFormat = src.indexFormat;
        mesh.vertices = outV;
        mesh.normals = outN;
        mesh.uv = src.uv;
        mesh.subMeshCount = src.subMeshCount;
        for (int s = 0; s < src.subMeshCount; s++) { mesh.SetTriangles(src.GetTriangles(s), s); }
        mesh.RecalculateBounds();
        if (saved == null) { AssetDatabase.CreateAsset(mesh, Mesh8294); }
        else { EditorUtility.SetDirty(mesh); }
        return mesh;
    }

    /// 몸체 재질(Folder8294 — gitignore, FBX 텍스처 그대로). 값은 언제나 이 함수가 정한다.
    private static Material Body8294Material()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(Mat8294);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard")) { name = "ACO_8294_Body" };
            AssetDatabase.CreateAsset(m, Mat8294);
        }
        m.color = Color.white;
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex8294));
        m.SetFloat("_Metallic", 0.2f);
        m.SetFloat("_Glossiness", 0.5f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
