using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

/// 동적 TMP 폰트 아틀라스 점검(6-356). 에디터에서 처음 보는 글자를 그리면 TMP가 폰트 에셋에 글자를 자동으로 더하고, 그림판(아틀라스)이 차면 새 장으로 넘어간다.
/// 이때 새 텍스처가 저장되지 않으면 "지금 쓰는 장" 번호가 빈 칸을 가리킨 채 남는다(2026-11-22 ACO_PretendardJP — 3번 장이 비어 있었다).
/// 그대로 올리면 VRChat에서 그 폰트에 새 글자를 더하는 순간 TMP가 매 프레임 NullReferenceException을 내고, 그 뒤 순서의 모든 글자 갱신이 멈춘다
/// (HUD 마커 글자가 다른 유닛 것으로 남고 점수 · 시간 · 목표 수가 멈췄다).
///  - 업로드 · Build & Test 직전(빌드 요청, 순서 14)에 깨진 폰트를 자동으로 비운다(자동으로 쌓인 글자만 지워진다 — 게임 중에 다시 만들어진다).
///  - Setup Check가 오류로 보여 주고 [고치기]로 같은 처리를 한다.
public class ACO_FontAtlasGuard : IVRCSDKBuildRequestedCallback
{
    private const string FontRoot = "Assets/ACO_Addon";

    // 네트워크 ID 정리(13) 다음
    public int callbackOrder => 14;

    public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
    {
        int n = RepairAll();
        if (n > 0) { Debug.LogWarning($"[ACO] 폰트 점검(6-356): 아틀라스가 깨진 동적 폰트 {n}개를 비웠습니다(자동으로 쌓인 글자만 지워짐 — 게임 중에 다시 만들어집니다)."); }
        return true;
    }

    /// ACO 폴더의 동적 TMP 폰트 중 아틀라스가 깨진 것(지금 쓰는 장 번호가 비어 있거나 범위를 넘는 것).
    public static List<TMP_FontAsset> FindBroken()
    {
        var list = new List<TMP_FontAsset>();
        foreach (string guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { FontRoot }))
        {
            TMP_FontAsset fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (fa != null && IsBroken(fa)) { list.Add(fa); }
        }
        return list;
    }

    public static bool IsBroken(TMP_FontAsset fa)
    {
        if (fa == null || fa.atlasPopulationMode != AtlasPopulationMode.Dynamic) { return false; }
        Texture2D[] textures = fa.atlasTextures;
        int last = fa.atlasTextureCount - 1;   // 지금 쓰는 장 번호
        if (textures == null || last < 0 || last >= textures.Length) { return true; }
        for (int i = 0; i <= last; i++) { if (textures[i] == null) { return true; } }
        return false;
    }

    /// 깨진 폰트를 비운다(그림판 1장 · 빈 상태). 고친 수.
    public static int RepairAll()
    {
        List<TMP_FontAsset> broken = FindBroken();
        foreach (TMP_FontAsset fa in broken)
        {
            Debug.LogWarning($"[ACO] 폰트 점검: '{fa.name}'의 아틀라스가 깨져 있습니다(지금 쓰는 장 {fa.atlasTextureCount - 1}번이 비어 있음) — 동적 글자 데이터를 비웁니다.", fa);
            fa.ClearFontAssetData(true);
            EditorUtility.SetDirty(fa);
        }
        if (broken.Count > 0) { AssetDatabase.SaveAssets(); }
        return broken.Count;
    }

    public static void RepairMenu()
    {
        int n = RepairAll();
        Debug.Log(n > 0 ? $"[ACO] 폰트 점검: {n}개를 비웠습니다." : "[ACO] 폰트 점검: 깨진 동적 폰트가 없습니다.");
    }
}
