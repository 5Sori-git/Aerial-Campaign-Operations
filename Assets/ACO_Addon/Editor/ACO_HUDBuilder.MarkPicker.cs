using System.Collections.Generic;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ACO;

/// 기체 표시 설정(6-368): 수직 꼬리 끝 헐넘버 판 + 데칼 스튜디오 [표시] 탭(자리 켜기 · 색).
public partial class ACO_HUDBuilder
{
    // ───────────── 수직 꼬리 끝 헐넘버 ─────────────

    /// 꼬리 헐넘버 판 이름(ACO_Marks/Marks 아래 — 꼬리는 움직이지 않는다).
    private static readonly string[] FinMarkNames = { "Fin_L", "Fin_R" };
    // 기체 기준점(SaccEntity) 좌표: 꼬리 바깥면 꼭대기 바로 아래(시위 가운데) — 사용자 "헐넘버는 수직 꼬리 날개 끝" →
    // 2026-11-25 "헐넘버 크기를 키우고 끝단 안에 들어가게 늘려서 통일 · 거의 위에 딱 붙이고 여유를 약간만": 판 1.3배, 글자 2.13 ~ 2.29m(꼬리 끝 2.35m 아래 6cm),
    // 도장 끝단(ACO_PaintPatterns.cginc ACO_FIN_CAP_Z 2.08m)이 글자를 감싼다. 크기가 다른 예전 판은 EnsureFinMarks가 다시 맞춘다.
    private static readonly Vector3 FinMarkCenter = new Vector3(1.95f, 4.78f, -6.10f);
    private static readonly Vector3 FinMarkNormal = new Vector3(0.95f, -0.31f, 0f);
    private static readonly Vector2 FinMarkSize = new Vector2(0.80f, 0.32f);
    private const float FinMarkFontMax = 2.9f;
    private const float FinMarkFontMin = 1f;

    /// 기체(또는 샘플)의 꼬리 헐넘버 판을 갖추고 FinTexts를 잇는다. 판은 꼬리 표면을 재서 붙인다. 바꿨으면 true.
    public static bool EnsureFinMarks(Transform vehicle, ACO_VehicleMarks marks)
    {
        if (vehicle == null || marks == null) { return false; }
        Transform group = marks.transform.Find("Marks");
        if (group == null) { return false; }
        TMP_FontAsset font = EnsureMarkFont();
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MarkMaterialPath);
        if (font == null || material == null) { return false; }
        bool changed = false;
        var list = new List<TextMeshPro>();
        List<Vector3> tris = null;
        for (int i = 0; i < 2; i++)
        {
            Transform t = group.Find(FinMarkNames[i]);
            TextMeshPro tmp = t != null ? t.GetComponent<TextMeshPro>() : null;
            if (tmp == null || FinMarkOutdated(tmp))
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 c = new Vector3(FinMarkCenter.x * side, FinMarkCenter.y, FinMarkCenter.z);
                Vector3 n = new Vector3(FinMarkNormal.x * side, FinMarkNormal.y, FinMarkNormal.z).normalized;
                // 표면을 잰다(기체 기준점 좌표의 삼각형 — 라운델 판과 같은 방법)
                if (tris == null) { tris = ACO_RoundelBuilder.SurfaceTriangles(vehicle, group); }
                var near = new List<int>();
                for (int k = 0; k < tris.Count; k += 3)
                {
                    Vector3 m = (tris[k] + tris[k + 1] + tris[k + 2]) / 3f;
                    if ((m - c).sqrMagnitude < 4f) { near.Add(k); }
                }
                Vector3 hit, hn;
                if (ACO_RoundelBuilder.Ray(tris, near, c + n * 1.5f, -n, 3f, out hit, out hn)) { c = hit; n = hn; }
                else { Debug.LogWarning($"[ACO] 꼬리 헐넘버: '{vehicle.name}' 꼬리 표면을 찾지 못해 어림 자리에 둡니다."); }
                bool made = tmp == null;
                if (made) { tmp = MakeMark(group, FinMarkNames[i], Vector3.zero, 0f, FinMarkSize, FinMarkFontMax, font, material); }
                else { Undo.RecordObject(tmp.rectTransform, "ACO fin mark"); Undo.RecordObject(tmp, "ACO fin mark"); tmp.rectTransform.sizeDelta = FinMarkSize; }   // 예전 크기 판: 자리 · 크기만 다시
                Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
                tmp.rectTransform.localRotation = Quaternion.LookRotation(-n, up);   // 글자 앞면(-Z) = 바깥
                tmp.rectTransform.anchoredPosition3D = c + n * 0.02f;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMax = FinMarkFontMax;
                tmp.fontSizeMin = FinMarkFontMin;
                if (made)
                {
                    TextMeshPro hull = marks.HullTexts != null && marks.HullTexts.Length > 0 ? marks.HullTexts[0] : null;
                    if (hull != null) { tmp.color = hull.color; }
                    tmp.gameObject.SetActive(false);   // 새 자리는 기본 꺼짐 — 실행 중에 조종사 설정대로 켠다
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(tmp.rectTransform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(tmp);
                EditorUtility.SetDirty(tmp);
                changed = true;
            }
            list.Add(tmp);
        }
        // 다른 형식 판(F-35B 6-376 · F-14 6-448 — 예전엔 F-14 판을 버려 Bake 뒤 격납고 미리보기 꼬리 헐넘버가 빈 글자로 남았다)은 남긴다
        if (marks.FinTexts != null) { foreach (TextMeshPro x in marks.FinTexts) { if (x != null && (x.name.EndsWith(ACO_F35BMarks.Suffix) || x.name.EndsWith(ACO_F14Marks.Suffix))) { list.Add(x); } } }
        bool same = marks.FinTexts != null && marks.FinTexts.Length == list.Count;
        for (int i = 0; same && i < list.Count; i++) { same = marks.FinTexts[i] == list[i]; }
        if (!same)
        {
            marks.FinTexts = list.ToArray();
            EditorUtility.SetDirty(marks);
            changed = true;
        }
        return changed;
    }

    /// 판 크기 · 글자 크기가 지금 값과 다른가(예전 판 — 자리를 다시 잰다).
    private static bool FinMarkOutdated(TextMeshPro tmp)
    {
        return (tmp.rectTransform.sizeDelta - FinMarkSize).sqrMagnitude > 1e-6f || Mathf.Abs(tmp.fontSizeMax - FinMarkFontMax) > 1e-4f;
    }

    /// 플레이어 기체 프리팹 · 격납고 샘플에 꼬리 헐넘버 판이 없거나 예전 크기인가(Setup Check).
    public static bool FinMarksMissing()
    {
        foreach (ACO_VehicleMarks m in Object.FindObjectsOfType<ACO_VehicleMarks>(true))
        {
            if (m.FinTexts == null || m.FinTexts.Length < 2 || m.FinTexts[0] == null || m.FinTexts[1] == null) { return true; }
            if (FinMarkOutdated(m.FinTexts[0]) || FinMarkOutdated(m.FinTexts[1])) { return true; }
        }
        return false;
    }

    // ───────────── 데칼 스튜디오 [표시] 탭 ─────────────

    /// 이름 입력 줄: 글자(번역) · 입력 칸(UI InputField — VRChat 키보드, 입력 끝 = 저장) · 설정 · 지우기.
    private static InputField MakeMarkNameRow(RectTransform page, TMP_FontAsset font, VRC.Udon.UdonBehaviour udon, string labelKey, float y, int maxLen, string placeholder, string submitEvent, string clearEvent)
    {
        Font legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (legacy == null) { legacy = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
        TextMeshProUGUI lbl = LocLabel(MakeUiText(page, "MarkNameLabel_" + submitEvent, new Vector2(80f, y), new Vector2(130f, 44f), 24f, font, ""), labelKey);
        lbl.alignment = TextAlignmentOptions.Left;
        lbl.color = new Color(0.49f, 0.78f, 0.56f, 1f);
        GameObject field = new GameObject("MarkInput_" + submitEvent, typeof(RectTransform));
        RectTransform fr = field.GetComponent<RectTransform>();
        fr.SetParent(page, false);
        fr.anchoredPosition = new Vector2(370f, y);
        fr.sizeDelta = new Vector2(300f, 50f);
        Image fbg = field.AddComponent<Image>();
        fbg.color = new Color(0.05f, 0.14f, 0.08f, 1f);
        InputField input = field.AddComponent<InputField>();
        input.characterLimit = maxLen;
        // 키보드 이동(Navigation) 끔 — Automatic이면 입력을 마친 칸이 선택된 채 남아 WASD(UI 이동)로 옆 칸이 선택되고 켜져 걷는 키가 글자로 들어갔다(사용자 "헐넘버에 wasdwds")
        input.navigation = new Navigation { mode = Navigation.Mode.None };
        input.lineType = InputField.LineType.SingleLine;
        Text txt = NewLegacyText(fr, "Text", legacy, "", new Color(0.35f, 1f, 0.45f, 1f));
        txt.fontSize = 30;
        Text ph = NewLegacyText(fr, "Placeholder", legacy, placeholder, new Color(0.35f, 0.55f, 0.4f, 1f));
        ph.fontSize = 30;
        ph.fontStyle = FontStyle.Italic;
        input.textComponent = txt;
        input.placeholder = ph;
        input.targetGraphic = fbg;
        Image set = LocButton(MakeUiButton(page, "Btn_" + submitEvent, new Vector2(590f, y), new Vector2(110f, 50f), font, "SET", 26f), "tac.set");
        Image clear = LocButton(MakeUiButton(page, "Btn_" + clearEvent, new Vector2(705f, y), new Vector2(100f, 50f), font, "CLEAR", 22f), "tac.clear");
        if (udon != null)
        {
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(input.onEndEdit, udon.SendCustomEvent, submitEvent);
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(set.GetComponent<Button>().onClick, udon.SendCustomEvent, submitEvent);
            UnityEditor.Events.UnityEventTools.AddStringPersistentListener(clear.GetComponent<Button>().onClick, udon.SendCustomEvent, clearEvent);
        }
        return input;
    }

    // 스위치: 번역 키 · 자리 비트 · 칸(열, 줄) — 글자 줄은 그룹 제목
    private static readonly string[] MarkToggleKeys =
    {
        "mark.pos.hullnose", "mark.pos.hullflap", "mark.pos.hullfin",
        "mark.pos.rndfuse", "mark.pos.rndfin", "mark.pos.rndwtl", "mark.pos.rndwtr", "mark.pos.rndwbl", "mark.pos.rndwbr",
        "mark.pos.callsign", "mark.pos.kills",
    };
    private static readonly int[] MarkToggleBits =
    {
        ACO_VehicleMarks.M_HULL_NOSE, ACO_VehicleMarks.M_HULL_FLAP, ACO_VehicleMarks.M_HULL_FIN,
        ACO_VehicleMarks.M_RND_FUSE, ACO_VehicleMarks.M_RND_FIN, ACO_VehicleMarks.M_RND_WTOP_L, ACO_VehicleMarks.M_RND_WTOP_R, ACO_VehicleMarks.M_RND_WBOT_L, ACO_VehicleMarks.M_RND_WBOT_R,
        ACO_VehicleMarks.M_CALLSIGN, ACO_VehicleMarks.M_KILLS,
    };
    // 칸 자리(x, y) — 판 좌표(1600 × 980)
    private static readonly Vector2[] MarkTogglePos =
    {
        new Vector2(-590f, 200f), new Vector2(-230f, 200f), new Vector2(-590f, 130f),
        new Vector2(-590f, 0f), new Vector2(-230f, 0f), new Vector2(-590f, -70f), new Vector2(-230f, -70f), new Vector2(-590f, -140f), new Vector2(-230f, -140f),
        new Vector2(-590f, -270f), new Vector2(-230f, -270f),
    };

    private static ACO_MarkPicker BuildMarkPage(Transform root, RectTransform page, TMP_FontAsset font, ACO_DecalStudio studio)
    {
        GameObject mgo = new GameObject("MarkPicker");
        mgo.transform.SetParent(root, false);
        ACO_MarkPicker picker = mgo.AddUdonSharpComponent<ACO_MarkPicker>();
        picker.Studio = studio;
        VRC.Udon.UdonBehaviour udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(picker);
        if (udon != null) { udon.SyncMethod = VRC.SDKBase.Networking.SyncType.None; }   // AddUdonSharpComponent는 Continuous로 붙는다
        Color dim = new Color(0.49f, 0.78f, 0.56f, 1f);
        Color green = new Color(0.35f, 1f, 0.45f, 1f);

        // 왼쪽: 자리 켜기
        MakeUiBox(page, "MarkLeftBack", new Vector2(-410f, -40f), new Vector2(760f, 700f), new Color(0.03f, 0.09f, 0.05f, 1f));
        string[] heads = { "mark.hdr.hull", "mark.hdr.roundel", "mark.hdr.other" };
        float[] headY = { 268f, 68f, -202f };
        for (int h = 0; h < heads.Length; h++)
        {
            TextMeshProUGUI ht = LocLabel(MakeUiText(page, "MarkHead_" + h, new Vector2(-480f, headY[h]), new Vector2(560f, 44f), 32f, font, ""), heads[h]);
            ht.alignment = TextAlignmentOptions.Left;
            ht.color = green;
        }
        int n = MarkToggleKeys.Length;
        var backs = new Image[n];
        var states = new TextMeshProUGUI[n];
        for (int i = 0; i < n; i++)
        {
            Image b = MakeUiButton(page, "Btn_Mark_" + i.ToString("00"), MarkTogglePos[i], new Vector2(340f, 60f), font, "", 26f);
            TextMeshProUGUI label = b.GetComponentInChildren<TextMeshProUGUI>(true);
            label.alignment = TextAlignmentOptions.Left;
            label.margin = new Vector4(18f, 0f, 90f, 0f);
            LocLabel(label, MarkToggleKeys[i]);
            TextMeshProUGUI st = MakeUiText(b.rectTransform, "State", new Vector2(120f, 0f), new Vector2(90f, 50f), 24f, font, "");
            st.alignment = TextAlignmentOptions.Right;
            st.color = new Color(0.85f, 1f, 0.88f, 1f);
            backs[i] = b;
            states[i] = st;
            if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(b.GetComponent<Button>().onClick, udon.SendCustomEvent, "T" + i.ToString("00")); }
        }
        picker.ToggleBacks = backs;
        picker.ToggleStates = states;
        picker.ToggleBits = (int[])MarkToggleBits.Clone();
        TextMeshProUGUI note = LocLabel(MakeUiText(page, "MarkNote", new Vector2(-410f, -350f), new Vector2(740f, 40f), 22f, font, ""), "mark.note.roundel");
        note.color = dim;

        // 오른쪽: 색(헐넘버 · 콜사인 · 킬마크 — 줄마다 팔레트 10칸)
        MakeUiBox(page, "MarkRightBack", new Vector2(380f, -40f), new Vector2(760f, 700f), new Color(0.03f, 0.09f, 0.05f, 1f));
        TextMeshProUGUI ch = LocLabel(MakeUiText(page, "MarkColorHead", new Vector2(320f, 272f), new Vector2(560f, 44f), 32f, font, ""), "mark.hdr.color");
        ch.alignment = TextAlignmentOptions.Left;
        ch.color = green;
        string[] rowKeys = { "mark.col.hullnose", "mark.col.hullflap", "mark.col.hullfin", "mark.pos.callsign", "mark.pos.kills" };
        string[] rowEvent = { "H", "W", "V", "N", "K" };
        float[] rowY = { 218f, 118f, 18f, -82f, -182f };
        int colors = ACO_VehicleMarks.COLOR_COUNT;
        var frames = new Image[rowKeys.Length * colors];
        for (int r = 0; r < rowKeys.Length; r++)
        {
            TextMeshProUGUI rl = LocLabel(MakeUiText(page, "MarkColorRow_" + r, new Vector2(320f, rowY[r] - 2f), new Vector2(560f, 34f), 24f, font, ""), rowKeys[r]);
            rl.alignment = TextAlignmentOptions.Left;
            rl.color = dim;
            for (int c = 0; c < colors; c++)
            {
                Vector2 pos = new Vector2(380f - (colors - 1) * 34f + c * 68f, rowY[r] - 50f);
                Image frame = MakeUiBox(page, "SwatchFrame_" + r + "_" + c, pos, new Vector2(62f, 62f), new Color(0f, 0f, 0f, 0.6f));
                Image sw = MakeUiButton(page, "Btn_Swatch_" + rowEvent[r] + c, pos, new Vector2(52f, 52f), font, "", 10f);
                sw.color = ACO_VehicleMarks.PaletteColor(c);
                Object.DestroyImmediate(sw.transform.Find("Label").gameObject);
                var cb = sw.GetComponent<Button>().colors;
                cb.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
                sw.GetComponent<Button>().colors = cb;
                if (udon != null) { UnityEditor.Events.UnityEventTools.AddStringPersistentListener(sw.GetComponent<Button>().onClick, udon.SendCustomEvent, rowEvent[r] + c); }
                frames[r * colors + c] = frame;
            }
        }
        picker.SwatchFrames = frames;
        // 콜사인 · 헐넘버 입력(기존 TAC 네임 패널과 같은 키 · 규칙 — ACO_TacName)
        picker.CallsignInput = MakeMarkNameRow(page, font, udon, "mark.pos.callsign", -300f, 12, "CALLSIGN", "SubmitCallsign", "ClearCallsign");
        picker.HullInput = MakeMarkNameRow(page, font, udon, "mark.hdr.hull", -357f, 6, "HULL NO.", "SubmitHull", "ClearHull");
        picker.MessageText = MakeUiText(page, "MarkMessage", new Vector2(0f, -428f), new Vector2(1500f, 40f), 24f, font, "");
        return picker;
    }
}
