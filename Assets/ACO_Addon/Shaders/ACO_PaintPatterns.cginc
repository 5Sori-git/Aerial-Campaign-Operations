// 기체 도장 무늬(6-367) — 실기체 셰이더(ACO_AircraftPaint)와 고르기 카드(ACO_PaintCard)가 같이 쓴다.
// p = 기체 좌표(Main.E 로컬 = Blender — X 날개폭(+X = 조종사 왼쪽) · Y 길이(기수 −Y) · Z 위), n = 기체 좌표 법선.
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
float ACO_FinMask(float3 p, float3 n)
{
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

fixed3 ACO_Paint(int mode, float3 p, float3 n, fixed3 baseCol, fixed3 _A, fixed3 _B, fixed3 _C, float patScale)
{
    float ax = abs(p.x);
    float tail = (p.z > 0.85 && p.y > 3.0 && ax > 0.55) ? 1 : 0;
    float nose = p.y < -7.2 ? 1 : 0;
    float tip = ax > 4.9 ? 1 : 0;
    float wingAny = (ax > 1.9 && p.z < 0.6 && p.y < 5.2) ? 1 : 0;
    float3 q = p / max(patScale, 0.01);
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
    if (mode == 7) { float w = sin((p.y + p.z * 0.8) * 3.2 + fbm(p * 0.6) * 6.0); float zone = max(tail, tip); fixed3 c = zone > 0 ? _B : _A; return (zone > 0 && w > 0.55) ? _C : c; }
    // 8 꼬리 · 기수 체크
    if (mode == 8)
    {
        float tpar = fmod(abs(floor(p.y / 0.45) + floor(p.z / 0.45)), 2.0);
        float npar = fmod(abs(floor(p.x / 0.35) + floor(p.y / 0.35)), 2.0);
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
    // 12 · 13 한쪽 날개(12 = +X 조종사 왼쪽), 14 양쪽 날개 사선
    if (mode == 12) { return (wingAny > 0 && p.x > 0) ? _B : _A; }
    if (mode == 13) { return (wingAny > 0 && p.x < 0) ? _B : _A; }
    if (mode == 14) { float lineY = (ax - 2.22) * 2.8 - 0.77; return (wingAny > 0 && p.y < lineY) ? _B : _A; }
    // 28 = 14 + 수직 꼬리 · 수평 꼬리(사용자 참고 사진 "사선날개 도장에 꼬리날개도 이렇게" → 그림 "색칠 방향이 이쪽이야, 수평꼬리날개도 칠해줘"):
    // 수직 꼬리(양면)는 앞전 뿌리 → 뒷전 약 45% 높이 사선 위를 B(아래 뒤쪽 쐐기만 몸색), 수평 꼬리는 전체 B
    // 29 = 사선 날개(다크)용(사용자 "어두운 버전은 좀 다르게 — 수평미익 도색을 빼고, 수직미익 전체를 도색"): 날개 사선 + 수직 꼬리 전체(양면) B, 수평 꼬리는 몸색
    if (mode == 29)
    {
        // 수직 꼬리 안쪽 면(가운데를 봄)은 칠하지 않고 몸색(사용자 "수직미익 안쪽은 도색에서 빼고 검게") — 바깥 면 · 꼭대기만 B
        if (ACO_FinMask(p, n) > 0.5)
        {
            float sxi = n.x * sign(p.x);
            return (sxi < -0.2 || (sxi < 0.2 && p.z < 0.3)) ? _A : _B;
        }
        float lineY = (ax - 2.22) * 2.8 - 0.77;
        return (wingAny > 0 && p.y < lineY) ? _B : _A;
    }
    if (mode == 28)
    {
        if (ACO_FinMask(p, n) > 0.5) return p.z > 0.355 * (p.y - 3.6) ? _B : _A;
        // 수평 꼬리(재서 얻음: z 약 −0.74, 앞전 뿌리 (|x| 1.2, y 5.2), 뒷전 y 약 7.8 ~ 8.4, 끝 |x| 3.4) — 사용자 "앞쪽 뿌리에서 나와서 뒤쪽 중간쯤에 끝나게":
        // 앞전 뿌리 → 뒷전 가운데(|x| 2.3, y 8.4) 사선의 바깥쪽을 B
        if (p.y > 5.0 && ax > 1.15 && p.z < -0.4 && p.z > -1.0) return ax > 1.2 + (p.y - 5.2) / 2.9 ? _B : _A;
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
        float fIn = (body > 0 && ft >= 0 && ft < 5) ? 1 : 0;
        if (wIn > 0) return fmod(floor(wt), 2.0) < 0.5 ? _C : _B;
        if (fIn > 0) return fmod(floor(ft), 2.0) < 0.5 ? _C : _B;
        return _A;
    }
    // 17 번개
    if (mode == 17)
    {
        float tri = abs(frac(p.y * 0.32) * 2.0 - 1.0) * 2.0 - 1.0;
        float zc = -0.05 + 0.32 * tri;
        float side = (abs(n.x) > 0.45 && ax < 1.7) ? 1 : 0;
        float bolt = side * (abs(p.z - zc) < 0.11 ? 1 : 0);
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
        return h31(float3(floor(id * 2.0), 3.0)) > 0.82 ? _C : _A;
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
        float sTip = (p.y > 5.5 && ax > 2.75 && p.z < 0.6) ? 1 : 0;
        float fTop = (tail > 0 && p.z > ACO_FIN_CAP_Z) ? 1 : 0;
        float nRing = (mode == 21 && p.y > -7.15 && p.y < -6.6) ? 1 : 0;
        float2 cuv = float2(0, 0);
        float on = 1;
        if (wTip + sTip > 0) cuv = p.xy;
        else if (fTop > 0) cuv = p.yz;
        else if (nRing > 0) cuv = float2(p.y, atan2(p.x, p.z + 0.6) * 0.45);
        else on = 0;
        if (on > 0)
        {
            float2 cc = floor(cuv / CS);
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
        if (ACO_FinMask(p, n) < 0.5) return _A;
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
        float sTip = (p.y > 5.5 && ax > 2.9 && p.z < 0.6) ? 1 : 0;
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
        float side = (abs(n.x) > 0.85 && ax < 0.66 && p.z > -0.85 && p.z < 0.45 && p.y < -1.0) ? 1 : 0;
        // 동체 아랫면(배)으로 이어 그려 반대쪽 평행선과 만난다(사용자 "아래에서 봤을 때 평행선이 이어지게 — LEX가 아니라 동체 하부에서 반대쪽이랑", LEX 아랫면은 안 칠함)
        // 재서 얻음: 옆면은 z −0.85까지 |n.x| > 0.9, 그 아래 z −0.85 ~ −1.0에서 배로 말려 들어간다(ax 0.3 ~ 0.45, 법선 아래로). d가 x와 상관없어 양쪽 줄이 배 가운데서 그대로 만난다
        if (n.z < -0.3 && ax < 0.7 && p.z < -0.7 && p.z > -1.4 && p.y < -1.0) side = 1;
        float d = (p.y + 3.9) + 0.55 * p.z;   // 캐노피 아래 옆면까지 당김(사용자 그림 "이쯤까지 당기자")
        if (side > 0 && abs(abs(d) - 0.17) < 0.032) return _C;
        if (side > 0 && abs(n.x) > 0.85 && abs(d) < 0.075)   // 쉐브론은 옆면에만(배에서는 줄만 이어진다)
        {
            // 띠 좌표: a = 가로(실제 m), u = 띠를 따라 위(앞 위)로(실제 m) — 꼭짓점이 위로 가는 작은 ^ 모양(사용자 "크기만 줄이고 간격은 유지" — 간격 0.26m)
            float a = d / 1.141;
            float u = (p.z - 0.55 * (p.y + 3.9)) / 1.141;
            float k = frac(u / 0.26) * 0.26 + abs(a) * 0.9;
            if (abs(k - 0.13) < 0.022) return _C;
        }
        // 뒤 몸통 옆 세로 가는 줄(꼬리 앞)
        float aft = (abs(n.x) > 0.5 && ax < 1.6 && p.z > -0.9 && p.z < 0.1) ? 1 : 0;
        if (aft > 0 && abs(p.y - 3.25) < 0.03) return _C;
        return p.y < -6.6 ? _B : _A;
    }
    // 26 쉐브론 띠 · 27 별 띠 + 검은 꼬리(사용자 참고 그림 "평행선 사이 검은 띠와 별무늬, 검은 수직 꼬리날개에 끝단색" → "별이 아니라 쉐브론이네" → "두 버전 다 만들자" — 엠블럼 · 글자 제외):
    // 몸 A, 25와 같은 자리 평행선(C) 사이를 B로 채우고 흰 쉐브론(26) 또는 흰 별(27)(옆면만), 배 아래에서 양쪽이 이어짐, 수직 꼬리 전체 B + 꼭대기 C
    if (mode == 26 || mode == 27)
    {
        if (ACO_FinMask(p, n) > 0.5) return p.z > ACO_FIN_CAP_Z ? _C : _B;
        float side = (abs(n.x) > 0.85 && ax < 0.66 && p.z > -0.85 && p.z < 0.45 && p.y < -1.0) ? 1 : 0;
        if (n.z < -0.3 && ax < 0.7 && p.z < -0.7 && p.z > -1.4 && p.y < -1.0) side = 1;
        float d = (p.y + 3.9) + 0.55 * p.z;
        if (side > 0 && abs(d) < 0.17 + 0.032)
        {
            if (abs(abs(d) - 0.17) < 0.032) return _C;
            if (abs(n.x) > 0.85)
            {
                float a = d / 1.141;
                float u = (p.z - 0.55 * (p.y + 3.9)) / 1.141;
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
    return baseCol;
}

// 경계 계단 줄이기(2026-11-25 사용자 "빗면 계단현상 어떻게 못하나?"): 한 픽셀 안 네 점(회전 격자)에서 무늬를 구해 평균.
// dpx · dpy = 화면 한 픽셀만큼 p가 바뀌는 양(ddx/ddy — 분기 밖에서 구해 넘긴다). 단색 면은 네 점이 같아 그대로, 경계 픽셀만 두 색 사이가 된다.
fixed3 ACO_PaintAA(int mode, float3 p, float3 dpx, float3 dpy, float3 n, fixed3 baseCol, fixed3 _A, fixed3 _B, fixed3 _C, float patScale)
{
    fixed3 c = ACO_Paint(mode, p - dpx * 0.125 - dpy * 0.375, n, baseCol, _A, _B, _C, patScale);
    c += ACO_Paint(mode, p + dpx * 0.375 - dpy * 0.125, n, baseCol, _A, _B, _C, patScale);
    c += ACO_Paint(mode, p + dpx * 0.125 + dpy * 0.375, n, baseCol, _A, _B, _C, patScale);
    c += ACO_Paint(mode, p - dpx * 0.375 + dpy * 0.125, n, baseCol, _A, _B, _C, patScale);
    return c * 0.25;
}

#endif
