// 후원 자판기 LED 간판(6-451). 간판 면 UV(0~1)를 _Cols x _Rows 개의 LED 점으로 나누고, 점마다 그 자리 텍스처 색 하나만 낸다.
//  - 텍스처(ACO_Int_vendled.png)에 페이지가 세로로 쌓여 있다: 페이지 k = v가 k * _PageStep ~ k * _PageStep + _PageH
//  - _Hold초 보여 준 뒤 _Trans초 동안 다음 페이지로 넘어간다. 전환은 순서대로 돈다: 0 가로 닦기(흰 빛 띠), 1 위로 밀기, 2 점 디졸브, 3 세로 블라인드
//  - 시간은 _Time — 플레이어마다 따로 돈다(로컬 연출, 동기화 없음)
//  - 멀리서 점이 화면 2px보다 작아지면 점 무늬를 평균 밝기로 흐려 반짝임(모아레)을 막는다
//  - 조명을 받지 않는 발광면. 안개는 받는다
Shader "ACO/LedSign"
{
    Properties
    {
        _MainTex ("Pages", 2D) = "black" {}
        _Pages ("Page count", Float) = 4
        _PageStep ("Page step (v)", Float) = 0.25
        _PageH ("Page height (v)", Float) = 0.17578125
        _Cols ("LED columns", Float) = 300
        _Rows ("LED rows", Float) = 53
        _Hold ("Hold (s)", Float) = 4
        _Trans ("Transition (s)", Float) = 0.6
        _Glow ("Brightness", Float) = 1.3
        _Off ("Unlit LED", Color) = (0.025, 0.03, 0.04, 1)
        _Freeze ("Fixed time for previews (-1 = live)", Float) = -1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Pages, _PageStep, _PageH, _Cols, _Rows, _Hold, _Trans, _Glow, _Freeze;
            float4 _Off;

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
                UNITY_FOG_COORDS(1)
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
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float hash(float2 c)
            {
                return frac(sin(dot(c, float2(127.1, 311.7))) * 43758.5453);
            }

            // 페이지 page의 (u, v) 색. 기울기는 연속 UV에서 받아 멀리서 밉맵이 맞게 고른다
            float3 page(float k, float2 uv, float2 dx, float2 dy)
            {
                uv.y = clamp(uv.y, 0.002, 0.998);
                float2 t = float2(uv.x, k * _PageStep + uv.y * _PageH);
                return tex2Dgrad(_MainTex, t, dx, float2(dy.x, dy.y)).rgb;
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 grid = float2(_Cols, _Rows);
                float2 cell = floor(i.uv * grid);
                float2 c = (cell + 0.5) / grid;                 // 이 LED의 가운데
                float2 dx = ddx(i.uv) * float2(1, _PageH);
                float2 dy = ddy(i.uv) * float2(1, _PageH);

                float time = _Freeze >= 0 ? _Freeze : _Time.y;   // 렌더 확인용 고정 시각
                float per = _Hold + _Trans;
                float n = floor(time / per);
                float f = time - n * per;
                float a = fmod(n, _Pages);
                float b = fmod(n + 1, _Pages);
                float p = saturate((f - _Hold) / _Trans);
                float fx = fmod(n, 4);

                float3 col = page(a, c, dx, dy);
                if (p > 0)
                {
                    if (fx < 0.5)                               // 가로 닦기: 지나가는 자리에 흰 빛 띠
                    {
                        float e = p * 1.15 - 0.075;
                        col = c.x < e - 0.03 ? page(b, c, dx, dy) : (c.x < e ? float3(1, 1, 1) : col);
                    }
                    else if (fx < 1.5)                          // 위로 밀기: 지금 페이지가 올라가고 다음 페이지가 아래에서 들어온다
                    {
                        float v = c.y - p;
                        col = v >= 0 ? page(a, float2(c.x, v), dx, dy) : page(b, float2(c.x, v + 1), dx, dy);
                    }
                    else if (fx < 2.5)                          // 점 디졸브
                    {
                        col = hash(cell) < p ? page(b, c, dx, dy) : col;
                    }
                    else                                        // 세로 블라인드(10열 단위)
                    {
                        col = frac(cell.x / 10) < p ? page(b, c, dx, dy) : col;
                    }
                }
                col *= 0.96 + 0.04 * sin(time * 9 + cell.y * 0.7);   // 약한 주사선 깜빡임

                // LED 점 무늬: 점 지름 0.84칸. 화면에서 한 칸이 작아지면 평균 밝기(0.7)로 흐린다
                float2 q = frac(i.uv * grid) - 0.5;
                float d = length(q);
                float2 w2 = fwidth(i.uv * grid);
                float w = max(w2.x, w2.y);
                float dotMask = 1 - smoothstep(0.42 - w, 0.42 + w, d);
                float mask = lerp(dotMask, 0.7, saturate(w * 2 - 0.5));
                float3 o = lerp(_Off.rgb, col * _Glow, mask);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return float4(o, 1);
            }
            ENDCG
        }
    }
    Fallback "Unlit/Texture"
}
