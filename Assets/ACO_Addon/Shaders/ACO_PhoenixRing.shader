// F-14 RIO 피닉스 유도 원(6-415 — ACO_PhoenixScope가 색을 넣는다): 기수 축 45° 원뿔 가장자리를 하늘에 그린 띠(설치 도구가 만든 메시, 원뿔 면 위 — 보는 방향과 수직).
// 조명 · 안개 없이 _Color, 띠 가운데가 진하고 가장자리로 옅어진다. 점선(2026-12-06 사용자 "락온범위 원은 점선으로" — 둘레 90칸, 칸의 55%만 그린다. 메시 uv.x = 둘레 0→1). 조종 HUD처럼 늘 맨 위(2026-12-06 사용자 "사물 무시하고 위에 보이게" — 깊이 판정 없음 · Overlay 큐,
// 예전엔 조종석 · 기체 · 지형 뒤로 가려졌다). 자리는 스크립트가 매 프레임 내 머리 위치 + 기체 자세로 놓는다(시준).
Shader "ACO/PhoenixRing"
{
    Properties
    {
        _Color ("Color", Color) = (0.3, 1, 0.4, 0.85)
        _Dashes ("Dashes Around (integer)", Float) = 90
        _DashFill ("Dash Fill (0-1)", Range(0, 1)) = 0.55
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZTest Always
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Dashes, _DashFill;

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
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float t = abs(i.uv.y * 2 - 1);
                float a = 1 - t * t;
                // 점선: 둘레(uv.x 0→1)를 _Dashes칸으로 나눠 칸마다 _DashFill만큼만 그린다 — 끝은 픽셀 폭만큼 부드럽게
                float u = i.uv.x * _Dashes;
                float d = abs(frac(u) - 0.5) * 2;
                float w = max(fwidth(u) * 2, 1e-4);
                a *= 1 - smoothstep(_DashFill - w, _DashFill + w, d);
                return fixed4(_Color.rgb, _Color.a * a);
            }
            ENDCG
        }
    }
}
