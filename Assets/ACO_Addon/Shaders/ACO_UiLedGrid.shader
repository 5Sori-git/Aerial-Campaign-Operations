// 자판기 큰 화면 LED 점 무늬(6-456). 화면 캔버스 맨 위에 덮는 판 — 아래 그림에 2배 곱하기로 섞는다(결과 = 2 × 이 색 × 아래 색).
//  - 점 가운데 _Dot(0.5보다 크면 밝게), 점 사이 _Gap(어둡게) → 글자 · 그림이 LED 점으로 보인다. 0.5 = 그대로.
//  - 점 수 = _Cols × _Rows(판 UV 0~1). 화면에서 한 칸이 작아지면(멀리서) 점 무늬의 평균 밝기로 흐려 반짝임(모아레)을 막는다(ACO_LedSign과 같은 방식).
//  - 조명 · 안개 없음, 누르기를 막지 않는다(Image.raycastTarget 끔).
Shader "ACO/UiLedGrid"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Cols ("LED columns", Float) = 204
        _Rows ("LED rows", Float) = 392
        _Dot ("LED centre", Range(0.5, 1)) = 0.82
        _Gap ("Between LEDs", Range(0, 0.5)) = 0.1
        _Radius ("LED radius (cells)", Range(0.2, 0.5)) = 0.42
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend DstColor SrcColor

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float _Cols, _Rows, _Dot, _Gap, _Radius;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 g = i.uv * float2(_Cols, _Rows);
                float d = length(frac(g) - 0.5);
                float2 w2 = fwidth(g);
                float w = max(w2.x, w2.y);
                float dotMask = 1 - smoothstep(_Radius - w, _Radius + w, d);
                float v = lerp(_Gap, _Dot, dotMask);
                float avg = lerp(_Gap, _Dot, saturate(3.14159 * _Radius * _Radius));   // 멀리서는 점 무늬의 평균 밝기로
                v = lerp(v, avg, saturate(w * 2 - 0.5));
                return fixed4(v, v, v, 1);
            }
            ENDCG
        }
    }
}
