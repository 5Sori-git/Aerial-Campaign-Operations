using System.IO;
using UnityEditor;
using UnityEngine;

/// F-35B 몸체 텍스처의 항공자위대 라운델 지우기(2026-11-28 사용자 요청): 원래 텍스처에 그려진 원(위 날개 2 · 아래 날개 2 · 동체 옆 2)을
/// 둘레 색에서 매끈하게 이어 메운(라플라스 채움) 복사본을 만들어 몸체 재질(本体)의 _MainTex로 쓴다.
///  - 원본 PNG는 건드리지 않는다. 복사본은 HHI 파생이라 Assets/HHI/Generated/F35B(git에서 빠짐).
///  - 노멀 · 금속성 · 발광 맵에는 원이 없다(2026-11-28 확인) — 알베도만.
///  - F-35B 설치가 도장 설치 전에 부른다(도장 머티리얼이 몸체 재질의 텍스처를 복사한다). 복사본이 이미 있으면 다시 만들지 않는다.
public static class ACO_F35BRoundelErase
{
    private const string SrcPath = "Assets/HHI/HF-35B/HF-35B MAT/F-35B/f-35B-unity-master_メイン　はしご_AlbedoTransparency.png";
    private const string BodyMatPath = "Assets/HHI/HF-35B/HF-35B MAT/F-35B/本体.mat";
    private const string Dir = "Assets/HHI/Generated/F35B";
    private const string OutPath = Dir + "/F35B_Body_Albedo_NoRoundel.png";
    private const string Version = "v1";

    // 원 대략 중심(UV — 아래가 0) · 찾는 반지름(텍스처 폭 비율). 정확한 중심 · 반지름은 밝은 테두리에서 다시 잰다
    private static readonly Vector3[] Spots =
    {
        new Vector3(0.0770f, 0.5928f, 0.0146f),   // 위 날개 왼쪽
        new Vector3(0.5154f, 0.5933f, 0.0146f),   // 위 날개 오른쪽
        new Vector3(0.6101f, 0.5586f, 0.0104f),   // 동체 옆(테두리만)
        new Vector3(0.8048f, 0.5579f, 0.0104f),   // 동체 옆
        new Vector3(0.5122f, 0.3593f, 0.0146f),   // 아래 날개
        new Vector3(0.9011f, 0.3596f, 0.0146f),   // 아래 날개
    };

    [MenuItem("ACO/Airframe Variant/Erase F-35B Base Roundels")]
    public static void MenuRebuild() { Apply(true); }

    /// 복사본을 (없거나 force면) 만들고 몸체 재질에 건다. 원본이 없으면(F-35B 미설치) 조용히 넘어간다.
    public static void Apply(bool force = false)
    {
        Texture2D src = AssetDatabase.LoadAssetAtPath<Texture2D>(SrcPath);
        Material body = AssetDatabase.LoadAssetAtPath<Material>(BodyMatPath);
        if (src == null || body == null) { return; }
        var outImp = AssetImporter.GetAtPath(OutPath) as TextureImporter;
        if (force || outImp == null || outImp.userData != Version)
        {
            if (!Build()) { return; }
            outImp = AssetImporter.GetAtPath(OutPath) as TextureImporter;
        }
        Texture2D clean = AssetDatabase.LoadAssetAtPath<Texture2D>(OutPath);
        if (clean != null && body.GetTexture("_MainTex") != clean)
        {
            Undo.RecordObject(body, "ACO F-35B roundel erase");
            body.SetTexture("_MainTex", clean);
            EditorUtility.SetDirty(body);
            AssetDatabase.SaveAssetIfDirty(body);
        }
    }

    private static bool Build()
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(File.ReadAllBytes(SrcPath))) { Debug.LogError("[ACO] F-35B 라운델 지우기: 원본 텍스처를 읽지 못했습니다."); return false; }
        int w = tex.width, h = tex.height;
        Color32[] px = tex.GetPixels32();
        int done = 0;
        foreach (Vector3 s in Spots)
        {
            if (Erase(px, w, h, Mathf.RoundToInt(s.x * w), Mathf.RoundToInt(s.y * h), Mathf.RoundToInt(s.z * w))) { done++; }
        }
        tex.SetPixels32(px);
        tex.Apply();
        ACO_PaintInstaller.EnsureFolderPublic(Dir);
        File.WriteAllBytes(OutPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(OutPath);
        // 가져오기 설정은 원본과 같게(크기 · 압축 · sRGB · 밉맵)
        var srcImp = (TextureImporter)AssetImporter.GetAtPath(SrcPath);
        var dstImp = (TextureImporter)AssetImporter.GetAtPath(OutPath);
        var ts = new TextureImporterSettings();
        srcImp.ReadTextureSettings(ts);
        dstImp.SetTextureSettings(ts);
        dstImp.maxTextureSize = srcImp.maxTextureSize;
        dstImp.textureCompression = srcImp.textureCompression;
        dstImp.crunchedCompression = srcImp.crunchedCompression;
        dstImp.compressionQuality = srcImp.compressionQuality;
        foreach (string plat in new[] { "Standalone", "Android" })
        {
            TextureImporterPlatformSettings ps = srcImp.GetPlatformTextureSettings(plat);
            ps.name = plat;
            dstImp.SetPlatformTextureSettings(ps);
        }
        dstImp.userData = Version;
        dstImp.SaveAndReimport();
        Debug.Log($"[ACO] F-35B 라운델 지우기: 원 {done}/{Spots.Length}개를 메운 몸체 텍스처를 만들었습니다 → {OutPath}");
        return true;
    }

    /// 한 원: 둘레보다 확실히 밝은 테두리 픽셀로 중심 · 반지름을 재고, 반지름 + 4px 안을 둘레 값으로 라플라스 채움(SOR).
    private static bool Erase(Color32[] px, int w, int h, int ax, int ay, int rs)
    {
        if (ax - rs - 40 < 0 || ay - rs - 40 < 0 || ax + rs + 40 >= w || ay + rs + 40 >= h) { return false; }
        // 바탕 밝기 = 바깥 고리의 최빈값
        var hist = new int[256];
        int ro = rs + 25;
        for (int y = -ro; y <= ro; y++)
        {
            for (int x = -ro; x <= ro; x++)
            {
                int d2 = x * x + y * y;
                if (d2 < rs * rs || d2 > ro * ro) { continue; }
                Color32 p = px[(ay + y) * w + ax + x];
                hist[(p.r + p.g + p.b) / 3]++;
            }
        }
        int bg = 0;
        for (int i = 1; i < 256; i++) { if (hist[i] > hist[bg]) { bg = i; } }
        double sx = 0, sy = 0; int n = 0;
        for (int y = -rs; y <= rs; y++)
        {
            for (int x = -rs; x <= rs; x++)
            {
                if (x * x + y * y > rs * rs) { continue; }
                Color32 p = px[(ay + y) * w + ax + x];
                if ((p.r + p.g + p.b) / 3 > bg + 25) { sx += x; sy += y; n++; }
            }
        }
        if (n < 200) { Debug.LogWarning($"[ACO] F-35B 라운델 지우기: ({ax},{ay}) 근처에서 원을 찾지 못했습니다."); return false; }
        double cx = ax + sx / n, cy = ay + sy / n, r = 0;
        for (int y = -rs; y <= rs; y++)
        {
            for (int x = -rs; x <= rs; x++)
            {
                if (x * x + y * y > rs * rs) { continue; }
                Color32 p = px[(ay + y) * w + ax + x];
                if ((p.r + p.g + p.b) / 3 <= bg + 25) { continue; }
                double dx = ax + x - cx, dy = ay + y - cy;
                r = System.Math.Max(r, System.Math.Sqrt(dx * dx + dy * dy));
            }
        }
        double rm = r + 4;
        int b = (int)rm + 10, x0 = (int)cx - b, y0 = (int)cy - b, size = 2 * b + 1;
        var mask = new bool[size * size];
        var f = new float[3][];
        for (int ch = 0; ch < 3; ch++) { f[ch] = new float[size * size]; }
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color32 p = px[(y0 + y) * w + x0 + x];
                int i = y * size + x;
                f[0][i] = p.r; f[1][i] = p.g; f[2][i] = p.b;
                double dx = x0 + x - cx, dy = y0 + y - cy;
                mask[i] = dx * dx + dy * dy <= rm * rm;
            }
        }
        for (int ch = 0; ch < 3; ch++)
        {
            float[] c = f[ch];
            double sum = 0; int cnt = 0;
            for (int i = 0; i < c.Length; i++) { if (!mask[i]) { sum += c[i]; cnt++; } }
            float mean = (float)(sum / cnt);
            for (int i = 0; i < c.Length; i++) { if (mask[i]) { c[i] = mean; } }
            for (int it = 0; it < 3000; it++)
            {
                for (int y = 1; y < size - 1; y++)
                {
                    for (int x = 1; x < size - 1; x++)
                    {
                        int i = y * size + x;
                        if (!mask[i]) { continue; }
                        float g = 0.25f * (c[i - 1] + c[i + 1] + c[i - size] + c[i + size]);
                        c[i] += 1.9f * (g - c[i]);
                    }
                }
            }
        }
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                if (!mask[i]) { continue; }
                int k = (y0 + y) * w + x0 + x;
                px[k] = new Color32(B(f[0][i]), B(f[1][i]), B(f[2][i]), px[k].a);
            }
        }
        return true;
    }

    private static byte B(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v), 0, 255); }
}
