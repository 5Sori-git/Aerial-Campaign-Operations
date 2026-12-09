// F-14 RIO 피닉스 레이더 스코프(6-415 — ACO_PhoenixScope가 MaterialPropertyBlock으로 값을 넣는다).
// 화면 전체(부채꼴 · 링 · 접촉점 · 커서 · 락온 링 · 미사일 · 글자)를 사각형 한 장의 픽셀 셰이더가 그린다 — 겹친 면이 없어 먼 좌표에서도 z-파이팅이 없다(2026-12-06 사용자).
// 계기판 면과도 떨어지게 정점을 카메라 쪽으로 _DepthPull(m)만큼 당기고(시점 공간 — 월드 좌표가 커도 정확) 깊이 오프셋을 준다.
// 값: _C0~_C15 접촉점(x, y = 부채꼴 좌표 · 반지름 1 = 최대 거리, z = 0 보통 / 1 커서 근처 / 2 락온 중 / 3 락온 / 4 락온 불가, w = 1 있음),
//     _Cur(커서 x, y, 락온 진행도, 켜짐), _M0~_M3 미사일(x, y, z = 0 중간유도 / 1 ACTIVE / 2 LOST, w), _Edge(-1 없음 / 0 초록 / 1 노랑 / 2 빨강),
//     _T0~_T5 글자 3줄 × 24자(float 하나에 3자 — 6비트씩), _On(1 = RIO가 보는 중), _FanAngle · _MinRange(스크립트 값),
//     _MT0~_MT3 미사일별 표적(6-445 — x, y 부채꼴 좌표, z = 0 중간유도(점선) / 1 ACTIVE(실선), w = 1 선 그림),
//     _View(6-444 확대: x, y = 화면 기준점에 올 부채꼴 좌표(커서), z = 배율, w = 기준점 부채꼴 y — z < 0.5면 확대 없음).
// 확대(6-444): 부채꼴 · 링 · 방위선 · 가장자리는 배율만큼 커지고(선 굵기는 그대로), 접촉점 · 미사일 · 커서 · 자기 기체 표시는 자리만 옮겨 크기 그대로. 글자는 확대하지 않는다.
// 배치(2026-12-06 사용자 — 정사각형 화면을 채우게): 부채꼴 ±45°를 화면 폭에 맞춰 크게(꼭짓점 아래 가운데, 반지름 0.675), 글자 3줄은 호 위.
// 사각형이 화면 칸에 맞춰 정사각형이 아니면(_Aspect = 가로/세로 — 설치 도구가 머티리얼에 넣는다) 그림은 정사각형 그대로 가운데에 두고 남는 쪽은 바탕색(2026-12-06 사용자 "화면칸에 맞게").
Shader "ACO/PhoenixScope"
{
    Properties
    {
        _BgColor ("Background", Color) = (0.01, 0.035, 0.02, 1)
        _FanColor ("Fan", Color) = (0.02, 0.09, 0.045, 1)
        _GridColor ("Grid", Color) = (0.15, 0.55, 0.25, 1)
        _ContactColor ("Contact", Color) = (1, 0.85, 0.2, 1)
        _DimColor ("Contact (not lockable)", Color) = (0.45, 0.4, 0.15, 1)
        _LockColor ("Lock", Color) = (1, 0.25, 0.2, 1)
        _CursorColor ("Cursor", Color) = (0.85, 1, 0.9, 1)
        _MissileColor ("Missile", Color) = (0.4, 0.9, 1, 1)
        _TextColor ("Text", Color) = (0.45, 1, 0.55, 1)
        _EdgeGreen ("Edge Green", Color) = (0.3, 1, 0.4, 1)
        _EdgeYellow ("Edge Yellow", Color) = (1, 0.85, 0.15, 1)
        _EdgeRed ("Edge Red", Color) = (1, 0.2, 0.15, 1)
        _FanAngle ("Fan Half Angle", Float) = 45
        _MinRange ("Min Range (fraction)", Float) = 0.0667
        _Brightness ("Brightness", Float) = 1.2
        _DepthPull ("Depth Pull (m)", Float) = 0.006
        _Aspect ("Quad Width / Height", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" }
        Cull Back
        Offset -1, -1

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _BgColor, _FanColor, _GridColor, _ContactColor, _DimColor, _LockColor, _CursorColor, _MissileColor, _TextColor;
            fixed4 _EdgeGreen, _EdgeYellow, _EdgeRed;
            float _FanAngle, _MinRange, _Brightness, _DepthPull, _Aspect;
            // 부채꼴 자리(uv): 꼭짓점 · 반지름 — ±45°일 때 폭 0.955(화면 폭), 호 꼭대기 y 0.72. 머티리얼 값이 아니라 여기 고정(예전 머티리얼 값이 남지 않게)
            static const float2 _Origin = float2(0.5, 0.045);
            static const float _Radius = 0.675;

            float4 _C0, _C1, _C2, _C3, _C4, _C5, _C6, _C7, _C8, _C9, _C10, _C11, _C12, _C13, _C14, _C15;
            float _CN;
            float4 _Cur;
            float4 _M0, _M1, _M2, _M3;
            float4 _MT0, _MT1, _MT2, _MT3;
            float _MN;
            float _Edge;
            float4 _T0, _T1, _T2, _T3, _T4, _T5;
            float _On;
            float4 _View;

            static const uint2 FONT[41] = {
                uint2(0u,0u),
                uint2(2738546222u,3u),
                uint2(2286031044u,3u),
                uint2(3292807726u,7u),
                uint2(2734952735u,3u),
                uint2(301246856u,2u),
                uint2(2735225919u,3u),
                uint2(2736227404u,3u),
                uint2(2216829471u,0u),
                uint2(2736211502u,3u),
                uint2(2433697326u,1u),
                uint2(1663026734u,4u),
                uint2(3809986095u,3u),
                uint2(2718991918u,3u),
                uint2(3810051631u,3u),
                uint2(3256321087u,7u),
                uint2(1108837439u,0u),
                uint2(2736686638u,7u),
                uint2(1663026737u,4u),
                uint2(2286030990u,3u),
                uint2(2458132764u,1u),
                uint2(1381078321u,4u),
                uint2(3255862305u,7u),
                uint2(1662703473u,4u),
                uint2(1671089713u,4u),
                uint2(2736309806u,3u),
                uint2(1108854319u,0u),
                uint2(2472068654u,5u),
                uint2(1381484079u,4u),
                uint2(3775333438u,3u),
                uint2(138547359u,1u),
                uint2(2736309809u,3u),
                uint2(353945137u,1u),
                uint2(2874852913u,2u),
                uint2(1654794801u,4u),
                uint2(138553905u,1u),
                uint2(3257016863u,7u),
                uint2(2348810240u,1u),
                uint2(1109533200u,0u),
                uint2(1015808u,0u),
                uint2(207624384u,0u)
            };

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
                float3 vp = UnityObjectToViewPos(v.vertex.xyz);
                float d = length(vp);
                vp *= max(d - _DepthPull, d * 0.5) / max(d, 1e-5);   // 카메라 쪽으로 당긴다(시점 공간)
                o.pos = mul(UNITY_MATRIX_P, float4(vp, 1));
                o.uv = v.uv;
                return o;
            }

            // 선 · 도형(거리 d, 반폭 w — 픽셀 크기 aa로 부드럽게)
            float Stroke(float d, float w, float aa) { return 1 - smoothstep(w - aa, w + aa, d); }

            float SegDist(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a, ba = b - a;
                float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-8));
                return length(pa - ba * h);
            }

            float BoxOutline(float2 q, float h, float w, float aa)
            {
                float2 d = abs(q) - h;
                float outside = length(max(d, 0)) + min(max(d.x, d.y), 0);
                return Stroke(abs(outside), w, aa);
            }

            float BoxFill(float2 q, float h, float aa)
            {
                float2 d = abs(q) - h;
                float s = length(max(d, 0)) + min(max(d.x, d.y), 0);
                return 1 - smoothstep(-aa, aa, s);
            }

            // 괄호(네 모서리) — 반크기 h, 모서리 길이 l
            float Brackets(float2 q, float h, float l, float w, float aa)
            {
                float2 a = abs(q);
                float m = 0;
                m = max(m, Stroke(SegDist(a, float2(h, h), float2(h - l, h)), w, aa));
                m = max(m, Stroke(SegDist(a, float2(h, h), float2(h, h - l)), w, aa));
                return m;
            }

            float CharCode(float4 t0, float4 t1, int col)
            {
                float4 t = col < 12 ? t0 : t1;
                int c = col - (col < 12 ? 0 : 12);
                int comp = c / 3;
                float f = comp == 0 ? t.x : (comp == 1 ? t.y : (comp == 2 ? t.z : t.w));
                int code = (int)(f + 0.5);
                int sh = c - comp * 3;
                code = (code >> (sh * 6)) & 63;
                return code;
            }

            float Glyph(int code, int gx, int gy)
            {
                if (code <= 0 || code >= 41 || gx < 0 || gx > 4 || gy < 0 || gy > 6) { return 0; }
                uint2 g = FONT[code];
                int bit = gy * 5 + gx;
                uint v = bit < 32 ? (g.x >> bit) : (g.y >> (bit - 32));
                return (float)(v & 1u);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = (i.uv - 0.5) * float2(max(_Aspect, 1.0), max(1.0 / max(_Aspect, 1e-3), 1.0)) + 0.5;
                float px = max(fwidth(uv.x), fwidth(uv.y));
                float aa = px * 0.75;
                float3 col = _BgColor.rgb;

                float2 O = _Origin;
                // 확대(6-444): 화면 uv → 부채꼴 좌표(V + ((uv - O)/R - S)/Z). 확대 없으면 그대로(d = uv - O)
                float Z = _View.z < 0.5 ? 1.0 : _View.z;
                float2 S = float2(0, _View.z < 0.5 ? 0 : _View.w);
                float2 V = _View.z < 0.5 ? S : _View.xy;
                float2 d = (V + ((uv - O) / _Radius - S) / Z) * _Radius;
                float r = length(d) / _Radius;
                float ang = degrees(atan2(d.x, max(d.y, 1e-6)));
                bool inFan = d.y > 0 && r <= 1 && abs(ang) <= _FanAngle;
                if (inFan) { col = _FanColor.rgb; }

                float s = sin(radians(_FanAngle)), c = cos(radians(_FanAngle));
                float grid = 0;
                // 거리 링(10 km마다) · 최소 거리
                if (d.y > 0 && abs(ang) <= _FanAngle)
                {
                    float rr = length(d);
                    for (int k = 1; k <= 3; k++) { grid = max(grid, Stroke(abs(rr - _Radius * k / 3.0) * Z, 0.0012, aa) * (k == 3 ? 1 : 0.6)); }
                    float dash = step(0.5, frac(ang / 6.0));
                    grid = max(grid, Stroke(abs(rr - _Radius * _MinRange) * Z, 0.001, aa) * 0.45 * dash);
                }
                // 방위선 0 · ±15 · ±30
                float2 tip = float2(0, _Radius);
                grid = max(grid, Stroke(SegDist(d, 0, tip) * Z, 0.0008, aa) * 0.35);
                float s30 = 0.5, c30 = 0.8660254, s15 = 0.2588190, c15 = 0.9659258;
                grid = max(grid, Stroke(SegDist(d, 0, float2(s30, c30) * _Radius) * Z, 0.0008, aa) * 0.3);
                grid = max(grid, Stroke(SegDist(d, 0, float2(-s30, c30) * _Radius) * Z, 0.0008, aa) * 0.3);
                grid = max(grid, Stroke(SegDist(d, 0, float2(s15, c15) * _Radius) * Z, 0.0008, aa) * 0.2);
                grid = max(grid, Stroke(SegDist(d, 0, float2(-s15, c15) * _Radius) * Z, 0.0008, aa) * 0.2);
                col = lerp(col, _GridColor.rgb, grid);

                // 부채꼴 가장자리(원뿔 경고 색)
                float3 edgeCol = _Edge < -0.5 ? _GridColor.rgb : (_Edge < 0.5 ? _EdgeGreen.rgb : (_Edge < 1.5 ? _EdgeYellow.rgb : _EdgeRed.rgb));
                float edgeW = _Edge < -0.5 ? 0.0014 : 0.0026;
                float edge = max(Stroke(SegDist(d, 0, float2(s, c) * _Radius) * Z, edgeW, aa), Stroke(SegDist(d, 0, float2(-s, c) * _Radius) * Z, edgeW, aa));
                col = lerp(col, edgeCol, edge);

                // 스윕(RIO가 볼 때)
                if (_On > 0.5 && inFan)
                {
                    float sw = _FanAngle * sin(_Time.y * 1.3);
                    float g = exp(-abs(ang - sw) * 0.6) * 0.35;
                    col += _GridColor.rgb * g;
                }

                // 자기 기체(원점 삼각형)
                {
                    float2 q = uv - (O + (S + (0 - V) * Z) * _Radius);
                    float tri = step(-0.008, q.y) * step(q.y, 0.016) * step(abs(q.x), (0.016 - q.y) * 0.5);
                    col = lerp(col, _CursorColor.rgb, tri);
                }

                // 미사일 ↔ 표적 선(6-445 — 접촉점 · 미사일 아래에, 글자 칸 위로는 안 그린다). 중간유도 점선 · ACTIVE 실선, 굵기는 화면 기준
                float4 ms[4] = { _M0, _M1, _M2, _M3 };
                float4 mts[4] = { _MT0, _MT1, _MT2, _MT3 };
                if (uv.y <= 0.765)
                {
                    [loop] for (int ln = 0; ln < 4; ln++)
                    {
                        float4 lm = ms[ln], lt = mts[ln];
                        if (lm.w < 0.5 || lt.w < 0.5) { continue; }
                        float2 la = O + (S + (lm.xy - V) * Z) * _Radius;
                        float2 lb = O + (S + (lt.xy - V) * Z) * _Radius;
                        float dl = SegDist(uv, la, lb);
                        if (dl > 0.01) { continue; }
                        float2 ab = lb - la;
                        float len = max(length(ab), 1e-5);
                        float along = dot(uv - la, ab / len);
                        float dash = lt.z > 0.5 ? 1 : step(0.45, frac(along / 0.018));
                        col = lerp(col, _MissileColor.rgb, Stroke(dl, 0.0009, aa) * 0.75 * dash);
                    }
                }

                // 접촉점
                float4 cs[16] = { _C0, _C1, _C2, _C3, _C4, _C5, _C6, _C7, _C8, _C9, _C10, _C11, _C12, _C13, _C14, _C15 };
                float blink = step(0.5, frac(_Time.y * 4.0));
                [loop] for (int n = 0; n < 16; n++)
                {
                    float4 ct = cs[n];
                    if (ct.w < 0.5) { continue; }
                    float2 q = uv - (O + (S + (ct.xy - V) * Z) * _Radius);
                    if (abs(q.x) > 0.06 || abs(q.y) > 0.06) { continue; }
                    float f = ct.z;
                    float3 cc = f > 3.5 ? _DimColor.rgb : (f > 1.5 ? _LockColor.rgb : _ContactColor.rgb);
                    col = lerp(col, cc, BoxFill(q, 0.008, aa));
                    if (f > 0.5 && f < 1.5) { col = lerp(col, _CursorColor.rgb, Brackets(q, 0.024, 0.01, 0.0014, aa)); }
                    if (f > 1.5 && f < 2.5)
                    {
                        // 락온 중: 진행도만큼 원호(위에서 시계 방향) + 깜빡이는 괄호
                        float a = atan2(q.x, q.y) / (2 * UNITY_PI);
                        a = a < 0 ? a + 1 : a;
                        float arc = Stroke(abs(length(q) - 0.028), 0.0018, aa) * step(a, _Cur.z);
                        col = lerp(col, _LockColor.rgb, arc);
                        col = lerp(col, _LockColor.rgb, Brackets(q, 0.022, 0.009, 0.0014, aa) * blink);
                    }
                    if (f > 2.5 && f < 3.5) { col = lerp(col, _LockColor.rgb, BoxOutline(q, 0.032, 0.0022, aa)); }
                }

                // 미사일
                [loop] for (int m = 0; m < 4; m++)
                {
                    float4 mt = ms[m];
                    if (mt.w < 0.5) { continue; }
                    float2 q = uv - (O + (S + (mt.xy - V) * Z) * _Radius);
                    if (abs(q.x) > 0.04 || abs(q.y) > 0.04) { continue; }
                    float dia = 1 - smoothstep(-aa, aa, abs(q.x) + abs(q.y) - 0.011);
                    if (mt.z < 0.5) { col = lerp(col, _MissileColor.rgb, dia); }
                    else if (mt.z < 1.5) { col = lerp(col, lerp(_MissileColor.rgb, _LockColor.rgb, blink), dia); col = lerp(col, _LockColor.rgb, Stroke(abs(length(q) - 0.02), 0.0015, aa)); }
                    else
                    {
                        float x = max(Stroke(abs(q.x - q.y) * 0.7071, 0.0015, aa), Stroke(abs(q.x + q.y) * 0.7071, 0.0015, aa)) * step(max(abs(q.x), abs(q.y)), 0.011);
                        col = lerp(col, _GridColor.rgb * 0.6, x);
                    }
                }

                // 커서
                if (_Cur.w > 0.5)
                {
                    float2 q = uv - (O + (S + (_Cur.xy - V) * Z) * _Radius);
                    float g0 = 0.012, l = 0.022, w = 0.0013;
                    float cur = 0;
                    cur = max(cur, Stroke(SegDist(q, float2(g0, 0), float2(g0 + l, 0)), w, aa));
                    cur = max(cur, Stroke(SegDist(q, float2(-g0, 0), float2(-g0 - l, 0)), w, aa));
                    cur = max(cur, Stroke(SegDist(q, float2(0, g0), float2(0, g0 + l)), w, aa));
                    cur = max(cur, Stroke(SegDist(q, float2(0, -g0), float2(0, -g0 - l)), w, aa));
                    col = lerp(col, _CursorColor.rgb, cur);
                }

                // 확대 중엔 글자 줄 뒤(0.765 위)를 어둡게 — 확대된 부채꼴 · 링이 글자와 겹치지 않게(접촉점은 스크립트가 이 위엔 놓지 않는다)
                if (Z > 1.01 && uv.y > 0.765) { col = lerp(col, _BgColor.rgb, 0.8); }

                // 글자 3줄(호 꼭대기 0.72 위 — 마지막 줄 아래 끝 0.783)
                float top = 0.965, rowH = 0.068, cellH = 0.046, adv = 0.04, x0 = 0.05;
                float ty = top - uv.y;
                if (ty >= 0 && ty < rowH * 3 && uv.x >= x0 && uv.x < x0 + adv * 24)
                {
                    int row = (int)floor(ty / rowH);
                    float ly = ty - row * rowH;
                    int colI = (int)floor((uv.x - x0) / adv);
                    float lx = uv.x - x0 - colI * adv;
                    float cellW = cellH * 5.0 / 7.0;
                    if (ly < cellH && lx < cellW)
                    {
                        float4 ta = row == 0 ? _T0 : (row == 1 ? _T2 : _T4);
                        float4 tb = row == 0 ? _T1 : (row == 1 ? _T3 : _T5);
                        int code = (int)CharCode(ta, tb, colI);
                        float on = Glyph(code, (int)floor(lx / cellW * 5.0), (int)floor(ly / cellH * 7.0));
                        col = lerp(col, _TextColor.rgb, on);
                    }
                }

                return fixed4(col * _Brightness, 1);
            }
            ENDCG
        }
    }
}
