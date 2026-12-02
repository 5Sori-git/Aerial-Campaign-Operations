// 선원실 투명 거울(6-352): VRChat 거울(VRCMirrorReflection)이 넣는 반사 텍스처를 그리되, 배경(거울 카메라가 투명 색으로 지운 곳)은 비우고
// 비친 사람만 불투명도(_Udon_ACO_MirrorOpacity — ACO_MirrorToggle이 VRCShader 전역 값으로 넣는다, 로컬)만큼 보인다.
// 아바타 셰이더가 알파를 0으로 쓰는 경우를 위해 색이 있는 곳도 보이는 곳으로 친다(완전한 검정만 비친다).
Shader "ACO/MirrorTransparent"
{
    Properties
    {
        [HideInInspector] _ReflectionTex0("", 2D) = "white" {}
        [HideInInspector] _ReflectionTex1("", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        LOD 100
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "UnityInstancing.cginc"

            sampler2D _ReflectionTex0;
            sampler2D _ReflectionTex1;
            float _Udon_ACO_MirrorOpacity;   // 전역(머티리얼 속성 아님) — 값이 없으면 0(안 보임)

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 refl : TEXCOORD0;
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.refl = ComputeNonStereoScreenPos(o.pos);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 refl = unity_StereoEyeIndex == 0 ? tex2Dproj(_ReflectionTex0, UNITY_PROJ_COORD(i.refl)) : tex2Dproj(_ReflectionTex1, UNITY_PROJ_COORD(i.refl));
                half cover = saturate(max(refl.a, dot(refl.rgb, half3(1, 1, 1)) * 20.0));
                return half4(refl.rgb, cover * saturate(_Udon_ACO_MirrorOpacity));
            }
            ENDCG
        }
    }
}
