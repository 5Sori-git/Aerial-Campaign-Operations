// 지형 장식(시가지 · 마을 · 비행장 · 항구 · 등대 · 레이더 · 통신탑 · 유적 — ACO_DecoBuilder 머티리얼 ACO_DecoMat_*) — 6-395.
// Standard와 같은 속성 이름(_Color · _MainTex · _Glossiness · _Metallic · _EmissionColor · _EmissionMap)이라 셰이더만 바꿔 끼워도 값이 그대로다.
//  - 이미션은 키워드 없이 늘 계산한다(_EmissionMap × _EmissionColor — 창문 불빛은 날씨가 _EmissionColor를 바꾼다, 맵이 없으면 흰색 = 색 그대로)
//  - 눈 날씨(전역 _UdonACOSnow — ACO_Rain, 6-394): 위를 보는 면(지붕 · 옥상 · 마당)을 머티리얼마다 _SnowAmount만큼 눈 색으로. 벽은 그대로
Shader "ACO/Deco"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0, 1)) = 0.15
        _Metallic ("Metallic", Range(0, 1)) = 0
        _EmissionColor ("Emission color", Color) = (0, 0, 0, 1)
        [NoScaleOffset] _EmissionMap ("Emission mask", 2D) = "white" {}

        [Header(Snow weather)]
        _SnowAmount ("Snow on top faces (0 = never)", Range(0, 1)) = 1
        _SnowColor ("Snow color", Color) = (0.9, 0.91, 0.94, 1)
        _SnowSmoothness ("Snow smoothness", Range(0, 1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex, _EmissionMap;
        fixed4 _Color, _EmissionColor, _SnowColor;
        half _Glossiness, _Metallic, _SnowAmount, _SnowSmoothness;
        // 쌓인 눈(ACO_Rain이 VRChat 셰이더 전역으로 넣는다 — 눈 날씨면 0 → 1)
        float _UdonACOSnow;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldNormal;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            float snow = _UdonACOSnow * _SnowAmount * smoothstep(0.6, 0.85, normalize(IN.worldNormal).y);
            // 눈 아래 무늬가 살짝 비치게(밝기 결만 남긴다)
            float lum = dot(c.rgb, float3(0.3, 0.59, 0.11));
            o.Albedo = lerp(c.rgb, _SnowColor.rgb * (0.88 + 0.24 * lum), snow);
            o.Metallic = _Metallic * (1 - snow);
            o.Smoothness = lerp(_Glossiness, _SnowSmoothness, snow);
            o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb * (1 - snow);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
