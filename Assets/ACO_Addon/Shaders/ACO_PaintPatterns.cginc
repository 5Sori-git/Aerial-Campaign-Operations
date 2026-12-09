// 기체 도장 무늬(6-367) — 실기체 셰이더(ACO_AircraftPaint)와 고르기 카드(ACO_PaintCard)가 같이 쓴다.
// p = 기체 좌표(Main.E 로컬 = Blender — X 날개폭(+X = 조종사 오른쪽 — 2026-11-25 조종석 기준으로 재서 바로잡음) · Y 길이(기수 −Y) · Z 위), n = 기체 좌표 법선.
// mode = 무늬 번호(Tools/aco_paint_schemes100.py → ACO_PaintCatalog와 같다), _A~_C = 색(선형), patScale = 위장 · 체크 · 벌집 크기.
#ifndef ACO_PAINT_PATTERNS_INCLUDED
#define ACO_PAINT_PATTERNS_INCLUDED

// 수직 꼬리 끝단 색 시작 높이(2026-11-25 사용자 "헐넘버 크기를 키우고 끝단 안에 들어가게 늘려서 통일" → "거의 위에 딱 붙이고 여유를 약간만" → "이렇게 통일하자"):
// 꼬리 끝 2.35m, 꼬리 헐넘버 글자 2.13 ~ 2.29m(ACO_HUDBuilder.MarkPicker FinMark*) — 그 아래 약 5cm. 끝단이 있는 무늬(3 · 5 · 21 · 22 · 24 · 25 · 26 · 27)가 같이 쓴다.
#define ACO_FIN_CAP_Z 2.08

// ── 노이즈
float h31(float3 p) { p = frac(p * 0.1031); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
float3 h33(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return frac((p.xxy + p.yxx) * p.zyx); }
float vnoise(float3 p)
{
    float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    float a = h31(i), b = h31(i + float3(1,0,0)), c = h31(i + float3(0,1,0)), d = h31(i + float3(1,1,0));
    float e = h31(i + float3(0,0,1)), g = h31(i + float3(1,0,1)), h = h31(i + float3(0,1,1)), k = h31(i + float3(1,1,1));
    return lerp(lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y), lerp(lerp(e, g, f.x), lerp(h, k, f.x), f.y), f.z);
}
float fbm(float3 p) { return vnoise(p) * 0.55 + vnoise(p * 2.1 + 7.3) * 0.3 + vnoise(p * 4.3 + 3.1) * 0.15; }
// 가장 가까운 셀의 무작위 값(보로노이 색)
float3 vcell(float3 p)
{
    float3 i = floor(p), f = frac(p); float best = 9; float3 col = 0;
    for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
    {
        float3 o = float3(x, y, z); float3 r = h33(i + o);
        float d = length(o + r - f);
        if (d < best) { best = d; col = h33(i + o + 17.0); }
    }
    return col;
}
// 가벼운 판(2026-11-25 사용자 "8개로 해볼까?"): 점이 있는 쪽 절반의 2×2×2 칸만 본다(27 → 8칸). 가장 가까운 점이 그 밖에 있을 때만 조금 다르다.
float3 vcell8(float3 p)
{
    float3 i = floor(p), f = frac(p); float3 b = step(0.5, f) - 1.0;   // 축마다 {-1, 0} 또는 {0, 1}
    float best = 9; float3 col = 0;
    for (int z = 0; z <= 1; z++) for (int y = 0; y <= 1; y++) for (int x = 0; x <= 1; x++)
    {
        float3 o = b + float3(x, y, z); float3 r = h33(i + o);
        float d = length(o + r - f);
        if (d < best) { best = d; col = h33(i + o + 17.0); }
    }
    return col;
}
#ifndef ACO_VCELL
#define ACO_VCELL vcell8   // 조각 무늬(2 · 10 · 15 · 24)가 쓰는 칸 찾기 — 비교할 때만 vcell(27칸)로 바꾼다
#endif
fixed3 pick3(float v, float t1, float t2, fixed3 a, fixed3 b, fixed3 c) { return v < t1 ? a : (v < t2 ? b : c); }

// 수직 꼬리 전체(양면, 뿌리 · 러더 아래까지) = 1 — 무늬 23(꼬리 투톤) · 26(검은 꼬리)이 같이 쓴다. 꼬리 면을 레이캐스트로 재서 정함(23 설명 참고).
float ACO_FinMask(float3 p, float3 n, float4 finUV, float3 pr)
{
    // F-14(finUV.z 3 · 4 — 6-412): 수직꼬리 · 방향타는 몸통과 떨어진 조각이라 굽을 때 조각째 3(꼬리) · 4(그 밖)로 적었다 — 경계가 조각 이음매 그대로
    if (finUV.z > 2.5) return finUV.z < 3.5 ? 1 : 0;
    // F-35B(finUV.z > 0.5 — 6-376): 굽을 때 꼬리 면 정점(꼬리 면에서 ±0.12m · 꼬리 앞뒤 안)을 1, 그 밖을 2로 적었다 — 그 경계로 정한다.
    // F/A-18 식(법선 · 높이 조건)은 F-35B 꼬리 뿌리(러더 힌지 홈 · 어깨)에서 법선이 뒤집혀 안쪽 아래에 톱니 · 홈이 생겼다(사용자 2026-11-28)
    // 안쪽 아래(꼬리 면 안쪽 · 뿌리 z 0.12 아래)는 실제 좌표의 곧은 두 면으로 자른다 — 뿌리 높이 z −0.06 위 · 꼬리 면에서 안쪽 9cm 안(사용자 2026-11-28 "안쪽 뿌리가 울퉁불퉁 — 일자로":
    // 정점 표시 · 법선으로 정하면 뿌리 모서리의 앞전 필렛 · 러더 힌지 정점(z 0.03 ~ 0.05)에서 V자 · 계단이 생겼다). F-35B 꼬리 치수는 ACO_F35BPaint와 같다
    if (finUV.z > 0.5)
    {
        float dpl = abs(pr.x) - (1.46 + 0.38 * (pr.z - 0.03));
        if (dpl < 0.0 && pr.z < 0.12 && pr.y > 4.2 && (n.x * sign(pr.x) < 0.0 || pr.z > -0.06))   // 바깥 꼬리 붐 옆벽(바깥을 보고 더 낮음)은 아래 정점 표시로
        {
            float hf = (pr.z - 0.03) / 1.88;
            return (pr.z > -0.06 && (dpl > -0.09 || n.x * sign(pr.x) < -0.3) && pr.y > 4.46 + 1.91 * hf - 0.10 && pr.y < 6.76 + 0.89 * hf + 0.40) ? 1 : 0;   // 뿌리 페어링 혹(꼬리 면에서 더 안쪽)은 법선으로
        }
        return finUV.z < 1.5 ? 1 : 0;
    }
    float ax = abs(p.x);
    float sx = n.x * sign(p.x);
    // 바깥 면은 접힘선(z −0.12)까지, 안쪽 면은 등판 골짜기 벽(법선이 위로 기움)에 번지지 않게 ax 0.95 + 꼬리 면 법선
    float outerSide = sx > 0.2 ? 1 : 0;
    // 안쪽 뒤(러더 아래)는 꼬리 면이 z −0.15까지 내려온다 — z −0.04 아래는 꼬리 면 법선(가운데를 정면으로, sx < −0.85)만
    float zMin = outerSide > 0 ? -0.12 : -0.16;
    float axMin = outerSide > 0 ? 0.88 : 0.95;
    float fin = (p.y > 3.55 && p.y < 7.1 && p.z > zMin && ax > axMin + 0.38 * p.z) ? 1 : 0;
    if (p.z < 0.05 && sx > 0.2 && n.z > 0.15) fin = 0;
    if (outerSide < 0.5 && p.z < -0.04 && sx > -0.85) fin = 0;
    return fin;
}

// 꼭짓점 5개 별의 거리(안쪽 음수) — q.y가 위, r = 바깥 반지름, rf = 안쪽 비율(무늬 27 별 띠)
float ACO_Star5(float2 q, float r, float rf)
{
    const float2 k1 = float2(0.809016994, -0.587785252);
    const float2 k2 = float2(-k1.x, k1.y);
    q.x = abs(q.x);
    q -= 2.0 * max(dot(k1, q), 0.0) * k1;
    q -= 2.0 * max(dot(k2, q), 0.0) * k2;
    q.x = abs(q.x);
    q.y -= r;
    float2 ba = rf * float2(-k1.y, k1.x) - float2(0, 1);
    float h = clamp(dot(q, ba) / dot(ba, ba), 0.0, r);
    return length(q - ba * h) * sign(q.y * ba.x - q.x * ba.y);
}

// F-14 옆구리 사선 띠 자리(25 · 26 · 27 — 2026-12-07 사용자 참고 그림 "스트라이프 있는 도장 위치조정(이미지에 보이는 위치로)"): 실제 좌표(pt)로 잰다 —
// 앞 조종석 캐노피 턱(y −3.8 · z 0.05)에서 아래 뒤로 내려가 흡입구 앞 동체 아래(y −2.7 · z −1.2)로, 킬마크 뒤 · 라운델 앞. 옮긴 좌표(p)로는 앞 동체가 늘어나 자리 · 기울기가 달랐다.
// d · u는 E 식과 같은 단위(줄 |d| 0.17 · a = d / 1.141)로 돌려준다 — 띠 폭은 E와 같다(그림 폭 약 0.3m와 같음). 턱 바로 밑(z > −0.16)은 콜사인 자리라 비운다.
// side = 줄을 그리는 면(옆면 + 배로 이어지는 면), flank = 옆면(쉐브론 · 별은 여기만)
void ACO_F14Flank(float3 pt, float3 n, out float side, out float flank, out float d, out float u)
{
    float axr = abs(pt.x);
    flank = (abs(n.x) > 0.6 && axr < 0.8 && pt.z > -1.3 && pt.z < -0.16 && pt.y < -1.3) ? 1 : 0;
    side = flank;
    if (n.z < -0.3 && axr < 0.75 && pt.z < -0.9 && pt.y < -1.3) side = 1;
    float dy = pt.y + 3.34, dz = pt.z + 0.5;
    d = (dy + 0.91 * dz) / 1.352 * 1.141;
    u = (dz - 0.91 * dy) / 1.352;
}

// fin = 꼬리 기준 실제 미터 좌표(6-376 — F-35B만 굽는다, TEXCOORD3): x 앞전에서 뒤로, y 꼬리 꼭대기 띠 아래로 깊이, z 1 = F-35B 꼬리 · 2 = F-35B 그 밖(동체 등) · 3 = F-14 꼬리 · 4 = F-14 그 밖(6-412 — 그 밖이면 x = 부위 1 가변익 · 2 수평꼬리 · 0 동체), w 그 높이 꼬리 앞뒤 폭(m — 높이에 선형이라 보간해도 정확). E는 0(없음).
// pr = F-35B 실제 좌표(Main.E 로컬, 미터 — TEXCOORD4, 6-376): F/A-18 좌표로 옮긴 p는 부위마다 늘어나는 비율이 달라(기수 길이 1.8배 등)
// 칸 · 벌집 · 별 · 위장 무늬가 찌그러졌다(사용자 2026-11-28) — 반복 무늬의 모양은 pr로, 자리(날개 끝 · 꼬리 · 기수 등)는 p로 정한다. E는 pr = p.
fixed3 ACO_Paint(int mode, float3 p, float3 n, fixed3 baseCol, fixed3 _A, fixed3 _B, fixed3 _C, float patScale, float4 finUV, float3 pr)
{
    float ax = abs(p.x);

    float tail = (p.z > 0.85 && p.y > 3.0 && ax > 0.55) ? 1 : 0;
    float nose = p.y < -7.2 ? 1 : 0;
    float tip = ax > 4.9 ? 1 : 0;
    float wingAny = (ax > 1.9 && p.z < 0.6 && p.y < 5.2) ? 1 : 0;
    // 형식 코드(UV3.z): 0 = F/A-18(E/F), 1 · 2 = F-35B(꼬리 · 그 밖 — 6-376), 3 · 4 = F-14(꼬리 · 그 밖 — 6-412). F-35B · F-14는 실제 좌표(pr)가 있다
    bool f14 = finUV.z > 2.5;
    bool f35 = finUV.z > 0.5 && !f14;
    bool realXY = finUV.z > 0.5;
    float3 pt = realXY ? pr : p;
    float3 q = pt / max(patScale, 0.01);
    // F-35B 날개 자리는 실제 좌표로(뿌리 선이 곧게 — 옮긴 좌표는 뿌리에서 섞여 경계가 물결쳤다, 사용자 2026-11-28 "한쪽 날개 뿌리 찌그러짐")
    if (f35) wingAny = (abs(pt.x) > 1.95 && pt.z < 0.3 && pt.y < 5.3) ? 1 : 0;
    // F-14(6-412): 가변익 · 수평꼬리는 굽을 때 적은 부위 표시(UV3.x 1 = 가변익 · 2 = 수평꼬리)로 — 글러브 · 엔진 덮개가 날개 · 수평꼬리 자리로 잡히지 않게.
    // 날개를 접어도 표시가 정점에 붙어 같이 움직인다. htOk = 수평꼬리 조건에 곱한다(F/A-18 · F-35B는 1)
    float f14Part = (f14 && finUV.z > 3.5) ? round(finUV.x) : 0;
    if (f14) wingAny = abs(f14Part - 1.0) < 0.5 ? 1 : 0;
    float htOk = f14 ? (abs(f14Part - 2.0) < 0.5 ? 1 : 0) : 1;
    // F-35B 칸 크기: 자리(꼬리 · 기수 · 날개 끝)가 F/A-18보다 작아 같은 칸이면 칸 수가 적고 길쭉해 보였다 — 꼬리 · 날개 끝 0.78배, 기수 0.63배
    float gsz = f35 ? 0.78 : 1.0, gsn = f35 ? 0.63 : 1.0;
    // 1 얼룩 위장

    if (mode == 1) { float v = fbm(q * 0.28); return v < 0.47 ? _A : (v < 0.58 ? _B : (v < 0.66 ? _C : _A)); }
    // 2 스플린터
    if (mode == 2) { float3 c = ACO_VCELL(q * float3(1.6, 0.7, 1.2) * 0.55); return pick3(c.x, 0.38, 0.68, _A, _B, _C); }
    // 3 야간 띠(날개 끝 띠 + 꼬리 위)
    if (mode == 3) { float band = tip * (abs(ax - 5.4) < 0.25 ? 1 : 0); float top = tail * (p.z > ACO_FIN_CAP_Z ? 1 : 0); return max(band, top) > 0 ? _B : _A; }
    // 4 디지털 위장
    if (mode == 4) { float3 qq = floor(q / 0.32) * 0.32; float v = fbm(qq * 0.45); return pick3(v, 0.45, 0.58, _A, _B, _C); }
    // 5 에이스(기수 · 꼬리 위 B, 꼬리 줄 C)
    if (mode == 5) { float dark = max(nose, tail * (p.z > ACO_FIN_CAP_Z ? 1 : 0)); float stripe = tail * (abs(p.z - (ACO_FIN_CAP_Z - 0.15)) < 0.08 ? 1 : 0); fixed3 c = dark > 0 ? _B : _A; return stripe > 0 ? _C : c; }
    // 6 투톤(위 A, 아래 B)
    if (mode == 6) { float f = saturate((n.z + 0.05) * 6.0); return lerp(_B, _A, f); }
    // 7 호랑이(꼬리 · 날개 끝)
    if (mode == 7) { float w = sin((pt.y + pt.z * 0.8) * 3.2 + fbm(pt * 0.6) * 6.0); float zone = max(tail, tip); fixed3 c = zone > 0 ? _B : _A; return (zone > 0 && w > 0.55) ? _C : c; }
    // 8 꼬리 · 기수 체크
    if (mode == 8)
    {
        float tpar = fmod(abs(floor(pt.y / (0.45 * gsz)) + floor(pt.z / (0.45 * gsz))), 2.0);   // 칸 모양은 실제 좌표(F-35B — 6-376)
        float npar = fmod(abs(floor(pt.x / (0.35 * gsn)) + floor(pt.y / (0.35 * gsn))), 2.0);
        // F-35B 기수는 옆면이 비스듬한 각진 단면이라 위에서 내려 찍은 칸이 사선 조각으로 보였다 — 기수 축(z −0.55) 둘레로 감아 찍는다
        if (f35) npar = fmod(abs(floor(pt.y / (0.35 * gsn)) + floor(atan2(pt.x, pt.z + 0.55) * 0.36 / (0.35 * gsn))), 2.0);
        fixed3 c = nose > 0 ? _B : _A;
        if (tail > 0 && p.z > 1.35) c = tpar > 0.5 ? _C : _B;
        if (p.y < -6.0 && p.y > -7.6) c = npar > 0.5 ? _C : _B;
        return c;
    }
    // 9 · 11 전체 체크(11 = 큰 체크 — 크기는 patScale)
    if (mode == 9 || mode == 11) { float par = fmod(abs(floor(q.x / 1.1) + floor(q.y / 1.1) + floor(q.z / 1.1)), 2.0); return par > 0.5 ? _B : _A; }
    // 10 다즐
    if (mode == 10)
    {
        float3 c = ACO_VCELL(q * float3(1.0, 0.7, 1.0) * 0.2);
        float ang = c.x * 3.14159; float freq = c.y * 6.0 + 8.0;
        float proj = q.x * cos(ang) + q.y * sin(ang) + q.z * 0.6;
        float band = sin(proj * freq) > 0 ? 1 : 0;
        fixed3 dark = c.z > 0.78 ? _C : _B;
        return band > 0 ? dark : _A;
    }
    // 15 넓은 다즐
    if (mode == 15)
    {
        float3 c = ACO_VCELL(q * float3(1.0, 0.7, 1.0) * 0.22);
        float ang = c.x * 3.14159; float freq = c.y * 2.2 + 1.6;
        float proj = q.x * cos(ang) + q.y * sin(ang) + q.z * 0.6;
        float band = sin(proj * freq) > 0 ? 1 : 0;
        fixed3 dark = c.z > 0.62 ? _C : _B;
        return band > 0 ? dark : _A;
    }
    // 12 · 13 한쪽 날개(12 = 왼쪽 = −X, 13 = 오른쪽 = +X — 2026-11-25 사용자 "이름이 오른쪽 왼쪽 반대" → 조종석 기준으로 재서 바로잡음), 14 양쪽 날개 사선
    if (mode == 12) { return (wingAny > 0 && p.x < 0) ? _B : _A; }
    if (mode == 13) { return (wingAny > 0 && p.x > 0) ? _B : _A; }
    if (mode == 14) { float lineY = (ax - 2.22) * 2.8 - 0.77; return (wingAny > 0 && p.y < lineY) ? _B : _A; }
    // 28 = 14 + 수직 꼬리 · 수평 꼬리(사용자 참고 사진 "사선날개 도장에 꼬리날개도 이렇게" → 그림 "색칠 방향이 이쪽이야, 수평꼬리날개도 칠해줘"):
    // 수직 꼬리(양면)는 앞전 뿌리 → 뒷전 약 45% 높이 사선 위를 B(아래 뒤쪽 쐐기만 몸색), 수평 꼬리는 전체 B
    // 29 = 사선 날개(다크)용(사용자 "어두운 버전은 좀 다르게 — 수평미익 도색을 빼고, 수직미익 전체를 도색"): 날개 사선 + 수직 꼬리 전체(양면) B, 수평 꼬리는 몸색
    if (mode == 29)
    {
        // 수직 꼬리 안쪽 면(가운데를 봄)은 칠하지 않고 몸색(사용자 "수직미익 안쪽은 도색에서 빼고 검게") — 바깥 면 · 꼭대기만 B
        if (ACO_FinMask(p, n, finUV, pt) > 0.5)
        {
            float sxi = n.x * sign(p.x);
            return (sxi < -0.2 || (sxi < 0.2 && p.z < 0.3)) ? _A : _B;
        }
        float lineY = (ax - 2.22) * 2.8 - 0.77;
        return (wingAny > 0 && p.y < lineY) ? _B : _A;
    }
    if (mode == 28)
    {
        if (ACO_FinMask(p, n, finUV, pt) > 0.5) return p.z > 0.355 * (p.y - 3.6) ? _B : _A;
        // 수평 꼬리(재서 얻음: z 약 −0.74, 앞전 뿌리 (|x| 1.2, y 5.2), 뒷전 y 약 7.8 ~ 8.4, 끝 |x| 3.4) — 사용자 "앞쪽 뿌리에서 나와서 뒤쪽 중간쯤에 끝나게":
        // 앞전 뿌리 → 뒷전 가운데(|x| 2.3, y 8.4) 사선의 바깥쪽을 B
        if (htOk > 0.5 && p.y > 5.0 && ax > 1.15 && p.z < -0.4 && p.z > -1.0) return ax > 1.2 + (p.y - 5.2) / 2.9 ? _B : _A;
        float lineY = (ax - 2.22) * 2.8 - 0.77;
        return (wingAny > 0 && p.y < lineY) ? _B : _A;
    }
    // 16 인베이전 스트라이프: 주날개(3.0~4.6m)와 날개 뒤 몸통 아래(날개 뿌리 모서리선 아래)에 C · B · C · B · C
    if (mode == 16)
    {
        float wt = (ax - 3.0) / 0.32;
        float ft = (p.y - 3.9) / 0.30;
        float wIn = (wingAny > 0 && wt >= 0 && wt < 5) ? 1 : 0;
        float body = (p.z < -0.46 && ax < 1.4) ? 1 : 0;
        if (f14) body = (n.z < -0.3 && abs(pt.x) < 1.6 && pt.z < -0.9) ? 1 : 0;   // F-14(6-412): 배만 — 옮긴 높이로 재면 엔진 사이 등판(z 약 −0.5)까지 띠가 올라왔다
        float fIn = (body > 0 && ft >= 0 && ft < 5) ? 1 : 0;
        if (wIn > 0) return fmod(floor(wt), 2.0) < 0.5 ? _C : _B;
        if (fIn > 0) return fmod(floor(ft), 2.0) < 0.5 ? _C : _B;
        return _A;
    }
    // 17 번개
    if (mode == 17)
    {
        float tri = abs(frac(p.y * 0.32) * 2.0 - 1.0) * 2.0 - 1.0;
        float zc = f14 ? (-0.40 + 0.26 * tri) : (-0.05 + 0.32 * tri);   // F-14(6-412): 캐노피 턱이 z 0.05로 낮아 E 높이면 번개가 턱 · 틀까지 올라왔다 — 옆면 가운데로
        float side = (abs(n.x) > 0.45 && ax < 1.7) ? 1 : 0;
        float bolt = side * (abs(p.z - zc) < 0.11 ? 1 : 0);
        if (f14)
        {
            // F-14(6-412 근접 점검 2): 옮긴 좌표 · 법선 조건만으로는 등판 옆 · 글러브 · 흡입구 안벽까지 같은 높이에 걸려 노란 조각이 흩어졌다 —
            // 실제 좌표로 바깥을 보는 옆면 두 곳만: 앞동체(y < −2, |x| < 0.8) · 흡입구 바깥벽(y −2 ~ 3, |x| > 1.5 — 그 뒤 엔진 아래쪽은 짧은 조각만 남아 뺌)
            float pax17 = abs(pt.x);
            float out17 = n.x * (pt.x >= 0 ? 1.0 : -1.0);
            float tri4 = abs(frac(pt.y * 0.32) * 2.0 - 1.0) * 2.0 - 1.0;
            float zc4 = -0.40 + 0.22 * tri4;
            float zone = ((pt.y < -2.0 && pax17 < 0.8) || (pt.y >= -2.0 && pt.y < 3.0 && pax17 > 1.5)) ? 1 : 0;
            bolt = (out17 > 0.6 && abs(n.z) < 0.6 && zone > 0 && abs(pt.z - zc4) < 0.10) ? 1 : 0;
        }
        float wtri = abs(frac(ax * 0.45) * 2.0 - 1.0) * 2.0 - 1.0;
        float wbolt = wingAny * (abs(p.y - (0.6 + 0.5 * wtri)) < 0.16 ? 1 : 0);
        return max(bolt, wbolt) > 0 ? _B : _A;
    }
    // 18 그라데이션
    if (mode == 18)
    {
        float t = smoothstep(-8.0, 8.0, p.y);
        fixed3 c = lerp(_A, _B, t);
        return lerp(c, _C, saturate(-n.z) * 0.35);
    }
    // 19 벌집
    if (mode == 19)
    {
        float2 uv = abs(n.z) > 0.5 ? q.xy : q.yz;
        uv /= 0.55;
        const float2 r = float2(1.0, 1.7320508);
        float2 h = r * 0.5;
        float2 a = uv - r * floor(uv / r) - h;
        float2 b = (uv - h) - r * floor((uv - h) / r) - h;
        float2 g = dot(a, a) < dot(b, b) ? a : b;
        float2 id = uv - g;
        float hd = max(abs(g.x) * 0.5 + abs(g.y) * 0.8660254, abs(g.x));
        if (0.5 - hd < 0.07) return _B;
        // 칸 번호 = 칸 중심 / 반 칸 간격을 반올림한 정수. 예전 floor(id * 2)는 중심 x가 정확히 0.5배수라
        // 부동소수 오차로 픽셀마다 정수 경계를 오가며 강조 칸이 노이즈처럼 깨졌다(2026-11-25 사용자 스크린샷).
        float2 ci = round(id / h);
        return h31(float3(ci, 3.0)) > 0.82 ? _C : _A;
    }
    // 20 꼬리 · 날개 끝 색
    if (mode == 20)
    {
        float tt = tail * (p.z > 1.45 ? 1 : 0);
        float te = tail * (abs(p.z - 1.45) < 0.06 ? 1 : 0);
        float wt = (ax > 5.2 && wingAny > 0) ? 1 : 0;
        float we = (abs(ax - 5.2) < 0.06 && wingAny > 0) ? 1 : 0;
        if (max(te, we) > 0) return _C;
        return max(tt, wt) > 0 ? _B : _A;
    }
    // 21 체크 끝 + 2색 얼룩, 22 몸 단색 + 날개 끝 체크만(기수 고리 없음)
    if (mode == 21 || mode == 22)
    {
        const float CS = 0.22;
        fixed3 dark = fixed3(0.07, 0.075, 0.08);
        float wTip = (wingAny > 0 && ax > 5.25) ? 1 : 0;
        float sTip = (htOk > 0.5 && p.y > 5.5 && ax > 2.75 && p.z < 0.6) ? 1 : 0;
        float fTop = (tail > 0 && p.z > ACO_FIN_CAP_Z) ? 1 : 0;
        float nRing = (mode == 21 && p.y > -7.15 && p.y < -6.6) ? 1 : 0;
        float2 cuv = float2(0, 0);
        float on = 1;
        if (wTip + sTip > 0) cuv = pt.xy;   // 칸 모양은 실제 좌표(F-35B — 6-376), 자리는 p
        else if (fTop > 0) cuv = pt.yz;
        else if (nRing > 0) cuv = float2(pt.y, atan2(p.x, p.z + 0.6) * (f35 ? 0.36 : 0.45));
        else on = 0;
        if (on > 0)
        {
            float2 cc = floor(cuv / (CS * (nRing > 0 ? gsn : gsz)));
            return fmod(abs(cc.x + cc.y), 2.0) < 0.5 ? _C : dark;
        }
        if (mode == 22) return _A;
        float v = fbm(q * 0.30);
        return v > 0.54 ? _B : _A;
    }
    // 23 꼬리 투톤(사용자 참고 사진): 몸 A, 수직 꼬리 전체(양면, 뿌리까지)를 사선으로 — 바깥 면은 앞 · 위 B, 뒤 · 아래 C(앞전 뿌리 → 뒷전 아래쪽), 안쪽 면은 반대
    // 꼬리 면(재서 얻음): 안쪽 ax ≈ 1.04 + 0.38z, 바깥 ax ≈ 1.22 + 0.33z(법선 아래로 −0.3), 뿌리 접힘선 z ≈ −0.12
    // (바깥 아래는 위를 향한 턱 — 법선 z > 0.15면 몸, 안쪽 아래는 몸통 등판 ax < 0.84)
    if (mode == 23)
    {
        float sx = n.x * sign(p.x);
        if (ACO_FinMask(p, n, finUV, pt) < 0.5) return _A;
        // 아래 삼각형은 얕게(뒷전에서 꼬리 높이의 약 40%), 안쪽 면(법선이 가운데를 향함)은 두 색을 바꾼다
        float zb = 0.02 + (p.y - 3.8) * 0.30;
        float inner = (sx < -0.2 || (sx < 0.2 && p.z < 0.3)) ? 1 : 0;  // 안쪽 뿌리 필렛(위를 향함)도 안쪽
        float low = p.z < zb ? 1 : 0;
        return (low != inner) ? _C : _B;
    }
    // 24 위장 + 끝 색(사용자 참고 사진): 몸 전체 각진 3톤 위장(A 밝게 · A/B 중간 · B 어둡게), 주날개 끝 · 수평꼬리 끝 · 수직 꼬리 꼭대기 C(비행 방향과 나란히 자름)
    if (mode == 24)
    {
        float wTip = (wingAny > 0 && ax > 5.0) ? 1 : 0;
        float sTip = (htOk > 0.5 && p.y > 5.5 && ax > 2.9 && p.z < 0.6) ? 1 : 0;
        float fTop = (tail > 0 && p.z > ACO_FIN_CAP_Z) ? 1 : 0;
        if (wTip + sTip + fTop > 0) return _C;
        // 각진 조각 위장(조각 약 0.8 ~ 1.6m — 사용자 "좀 더 촘촘하게", 디지털 계단 버전은 "그냥 직전 걸로")
        float3 c = ACO_VCELL(q * float3(0.9, 0.55, 0.9) * 1.15);
        return pick3(c.x, 0.42, 0.68, _A, lerp(_A, _B, 0.5), _B);
    }
    // 25 어두운 몸 + 가는 줄(사용자 참고 도면 · 사진): 몸 A, 기수 B, 수직 꼬리 꼭대기 · 조종석 뒤 옆구리 사선 평행선 · 뒤 몸통 세로 줄 C
    // 평행선 사이 위(앞 위)를 보는 작은 쉐브론 + 배 아래에서 양쪽 줄이 이어짐(사용자 "쉐브론 몇 개" → "크기만 줄이고 간격 유지 · 동체 하부에서 반대쪽이랑 이어지게" → 기존 다섯 개를 "바꾸자")
    if (mode == 25)
    {
        // 주날개 · 수평꼬리 끝 색은 뺐다(사용자 "주익 끝이랑 수평미익 끝단 색은 지워주고") — 수직 꼬리 꼭대기만
        float fTop = (tail > 0 && p.z > ACO_FIN_CAP_Z) ? 1 : 0;
        if (fTop > 0) return _C;
        // 옆구리 사선 평행선 두 줄(사용자 사진 "이런 느낌" + 슈퍼호넷 참고 그림 위치): 캐노피 뒤 등 옆에서 흡입구 쪽으로 아래 뒤로
        // 몸통 옆 세로면만(재서 얻음: LEX 위 옆면 ax 0.47 ~ 0.55 · z −0.1 ~ 0.3, LEX 아래 흡입구 옆 z −0.3 ~ −0.85 — 둘 다 |n.x| > 0.9,
        // LEX 윗면은 z −0.1 ~ −0.2 · ax 0.6 ~ 1.4 · 위를 향함(|n.x| < 0.55)이라 빠진다) — 사용자 "평행선을 앞으로 당기고 LEX 위에 안 칠해지게"
        // F-35B(finUV.z > 0.5 — 6-376): 조종석 아래가 넓은 흡입구 옆면이라 F/A-18 좌표로 옮겨도 폭이 1m 넘는다 — 폭 조건을 넓힌다(줄이 끊겼다 · 사용자 2026-11-28)
        float sideAx = f14 ? 1.0 : (f35 ? 1.5 : 0.66); float nThr = f14 ? 0.6 : (f35 ? 0.35 : 0.85);   // F-35B는 차인 모서리 · 흡입구 위 경사면도 옆면으로(띠가 끊겼다 · 사용자 2026-11-28)
        float side = (abs(n.x) > nThr && ax < sideAx && p.z > -0.85 && p.z < 0.45 && p.y < -1.0) ? 1 : 0;
        // 동체 아랫면(배)으로 이어 그려 반대쪽 평행선과 만난다(사용자 "아래에서 봤을 때 평행선이 이어지게 — LEX가 아니라 동체 하부에서 반대쪽이랑", LEX 아랫면은 안 칠함)
        // 재서 얻음: 옆면은 z −0.85까지 |n.x| > 0.9, 그 아래 z −0.85 ~ −1.0에서 배로 말려 들어간다(ax 0.3 ~ 0.45, 법선 아래로). d가 x와 상관없어 양쪽 줄이 배 가운데서 그대로 만난다
        if (n.z < -0.3 && ax < 0.7 && p.z < -0.7 && p.z > -1.4 && p.y < -1.0) side = 1;
        float d = (p.y + 3.9) + 0.55 * p.z;   // 캐노피 아래 옆면까지 당김(사용자 그림 "이쯤까지 당기자")
        float u = (p.z - 0.55 * (p.y + 3.9)) / 1.141;
        float flank = abs(n.x) > nThr ? 1 : 0;
        if (f14) ACO_F14Flank(pt, n, side, flank, d, u);   // F-14는 실제 좌표의 제 자리(2026-12-07)
        if (side > 0 && abs(abs(d) - 0.17) < 0.032) return _C;
        if (side > 0 && flank > 0 && abs(d) < 0.075)   // 쉐브론은 옆면에만(배에서는 줄만 이어진다)
        {
            // 띠 좌표: a = 가로(실제 m), u = 띠를 따라 위(앞 위)로(실제 m) — 꼭짓점이 위로 가는 작은 ^ 모양(사용자 "크기만 줄이고 간격은 유지" — 간격 0.26m)
            float a = d / 1.141;
            float k = frac(u / 0.26) * 0.26 + abs(a) * 0.9;
            if (abs(k - 0.13) < 0.022) return _C;
        }
        // 뒤 몸통 옆 세로 가는 줄(꼬리 앞)
        float aft = (abs(n.x) > 0.5 && ax < 1.6 && p.z > -0.9 && p.z < 0.1) ? 1 : 0;
        float aftY = p.y - 3.25;
        if (f14)
        {
            // F-14(6-412 근접 점검 2): 옮긴 y 3.25가 엔진 사이 몸통 안벽(|x| 0.8)과 엔진 덮개 위 모서리(|x| 1.73)에 걸려 빨간 점이 흩어졌다 —
            // 실제 좌표로 엔진 바깥벽(|x| > 1.9, 바깥을 봄)에 세로 줄 하나(y 3.3, z −1.6 ~ −0.1)
            aft = (n.x * (pt.x >= 0 ? 1.0 : -1.0) > 0.6 && abs(n.z) < 0.6 && abs(pt.x) > 1.9 && pt.z > -1.6 && pt.z < -0.1) ? 1 : 0;
            aftY = pt.y - 3.3;
        }
        if (aft > 0 && abs(aftY) < 0.03) return _C;
        return p.y < -6.6 ? _B : _A;
    }
    // 26 쉐브론 띠 · 27 별 띠 + 검은 꼬리(사용자 참고 그림 "평행선 사이 검은 띠와 별무늬, 검은 수직 꼬리날개에 끝단색" → "별이 아니라 쉐브론이네" → "두 버전 다 만들자" — 엠블럼 · 글자 제외):
    // 몸 A, 25와 같은 자리 평행선(C) 사이를 B로 채우고 흰 쉐브론(26) 또는 흰 별(27)(옆면만), 배 아래에서 양쪽이 이어짐, 수직 꼬리 전체 B + 꼭대기 C
    if (mode == 26 || mode == 27)
    {
        if (ACO_FinMask(p, n, finUV, pt) > 0.5) return p.z > ACO_FIN_CAP_Z ? _C : _B;
        // F-35B(finUV.z > 0.5 — 6-376): 조종석 아래가 넓은 흡입구 옆면이라 F/A-18 좌표로 옮겨도 폭이 1m 넘는다 — 폭 조건을 넓힌다(줄이 끊겼다 · 사용자 2026-11-28)
        float sideAx = f14 ? 1.0 : (f35 ? 1.5 : 0.66); float nThr = f14 ? 0.6 : (f35 ? 0.35 : 0.85);   // F-35B는 차인 모서리 · 흡입구 위 경사면도 옆면으로(띠가 끊겼다 · 사용자 2026-11-28)
        float side = (abs(n.x) > nThr && ax < sideAx && p.z > -0.85 && p.z < 0.45 && p.y < -1.0) ? 1 : 0;
        if (n.z < -0.3 && ax < 0.7 && p.z < -0.7 && p.z > -1.4 && p.y < -1.0) side = 1;
        float d = (p.y + 3.9) + 0.55 * p.z;
        float u = (p.z - 0.55 * (p.y + 3.9)) / 1.141;
        float flank = abs(n.x) > nThr ? 1 : 0;
        if (f14) ACO_F14Flank(pt, n, side, flank, d, u);   // F-14는 실제 좌표의 제 자리(2026-12-07)
        if (side > 0 && abs(d) < 0.17 + 0.032)
        {
            if (abs(abs(d) - 0.17) < 0.032) return _C;
            if (flank > 0)
            {
                float a = d / 1.141;
                if (mode == 27)
                {
                    float2 sq = float2(a, frac(u / 0.24) * 0.24 - 0.12);
                    if (ACO_Star5(sq, 0.065, 0.42) < 0.0) return fixed3(0.92, 0.92, 0.9);
                }
                else
                {
                    // 검은 띠 안에 흰 ^(사용자 "쉐브론은 흰색으로 통일, 너무 커" — 별과 같은 흰색, 폭 · 굵기 줄임, 간격 0.2m 그대로)
                    float k = frac(u / 0.20) * 0.20 + abs(a) * 0.9;
                    if (abs(a) < 0.075 && abs(k - 0.10) < 0.02) return fixed3(0.92, 0.92, 0.9);
                }
            }
            return _B;
        }
        // 캐노피 둘레 검은 칠(사용자 참고 사진 "캐노피랑 앞뒤로 검게" → "앞부분은 노즈콘 앞까지만 덮게 안 뾰족하게, 뒷부분은 유선형으로 뾰족하게"):
        // 재서 얻음 — 기수 끝 y −9.23, 레이돔 이음 약 −7.3, 앞유리 틀 −5.8 ~ −4.9, 캐노피 −4.8 ~ −2.3. 앞은 레이돔 이음에서 곧게 자르고, 캐노피 뒤 등에서 −0.3까지 유선형으로 좁아진다
        // 아래 경계는 한 줄의 매끈한 선(사용자 "이 부분이 자연스럽게 이어지게"): 레이돔 이음 z −0.15에서 캐노피 뒤 −2.6까지 완만히 올라가고,
        // 그 뒤로 등 꼭대기(약 0.55)까지 부드럽게 올라가 위에서 보면 유선형으로 뾰족해진다. LEX 윗면(z −0.1 ~ −0.2, ax 0.6 이상)은 선보다 아래라 안 칠한다
        // 사용자 "이 부분 좀 더 얕게 들어가서 뒷부분이 날카롭게 끝나면, 앞부분은 기총구에 딱 맞춰 끊게":
        // 앞 = 기총구(재서 얻음: 기수 위 가운데 y −7.5, 총구 덮개 −7.48 ~ −6.75)에서 곧게. 뒤 = 캐노피 뒤에서 경계가 빨리 등 꼭대기로 올라가(얕게)
        // 등 위에 남은 좁은 띠가 캐노피 뒤 폭(약 0.48)에서 곧게 좁아져 −0.3에서 날카롭게 끝난다
        // → "옆에서 봤을 때 자연스럽게 윗부분이랑 이어지게, 위에서 봤을 때 직선으로 뾰족한 게 아니라 곡선이 좀 들어가게"(사용자 그림: 끝은 캐노피 뒤 약 1.1m):
        // 아래 경계가 캐노피 앞쪽부터 끝(−1.2)까지 한 번에 부드럽게 등 꼭대기로 올라가고, 위에서 보면 폭이 포탄 모양(1 − s²)으로 둥글게 줄어 끝만 뾰족하다
        // → "F형은 어때?"(F 캐노피는 −1.0까지라 꼬리가 유리 밑에 숨음) → "그냥 뒤를 더 늘리고 F형 기준으로 하나만": 캐노피 뒤끝 −1.0(F) 기준, 끝 +0.1 — E형은 등 위로 더 길게 이어진다
        // → "뒷부분을 뒤로 좀 더 늘려도 되니까 약간 뾰족하게": 끝을 캐노피 뒤 1.8m(+0.8)로, 폭은 0.48(1 − s^1.5)(어깨는 둥글고 끝이 더 날카로움)
        if (f14)
        {
            // F-14(6-412 — 실제 좌표): 캐노피 유리 y −4.72 ~ −0.84 · 턱 z 0.05 · 폭 0.4(재서 얻음). E와 같은 모양 — 앞은 앞유리 1.6m 앞(−6.6)에서 곧게,
            // 아래 경계는 턱보다 20cm 아래에서 캐노피 뒤로 등 쪽으로 올라가고, 캐노피 뒤 1.8m(+0.96)까지 포탄 모양으로 좁아진다
            float pax26 = abs(pt.x);
            if (pt.y > -6.6 && pt.y < 0.96 && pax26 < 0.75)
            {
                float zE4 = lerp(-0.45, -0.15, saturate((pt.y + 6.6) / 1.9));
                zE4 = lerp(zE4, 0.0, smoothstep(-1.6, 0.96, pt.y));
                float s4 = saturate((pt.y + 0.84) / 1.8);
                float wT4 = pt.y < -0.84 ? 0.75 : 0.48 * (1.0 - pow(s4, 1.5));
                if (pt.z > zE4 && pax26 < wT4) return _B;
            }
            return _A;
        }
        if (p.y > -7.48 && p.y < 0.8 && ax < 0.7)
        {
            float zEdge = -0.16 + (p.y + 7.48) * 0.06;
            zEdge = lerp(zEdge, 0.42, smoothstep(-2.1, 0.8, p.y));   // 등 꼭대기(약 0.46)보다 조금 아래까지만 — 끝(+0.8)까지 폭 곡선이 모양을 정한다
            float s = saturate((p.y + 1.0) / 1.8);
            float wTail = p.y < -1.0 ? 0.7 : 0.48 * (1.0 - pow(s, 1.5));
            if (p.z > zEdge && ax < wTail) return _B;
        }
        return _A;
    }
    // 30 성조 꼬리(2026-11-25 사용자 "선다운 빼고 다른 걸로" → 후보 "성조 꼬리 괜찮네"): 수직 꼬리 = 위 끝단 B(헐넘버 자리) · 앞쪽 위 별 칸 B + 흰 별 ·
    // 나머지 가로 줄(0.2m, C · 흰 번갈아). 수평 꼬리 끝 · 주날개 끝에도 같은 줄(폭 방향으로). 몸은 A.
    // 꼬리 앞전 y ≈ 3.6 + 0.894z(뿌리 3.6 → 끝 5.7, z 2.35), 뒷전 y ≈ 7.1 − 0.08z(재서 얻음)
    if (mode == 30)
    {
        const fixed3 W = fixed3(0.92, 0.92, 0.9);
        if (ACO_FinMask(p, n, finUV, pt) > 0.5)
        {
            if (p.z > ACO_FIN_CAP_Z) return _B;
            float le = 3.6 + 0.894 * p.z, te = 7.1 - 0.08 * p.z;
            float u = (p.y - le) / max(te - le, 0.3);
            // F-35B 꼬리: 별 칸 뒤 경계도 꼬리 실제 좌표(앞전에서 거리 / 그 높이 꼬리 폭)로 — F/A-18 좌표로 재면 큰 삼각형 보간으로 꺾였다(사용자 2026-11-28 "안쪽이 꺾여 있다")
            bool f35Fin = abs(finUV.z - 1.0) < 0.5;
            bool f14Fin = abs(finUV.z - 3.0) < 0.5;   // F-14 꼬리(6-412) — 같은 방식, 칸 · 별 크기는 F/A-18과 같게(꼬리 크기가 비슷하다)
            if (f35Fin || f14Fin) { u = finUV.x / max(finUV.w, 0.3); }
            if (p.z > ACO_FIN_CAP_Z - 1.0 && u < 0.5)
            {
                if (f35Fin || f14Fin)
                {
                    // F-35B(6-376): 꼬리가 작고 모양이 달라 F/A-18 좌표로 늘린 별이 찌그러졌다(사용자 2026-11-28) — 꼬리 실제 미터 좌표로 별 격자를 반복
                    float RP = f14Fin ? 0.165 : 0.117, CP = f14Fin ? 0.2 : 0.142, SR = f14Fin ? 0.052 : 0.037;
                    float frow = floor(finUV.y / RP);
                    float fzc = (frow + 0.5) * RP;
                    float foff = fmod(frow, 2.0) > 0.5 ? CP * 0.5 : 0.0;
                    float fxc = (floor((finUV.x + foff) / CP) + 0.5) * CP - foff;
                    float FSL = f14Fin ? 1.10 : 1.014;   // 꼬리 앞전 기울기(dy/dz — ACO_F35BPaint · ACO_F14Paint 꼬리 치수)
                    return ACO_Star5(float2((finUV.x - fxc) - FSL * (finUV.y - fzc), fzc - finUV.y), SR, 0.42) < 0 ? W : _B;   // 중심은 앞전 기울기를 따르고 모양은 똑바로
                }
                // 별: 줄마다 반 칸 어긋난 격자(꼬리 앞전과 같은 기울기로 민다)
                float sy = p.y - 0.894 * p.z;
                float row = floor((ACO_FIN_CAP_Z - p.z) / 0.165);
                float zc = ACO_FIN_CAP_Z - (row + 0.5) * 0.165;
                float off = fmod(row, 2.0) > 0.5 ? 0.1 : 0.0;
                float yc = (floor((sy + off) / 0.2) + 0.5) * 0.2 - off + 0.894 * zc;   // 별 중심만 기울기를 따르고 모양은 똑바로
                float2 sq = float2(p.y - yc, p.z - zc);
                return ACO_Star5(sq, 0.052, 0.42) < 0 ? W : _B;
            }
            float band = floor((ACO_FIN_CAP_Z - p.z) / 0.2);
            return fmod(band, 2.0) < 0.5 ? _C : W;
        }
        // 수평 꼬리 끝(바깥 1m)
        if (htOk > 0.5 && p.y > 5.0 && ax > 2.4 && p.z < -0.4 && p.z > -1.0)
        {
            float band = floor((ax - 2.4) / 0.2);
            return fmod(band, 2.0) < 0.5 ? _C : W;
        }
        // 주날개 끝(바깥 약 1.2m)
        if (wingAny > 0 && ax > 4.5)
        {
            float band = floor((ax - 4.5) / 0.24);
            return fmod(band, 2.0) < 0.5 ? _C : W;
        }
        return _A;
    }
    // 31 샤크마우스(2026-11-25 새 그룹 제안 1번 → 참고 사진 → 사용자가 렌더 위에 그린 모양 "분홍색으로 칠해진 페인트 모양으로" → "아래쪽으로 반대편이랑 이어지게" · "입이 아래로 벌린 모양"
    // → "옆에서 볼 때 아랫니가 바닥에 있으면 안 되지, 앞부분은 부드럽게 아래쪽으로" → "방향성은 맞는데 아래쪽이랑 연결되는 부분이 부자연스러워, 이빨 조각도 떨어져 있고 다듬어줘"):
    // 옆면과 턱 밑을 한 장으로 편 좌표 w(옆면 = z, 턱 밑 = 배 높이에서 가운데 쪽으로 간 거리만큼 더 아래)에서 그린다 — 옆에서 턱 밑으로 무늬가 끊기지 않는다.
    //  윗입술: 입꼬리(y −5.5, z −0.55)에서 앞으로 거의 수평 → 앞 끝(레이돔 이음 y −7.44 뒤)에서 반지름 0.3 둥근 모서리로 내려가 턱 밑을 가로지른다.
    //  아랫입술: 입꼬리에서 앞 아래로 사선 → 앞쪽에서 더 급하게 내려가 턱 밑에서 반대편과 V자로 만난다. 이빨은 입술을 따라(길이 방향 좌표) 수직으로 난다.
    //  입술 테두리 B · 입 안 C · 흰 이빨. 눈 = 편대등 뒤쪽 위, 비스듬한 눈꺼풀.
    if (mode == 31)
    {
        const fixed3 W = fixed3(0.95, 0.95, 0.92);
        if (p.y > -7.62 && p.y < -5.3 && ax < 0.8 && p.z > -1.25)
        {
            // 눈(옆면만). F-35B(finUV.z > 0.5 — 6-376)는 눈을 10cm 내린다(사용자 2026-11-28 "35는 눈 위치를 살짝 내리자")
            float eyeDrop = f35 ? 0.10 : 0.0;
            if (abs(n.x) > 0.3 && p.z > -0.28 - eyeDrop)
            {
                const float EY = -6.62;
                float EZ = -0.13 - eyeDrop;
                float2 e = float2((p.y - EY) / 0.15, (p.z - EZ) / 0.085);
                float er = length(e);
                float lid = EZ + 0.02 + (p.y - EY) * 0.22;                        // 눈꺼풀(기수 쪽이 낮다)
                // 굵은 눈꺼풀 선(사용자 "눈썹 부분 더 길고 두껍게"): 눈 앞 0.36m ~ 뒤 0.52m, 두께 약 6cm, 끝은 둥글게
                float ly = clamp(p.y, EY - 0.36, EY + 0.52);
                float lz = EZ + 0.05 + (ly - EY) * 0.22;
                if (length(float2(p.y - ly, p.z - lz)) < 0.03) return _C;
                if (p.z <= lid)
                {
                    if (er < 1.0)
                    {
                        float2 pu = float2((p.y - (EY - 0.03)) / 0.05, (p.z - (EZ + 0.005)) / 0.05);
                        return length(pu) < 1.0 ? _C : W;
                    }
                    if (er < 1.22) return _C;
                }
            }
            const float YF = -7.44, YR = -5.5, ZR = -0.55, ZU0 = -0.62, ZL0 = -1.12, OL = 0.05, RC = 0.30, EX = 1.0, T1 = 0.4;
            float len = YR - YF;
            float t = (p.y - YF) / len;                                           // 0 = 앞 끝 ~ 1 = 입꼬리
            float tc = saturate(t);
            // 편 좌표: 아래를 보는 면일수록 배 가장자리(반폭 hw)에서 가운데 쪽으로 간 만큼 내린다
            float hw = lerp(0.36, 0.47, saturate((p.y + 7.5) / 1.2));
            float w = p.z - saturate((-n.z - 0.35) / 0.45) * max(hw - ax, 0.0);
            // 윗입술 · 앞 끝(둥근 ㄱ자): d = 입술에서 입 안쪽으로 잰 거리, s = 입술을 따라간 길이
            float flatZ = lerp(ZU0, ZR, pow(tc, 1.6));
            float dy = p.y - (YF + RC), dw = (ZU0 - RC) - w;
            float d, s;
            if (dy >= 0.0) { d = flatZ - w; s = dy + RC * 1.5708; }
            else if (dw >= 0.0) { d = p.y - YF; s = -dw; }
            else { d = RC - length(float2(dy, dw)); s = RC * atan2(-dw, -dy); }
            // 아랫입술: 사선 + 앞쪽 추가 내림(턱 밑에서 가운데까지)
            float q1 = saturate(1.0 - t / T1);
            float ext = EX * q1 * sqrt(q1);
            float zL = lerp(ZL0, ZR, tc) - ext;
            float sl = ((ZR - ZL0) + EX * 1.5 / T1 * sqrt(q1)) / len;             // 아랫입술 기울기
            float nrm = sqrt(1.0 + sl * sl);
            float b = (w - zL) / nrm;                                              // 아랫입술에서 수직으로 잰 거리
            if (d > 0.0 && b > 0.0 && t < 1.0)
            {
                float gap = max(flatZ - zL, 0.0);
                float lu = dy >= 0.0 ? min(lerp(0.17, 0.08, tc), gap * 0.5) : 0.15;
                float fu = frac(s / 0.19) - 0.5;
                if (d < lu * saturate(1.0 - abs(fu) * 2.0) && tc < 0.95) return W;
                float s2 = (1.0 - t) * len + ext;                                  // 입꼬리에서 아랫입술을 따라간 길이
                float ll = min(lerp(0.15, 0.07, tc), gap * 0.45) * saturate(1.0 - ext / 0.28);   // 턱 밑 V 꼭짓점 쪽으로 줄여 없앤다(입술이 급히 꺾여 이빨 조각이 떨어져 보였다)
                float fl = frac(s2 / 0.19 + 0.5) - 0.5;
                if (b < ll * saturate(1.0 - abs(fl) * 2.0) && tc < 0.93) return W;
                return _C;
            }
            if (d > -OL && b > -OL && t < 1.0 + OL / len) return _B;               // 입술 테두리
        }
        return _A;
    }
    // 32 불꽃(2026-11-25 새 그룹 2번 → "너무 규칙적" → 참고 이미지(핫로드 불꽃) "이런 느낌으로"):
    // 기수 = 단색(끝 B → 불꽃 뿌리 C로 그라데이션), 레이돔 뒤부터 혀 7개(한쪽, 뿌리 굵고 끝 뾰족) — 혀마다 휘는 중심선(S자 + 끝이 갈고리처럼 말림) · 끝으로 가늘어지는 폭 · 길이가 다르다.
    // 혀 색 = 뿌리 C(노랑) → 끝 B(빨강) 그라데이션, 가는 진한 테두리(B × 0.6). 뒤에 그린 혀가 앞 혀를 덮는다. 동체 둘레(옆 · 위 · 아래) — |x| < 0.75(날개 · LEX 제외).
    if (mode == 32)
    {
        if (p.y < -3.0 && ax < 0.75)
        {
            const float Y0 = -7.7, R = 0.45;
            if (p.y < Y0) return lerp(_B, _C, saturate((p.y + 9.2) / 1.5));
            float zc = lerp(-0.62, -0.30, saturate((p.y + 9.2) / 5.5));         // 동체 중심 높이(기수 → 조종석)
            float lat = atan2(p.z - zc, max(ax, 1e-3)) * R;                    // 둘레 방향 거리(m) — 아래 −0.7 ~ 위 +0.7
            float sdU = 1.0, sU = 0.0;                                         // 혀 전체를 합친 모양까지 거리(안쪽 음수) · 그 혀의 길이 비율
            [loop] for (int i = 0; i < 7; i++)
            {
                float3 hr = h33(float3(i, 3.7, 1.3));
                float L = 2.6 + 2.0 * hr.x;                                     // 길이
                float s = (p.y - Y0) / L;
                if (s < 0.0 || s > 1.0) continue;
                float c0 = (-0.6 + i * 0.205 + (hr.y - 0.5) * 0.08);          // 뿌리 위치(둘레)
                float hook = (fmod(i, 2.0) < 0.5 ? 1.0 : -1.0) * (0.16 + 0.14 * hr.z);
                float c = c0 + (0.04 + 0.05 * hr.y) * sin(s * 4.2 + i * 1.9) + hook * s * s * s * s;   // S자 + 끝 갈고리
                float w0 = 0.11 + 0.05 * hr.z;
                float w = w0 * pow(1.0 - s, 0.55) + 0.13 * pow(saturate(1.0 - s / 0.2), 1.5);   // 반폭(끝으로 가늘어진다) — 뿌리는 넓혀 옆 혀와 겹친다(노즈에서 틈 · 테두리가 안 보이게)
                float sd = abs(lat - c) - w;                                    // 혀 경계까지 거리(안쪽 음수)
                // 두 갈래(사용자 "혀가 중간에 두 갈래로 나뉘는 게 어때?"): 혀 약 2/3가 길이 40 ~ 55%에서 갈라진다 — 긴 갈래는 끝까지, 짧은 갈래는 70%에서 끝, 서로 반대로 벌어진다
                float sf = 0.4 + 0.15 * hr.z;
                if (hr.y > 0.33 && s > sf)
                {
                    float u = (s - sf) / (1.0 - sf);
                    float sep = 1.05 * w0 * pow(u, 0.75);
                    float wa = w * lerp(1.0, 0.62, saturate(u * 2.5));
                    float wb = wa * pow(saturate(1.0 - u / 0.7), 0.55);
                    float cb = c - sep - hook * 0.6 * u * u;
                    sd = min(abs(lat - (c + sep)) - wa, abs(lat - cb) - wb);
                }
                if (sd < sdU) { sdU = sd; sU = s; }
            }
            // 테두리는 합친 모양의 바깥 윤곽에만(겹친 안쪽에는 없다) — 빨간 테두리: 뿌리 굵게 → 끝 가늘게(사용자 "빨간 부분이 뿌리는 굵게, 끝으로 갈수록 얇아지는 느낌")
            if (sdU < 0.0) return sdU > -lerp(0.045, 0.01, sU) ? _B : lerp(_C, lerp(_C, _B, 0.6), saturate(sU * 1.15));   // 안쪽 = 노랑 → 주황, 테두리 = B
        }
        return _A;
    }
    // 33 카운터셰이딩 + 가짜 캐노피(2026-11-25 새 그룹 3번): 위를 보는 면 A(진한 색) · 아래를 보는 면 B(밝은 색), 동체 옆면은 물결 경계(중심 높이 근처).
    // 수직 꼬리는 A. 조종석 바로 아래 배에 가짜 캐노피 C(물방울 모양 — 앞이 길다) + 가운데 프레임(A).
    if (mode == 33)
    {
        // 가짜 캐노피(아래를 보는 면)
        if (n.z < -0.55 && p.y > -6.4 && p.y < -2.9 && ax < 0.5)
        {
            const float YC = -4.45;
            float dy = p.y - YC;
            float ry = dy < 0.0 ? 1.35 : 0.85;
            float e = (dy / ry) * (dy / ry) + (ax / 0.34) * (ax / 0.34);
            if (e < 1.0)
            {
                if (abs(dy + 0.45) < 0.035 || e > 0.86) return _A;               // 프레임(진짜 캐노피 앞유리 아치 y −4.9와 같은 자리 — 사용자 "가로줄이 조금 앞으로") · 가장자리 틀
                return _C;
            }
        }
        if (ACO_FinMask(p, n, finUV, pt) > 0.5) return _A;
        if (abs(n.z) > 0.35 && (ax > 0.75 || p.y > -3.0)) return n.z > 0.0 ? _A : _B;   // 날개 · LEX · 수평 꼬리 · 뒤 동체 = 면 방향
        float zb = lerp(-0.6, -0.42, saturate((p.y + 9.2) / 6.0)) + 0.07 * sin(p.y * 1.9 + 0.6);   // 옆면 물결 경계
        return p.z > zb ? _A : _B;
    }
    // 34 좌우 분할 · 할리퀸(2026-11-25 새 그룹 5번): 조종사 왼쪽 반(−X) B · 오른쪽 반(+X) A — 수직 꼬리도 자기 쪽 색. 등 · 배 가운데에 C 가는 띠(폭 6cm)로 나눈다.
    if (mode == 34)
    {
        if (ax < 0.03) return _C;
        return p.x < 0.0 ? _B : _A;
    }
    // 35 물결 위장(2026-11-25 새 그룹 6번): 기수 → 꼬리로 크게 휘어 흐르는 넓은 띠 3색(A · B · C 반복) — 위에서 보면 S자로 기체를 비스듬히 가로지른다.
    // 띠 = 기체 길이 방향 좌표를 폭 방향 · 높이 · 노이즈로 휜 값의 주기. 띠 폭이 자리마다 조금씩 다르다.
    if (mode == 35)
    {
        // 띠는 길이 방향으로 눕혀(폭 방향 좌표가 주) 기수 → 꼬리로 흐르고, 길이를 따라 크게 S자로 휜다(첫 시안은 가로 줄무늬처럼 보였다)
        // 사용자 "물결이랑은 거리가 멀다" → 경계가 약 6m 파장으로 크게 출렁이게(두 번째 고조파로 물마루를 비대칭으로)
        float u = q.x * 0.36 + q.y * 0.06 + 0.8 * sin(q.y * 0.95 + q.x * 0.3) + 0.28 * sin(q.y * 2.1 + q.x * 0.5 + 1.3) + 0.2 * q.z + 0.35 * (vnoise(q * 0.15) - 0.5);
        float f = frac(u / 2.6);
        return f < 0.36 ? _A : (f < 0.68 ? _B : _C);
    }
    // 36 윤곽선(2026-11-25 새 그룹 7번 다이아몬드 → "생각보다 안 예쁘다, 이렇게 동체 안쪽 따라서 선 그어놓은 거" 참고 그림(어두운 몸 + 주황 · 노랑 선)):
    // 위에서 본 평면 윤곽(LEX · 날개 앞전 · 끝 · 뒷전 · 엔진 옆 · 수평 꼬리 — 평면 지도에서 잼) 22cm 안쪽에 선 B(위 · 아래를 보는 면). 기수는 폭이 좁아
    // 옆면 아래(차인 높이)를 따라 LEX 선과 만난다. 수직 꼬리는 앞전 · 윗변 18cm 안쪽. 몸 A. C는 날개 끝 · 수평 꼬리 끝 바깥 띠.
    if (mode == 36)
    {
        const float LW = 0.035;
        if (f14)
        {
            // F-14(6-412): F-14 평면 윤곽(실제 좌표 — 가변익은 펼친 자세로 잼, 날개를 접으면 선도 날개를 따라 움직인다) 20cm 안쪽 꺾은선.
            // 수직 꼬리는 앞전 · 끝 18cm 안쪽, 글러브 앞(기수 · 조종석 옆)은 옆면 최대 폭 높이의 선.
            if (ACO_FinMask(p, n, finUV, pt) > 0.5)
            {
                float dLE4 = finUV.x * 0.673, dTop4 = finUV.y + 0.256;   // 앞전 기울기 1.10 · 꼬리 끝 1.92 − 끝단 높이 1.664(ACO_F14Paint 꼬리 치수)
                bool onFin4 = abs(finUV.z - 3.0) < 0.5;
                return (onFin4 && abs(min(dLE4, dTop4) - 0.18) < LW) ? _B : _A;
            }
            float pax4 = abs(pt.x);
            if (pt.y < -1.85 && pax4 < 0.9)
            {
                if (pt.y > -6.6 && abs(n.x) > 0.35 && abs(pt.z + 0.78) < LW) return _B;
                return _A;
            }
            if (abs(n.z) > 0.35)
            {
                const float2 P4[16] = {
                    float2(0.694, -1.808), float2(1.450, -1.588), float2(1.880, -0.186), float2(2.341, 1.065), float2(2.689, 2.153), float2(8.139, 4.233), float2(8.239, 4.547), float2(8.160, 4.773),
                    float2(2.865, 4.520), float2(1.964, 4.429), float2(1.939, 5.903), float2(4.290, 8.624), float2(4.290, 8.932), float2(2.102, 8.739), float2(0.500, 8.853), float2(0.000, 9.080) };
                float2 v4 = float2(pax4, pt.y);
                float d4 = 99.0;
                [loop] for (int k4 = 0; k4 < 15; k4++)
                {
                    float2 a4 = P4[k4], e4 = P4[k4 + 1] - P4[k4];
                    d4 = min(d4, length(v4 - a4 - e4 * saturate(dot(v4 - a4, e4) / dot(e4, e4))));
                }
                if (n.z > 0.0)
                {
                    // 등 패널 사각형(E · F-35B와 같은 자리 — 날개 뿌리 앞 동체 위, 캐노피 뒤 글러브 윗면)
                    const float2 Q4[4] = { float2(0.80, -0.50), float2(1.25, -0.50), float2(1.25, 0.80), float2(0.80, 0.80) };
                    for (int g4 = 0; g4 < 4; g4++)
                    {
                        float2 a7 = Q4[g4], e7 = Q4[(g4 + 1) % 4] - a7;
                        d4 = min(d4, length(v4 - a7 - e7 * saturate(dot(v4 - a7, e7) / dot(e7, e7))));
                    }
                }
                if (d4 < LW) return _B;
                if ((wingAny > 0 && pax4 > 8.3) || (htOk > 0.5 && pax4 > 4.35)) return _C;   // 날개 끝 · 수평 꼬리 끝 가장자리
            }
            return _A;
        }
        if (f35)
        {
            // F-35B(6-376, 사용자 2026-11-28 "윤곽선 찌그러짐"): F/A-18 평면 윤곽을 옮긴 좌표로 그리면 선이 F-35B 모서리와 안 맞고 끊겼다 —
            // F-35B 평면 윤곽(실제 좌표로 잼) 20cm 안쪽 꺾은선, 수직 꼬리는 앞전 · 끝 15cm 안쪽, 기수는 차인 모서리 선(옆면).
            if (ACO_FinMask(p, n, finUV, pt) > 0.5)
            {
                float dLE5 = finUV.x * 0.702, dTop5 = finUV.y + 0.207;   // 꼬리 끝 1.91 − 끝단 높이 1.703(ACO_F35BPaint 꼬리 치수)
                bool onFin = abs(finUV.z - 1.0) < 0.5;
                return (onFin && abs(min(dLE5, dTop5) - 0.15) < LW) ? _B : _A;
            }
            float pax = abs(pt.x);
            // 조종석 옆 이음(2026-12-06 사용자 "이부분 튀어서 이상해보이네"): 꺾은선 첫 마디(0.763, −2.815 → 1.289, −2.596)가 흡입구 앞 비탈면에 걸려
            // 옆에서 차인 선 위로 비스듬히 튀어 오른 토막이 됐다 — 그 마디는 흡입구 앞 날카로운 입술(차인 끝 0.84, −3.0 → 입술 윗면 1.28, −2.60)을 따라가 칠할 면이 없다.
            // 첫 마디를 빼서 차인 선은 흡입구 입구에서 끝나고, 꺾은선은 입술 뒤 흡입구 윗면에서 시작한다(입구 자리만 비어 자연스럽다)
            if (pt.y < -3.0)
            {
                if (pt.y > -6.6 && abs(n.x) > 0.35)
                {
                    float zch5 = -0.56 + (pt.y + 6.6) * 0.0944;
                    if (abs(pt.z - zch5) < LW) return _B;
                }
                return _A;
            }
            if (abs(n.z) > 0.35)
            {
                const float2 P5[13] = {
                    float2(1.289, -2.596), float2(1.482, -2.155), float2(1.541, -0.580), float2(1.715, 0.511), float2(5.100, 3.050), float2(5.100, 4.239),
                    float2(1.686, 4.981), float2(1.517, 5.657), float2(3.200, 6.503), float2(3.200, 7.565), float2(1.722, 7.948), float2(1.367, 8.070), float2(0.000, 8.070) };
                float2 v5 = float2(pax, pt.y);
                float d5 = 99.0;
                [loop] for (int k5 = 0; k5 < 12; k5++)
                {
                    float2 a5 = P5[k5], e5 = P5[k5 + 1] - P5[k5];
                    d5 = min(d5, length(v5 - a5 - e5 * saturate(dot(v5 - a5, e5) / dot(e5, e5))));
                }
                if (n.z > 0.0)
                {
                    const float2 Q5[4] = { float2(0.62, -1.30), float2(1.02, -1.30), float2(1.02, -0.20), float2(0.62, -0.20) };
                    for (int g5 = 0; g5 < 4; g5++)
                    {
                        float2 a6 = Q5[g5], e6 = Q5[(g5 + 1) % 4] - a6;
                        d5 = min(d5, length(v5 - a6 - e6 * saturate(dot(v5 - a6, e6) / dot(e6, e6))));
                    }
                }
                // 동체 구간(|x| < 1.8): 흡입구 옆 아래 비탈면(z 약 −0.6, 법선 z ±0.4 ~ 0.7)에도 선이 걸려 옆에서 보면 굵게 일렁이는 띠가 됐다
                // (2026-12-06 사용자 "F-35 외곽선도 뭔가 이상") — 아랫면은 평평한 배(n.z < −0.75)만, 앞쪽(y < 1) 윗면은 차인 위(z > −0.35)만
                bool body5 = pax < 1.8;
                bool okFace5 = !body5 || (n.z > 0.0 ? (pt.y > 1.0 || pt.z > -0.35) : n.z < -0.75);
                if (d5 < LW && okFace5) return _B;
                if (pax > 5.18 || (pax > 3.28 && pt.y > 6.4 && pt.y < 7.72)) return _C;   // 날개 끝 · 수평 꼬리 끝 가장자리
            }
            return _A;
        }

        if (ACO_FinMask(p, n, finUV, pt) > 0.5)
        {
            float dLE = (p.y - (3.6 + 0.894 * p.z)) * 0.745;
            float dTop = 2.35 - p.z;
            float df = min(dLE, dTop);
            return abs(df - 0.18) < LW ? _B : _A;
        }
        if (p.y < -4.3)
        {
            // 기수 차인 선(옆면) — 위 꺾은선 시작(y −4.3)과 만난다
            if (p.y > -8.4 && abs(n.x) > 0.35)
            {
                float zch = lerp(-0.66, -0.18, saturate((p.y + 8.4) / 4.1));
                if (abs(p.z - zch) < LW) return _B;
            }
            return _A;
        }
        if (abs(n.z) > 0.35)
        {
            // 사용자 "등에 선 하나 더, 가운데에서 양쪽이 만나 이어지게, LEX만 빼고 곡선 없이 직선에서 각도만 줘서 꺾어줘":
            // 평면 윤곽을 24cm 안쪽으로 평행 이동해 모서리를 맞댄(미터) 꺾은선 — 윤곽까지 거리로 그리면 안쪽 모서리가 둥글어진다. LEX만 잘게 꺾인 곡선.
            const float2 P[16] = {
                float2(0.462, -4.300), float2(0.779, -3.605), float2(1.093, -2.821), float2(1.327, -2.042), float2(1.483, -1.261), float2(1.561, -0.674),
                float2(1.612, -0.105), float2(5.960, 2.438), float2(5.960, 3.780), float2(1.181, 4.206), float2(1.389, 5.067), float2(1.749, 6.124),
                float2(3.240, 7.792), float2(3.240, 8.580), float2(3.000, 8.760), float2(0.000, 8.760) };
            float2 v = float2(ax, p.y);
            float d = 99.0;
            [loop] for (int k = 0; k < 15; k++)
            {
                float2 a = P[k], e = P[k + 1] - P[k];
                float h = saturate(dot(v - a, e) / dot(e, e));
                d = min(d, length(v - a - e * h));
            }
            // 위를 보는 면: 안쪽 패널선(사용자 그림 — "등쪽에 패널선 같은 거, Y · V자 · 가운데 선은 빼고, 안쪽에 라인 하나씩 더, 양쪽 대칭"):
            // 날개 뿌리 앞 동체 위 작은 사각형(4변). 날개 패널선은 뺐다(사용자 "그냥 날개 쪽 패널선만 다 빼줘")
            if (n.z > 0.0)
            {
                const float2 Q[4] = { float2(0.70, -1.15), float2(1.12, -1.15), float2(1.12, 0.00), float2(0.70, 0.00) };
                for (int g = 0; g < 1; g++)
                {
                    for (int k2 = 0; k2 < 4; k2++)
                    {
                        float2 a2 = Q[g * 4 + k2], e2 = Q[g * 4 + (k2 + 1) % 4] - a2;
                        d = min(d, length(v - a2 - e2 * saturate(dot(v - a2, e2) / dot(e2, e2))));
                    }
                }
            }
            if (d < LW) return _B;
            if (ax > 6.08 || (ax > 3.4 && p.y > 7.7 && p.y < 8.7)) return _C;   // 날개 끝 · 수평 꼬리 끝 가장자리
        }
        return _A;
    }
    // 37 스타더스트(2026-11-25 새 그룹 8번 → "별 안 잘리게 — 이어지게 하거나, 잘릴 만한 부분에 배치하지 말거나"): 몸 A에 크고 작은 오각별 B, 기수(레이돔) C.
    // 별 중심은 3D 칸(1.2m, 네 겹 엇갈림) 안쪽에만 — 칸 경계에서 안 잘린다. 각 점의 법선 평면에 그려 곡면을 따라 휘어 감긴다(면 방향 투영 경계 없음).
    // 각진 모서리는 피한다: 평면 윤곽(LEX · 날개 · 수평 꼬리, 윤곽선 무늬와 같은 점) · 수직 꼬리 앞전 · 윗변 · 뒷전에서 별 크기 + 10cm 안쪽에만 둔다.
    if (mode == 37)
    {
        if (p.y < -7.48) return _C;

        const float CELL = 1.2;
        float3 ref = abs(n.y) < 0.95 ? float3(0, 1, 0) : float3(1, 0, 0);
        float3 t1 = normalize(ref - n * dot(n, ref));
        float3 t2 = cross(n, t1);
        bool fin = ACO_FinMask(p, n, finUV, pt) > 0.5;
        [loop] for (int layer = 0; layer < 4; layer++)
        {
            float3 off = layer == 1 ? float3(0.5, 0.5, 0.5) : (layer == 2 ? float3(0.25, 0.75, 0.5) : (layer == 3 ? float3(0.75, 0.25, 0.25) : float3(0, 0, 0)));
            float3 x = q / CELL + off;
            float3 ci = floor(x);
            float3 hr = h33(ci + layer * 17.0);
            if (hr.x > 0.75) continue;
            float r = 0.07 + 0.23 * hr.y * hr.y;
            float m = (r + 0.3) / CELL;                                        // 칸 경계까지 여유(별 반지름 + 법선 방향 허용 거리)
            float3 cc = (ci + m + (1.0 - 2.0 * m) * h33(ci + 5.0 + layer * 3.0) - off) * CELL * max(patScale, 0.01);
            float3 d3 = pt - cc;
            if (abs(dot(d3, n)) > 0.3) continue;
            float2 d = float2(dot(d3, t1), dot(d3, t2));
            if (dot(d, d) > r * r) continue;
            // 모서리 피하기
            float cax = abs(cc.x);
            if (fin && f35)
            {
                // F-35B 꼬리(실제 좌표): 앞전 y 4.97 + 1.014(z − 0.53), 뒷전 7.00 + 0.471(z − 0.53), 끝 z 1.91
                float dLE = (cc.y - (4.97 + 1.014 * (cc.z - 0.53))) * 0.702, dTop = 1.91 - cc.z, dTE = ((7.0 + 0.471 * (cc.z - 0.53)) - cc.y) * 0.905;
                if (min(min(dLE, dTop), dTE) < r + 0.08) continue;
            }
            else if (fin && f14)
            {
                // F-14 꼬리(실제 좌표 — 6-412): 앞전 y 6.10 + 1.10z, 뒷전 8.72 + 0.35z, 끝 z 1.92
                float dLE4 = (cc.y - (6.10 + 1.10 * cc.z)) * 0.673, dTop4 = 1.92 - cc.z, dTE4 = ((8.72 + 0.35 * cc.z) - cc.y) * 0.944;
                if (min(min(dLE4, dTop4), dTE4) < r + 0.1) continue;
            }
            else if (fin)
            {
                float dLE = (cc.y - (3.6 + 0.894 * cc.z)) * 0.745, dTop = 2.35 - cc.z, dTE = (7.1 - 0.08 * cc.z) - cc.y;
                if (min(min(dLE, dTop), dTE) < r + 0.1) continue;
            }
            else if (f35 && cax > 0.75 && cc.y > -3.1)
            {
                const float2 O5[14] = {
                    float2(0.84, -3.00), float2(1.44, -2.75), float2(1.68, -2.20), float2(1.74, -0.60), float2(1.90, 0.40), float2(5.30, 2.95), float2(5.30, 4.40),
                    float2(1.85, 5.15), float2(1.75, 5.55), float2(3.40, 6.38), float2(3.40, 7.72), float2(1.78, 8.14), float2(1.40, 8.27), float2(0.0, 8.27) };
                float2 v5 = float2(cax, cc.y);
                float dO5 = 99.0;
                [loop] for (int k5 = 0; k5 < 13; k5++)
                {
                    float2 a5 = O5[k5], e5 = O5[k5 + 1] - O5[k5];
                    dO5 = min(dO5, length(v5 - a5 - e5 * saturate(dot(v5 - a5, e5) / dot(e5, e5))));
                }
                if (dO5 < r + 0.1) continue;
            }
            else if (f14 && cc.y > -2.0)
            {
                // F-14 평면 윤곽(실제 좌표, 날개 펼침 — 6-412)
                const float2 O4[16] = {
                    float2(0.75, -2.00), float2(1.61, -1.75), float2(2.07, -0.25), float2(2.53, 1.00), float2(2.85, 2.00), float2(8.30, 4.08), float2(8.45, 4.55), float2(8.30, 4.98),
                    float2(2.85, 4.72), float2(2.16, 4.65), float2(2.14, 5.83), float2(4.49, 8.55), float2(4.49, 9.15), float2(2.10, 8.94), float2(0.55, 9.05), float2(0.0, 9.30) };
                float2 v4 = float2(cax, cc.y);
                float dO4 = 99.0;
                [loop] for (int k4 = 0; k4 < 15; k4++)
                {
                    float2 a4 = O4[k4], e4 = O4[k4 + 1] - O4[k4];
                    dO4 = min(dO4, length(v4 - a4 - e4 * saturate(dot(v4 - a4, e4) / dot(e4, e4))));
                }
                if (dO4 < r + 0.1) continue;
            }
            else if (!realXY && cax > 0.9 && cc.y > -4.9)
            {
                const float2 O[17] = {
                    float2(0.44, -4.8), float2(0.68, -4.4), float2(1.0, -3.7), float2(1.32, -2.9), float2(1.56, -2.1), float2(1.72, -1.3),
                    float2(1.80, -0.7), float2(1.84, -0.25), float2(6.2, 2.3), float2(6.2, 4.0), float2(1.48, 4.42), float2(1.62, 5.0),
                    float2(1.96, 6.0), float2(3.48, 7.7), float2(3.48, 8.7), float2(3.08, 9.0), float2(0.9, 9.0) };
                float2 v = float2(cax, cc.y);
                float dO = 99.0;
                [loop] for (int k = 0; k < 16; k++)
                {
                    float2 a = O[k], e = O[k + 1] - O[k];
                    dO = min(dO, length(v - a - e * saturate(dot(v - a, e) / dot(e, e))));
                }
                if (dO < r + 0.1) continue;
            }
            float an = hr.z * 6.2832;
            d = float2(d.x * cos(an) - d.y * sin(an), d.x * sin(an) + d.y * cos(an));
            if (ACO_Star5(d, r, 0.42) < 0.0) return _B;
        }
        return _A;
    }
    return baseCol;
}

// 경계 계단 줄이기(2026-11-25 사용자 "빗면 계단현상 어떻게 못하나?"): 한 픽셀 안 네 점(회전 격자)에서 무늬를 구해 평균.
// dpx · dpy = 화면 한 픽셀만큼 p가 바뀌는 양(ddx/ddy — 분기 밖에서 구해 넘긴다). 단색 면은 네 점이 같아 그대로, 경계 픽셀만 두 색 사이가 된다.
fixed3 ACO_PaintAA(int mode, float3 p, float3 dpx, float3 dpy, float3 n, fixed3 baseCol, fixed3 _A, fixed3 _B, fixed3 _C, float patScale)
{
    const float4 f0 = float4(0, 0, 0, 0);
    const float2 o[4] = { float2(-0.125, -0.375), float2(0.375, -0.125), float2(0.125, 0.375), float2(-0.375, 0.125) };
    fixed3 c = 0;
    // 4점을 반복문으로(무늬 함수를 한 번만 컴파일 — 펼쳐 넣으면 셰이더 컴파일이 몇 분씩 걸렸다)
    [loop] for (int i = 0; i < 4; i++)
    {
        float3 q = p + dpx * o[i].x + dpy * o[i].y;
        c += ACO_Paint(mode, q, n, baseCol, _A, _B, _C, patScale, f0, q);
    }
    return c * 0.25;
}

// 꼬리 좌표(fin — F-35B)도 같이 넘기는 판(기체 도장 셰이더). 고르기 카드는 위 함수.
// pr = F-35B 실제 좌표(TEXCOORD4 — 6-376, E는 쓰지 않는다), dprx · dpry = 그 화면 미분.
fixed3 ACO_PaintAAF(int mode, float3 p, float3 dpx, float3 dpy, float3 n, float4 fin, float4 dfx, float4 dfy, float3 pr, float3 dprx, float3 dpry, fixed3 baseCol, fixed3 _A, fixed3 _B, fixed3 _C, float patScale)
{
    const float2 o[4] = { float2(-0.125, -0.375), float2(0.375, -0.125), float2(0.125, 0.375), float2(-0.375, 0.125) };
    fixed3 c = 0;
    [loop] for (int i = 0; i < 4; i++)
    {
        float2 k = o[i];
        c += ACO_Paint(mode, p + dpx * k.x + dpy * k.y, n, baseCol, _A, _B, _C, patScale, fin + dfx * k.x + dfy * k.y, pr + dprx * k.x + dpry * k.y);
    }
    return c * 0.25;
}

#endif
