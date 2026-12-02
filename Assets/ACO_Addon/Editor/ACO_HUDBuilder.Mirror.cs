using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ACO;

/// 선원실 투명 거울(6-352, 프리팹 ACO_CrewMirror): 북쪽(문쪽) 벽 전체 폭 6.1 × 2.0m. 플레이어만 비치고 배경은 비어 있다(거울 카메라가 투명 색으로 지우고
/// 셰이더 ACO/MirrorTransparent가 알파로 그린다). 버튼: 켜기/끄기 + 불투명도 − / +(20% 단위) — 로컬.
/// 앞면 = 루트 +Z(방 쪽). 버튼 판은 서쪽(방에서 보면 왼쪽) 사물함과 문 사이. Setup Check가 선원실 북쪽 벽 TV 앞에 대략 놓는다 — 자리는 씬에서 맞춘다.
public partial class ACO_HUDBuilder
{
    public const string CrewMirrorPrefabName = "ACO_CrewMirror";
    public const float CrewMirrorW = 6.1f, CrewMirrorH = 2.0f;
    private const string MirrorShaderName = "ACO/MirrorTransparent";
    private const string MirrorMaterialPath = "Assets/ACO_Addon/Generated/ACO_MirrorTransparent.mat";
    private const float MirrorPanelW = 360f;

    /// 비추는 레이어: Player(9) · MirrorReflection(18 — 내 아바타의 거울용 사본). 배경(함내)은 비추지 않는다.
    public const int MirrorPlayerLayers = (1 << 9) | (1 << 18);
    private const int MirrorClearSolidColor = 2;   // VRC.SDK3.Components.MirrorClearFlags.SolidColor

    public static void CreateCrewMirrorPrefab()
    {
        EnsureFolder("Assets/ACO_Addon", "Prefabs");
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (font == null) { Debug.LogError($"[ACO] TMP 폰트를 찾지 못했습니다: {FontPath}"); return; }
        Material mat = MirrorMaterial();
        if (mat == null) { return; }

        GameObject root = new GameObject(CrewMirrorPrefabName);
        ACO_MirrorToggle tog = root.AddUdonSharpComponent<ACO_MirrorToggle>();
        tog.Mirror = MakeMirror(root.transform, "Mirror", mat);

        // 버튼 판: 서쪽(루트 +X 쪽 — 방에서 보면 왼쪽) 사물함과 문 사이(레이아웃 x ≈ 15.3), 거울 1cm 앞. 끝까지 가면 사물함에 묻힌다
        GameObject panel = new GameObject("Controls");
        panel.transform.SetParent(root.transform, false);
        panel.transform.localPosition = new Vector3(2.0f, -0.15f, 0.01f);
        RectTransform canvas = MakeUiPanel(panel.transform, MirrorPanelW, 190f);
        Image toggle = MakeUiButton(canvas, "Btn_Toggle", new Vector2(0f, 45f), new Vector2(MirrorPanelW - 8f, 80f), font, "MIRROR ON / OFF", 30f);
        TextMeshProUGUI tl = toggle.GetComponentInChildren<TextMeshProUGUI>(true);
        if (tl != null) { tl.name = "mirror.toggle"; }   // Bake 번역이 이름(키)으로 찾는다
        WireEvent(toggle.GetComponent<Button>(), tog, "Toggle");
        Image down = MakeUiButton(canvas, "Btn_OpacityDown", new Vector2(-135f, -50f), new Vector2(82f, 80f), font, "-", 44f);
        WireEvent(down.GetComponent<Button>(), tog, "OpacityDown");
        Image up = MakeUiButton(canvas, "Btn_OpacityUp", new Vector2(135f, -50f), new Vector2(82f, 80f), font, "+", 44f);
        WireEvent(up.GetComponent<Button>(), tog, "OpacityUp");
        TextMeshProUGUI op = MakeUiText(canvas, "OpacityText", new Vector2(0f, -50f), new Vector2(180f, 80f), 28f, font, "OPACITY 100%");
        op.enableAutoSizing = true;
        op.fontSizeMax = 28f;
        op.fontSizeMin = 18f;
        op.raycastTarget = false;
        tog.ToggleButton = toggle;
        tog.OpacityText = op;
        tog.OnColor = ButtonGreen;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{CrewMirrorPrefabName}.prefab");
        ACO_PrefabVersions.Stamp(CrewMirrorPrefabName);
        ACO_PrefabBuilder.DestroyAfterSetup(root);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ACO] 선원실 거울 프리팹 생성 완료: {AssetDatabase.GetAssetPath(prefab)} — Setup Check가 선원실 북쪽 벽에 놓는다(자리는 씬에서 맞춘다).");
    }

    /// 투명 거울 재질(Generated/ACO_MirrorTransparent.mat — 셰이더 ACO/MirrorTransparent). 없으면 만든다.
    private static Material MirrorMaterial()
    {
        Shader sh = Shader.Find(MirrorShaderName);
        if (sh == null) { Debug.LogError($"[ACO] 셰이더를 찾지 못했습니다: {MirrorShaderName}"); return null; }
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MirrorMaterialPath);
        if (mat == null)
        {
            EnsureFolder("Assets/ACO_Addon", "Generated");
            mat = new Material(sh) { name = "ACO_MirrorTransparent" };
            AssetDatabase.CreateAsset(mat, MirrorMaterialPath);
        }
        else if (mat.shader != sh) { mat.shader = sh; EditorUtility.SetDirty(mat); }
        return mat;
    }

    /// 거울: Quad(콜라이더 없음, 보이는 면 = 루트 +Z 쪽) + VRCMirrorReflection(플레이어만, 투명 색으로 지움). 처음엔 꺼 둔다.
    private static GameObject MakeMirror(Transform parent, string name, Material mat)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false);
        q.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // Quad는 -Z 쪽에서 보인다 → 루트 +Z(방)를 보게
        q.transform.localScale = new Vector3(CrewMirrorW, CrewMirrorH, 1f);
        MeshRenderer mr = q.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        var mirror = q.AddComponent<VRC.SDK3.Components.VRCMirrorReflection>();
        var so = new SerializedObject(mirror);
        SerializedProperty layers = so.FindProperty("m_ReflectLayers");
        SerializedProperty clear = so.FindProperty("cameraClearFlags");
        SerializedProperty color = so.FindProperty("customClearColor");
        if (layers != null) { layers.intValue = MirrorPlayerLayers; }
        if (clear != null) { clear.intValue = MirrorClearSolidColor; }
        if (color != null) { color.colorValue = new Color(0f, 0f, 0f, 0f); }
        // 거울은 이 셰이더로 재질을 새로 만든다(비우면 SDK 기본 FX/MirrorReflection — 불투명)
        // 컴포넌트가 붙는 순간 재질 셰이더를 SDK 기본으로 되돌리므로, 셰이더는 이름으로 찾아 넣고 재질도 다시 맞춘다
        Shader transparent = Shader.Find(MirrorShaderName);
        SerializedProperty shader = so.FindProperty("customShader");
        if (shader != null) { shader.objectReferenceValue = transparent; }
        so.ApplyModifiedPropertiesWithoutUndo();
        if (transparent != null && mat.shader != transparent) { mat.shader = transparent; EditorUtility.SetDirty(mat); }
        if (layers == null || clear == null || color == null) { Debug.LogWarning("[ACO] 거울 설정(비추는 레이어 · 지우기 · 지우기 색)을 일부 찾지 못했습니다 — 거울 컴포넌트에서 직접 맞추세요.", q); }
        q.SetActive(false);
        return q;
    }
}
