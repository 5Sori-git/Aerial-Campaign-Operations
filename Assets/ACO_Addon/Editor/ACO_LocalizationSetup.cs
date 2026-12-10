using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ACO;

/// 패널 번역(6-166) 편집기 쪽: 문장 표(Localization/ACO_Strings.tsv) 읽기, 씬의 번역 장치(ACO_Localization) 만들기 · 표 넣기,
/// 패널 글꼴(LiberationSans)에 한글 · 일본어 보조 글꼴 붙이기. 생성기는 English(키)로 라벨 기본 글자를 얻고 라벨 이름을 키로 짓는다.
public static class ACO_LocalizationSetup
{
    public const string TablePath = "Assets/ACO_Addon/Localization/ACO_Strings.tsv";
    public const string PanelFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

    public class Table
    {
        public readonly List<string> Keys = new List<string>();
        public readonly List<string> Ko = new List<string>();
        public readonly List<string> En = new List<string>();
        public readonly List<string> Ja = new List<string>();
        public readonly List<string> Zht = new List<string>();   // 번체 중국어(6-477)
        public readonly List<string> Zhs = new List<string>();   // 간체 중국어(6-478)
        public readonly Dictionary<string, int> Index = new Dictionary<string, int>();
    }

    private static Table _cache;
    private static System.DateTime _cacheTime;

    /// 표를 읽는다(줄: 키 \t 한국어 \t 영어 \t 일본어 \t 번체 중국어, # 주석, 첫 줄 머리). 칸 안의 \n은 줄바꿈. 없는 칸은 빈칸(게임에서는 영어).
    public static Table Load()
    {
        if (!File.Exists(TablePath)) { return new Table(); }
        System.DateTime t = File.GetLastWriteTimeUtc(TablePath);
        if (_cache != null && t == _cacheTime) { return _cache; }
        var table = new Table();
        string[] lines = File.ReadAllText(TablePath, Encoding.UTF8).Replace("\r\n", "\n").Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Length == 0 || line.StartsWith("#")) { continue; }
            string[] c = line.Split('\t');
            string key = c[0].Trim();
            if (key.Length == 0) { continue; }
            if (table.Index.ContainsKey(key)) { Debug.LogWarning($"[ACO] 번역 표에 같은 키가 두 번 있습니다: {key} ({TablePath} {i + 1}줄) — 앞의 것을 씁니다."); continue; }
            table.Index[key] = table.Keys.Count;
            table.Keys.Add(key);
            table.Ko.Add(Cell(c, 1));
            table.En.Add(Cell(c, 2));
            table.Ja.Add(Cell(c, 3));
            table.Zht.Add(Cell(c, 4));
            table.Zhs.Add(Cell(c, 5));
        }
        _cache = table;
        _cacheTime = t;
        return table;
    }

    private static string Cell(string[] c, int i)
    {
        return i < c.Length ? c[i].Replace("\\n", "\n") : "";
    }

    /// 생성기용: 키의 영어 문장(표에 없으면 경고하고 키).
    public static string English(string key)
    {
        Table t = Load();
        if (t.Index.TryGetValue(key, out int i) && !string.IsNullOrEmpty(t.En[i])) { return t.En[i]; }
        Debug.LogWarning($"[ACO] 번역 표에 키가 없습니다: {key} — {TablePath}에 더하세요.");
        return key;
    }

    public static ACO_Localization FindManager()
    {
        foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            ACO_Localization l = r.GetComponentInChildren<ACO_Localization>(true);
            if (l != null) { return l; }
        }
        return null;
    }

    /// 씬의 번역 장치가 표와 같은가.
    public static bool ManagerUpToDate(ACO_Localization m)
    {
        if (m == null) { return false; }
        Table t = Load();
        return Same(m.Keys, t.Keys) && Same(m.Ko, t.Ko) && Same(m.En, t.En) && Same(m.Ja, t.Ja) && Same(m.Zht, t.Zht) && Same(m.Zhs, t.Zhs);
    }

    private static bool Same(string[] a, List<string> b)
    {
        if (a == null) { return b.Count == 0; }
        if (a.Length != b.Count) { return false; }
        for (int i = 0; i < a.Length; i++) { if (a[i] != b[i]) { return false; } }
        return true;
    }

    /// 번역 장치가 없으면 씬 맨 위에 만들고, 표를 넣는다.
    public static void ApplyTable()
    {
        ACO_Localization m = FindManager();
        if (m == null)
        {
            var go = new GameObject("ACO_Localization");
            m = go.AddUdonSharpComponent<ACO_Localization>();
            Undo.RegisterCreatedObjectUndo(go, "ACO localization");
            Debug.Log("[ACO] 번역 장치(ACO_Localization)를 씬에 만들었습니다 — Bake가 라벨과 패널 스크립트를 연결합니다.", go);
        }
        Table t = Load();
        m.Keys = t.Keys.ToArray();
        m.Ko = t.Ko.ToArray();
        m.En = t.En.ToArray();
        m.Ja = t.Ja.ToArray();
        m.Zht = t.Zht.ToArray();
        m.Zhs = t.Zhs.ToArray();
        EditorUtility.SetDirty(m);
        PrefabUtility.RecordPrefabInstancePropertyModifications(m);
        EditorSceneManager.MarkSceneDirty(m.gameObject.scene);
        Debug.Log($"[ACO] 번역 표 {t.Keys.Count}줄을 넣었습니다({TablePath}). 라벨 연결은 Bake가 합니다.", m);
    }

    /// 무전 자막(6-175): 씬 · 프리팹의 무전 대사 중 번역 표(radio.*의 영어 칸)에 없는 줄. 발사 코드(LaunchTexts) · 셰이드 응답(LineReply)은 번역하지 않으니 뺀다.
    /// 대사 칸: 무전기(ACO_Chatter) · 페이즈 모듈 · 에이스 · 지원 호출 스크립트의 Line* · *Text(s) · Awacs* 문자열(배열 포함).
    public static List<string> MissingRadioLines()
    {
        Table t = Load();
        var known = new HashSet<string>();
        for (int i = 0; i < t.Keys.Count; i++)
        {
            if (t.Keys[i].StartsWith("radio.") && !string.IsNullOrEmpty(t.En[i])) { known.Add(t.En[i].Trim()); }
        }
        var objs = new List<MonoBehaviour>();
        foreach (GameObject r in SceneManager.GetActiveScene().GetRootGameObjects()) { objs.AddRange(r.GetComponentsInChildren<MonoBehaviour>(true)); }
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/ACO_Addon/Prefabs" }))
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (go != null) { objs.AddRange(go.GetComponentsInChildren<MonoBehaviour>(true)); }
        }
        var missing = new List<string>();
        var seen = new HashSet<string>();
        foreach (MonoBehaviour mb in objs)
        {
            if (mb == null) { continue; }
            System.Type ty = mb.GetType();
            bool radio = ty == typeof(ACO_Chatter) || typeof(ACO_PhaseModule).IsAssignableFrom(ty) || typeof(ACO_AceBase).IsAssignableFrom(ty) || ty == typeof(ACO_SupportManager)
                || ty == typeof(ACO_CicConsole) || ty == typeof(ACO_CicStrike);   // CIC 도구 무전(6-282)
            if (!radio) { continue; }
            foreach (System.Reflection.FieldInfo f in ty.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                string fn = f.Name;
                if (fn == "LaunchTexts" || fn == "LineReply" || fn == "PhaseName" || fn == "Description" || fn == "FailText" || fn == "LaunchFormat") { continue; }
                if (!(fn.StartsWith("Line") || fn.EndsWith("Text") || fn.EndsWith("Texts") || fn.StartsWith("Awacs"))) { continue; }
                object v = f.GetValue(mb);
                if (v is string s) { CheckRadio(s, known, seen, missing); }
                else if (v is string[] arr) { foreach (string s2 in arr) { CheckRadio(s2, known, seen, missing); } }
            }
        }
        return missing;
    }

    private static void CheckRadio(string s, HashSet<string> known, HashSet<string> seen, List<string> missing)
    {
        if (string.IsNullOrEmpty(s)) { return; }
        s = s.Trim();
        if (s.Length < 2 || !seen.Add(s) || known.Contains(s)) { return; }
        missing.Add(s);
    }

    /// 번역 없는 무전 대사를 콘솔에 모두 적는다(Setup Check [고치기] — 표에 줄을 더하는 건 사람이 한다).
    public static void LogMissingRadioLines()
    {
        List<string> m = MissingRadioLines();
        var sb = new StringBuilder();
        sb.AppendLine($"[ACO] 번역 없는 무전 대사 {m.Count}줄 — {TablePath}에 radio.* 줄로 더하세요(영어 칸 = 아래 글자 그대로, 줄바꿈은 \\n):");
        foreach (string s in m) { sb.AppendLine(s.Replace("\n", "\\n")); }
        Debug.Log(sb.ToString());
    }

    /// 패널 글꼴(LiberationSans)의 보조 글꼴에 Pretendard(한글, 그 뒤에 일본어 보조가 붙어 있다)가 있는가.
    public static bool PanelFallbackReady()
    {
        TMP_FontAsset lib = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PanelFontPath);
        TMP_FontAsset kr = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ACO_HUDBuilder.TutorialFontPath);
        return lib != null && kr != null && lib.fallbackFontAssetTable != null && lib.fallbackFontAssetTable.Contains(kr);
    }

    /// LiberationSans에 Pretendard 보조 글꼴을 붙인다(영어 모양은 그대로, 한글 · 가나 · 한자만 Pretendard로).
    public static void EnsurePanelFallback()
    {
        if (!ACO_HUDBuilder.PanelFontsReady()) { ACO_HUDBuilder.EnsureTutorialFonts(); }
        TMP_FontAsset lib = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(PanelFontPath);
        TMP_FontAsset kr = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ACO_HUDBuilder.TutorialFontPath);
        if (lib == null || kr == null) { Debug.LogError("[ACO] 패널 글꼴 또는 Pretendard 글꼴을 찾지 못했습니다."); return; }
        if (lib.fallbackFontAssetTable == null) { lib.fallbackFontAssetTable = new List<TMP_FontAsset>(); }
        if (!lib.fallbackFontAssetTable.Contains(kr)) { lib.fallbackFontAssetTable.Add(kr); }
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        Debug.Log("[ACO] 패널 글꼴(LiberationSans)에 Pretendard(한글 + 일본어 보조)를 보조 글꼴로 붙였습니다.", lib);
    }

    // ───────────── 중국어 검사(6-477 번체 · 6-478 간체) ─────────────

    /// 번역 표 · 튜토리얼 · 업데이트 노트의 번체 칸 검사: 빈칸 수, {0} · 태그 수가 영어와 다른 줄, 패널 글꼴(Pretendard · JP · Noto Sans TC · SC) 어디에도 없는 글자.
    [MenuItem("ACO/Check Traditional Chinese")]
    public static void CheckTraditionalChinese() { CheckChinese(3, "번체"); }

    /// 간체 칸 검사(6-478) — 번체와 같은 항목.
    [MenuItem("ACO/Check Simplified Chinese")]
    public static void CheckSimplifiedChinese() { CheckChinese(4, "간체"); }

    /// lang: 3 번체 · 4 간체(ACO_Localization.LANG_*).
    private static void CheckChinese(int lang, string name)
    {
        var rows = new List<KeyValuePair<string, KeyValuePair<string, string>>>();   // 키 → (영어, 그 언어)
        Table t = Load();
        List<string> col = lang == 3 ? t.Zht : t.Zhs;
        for (int i = 0; i < t.Keys.Count; i++) { rows.Add(new KeyValuePair<string, KeyValuePair<string, string>>(t.Keys[i], new KeyValuePair<string, string>(t.En[i], col[i]))); }
        foreach (string[] r in ACO_HUDBuilder.TutorialRows(lang)) { rows.Add(new KeyValuePair<string, KeyValuePair<string, string>>(r[0], new KeyValuePair<string, string>(r[1], r[2]))); }

        var text = new StringBuilder();
        int empty = 0, total = 0;
        var issues = new List<string>();
        foreach (var row in rows)
        {
            string en = row.Value.Key, zh = row.Value.Value;
            if (string.IsNullOrEmpty(en)) { continue; }
            total++;
            if (string.IsNullOrEmpty(zh)) { empty++; continue; }
            text.Append(zh);
            foreach (string p in new[] { "{0}", "{1}", "{2}", "<", "\n" })
            {
                if (Count(en, p) != Count(zh, p)) { issues.Add($"{row.Key}: '{(p == "\n" ? "\\n" : p)}' 영어 {Count(en, p)}개 · {name} {Count(zh, p)}개"); }
            }
        }
        string notes = ACO_HUDBuilder.UpdatesPaths.Length > lang && File.Exists(ACO_HUDBuilder.UpdatesPaths[lang]) ? File.ReadAllText(ACO_HUDBuilder.UpdatesPaths[lang], Encoding.UTF8) : "";
        text.Append(notes);

        string missing = MissingGlyphs(text.ToString());
        Debug.Log($"[ACO] {name} 검사: 번역할 줄 {total}개 중 빈칸 {empty}개(게임에서는 영어), 자리표시 · 태그 · 줄바꿈이 다른 줄 {issues.Count}개, 글꼴에 없는 글자 {missing.Length}개"
            + (missing.Length > 0 ? $" — {missing}" : "") + (notes.Length > 0 ? $", 업데이트 노트 {name} 파일 있음" : $", 업데이트 노트 {name} 파일 없음(영어판)") + ".");
        for (int i = 0; i < issues.Count && i < 40; i++) { Debug.LogWarning($"[ACO] {name} 검사: " + issues[i]); }
    }

    private static int Count(string s, string p)
    {
        int n = 0;
        for (int i = s.IndexOf(p, System.StringComparison.Ordinal); i >= 0; i = s.IndexOf(p, i + p.Length, System.StringComparison.Ordinal)) { n++; }
        return n;
    }

    /// 패널 글꼴(TTF 원본) 어디에도 없는 글자(겹치지 않게, 공백 · 제어 문자 빼고).
    public static string MissingGlyphs(string s)
    {
        var need = new HashSet<int>();
        for (int i = 0; i < s.Length; i++)
        {
            int cp = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? char.ConvertToUtf32(s[i], s[++i]) : s[i];
            if (cp <= 0x20 || cp == 0x3000 || (cp >= 0x7F && cp <= 0xA0)) { continue; }
            need.Add(cp);
        }
        UnityEngine.TextCore.LowLevel.FontEngine.InitializeFontEngine();
        foreach (string path in new[] { ACO_HUDBuilder.TutorialFontSource, ACO_HUDBuilder.TutorialJpFontSource, ACO_HUDBuilder.TutorialTcFontSource, ACO_HUDBuilder.TutorialScFontSource })
        {
            Font f = AssetDatabase.LoadAssetAtPath<Font>(path);
            if (f == null || UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(f) != UnityEngine.TextCore.LowLevel.FontEngineError.Success) { Debug.LogWarning($"[ACO] 번체 검사: 글꼴을 열지 못했습니다 — {path}"); continue; }
            need.RemoveWhere(cp => UnityEngine.TextCore.LowLevel.FontEngine.TryGetGlyphIndex((uint)cp, out uint gi) && gi != 0);
        }
        var sb = new StringBuilder();
        foreach (int cp in need) { sb.Append(char.ConvertFromUtf32(cp)); }
        return sb.ToString();
    }
}
