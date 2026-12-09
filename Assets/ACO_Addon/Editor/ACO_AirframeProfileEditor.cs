using System.Collections.Generic;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using ACO;

/// 기체 형식 프로필 인스펙터(2026-11-29 사용자 "발사 지점 배열을 하나로 묶어"): 형식별 발사 지점(LaunchModules · LaunchStart · LaunchCount · LaunchPointsFlat —
/// U#에 배열 안 배열이 없어 펴서 저장한다)을 무장 모듈마다 상자 하나로 보여 준다. 모듈 칸 + 지점 목록([+ 지점 추가] · [X]), 시작 번호 · 개수는 고칠 때마다 다시 계산.
/// 나머지 필드는 기본 그대로. 게임 동작은 바뀌지 않는다(저장 배열 모양이 같다).
[CustomEditor(typeof(ACO_AirframeProfile))]
public class ACO_AirframeProfileEditor : Editor
{
    private static readonly string[] LaunchFields = { "LaunchModules", "LaunchStart", "LaunchCount", "LaunchPointsFlat", "LaunchVehicleForward" };
    private bool _showLaunch = true;

    private class Entry
    {
        public Object Module;
        public List<Object> Points = new List<Object>();
    }

    public override void OnInspectorGUI()
    {
        if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) { return; }
        serializedObject.Update();
        var exclude = new List<string> { "m_Script" };
        exclude.AddRange(LaunchFields);
        DrawPropertiesExcluding(serializedObject, exclude.ToArray());
        DrawLaunch();
        serializedObject.ApplyModifiedProperties();
    }

    private void DrawLaunch()
    {
        SerializedProperty mods = serializedObject.FindProperty("LaunchModules");
        SerializedProperty start = serializedObject.FindProperty("LaunchStart");
        SerializedProperty count = serializedObject.FindProperty("LaunchCount");
        SerializedProperty flat = serializedObject.FindProperty("LaunchPointsFlat");
        if (mods == null || start == null || count == null || flat == null) { return; }

        bool broken;
        List<Entry> list = Read(mods, start, count, flat, out broken);

        EditorGUILayout.Space(6f);
        _showLaunch = EditorGUILayout.Foldout(_showLaunch, $"형식별 발사 지점 — 모듈 {list.Count}개 · 지점 {flat.arraySize}개", true);
        if (!_showLaunch) { return; }
        EditorGUILayout.HelpBox("이 형식일 때 무장 모듈의 발사 지점을 바꿔 낀다(ACO_AirframeVariant). 지점은 무장 모형 아래에 두어야 문 · 레일과 같이 움직인다.\n"
            + "F-35B 프로필은 F-35B 설치 도구가 이 목록을 다시 만든다 — 다시 설치하면 손으로 고친 것이 덮어써진다. 씬이 아니라 E 프리팹에서 고친다.", MessageType.Info);
        if (broken)
        {
            EditorGUILayout.HelpBox("저장 배열 길이 · 번호가 서로 맞지 않습니다(예전 데이터). 아래 목록은 맞는 데까지만 읽은 것입니다 — 아무 칸이나 고치거나 [정리]를 누르면 이 모양으로 다시 씁니다.", MessageType.Warning);
            if (GUILayout.Button("정리(읽은 모양으로 다시 쓰기)")) { Write(list, mods, start, count, flat); return; }
        }

        bool changed = false;
        int removeModule = -1;
        for (int j = 0; j < list.Count; j++)
        {
            Entry e = list[j];
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{j}.", GUILayout.Width(22f));
                    EditorGUI.BeginChangeCheck();
                    Object m = EditorGUILayout.ObjectField(e.Module, typeof(ACO_DFUNC_Missile), true);
                    if (EditorGUI.EndChangeCheck()) { e.Module = m; changed = true; }
                    var missile = e.Module as ACO_DFUNC_Missile;
                    string info = missile != null ? $"슬롯 {missile.SlotCount} · 지점 {e.Points.Count}" : $"지점 {e.Points.Count}";
                    EditorGUILayout.LabelField(info, EditorStyles.miniLabel, GUILayout.Width(96f));
                    if (GUILayout.Button(new GUIContent("X", "이 모듈과 지점들을 목록에서 뺀다(지점 오브젝트는 지우지 않는다)"), GUILayout.Width(24f))) { removeModule = j; }
                }
                var mm = e.Module as ACO_DFUNC_Missile;
                if (mm != null && e.Points.Count > 0 && e.Points.Count < mm.SlotCount)
                {
                    EditorGUILayout.LabelField($"지점이 슬롯 수({mm.SlotCount})보다 적다 — 모자란 슬롯은 앞 지점을 돌려 쓴다", EditorStyles.miniLabel);
                }
                int removePoint = -1;
                for (int i = 0; i < e.Points.Count; i++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(26f);
                        EditorGUILayout.LabelField($"슬롯 {i}", GUILayout.Width(44f));
                        EditorGUI.BeginChangeCheck();
                        Object t = EditorGUILayout.ObjectField(e.Points[i], typeof(Transform), true);
                        if (EditorGUI.EndChangeCheck()) { e.Points[i] = t; changed = true; }
                        if (GUILayout.Button(new GUIContent("X", "이 지점을 목록에서 뺀다(오브젝트는 지우지 않는다)"), GUILayout.Width(24f))) { removePoint = i; }
                    }
                }
                if (removePoint >= 0) { e.Points.RemoveAt(removePoint); changed = true; }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(26f);
                    if (GUILayout.Button("+ 지점 추가")) { e.Points.Add(null); changed = true; }
                }
            }
        }
        if (removeModule >= 0) { list.RemoveAt(removeModule); changed = true; }
        if (GUILayout.Button("+ 모듈 추가")) { list.Add(new Entry()); changed = true; }
        EditorGUILayout.PropertyField(serializedObject.FindProperty("LaunchVehicleForward"));
        if (changed) { Write(list, mods, start, count, flat); }
    }

    /// 저장 배열 → 모듈별 목록. 번호가 범위를 벗어나거나 길이가 안 맞으면 맞는 데까지만 읽고 broken.
    private static List<Entry> Read(SerializedProperty mods, SerializedProperty start, SerializedProperty count, SerializedProperty flat, out bool broken)
    {
        var list = new List<Entry>();
        int n = mods.arraySize;
        int fl = flat.arraySize;
        broken = start.arraySize != n || count.arraySize != n;
        int expect = 0;
        for (int j = 0; j < n; j++)
        {
            var e = new Entry { Module = mods.GetArrayElementAtIndex(j).objectReferenceValue };
            int s = j < start.arraySize ? start.GetArrayElementAtIndex(j).intValue : -1;
            int c = j < count.arraySize ? count.GetArrayElementAtIndex(j).intValue : 0;
            if (s != expect) { broken = true; }
            if (s < 0 || c < 0 || s + c > fl) { broken = true; s = Mathf.Clamp(s, 0, fl); c = Mathf.Clamp(c, 0, fl - s); }
            for (int i = 0; i < c; i++) { e.Points.Add(flat.GetArrayElementAtIndex(s + i).objectReferenceValue); }
            expect = s + c;
            list.Add(e);
        }
        if (expect != fl) { broken = true; }
        return list;
    }

    /// 모듈별 목록 → 저장 배열 4개(모듈 순서대로 지점을 이어 붙이고 시작 번호 · 개수를 다시 센다).
    private static void Write(List<Entry> list, SerializedProperty mods, SerializedProperty start, SerializedProperty count, SerializedProperty flat)
    {
        int total = 0;
        foreach (Entry e in list) { total += e.Points.Count; }
        mods.arraySize = list.Count;
        start.arraySize = list.Count;
        count.arraySize = list.Count;
        flat.arraySize = total;
        int k = 0;
        for (int j = 0; j < list.Count; j++)
        {
            mods.GetArrayElementAtIndex(j).objectReferenceValue = list[j].Module;
            start.GetArrayElementAtIndex(j).intValue = k;
            count.GetArrayElementAtIndex(j).intValue = list[j].Points.Count;
            foreach (Object p in list[j].Points) { flat.GetArrayElementAtIndex(k++).objectReferenceValue = p; }
        }
    }
}
