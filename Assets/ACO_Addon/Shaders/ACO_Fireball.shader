// 스칼렛1 운석 착탄 화구(6-407) — 땅에 붙은 빛나는 반구. 구 메시의 중심(물체 원점) 아래는 버린다(바다 위에서도 반구).
//  - 가산: 색 = _Color(HDR — ACO_ScarletIntro가 흰색 → 주황 → 검붉은색으로 줄인다). 가장자리는 시선과 기울수록 옅어져 윤곽이 부드럽다.
//  - 표면이 끓는 듯한 얼룩: 물체 공간 사인 무늬(구가 커져도 무늬가 함께 커진다).
//  - 안개 · 체적 구름층: ACO/FxParticle과 같은 계산이지만 밝은 불이라 안개를 덜 탄다(남는 비율의 제곱근).
Shader "ACO/Fireball"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 0.6, 0.25, 1)
        _Mottle ("Mottle", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Sphere" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Back
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            float4 _Color;
            float _Mottle;
            float _UdonACOFogBottom, _UdonACOFogTop, _UdonACOFogDensity, _UdonACOFogFade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 obj : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float keep : TEXCOORD3;
                float floorY : TEXCOORD4;
                float3 toCam : TEXCOORD5;   // 픽셀 셰이더에서 _WorldSpaceCameraPos 금지(VR D3D11, 6-288)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float VolumeKeep(float3 worldPos, float3 camPos)
            {
                if (_UdonACOFogFade <= 0) { return 1; }
                float3 ray = worldPos - camPos;
                float low = min(camPos.y, worldPos.y);
                float high = max(camPos.y, worldPos.y);
                float overlap = max(min(high, _UdonACOFogTop) - max(low, _UdonACOFogBottom), 0);
                float inside = length(ray) * overlap / max(high - low, 0.001);
                return 1 - (1 - exp(-_UdonACOFogDensity * inside)) * _UdonACOFogFade;
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.obj = v.vertex.xyz;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.floorY = unity_ObjectToWorld._m13;
                float3 camPos = _WorldSpaceCameraPos;
                o.toCam = camPos - o.worldPos;
                float keep = VolumeKeep(o.worldPos, camPos);
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                {
                    UNITY_CALC_FOG_FACTOR_RAW(length(o.worldPos - camPos));
                    keep *= saturate(unityFogFactor);
                }
                #endif
                o.keep = sqrt(saturate(keep));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(i.worldPos.y - i.floorY);
                float3 n = normalize(i.worldNormal);
                float3 v = normalize(i.toCam);
                float facing = saturate(dot(n, v));
                float soft = pow(facing, 0.6);
                float3 p = i.obj * 9;
                float t = _Time.y;
                float m = sin(p.x * 1.7 + t * 0.9) * sin(p.y * 2.3 - t * 1.3) * sin(p.z * 1.9 + t * 0.7);
                float mottle = 1 + _Mottle * m;
                float3 c = _Color.rgb * soft * mottle * i.keep;
                return float4(max(c, 0), 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
