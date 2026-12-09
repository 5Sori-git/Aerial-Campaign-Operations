// 도장 시안 시험 셰이더(6-367 — 셰이더 방식 미리보기, 게임에는 아직 쓰지 않음).
// 원래 기체 텍스처(Standard와 같은 슬롯)의 밝기(패널 선 · 그을음)에 도장 색을 곱한다. 무늬는 기체 좌표(Main.E 로컬 = Blender 좌표,
// X 날개폭(+X = 조종사 왼쪽) · Y 길이(기수 −Y) · Z 위)로 계산 — 텍스처 없이 시안마다 숫자 · 색만 바뀐다.
// _PaintW2L = Main.E의 worldToLocalMatrix(스크립트가 넣는다).
Shader "ACO/PaintPreview"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Metallic (R) Smooth (A)", 2D) = "black" {}
        _GlossMapScale ("Smoothness Scale", Range(0,1)) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1
        _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _Mode ("Scheme", Int) = 0
        _ColA ("Color A", Color) = (0.5,0.5,0.5,1)
        _ColB ("Color B", Color) = (0.5,0.5,0.5,1)
        _ColC ("Color C", Color) = (0.5,0.5,0.5,1)
        _ColD ("Color D", Color) = (0.5,0.5,0.5,1)
        _DetailRef ("Detail reference brightness", Float) = 0.42
        [Toggle] _PaintSpace ("Object space (fixed matrix)", Float) = 1
        [Toggle] _ShowMask ("Show paint mask (red = painted)", Float) = 0
        _PatScale ("Pattern scale (camo / checker / hex)", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5

        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _OcclusionMap, _EmissionMap;
        half _BumpScale, _GlossMapScale, _OcclusionStrength, _DetailRef;
        half4 _EmissionColor;
        int _Mode;
        fixed4 _ColA, _ColB, _ColC, _ColD;
        float4x4 _PaintW2L;
        float4x4 _PaintO2M;
        float _PaintSpace;
        float _ShowMask;
        float _PatScale;

        struct Input { float2 uv_MainTex; float3 pp; float3 wn; float mask; };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.mask = v.color.r;   // 바깥 노출 마스크(정점 색 R — 1 = 칠함, 0 = 기어 베이 · 흡입구 · 노즐 · 캐노피 틀 안쪽). 정점 색이 없는 메시는 흰색 = 전부 칠함
            if (_PaintSpace > 0.5)
            {
                // 오브젝트 좌표(스킨 메시면 기준 뼈 좌표) → 기체 좌표: 기체 형식마다 고정 행렬 하나 — 기체가 움직여도 무늬가 붙어 있고 스크립트 갱신이 없다
                o.pp = mul(_PaintO2M, v.vertex).xyz;
                o.wn = normalize(mul((float3x3)_PaintO2M, v.normal));
            }
            else
            {
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pp = mul(_PaintW2L, float4(w, 1)).xyz;
                float3 wn = UnityObjectToWorldNormal(v.normal);
                o.wn = normalize(mul((float3x3)_PaintW2L, wn));
            }
        }

        // ── 노이즈
        float h31(float3 p) { p = frac(p * 0.1031); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
        float3 h33(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return frac((p.xxy + p.yxx) * p.zyx); }
        float vnoise(float3 p)
        {
            float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            float a = h31(i), b = h31(i + float3(1,0,0)), c = h31(i + float3(0,1,0)), d = h31(i + float3(1,1,0));
            float e = h31(i + float3(0,0,1)), g = h31(i + float3(1,0,1)), h = h31(i + float3(0,1,1)), k = h31(i + float3(1,1,1));
            return lerp(lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y), lerp(lerp(e, g, f.x), lerp(h, k, f.x), f.y), f.z);
        }
        float fbm(float3 p) { return vnoise(p) * 0.55 + vnoise(p * 2.1 + 7.3) * 0.3 + vnoise(p * 4.3 + 3.1) * 0.15; }
        // 가장 가까운 셀의 무작위 값(보로노이 색)
        float3 vcell(float3 p)
        {
            float3 i = floor(p), f = frac(p); float best = 9; float3 col = 0;
            for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
            {
                float3 o = float3(x, y, z); float3 r = h33(i + o);
                float d = length(o + r - f);
                if (d < best) { best = d; col = h33(i + o + 17.0); }
            }
            return col;
        }
        fixed3 pick3(float v, float t1, float t2, fixed3 a, fixed3 b, fixed3 c) { return v < t1 ? a : (v < t2 ? b : c); }

        fixed3 paint(float3 p, float3 n, fixed3 baseCol)
        {
            float ax = abs(p.x);
            float tail = (p.z > 0.85 && p.y > 3.0 && ax > 0.55) ? 1 : 0;
            float nose = p.y < -7.2 ? 1 : 0;
            float tip = ax > 4.9 ? 1 : 0;
            float wingAny = (ax > 1.9 && p.z < 0.6 && p.y < 5.2) ? 1 : 0;
            float3 q = p / max(_PatScale, 0.01);
            if (_Mode == 1) { float v = fbm(q * 0.28); return v < 0.47 ? _ColA.rgb : (v < 0.58 ? _ColB.rgb : (v < 0.66 ? _ColC.rgb : _ColA.rgb)); }
            if (_Mode == 2) { float3 c = vcell(q * float3(1.6, 0.7, 1.2) * 0.55); return pick3(c.x, 0.38, 0.68, _ColA.rgb, _ColB.rgb, _ColC.rgb); }
            if (_Mode == 3) { float band = tip * (abs(ax - 5.4) < 0.25 ? 1 : 0); float top = tail * (p.z > 2.0 ? 1 : 0); return max(band, top) > 0 ? _ColB.rgb : _ColA.rgb; }
            if (_Mode == 4) { float3 qq = floor(q / 0.32) * 0.32; float v = fbm(qq * 0.45); return pick3(v, 0.45, 0.58, _ColA.rgb, _ColB.rgb, _ColC.rgb); }
            if (_Mode == 5) { float dark = max(nose, tail * (p.z > 1.9 ? 1 : 0)); float stripe = tail * (abs(p.z - 1.75) < 0.08 ? 1 : 0); fixed3 c = dark > 0 ? _ColB.rgb : _ColA.rgb; return stripe > 0 ? _ColC.rgb : c; }
            if (_Mode == 6) { float f = saturate((n.z + 0.05) * 6.0); return lerp(_ColB.rgb, _ColA.rgb, f); }
            if (_Mode == 7) { float w = sin((p.y + p.z * 0.8) * 3.2 + fbm(p * 0.6) * 6.0); float zone = max(tail, tip); fixed3 c = zone > 0 ? _ColB.rgb : _ColA.rgb; return (zone > 0 && w > 0.55) ? _ColC.rgb : c; }
            if (_Mode == 8)
            {
                float tpar = fmod(abs(floor(p.y / 0.45) + floor(p.z / 0.45)), 2.0);
                float npar = fmod(abs(floor(p.x / 0.35) + floor(p.y / 0.35)), 2.0);
                fixed3 c = nose > 0 ? _ColB.rgb : _ColA.rgb;
                if (tail > 0 && p.z > 1.35) c = tpar > 0.5 ? _ColC.rgb : _ColB.rgb;
                if (p.y < -6.0 && p.y > -7.6) c = npar > 0.5 ? _ColC.rgb : _ColB.rgb;
                return c;
            }
            if (_Mode == 9 || _Mode == 11) { float par = fmod(abs(floor(q.x / 1.1) + floor(q.y / 1.1) + floor(q.z / 1.1)), 2.0); return par > 0.5 ? _ColB.rgb : _ColA.rgb; }
            if (_Mode == 10)
            {
                float3 c = vcell(q * float3(1.0, 0.7, 1.0) * 0.2);
                float ang = c.x * 3.14159; float freq = c.y * 6.0 + 8.0;
                float proj = q.x * cos(ang) + q.y * sin(ang) + q.z * 0.6;
                float band = sin(proj * freq) > 0 ? 1 : 0;
                fixed3 dark = c.z > 0.78 ? _ColC.rgb : _ColB.rgb;
                return band > 0 ? dark : _ColA.rgb;
            }
            if (_Mode == 15)
            {
                // dazzle_wide: 처음 다즐(넓은 띠 — 큰 각진 덩어리). Blender 시안과 같은 값(보로노이 0.22, 띠 간격 1.6~3.8, 청회색 문턱 0.62)
                float3 c = vcell(q * float3(1.0, 0.7, 1.0) * 0.22);
                float ang = c.x * 3.14159; float freq = c.y * 2.2 + 1.6;
                float proj = q.x * cos(ang) + q.y * sin(ang) + q.z * 0.6;
                float band = sin(proj * freq) > 0 ? 1 : 0;
                fixed3 dark = c.z > 0.62 ? _ColC.rgb : _ColB.rgb;
                return band > 0 ? dark : _ColA.rgb;
            }
            if (_Mode == 12) { return (wingAny > 0 && p.x > 0) ? _ColB.rgb : _ColA.rgb; }
            if (_Mode == 13) { return (wingAny > 0 && p.x < 0) ? _ColB.rgb : _ColA.rgb; }
            if (_Mode == 14) { float lineY = (ax - 2.22) * 2.8 - 0.77; return (wingAny > 0 && p.y < lineY) ? _ColB.rgb : _ColA.rgb; }
            if (_Mode == 16)
            {
                // 인베이전 스트라이프: 주날개(날개 길이 방향 3.0~4.6m)와 날개 뒤 몸통 고리에 C · B · C · B · C 다섯 줄
                float wt = (ax - 3.0) / 0.32;
                float ft = (p.y - 3.9) / 0.30;
                float wIn = (wingAny > 0 && wt >= 0 && wt < 5) ? 1 : 0;
                // 몸통 줄은 아래쪽에만(꼬리날개 사이 윗면은 안 칠함 — 2026-11-25 사용자): 날개 뿌리 모서리선(z ≈ -0.44) 아래만, 몸통 폭(ax < 1.4)
                float body = (p.z < -0.46 && ax < 1.4) ? 1 : 0;
                float fIn = (body > 0 && ft >= 0 && ft < 5) ? 1 : 0;
                if (wIn > 0) return fmod(floor(wt), 2.0) < 0.5 ? _ColC.rgb : _ColB.rgb;
                if (fIn > 0) return fmod(floor(ft), 2.0) < 0.5 ? _ColC.rgb : _ColB.rgb;
                return _ColA.rgb;
            }
            if (_Mode == 17)
            {
                // 번개: 몸통 옆면에 지그재그 띠(B) + 날개 앞전 쪽 사선 번개(B)
                float tri = abs(frac(p.y * 0.32) * 2.0 - 1.0) * 2.0 - 1.0;
                float zc = -0.05 + 0.32 * tri;
                float side = (abs(n.x) > 0.45 && ax < 1.7) ? 1 : 0;
                float bolt = side * (abs(p.z - zc) < 0.11 ? 1 : 0);
                float wtri = abs(frac(ax * 0.45) * 2.0 - 1.0) * 2.0 - 1.0;
                float wbolt = wingAny * (abs(p.y - (0.6 + 0.5 * wtri)) < 0.16 ? 1 : 0);
                return max(bolt, wbolt) > 0 ? _ColB.rgb : _ColA.rgb;
            }
            if (_Mode == 18)
            {
                // 그라데이션: 기수(A) → 꼬리(B), 위 · 아래 면은 C를 살짝 섞음
                float t = smoothstep(-8.0, 8.0, p.y);
                fixed3 c = lerp(_ColA.rgb, _ColB.rgb, t);
                return lerp(c, _ColC.rgb, saturate(-n.z) * 0.35);
            }
            if (_Mode == 19)
            {
                // 벌집: 위 · 아래 면은 XY, 옆면은 YZ에 육각 칸 — 칸 A, 테두리 B, 칸 일부 C
                float2 uv = abs(n.z) > 0.5 ? q.xy : q.yz;
                uv /= 0.55;
                const float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = uv - r * floor(uv / r) - h;
                float2 b = (uv - h) - r * floor((uv - h) / r) - h;
                float2 g = dot(a, a) < dot(b, b) ? a : b;
                float2 id = uv - g;
                float hd = max(abs(g.x) * 0.5 + abs(g.y) * 0.8660254, abs(g.x));
                if (0.5 - hd < 0.07) return _ColB.rgb;
                return h31(float3(floor(id * 2.0), 3.0)) > 0.82 ? _ColC.rgb : _ColA.rgb;
            }
            if (_Mode == 20)
            {
                // 꼬리 · 날개 끝 색: 수직 꼬리 위쪽과 주날개 끝(B), 경계에 가는 줄(C)
                float tt = tail * (p.z > 1.45 ? 1 : 0);
                float te = tail * (abs(p.z - 1.45) < 0.06 ? 1 : 0);
                float wt = (ax > 5.2 && wingAny > 0) ? 1 : 0;
                float we = (abs(ax - 5.2) < 0.06 && wingAny > 0) ? 1 : 0;
                if (max(te, we) > 0) return _ColC.rgb;
                return max(tt, wt) > 0 ? _ColB.rgb : _ColA.rgb;
            }
            if (_Mode == 21 || _Mode == 22)
            {
                // 체크 끝 + 2색 얼룩(사용자 사진, 인베이전 뺀 것): 몸 A 바탕 · B 얼룩,
                // 주날개 끝 · 수평 꼬리 끝 · 수직 꼬리 위 · 기수 고리에 C / 검정 체크
                // 22 = 몸 단색(A) + 날개 끝 체크만(기수 고리 없음 — 2026-11-25 사용자)
                const float CS = 0.22;
                fixed3 dark = fixed3(0.07, 0.075, 0.08);
                float wTip = (wingAny > 0 && ax > 5.25) ? 1 : 0;
                float sTip = (p.y > 5.5 && ax > 2.75 && p.z < 0.6) ? 1 : 0;
                float fTop = (tail > 0 && p.z > 1.85) ? 1 : 0;
                float nRing = (_Mode == 21 && p.y > -7.15 && p.y < -6.6) ? 1 : 0;
                float2 cuv = float2(0, 0);
                float on = 1;
                if (wTip + sTip > 0) cuv = p.xy;
                else if (fTop > 0) cuv = p.yz;
                else if (nRing > 0) cuv = float2(p.y, atan2(p.x, p.z + 0.6) * 0.45);
                else on = 0;
                if (on > 0)
                {
                    float2 cc = floor(cuv / CS);
                    return fmod(abs(cc.x + cc.y), 2.0) < 0.5 ? _ColC.rgb : dark;
                }
                if (_Mode == 22) return _ColA.rgb;
                float v = fbm(q * 0.30);
                return v > 0.54 ? _ColB.rgb : _ColA.rgb;
            }
            return baseCol;
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            fixed3 col = tex.rgb;
            float m = step(0.5, IN.mask);
            if (_ShowMask > 0.5)
            {
                col = lerp(tex.rgb * 0.55, float3(0.95, 0.12, 0.08), m * 0.85);
            }
            else if (_Mode != 0)
            {
                // 원래 텍스처 밝기(선형)를 세부로 — Blender 시안(RGB to BW / 0.42)과 같은 계산
                float lum = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                float detail = min(lum / _DetailRef, 1.35);
                col = lerp(tex.rgb, paint(IN.pp, IN.wn, tex.rgb) * detail, m);
            }
            o.Albedo = col;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            fixed4 mg = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Metallic = mg.r;
            o.Smoothness = mg.a * _GlossMapScale;
            o.Occlusion = lerp(1, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength);
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
        }
        ENDCG
    }
    FallBack "Standard"
}
