// 비행 HUD ECM 노이즈(6-385): 적 재밍 구역 안에서 HUD 판 위에 겹치는 정전기 — 지글거리는 점 잡음(초당 24번 바뀜) + 위로 흐르는 옅은 띠 + 촘촘한 가로줄.
// 가장자리는 타원으로 흐려져 사각형 테두리가 보이지 않는다. HUD 선(Overlay+10) 다음에 그린다 — 깊이 무시, 맨 위. _Strength(0~1)가 전체 알파.
Shader "ACO/HudNoise"
{
    Properties
    {
        _Color ("Color", Color) = (0.6, 1, 0.7, 1)
        _Strength ("Strength", Range(0, 1)) = 0
        _Grain ("Grain cells (across)", Float) = 120
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZTest Always
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Strength;
            float _Grain;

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

            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float frame = floor(_Time.y * 24.0);
                float n = Hash(floor(uv * float2(_Grain * 1.4, _Grain)) + frame * 17.13);
                float b = frac(uv.y * 2.0 - _Time.y * 0.6);
                float band = smoothstep(0.0, 0.06, b) * smoothstep(0.22, 0.06, b);
                float scan = 0.8 + 0.2 * sin(uv.y * 360.0);
                float2 c = uv * 2.0 - 1.0;
                float edge = saturate(1.0 - dot(c, c));
                float a = (n * n * 0.9 + band * 0.5) * scan * edge * _Strength;
                return fixed4(_Color.rgb * (0.55 + 0.45 * n), saturate(a) * _Color.a);
            }
            ENDCG
        }
    }
}
