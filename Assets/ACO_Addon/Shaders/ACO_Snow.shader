// 눈송이(ACO_Rain 눈 모드 — 6-394). 빗방울과 같은 메시(ACO_RainDrops — 방울마다 정점 4개가 단위 상자 안 한 점에 겹침)를 쓰고,
// 정점 셰이더가 카메라 둘레 _Box(m) 상자 안에서 반복(wrap)시켜 끝없는 눈을 만든다 — Udon은 프레임마다 카메라 속도만 넘긴다.
//  - 송이는 월드에 붙어 천천히 떨어지며(_FallSpeed + _WindVel) 송이마다 다른 위상으로 좌우로 흔들린다(_Sway)
//  - 느리면 둥근 점, 빠르면 상대 속도 방향으로 짧게 늘어난다(길이 = 상대 속도 × _StreakTime, 최대 _MaxLength) — 늘어날수록 흐리게(하얀 벽이 되지 않게)
//  - _Intensity: 송이의 무작위 값이 이보다 작은 것만 그린다(0이면 하나도 안 그린다)
//  - 조종석 안(_NearHide m)과 상자 가장자리(반복 경계)는 흐리게 숨긴다
//  - VR: 두 눈의 가운데를 기준으로 반복·방향을 정한다
Shader "ACO/Snow"
{
    Properties
    {
        _Color ("Color (A = opacity)", Color) = (0.95, 0.96, 1, 0.85)
        _Intensity ("Intensity", Range(0, 1)) = 1
        _Box ("Box size (m)", Float) = 32
        _FallSpeed ("Fall speed (m/s)", Float) = 1.6
        _WindVel ("Wind (m/s, xyz)", Vector) = (1.5, 0, 0.8, 0)
        _Sway ("Sway (m)", Float) = 0.5
        _SwaySpeed ("Sway speed", Float) = 1.2
        _CamVel ("Camera velocity (set by ACO_Rain)", Vector) = (0, 0, 0, 0)
        _Size ("Flake size (m)", Float) = 0.06
        _StreakTime ("Streak length (s of motion)", Float) = 0.012
        _MaxLength ("Max length (m)", Float) = 2.5
        _NearHide ("Hidden closer than (m)", Float) = 1.5
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+50" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            fixed4 _Color;
            float _Intensity, _Box, _FallSpeed, _Sway, _SwaySpeed, _Size, _StreakTime, _MaxLength, _NearHide;
            float4 _WindVel, _CamVel;

            struct appdata
            {
                float4 vertex : POSITION;    // 단위 상자 안 자리
                float2 uv0 : TEXCOORD0;      // x = 폭 방향 -1~1, y = 0(앞) ~ 1(꼬리)
                float2 uv1 : TEXCOORD1;      // x = 무작위
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 data : TEXCOORD0;     // x = 폭 위치, y = 길이 위치, z = 페이드, w = 늘어난 만큼 흐리게
                float3 tint : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            #if defined(USING_STEREO_MATRICES)
                float3 cam = (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
            #else
                float3 cam = _WorldSpaceCameraPos;
            #endif
                // 송이마다 다른 위상(자리 해시 — 무작위 값 uv1.x는 보일지 말지에 쓴다)
                float ph = frac(v.vertex.x * 91.7 + v.vertex.z * 37.3 + v.vertex.y * 13.1) * 6.2832;
                float t = _Time.y * _SwaySpeed;
                float3 fall = float3(0, -_FallSpeed, 0) + _WindVel.xyz;
                float3 swayPos = float3(sin(t + ph), 0, cos(t * 0.83 + ph * 1.7)) * _Sway;
                float3 swayVel = float3(cos(t + ph), 0, -0.83 * sin(t * 0.83 + ph * 1.7)) * (_Sway * _SwaySpeed);
                // 월드에 붙어 떨어지는 송이를 카메라 둘레 상자 안으로 반복시킨다
                float3 p = v.vertex.xyz * _Box + fall * _Time.y + swayPos;
                float3 rel = (frac((p - cam) / _Box) - 0.5) * _Box;
                float3 flake = cam + rel;

                float3 relVel = fall + swayVel - _CamVel.xyz;
                float spd = max(length(relVel), 0.001);
                float3 axis = relVel / spd;
                float len = clamp(spd * _StreakTime, _Size, _MaxLength);
                float3 toCam = normalize(cam - flake);
                float3 side = normalize(cross(axis, toCam) + float3(0.0001, 0, 0));
                float d = length(rel);
                float w = max(_Size * 0.5, d * 0.0012);   // 멀어도 한 픽셀쯤은 남게

                float show = v.uv1.x < _Intensity ? 1 : 0;
                float fade = smoothstep(_NearHide, _NearHide + 1.5, d) * (1 - smoothstep(_Box * 0.3, _Box * 0.48, d));
                show *= fade > 0.001 ? 1 : 0;

                // 송이 가운데를 기준으로 앞뒤로 늘린다
                float3 posWS = flake - axis * len * (v.uv0.y - 0.5) * show + side * w * v.uv0.x * show;
                o.pos = UnityWorldToClipPos(posWS);
                o.data = float4(v.uv0.x, v.uv0.y, fade, max(sqrt(_Size / len), 0.25));
                o.tint = _Color.rgb * (ShadeSH9(float4(0, 1, 0, 1)) * 1.0 + _LightColor0.rgb * 0.4);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float dy = i.data.y * 2 - 1;
                float a = _Color.a * i.data.z * i.data.w * saturate(1 - i.data.x * i.data.x) * saturate(1 - dy * dy);
                fixed4 o = fixed4(i.tint, a);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return o;
            }
            ENDCG
        }
    }
    FallBack Off
}
