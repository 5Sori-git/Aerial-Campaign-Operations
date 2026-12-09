// 라거 효과(6-455): 머리를 감싼 구 안쪽에 그려 화면 가장자리만 호박색으로 물들인다. 가운데는 투명, 화면 이동 · 왜곡 없음.
// 눈마다 화면 좌표(0~1)로 가운데에서 떨어진 정도를 재므로 VR · 데스크톱이 같게 보인다. UI 레이어(5)에 두어 VRChat 카메라 사진에 안 찍힌다.
Shader "ACO/DrinkBuzz"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.6, 0.15, 1)
        _Strength ("Strength", Range(0, 1)) = 0
        _Inner ("Clear radius", Range(0, 1.4)) = 0.55
        _Soft ("Edge softness", Range(0.05, 1.5)) = 0.75
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZTest Always
        ZWrite Off
        Cull Front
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
            float _Inner;
            float _Soft;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 sp : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.sp = ComputeNonStereoScreenPos(o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = i.sp.xy / i.sp.w;
                float d = length(uv - 0.5) * 2.0;          // 가운데 0, 변 가운데 1, 모서리 1.41
                float a = smoothstep(_Inner, _Inner + _Soft, d) * _Strength;
                return fixed4(_Color.rgb, a * _Color.a);
            }
            ENDCG
        }
    }
}
