// 항모 착함 등화(6-396, ACO_DeckLightsBuilder가 메시를 만든다). 등마다 정점 4개가 한 점(등 자리)에 겹쳐 있고,
// 정점 셰이더가 카메라(VR이면 두 눈 가운데)를 향한 빛 점으로 펼친다 — 실제 조명(Light)은 없다, 드로우콜 하나.
//  - 정점 색 = 등 색, UV0 = 모서리(-1~1), UV1.x = 종류(0 = 늘 켜진 등, 1 = LRLS), UV1.y = 가까이서 크기(m)
//  - 멀어져도 화면에서 _MinAngle(라디안)보다 작아지지 않는다 — 10km 밖에서도 점이 남는다(LRLS는 _LrlsMinScale배)
//  - 안개를 뚫는다: 씬 안개(Exp², unity_FogParams — 날씨 · 구름 속 안개 포함)를 _FogPierce배 밀도로만 받아 빛을 줄인다
//  - LRLS(장거리 정렬 장치): 보는 카메라가 접근 축(_LrlsAim · _LrlsDir — 빌더가 비행 HUD ILS 값으로 넣는다)에서 좌우로 벗어난 각도로
//    색 · 깜빡임이 정해진다 — ±0.38° 주황, ~0.75° 빨강(왼쪽) · 초록(오른쪽), ~4° 느린 깜빡임, ~6° 빠른 깜빡임, 그 밖 · 목표점 앞은 꺼짐
//  - _Intensity: 날씨가 정한다(ACO_Weather.DeckLightLevel — 맑음 은은하게, 시야 나쁜 날 1). LRLS는 늘 1. _MaxDistance 밖은 안 그린다
//  - 붙어 있는 면(갑판 · 함체)에 묻히지 않게 점을 카메라 쪽으로 조금 당긴다
//  - 미리 곱한 알파: 어두운 바다 · 밤에는 빛이 더해지고, 하얀 안개 위에서는 심이 안개색을 등 색으로 덮는다(흰 안개 + 더하기 빛은 안 보인다 — 6-396 확인)
Shader "ACO/DeckLights"
{
    Properties
    {
        _Intensity ("Intensity (set by ACO_Weather)", Range(0, 2)) = 1
        _Brightness ("Brightness", Float) = 3
        _MinAngle ("Min size (rad of view)", Float) = 0.0045
        _Cover ("Core covers background", Range(0, 1)) = 0.85
        _FogPierce ("Fog density scale", Range(0, 1)) = 0.25
        _MaxDistance ("Max distance (m)", Float) = 16000
        [Header(LRLS)]
        _LrlsAim ("Aim point (world, set by builder)", Vector) = (0, 0, 0, 0)
        _LrlsDir ("Landing direction (world, set by builder)", Vector) = (0, 0, 1, 0)
        _LrlsMinScale ("Min size x", Float) = 2
        _LrlsMinRange ("Off closer than (m)", Float) = 20
        _LrlsAmber ("Amber color", Color) = (1, 0.6, 0.08, 1)
        _LrlsLeft ("Left of axis color", Color) = (1, 0.12, 0.08, 1)
        _LrlsRight ("Right of axis color", Color) = (0.15, 1, 0.3, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+40" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0
            #include "UnityCG.cginc"

            float _Intensity, _Brightness, _MinAngle, _Cover, _FogPierce, _MaxDistance, _LrlsMinScale, _LrlsMinRange;
            float4 _LrlsAim, _LrlsDir, _LrlsAmber, _LrlsLeft, _LrlsRight;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 col : TEXCOORD1;   // rgb = 등 색, a = 켜진 정도(밝기 × 래빗 × 안개)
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
                float3 p = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
                float3 toCam = cam - p;
                float d = max(length(toCam), 0.01);
                toCam /= d;
                bool lrls = v.uv1.x > 0.5;
                float size = max(v.uv1.y, d * _MinAngle * (lrls ? _LrlsMinScale : 1));
                float3 rgb = v.color.rgb;
                float k = saturate(_Intensity);
                if (lrls)
                {
                    // 접근 축 기준: 목표점 뒤 거리 a, 축 오른쪽 거리 l(HUD ICLS와 같은 정의)
                    float3 dir = normalize(float3(_LrlsDir.x, 0, _LrlsDir.z));
                    float3 rel = cam - _LrlsAim.xyz;
                    float a = -dot(rel, dir);
                    float l = dot(rel, float3(dir.z, 0, -dir.x));
                    float ang = abs(degrees(atan2(l, max(a, 0.001))));
                    float3 sideCol = l < 0 ? _LrlsLeft.rgb : _LrlsRight.rgb;
                    rgb = ang < 0.38 ? _LrlsAmber.rgb : sideCol;
                    float rate = ang < 0.75 ? 0 : (ang < 4 ? 1 : 3);
                    float blink = rate > 0 ? step(frac(_Time.y * rate), 0.5) : 1;
                    k = (a > _LrlsMinRange && ang < 6) ? blink : 0;
                }
                // 안개를 덜 받는다(Exp² — unity_FogParams.x = 밀도 / sqrt(ln2))
                float f = unity_FogParams.x * _FogPierce * d;
                float fog = saturate(exp2(-f * f));
                float show = d < _MaxDistance ? 1 : 0;
                float lit = k * fog * show;
                o.col = float4(rgb, lit);
                // 카메라를 향한 점 + 붙은 면에 묻히지 않게 카메라 쪽으로
                float3 up = abs(toCam.y) > 0.99 ? float3(1, 0, 0) : float3(0, 1, 0);
                float3 side = normalize(cross(up, toCam));
                float3 vert = cross(toCam, side);
                float3 posWS = p + toCam * min(size, d * 0.3) + (side * v.uv0.x + vert * v.uv0.y) * size * (lit > 0 ? 1 : 0);
                o.pos = UnityWorldToClipPos(posWS);
                o.uv = v.uv0;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float r = length(i.uv);
                // 심 = 등 색 그대로(밝기를 곱하면 하늘색 · 노란색이 하얗게 넘쳐 흰 안개와 구별이 안 된다) + 빛무리만 _Brightness로 더한다
                float a = saturate(1 - r);
                float core = smoothstep(0.35, 0.6, a);
                float halo = a * a * 0.3 * _Brightness;
                return fixed4(i.col.rgb * (core + halo) * i.col.a, core * _Cover * i.col.a);
            }
            ENDCG
        }
    }
    FallBack Off
}
