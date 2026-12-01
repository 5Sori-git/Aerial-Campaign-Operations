// 도장 고르기 카드(6-367 — 데칼 스튜디오 [도장] 탭): 기체 평면도(왼쪽 = 위에서, 오른쪽 = 아래에서)를 실기체와 같은 무늬 계산으로 칠한다.
// 선택한 도장 칸의 옆모습(ACO_PaintCardSide.mat)도 같은 셰이더 — 지도만 옆에서 찍은 것, _ShadeAxis = 옆.
// 카드는 모두 이 머티리얼 하나를 같이 쓴다(UI 배치 · RectMask2D 잘림). 카드마다 다른 값은 RawImage.uvRect에 담는다:
//   uvRect.x = 도장 번호 × 2, uvRect.y = 표시 깃발 × 2(1 = 잠김 — 어둡게), 폭 · 높이 1 → 셰이더가 floor로 번호 · 깃발, 나머지로 칸 안 좌표.
// _PosTex = 평면도 위치 지도(RGB = 기체 좌표, A = 1 칠함 / 0.6 안 칠하는 몸통 / 0.3 다른 부품 / 0 빈칸),
// _NrmTex = 평면도 법선 지도(RGB = 법선 0~1), _ParamTex = 도장 값 표(가로 = 도장 번호, 세로 0 무늬 · 크기 / 1~3 색 A~C 선형).
// 지도 · 표는 설치 도구(ACO_PaintInstaller)가 만든다.
Shader "ACO/PaintCard"
{
    Properties
    {
        [PerRendererData] _MainTex ("Unused (UI)", 2D) = "white" {}
        _PosTex ("Plan position map", 2D) = "black" {}
        _NrmTex ("Plan normal map", 2D) = "black" {}
        _ParamTex ("Scheme params", 2D) = "black" {}
        _ParamWidth ("Param texture width", Float) = 256
        _Back ("Background", Color) = (0.06, 0.16, 0.09, 1)
        _ShadeAxis ("Shade axis (plan = up, side = sideways)", Vector) = (0, 0, 1, 0)
        _Color ("Tint", Color) = (1,1,1,1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float4 world : TEXCOORD1; };

            sampler2D _PosTex, _NrmTex, _ParamTex;
            float _ParamWidth;
            fixed4 _Back, _Color;
            float4 _ShadeAxis;
            float4 _ClipRect;

            #include "ACO_PaintPatterns.cginc"

            v2f vert(appdata v)
            {
                v2f o;
                o.world = v.vertex;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            float4 Param(float idx, float row) { return tex2Dlod(_ParamTex, float4((idx + 0.5) / _ParamWidth, (row + 0.5) / 4.0, 0, 0)); }

            fixed4 frag(v2f i) : SV_Target
            {
                float idx = floor(i.uv.x * 0.5);
                float flags = floor(i.uv.y * 0.5);
                float2 uv = float2(i.uv.x - idx * 2.0, i.uv.y - flags * 2.0);
                float4 P = tex2Dlod(_PosTex, float4(uv, 0, 0));
                // 무늬 경계 4점 평균용 — 기체 윤곽에서는 위치가 튀므로 한 픽셀 폭을 0.12m로 묶는다
                float3 dpx = ddx(P.xyz), dpy = ddy(P.xyz);
                dpx *= min(1.0, 0.12 / max(length(dpx), 1e-5));
                dpy *= min(1.0, 0.12 / max(length(dpy), 1e-5));
                fixed3 col;
                if (P.a < 0.1) { col = _Back.rgb; }
                else
                {
                    float3 n = normalize(tex2Dlod(_NrmTex, float4(uv, 0, 0)).xyz * 2.0 - 1.0);
                    float shade = 0.55 + 0.45 * abs(dot(n, _ShadeAxis.xyz));   // 평면도 = 위를 본 면이 밝게, 옆모습 = 옆을 본 면이 밝게
                    if (P.a > 0.9)
                    {
                        float4 m = idx < 0 ? float4(0, 1, 0, 0) : Param(idx, 0);   // -1 = 원래 도장
                        int mode = (int)round(m.x);
                        fixed3 baseCol = fixed3(0.42, 0.45, 0.5);
                        col = mode == 0 ? baseCol : ACO_PaintAA(mode, P.xyz, dpx, dpy, n, baseCol, Param(idx, 1).rgb, Param(idx, 2).rgb, Param(idx, 3).rgb, m.y);
                    }
                    else { col = P.a > 0.5 ? fixed3(0.25, 0.25, 0.27) : fixed3(0.42, 0.45, 0.5); }
                    col *= shade;
                    if (flags > 0.5) { col = lerp(col, dot(col, fixed3(0.3, 0.59, 0.11)).xxx, 0.6); col = lerp(_Back.rgb, col * 0.25, 0.9); }   // 잠김: 채도 60% 빼고 밝기 약 25%(사용자 "미소유 도장은 좀 어둡게")
                }
                fixed4 o = fixed4(col, 1) * i.color;
                #ifdef UNITY_UI_CLIP_RECT
                o.a *= UnityGet2DClipping(i.world.xy, _ClipRect);
                #endif
                return o;
            }
            ENDCG
        }
    }
}
