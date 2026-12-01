// 기체 도장(6-367): 원래 기체 텍스처(Standard와 같은 슬롯)의 밝기(패널 선 · 그을음)에 도장 색을 곱한다.
// 무늬는 기체 좌표(Main.E 로컬 = Blender 좌표 — X 날개폭(+X = 조종사 오른쪽 — 2026-11-25 조종석 기준으로 재서 바로잡음) · Y 길이(기수 −Y) · Z 위)로 계산 — 텍스처 없이 무늬 번호 · 색만 바뀐다.
// 정점 데이터(설치 도구 ACO_PaintInstaller가 마스크 메시에 굽는다 — 바퀴 올림 · 캐노피 닫힘 자세):
//   TEXCOORD2.xyz = 그 정점의 기체 좌표, COLOR.r = 칠함(1) / 안 칠함(0 — 기어 베이 · 흡입구 안 · 노즐 · 캐노피 틀 안쪽), COLOR.gba = 기체 좌표 법선(0~1로).
//   스킨 · 애니메이션(캐노피 · 조종면)이 움직여도 무늬가 표면에 붙어 있다.
// 기체마다 다른 값(_Mode · _PatScale · _ColA~C)은 ACO_VehiclePaint가 MaterialPropertyBlock으로 넣는다. 도장이 없으면 원래 머티리얼을 쓴다.
// 무늬 계산은 ACO_PaintPatterns.cginc(고르기 카드와 같이 쓴다). 무늬 번호는 Tools/aco_paint_schemes100.py(→ ACO_PaintCatalog)와 같다.
Shader "ACO/AircraftPaint"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Metallic (R) Smooth (A)", 2D) = "black" {}
        _GlossMapScale ("Smoothness Scale", Range(0,1)) = 1
        _Metallic ("Metallic (no map)", Range(0,1)) = 0
        _Glossiness ("Smoothness (no map)", Range(0,1)) = 0.5
        [Toggle] _UseMetallicMap ("Use metallic map", Float) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1
        _EmissionMap ("Emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
        _Mode ("Scheme pattern", Float) = 0
        _ColA ("Color A", Color) = (0.5,0.5,0.5,1)
        _ColB ("Color B", Color) = (0.5,0.5,0.5,1)
        _ColC ("Color C", Color) = (0.5,0.5,0.5,1)
        _PatScale ("Pattern scale", Float) = 1
        _DetailRef ("Detail reference brightness", Float) = 0.42
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5

        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _OcclusionMap, _EmissionMap;
        fixed4 _Color;
        half _BumpScale, _GlossMapScale, _OcclusionStrength, _DetailRef, _Metallic, _Glossiness, _UseMetallicMap;
        half4 _EmissionColor;
        float _Mode;
        fixed4 _ColA, _ColB, _ColC;
        float _PatScale;

        struct Input { float2 uv_MainTex; float3 pp; float3 wn; float mask; float4 fin; float3 pr; };

        // appdata_full에는 TEXCOORD4가 없다 — F-35B 실제 좌표(6-376)를 받으려고 직접 정의
        struct appdata_aco
        {
            float4 vertex : POSITION;
            float4 tangent : TANGENT;
            float3 normal : NORMAL;
            float4 texcoord : TEXCOORD0;
            float4 texcoord1 : TEXCOORD1;
            float4 texcoord2 : TEXCOORD2;
            float4 texcoord3 : TEXCOORD3;
            float4 texcoord4 : TEXCOORD4;
            fixed4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        void vert(inout appdata_aco v, out Input o)
        {

            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.mask = v.color.r;
            o.pp = v.texcoord2.xyz;
            o.wn = v.color.gba * 2.0 - 1.0;
            o.fin = v.texcoord3;   // 꼬리 실제 미터 좌표(F-35B — 6-376, 없으면 0)
            o.pr = v.texcoord4.xyz;   // F-35B 실제 좌표(반복 무늬 모양 — 6-376, E는 쓰지 않는다)
        }

        #include "ACO_PaintPatterns.cginc"

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            fixed3 col = tex.rgb;
            int mode = (int)round(_Mode);
            float3 dpx = ddx(IN.pp), dpy = ddy(IN.pp);   // 무늬 경계 4점 평균용(분기 밖에서)
            float4 dfx = ddx(IN.fin), dfy = ddy(IN.fin);
            float3 drx = ddx(IN.pr), dry = ddy(IN.pr);
            if (mode != 0)
            {
                // 원래 텍스처 밝기(선형)를 세부로 — Blender 시안(RGB to BW / 0.42)과 같은 계산
                float m = step(0.5, IN.mask);
                float lum = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                float detail = min(lum / _DetailRef, 1.35);
                col = lerp(tex.rgb, ACO_PaintAAF(mode, IN.pp, dpx, dpy, normalize(IN.wn), IN.fin, dfx, dfy, IN.pr, drx, dry, tex.rgb, _ColA.rgb, _ColB.rgb, _ColC.rgb, _PatScale) * detail, m);
            }
            o.Albedo = col;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            fixed4 mg = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            // 원래 머티리얼(Standard)처럼: 금속 맵이 있으면 맵, 없으면 값(설치 도구가 원래 머티리얼에서 옮긴다)
            o.Metallic = _UseMetallicMap > 0.5 ? mg.r : _Metallic;
            o.Smoothness = _UseMetallicMap > 0.5 ? mg.a * _GlossMapScale : _Glossiness;
            o.Occlusion = lerp(1, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength);
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb;
        }
        ENDCG
    }
    FallBack "Standard"
}
