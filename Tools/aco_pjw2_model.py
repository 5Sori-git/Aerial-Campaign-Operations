"""PJ.W MK2 — NPC 기체(가공 — 실존 기체 아님). Su-33 계열 배치(처진 긴 기수 · 높은 캐노피 · LERX · 후퇴 카나드 · 42° 사다리꼴 주익 ·
나셀 위 쌍수직미익 · 나셀 바깥 수평미익 · 가운데 스팅어) + XF-W(MISTER.S) 방식 나셀 · 흡입구(날개 밑 경사 사각 입구 → 위로 휘어 올라 등 양옆으로
솟는 나셀, 배 밑은 터널) + 터널에 매단 레일건(붉은 빛) + 원형 에어로스파이크 노즐. 나셀 위 VLS는 텍스처로만 그린다.
XF-W 스크립트(aco_xfw_model.py)의 동체 단면표 · 덕트 · 레일건을 복사해 고쳐 쓴다(그 파일은 건드리지 않는다).
NPC 기체라 한 덩어리 로우폴리(움직이는 면 · 기어 · 조종석 없음).

좌표(블렌더): x 옆(+ 오른쪽), y 뒤(+ = 꼬리, 기수는 -y), z 위. 단위 m. 아래 숫자는 XF-W와 같은 20m 기준 '앞이 +' 좌표(F(x, 앞, z))로 적고,
만든 뒤 SCALE배 한다(길이 약 22m, 폭 약 14.5m). 기수 처짐(DROOP)은 F가 앞쪽 점에 더한다.
실행: blender --background --factory-startup --python Tools/aco_pjw2_model.py
      ACO_PJW2_PREVIEW=경로접두 → 위 · 옆 · 앞 · 비스듬히 미리보기(한 장으로 붙임), ACO_PJW2_BLEND=경로 → .blend 저장"""
import math
import os
import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
NAME = "ACO_PJW2"
SCALE = 1.05

DROOP_START = 4.0     # 이 앞부터 기수가 아래로 처진다
DROOP_K = 0.015       # 처짐 = K × (앞 - 시작)² — 기수 끝(앞 10) 약 0.54m


def droop(fwd):
    return DROOP_K * (fwd - DROOP_START) ** 2 if fwd > DROOP_START else 0.0


def F(x, fwd, z):
    """형상안 좌표(앞 +) → 블렌더(뒤 +). 기수 처짐을 더한다."""
    return Vector((x, -fwd, z - droop(fwd)))


# ───────────── 재질 ─────────────

def material(name, color, rough=0.6, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = (*color, 1.0)
    m.roughness = rough
    m.metallic = metal
    return m


MAT_BODY = 0
MAT_DARK = 1      # 흡입구 안 · 노즐 목
MAT_CANOPY = 2
MAT_NOZZLE = 3    # 노즐 덮개 · 스파이크(그을린 금속)
MAT_WING = 4      # 주익(도장 구분용)
MAT_RAIL = 5      # 레일건 금속
MAT_GLOW = 6      # 레일 사이(붉은 빛)
MAT_HOT = 7       # 스파이크 잘린 끝(뜨거운 색)
MAT_VLS = 8       # 나셀 위 VLS 띠(도장 구분용 — 아래 셋도 내보낼 때는 몸체 재질로 합친다)
MAT_VT = 9        # 수직미익
MAT_HT = 10       # 수평미익
MAT_CANARD = 11
MATS = [
    ("PJW2_Body", (0.26, 0.05, 0.06), 0.6, 0.0),       # 검붉은색
    ("PJW2_Dark", (0.02, 0.02, 0.025), 0.9, 0.0),
    ("PJW2_Canopy", (0.12, 0.1, 0.1), 0.15, 0.6),
    ("PJW2_Nozzle", (0.18, 0.16, 0.15), 0.4, 0.8),
    ("PJW2_Wing", (0.26, 0.05, 0.06), 0.6, 0.0),
    ("PJW2_Rail", (0.16, 0.15, 0.16), 0.35, 0.8),
    ("PJW2_Glow", (1.0, 0.12, 0.08), 0.3, 0.0),
    ("PJW2_Hot", (1.0, 0.5, 0.15), 0.3, 0.0),
    ("PJW2_Vls", (0.14, 0.14, 0.15), 0.6, 0.0),
    ("PJW2_VT", (0.26, 0.05, 0.06), 0.6, 0.0),
    ("PJW2_HT", (0.26, 0.05, 0.06), 0.6, 0.0),
    ("PJW2_Canard", (0.26, 0.05, 0.06), 0.6, 0.0),
]


# ───────────── 도우미 ─────────────

def loft(bm, rings, cap_front=None, cap_back=None):
    """rings: [[Vector,...], ...] 같은 점 수의 단면들(앞 → 뒤). 이웃 단면을 사각형으로 잇는다. cap_*: 막을 재질(None이면 열어 둔다)."""
    verts = [[bm.verts.new(p) for p in ring] for ring in rings]
    n = len(rings[0])
    for a, b in zip(verts[:-1], verts[1:]):
        for i in range(n):
            j = (i + 1) % n
            f = bm.faces.new((a[i], a[j], b[j], b[i]))
            f.material_index = MAT_BODY
    caps = []
    if cap_front is not None:
        f = bm.faces.new(list(reversed(verts[0])))
        f.material_index = cap_front
        caps.append(f)
    if cap_back is not None:
        f = bm.faces.new(verts[-1])
        f.material_index = cap_back
        caps.append(f)
    return verts, caps


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(a, b, v):
    t = min(max((v - a) / (b - a), 0.0), 1.0)
    return t * t * (3 - 2 * t)


def table(rows, fwd):
    """rows: [(앞, 값...), ...] 앞이 큰 쪽부터. fwd에서 선형 보간한 값들."""
    for (f0, *v0), (f1, *v1) in zip(rows[:-1], rows[1:]):
        if f1 <= fwd <= f0:
            t = (f0 - fwd) / (f0 - f1) if f0 != f1 else 0.0
            return [lerp(a, b, t) for a, b in zip(v0, v1)]
    return list(rows[0][1:]) if fwd > rows[0][0] else list(rows[-1][1:])


def plate(bm, outline_top, outline_bot, mat=MAT_BODY):
    """위 · 아래 윤곽(같은 점 수, 둘레 순서)으로 닫힌 판."""
    top = [bm.verts.new(p) for p in outline_top]
    bot = [bm.verts.new(p) for p in outline_bot]
    n = len(top)
    bm.faces.new(top).material_index = mat
    bm.faces.new(list(reversed(bot))).material_index = mat
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((top[j], top[i], bot[i], bot[j])).material_index = mat


def box(bm, x0, x1, f0, f1, z0, z1, mat, side_mats=None):
    """닫힌 상자(형상안 좌표: x, 앞, z). side_mats: {'top','bot','in'} 면별 재질(없으면 mat)."""
    side_mats = side_mats or {}
    c = [F(x, f, z) for f in (f0, f1) for z in (z0, z1) for x in (x0, x1)]
    v = [bm.verts.new(p) for p in c]
    faces = {
        'front': (4, 5, 7, 6), 'back': (0, 2, 3, 1), 'bot': (0, 1, 5, 4), 'top': (2, 6, 7, 3),
        'left': (0, 4, 6, 2), 'right': (1, 3, 7, 5)}
    for k, idx in faces.items():
        bm.faces.new([v[i] for i in idx]).material_index = side_mats.get(k, mat)


# ───────────── 동체(XF-W 단면표 + 굵은 기수) ─────────────

# 열: 앞, 등 높이 zt, 어깨 xs zs, 골 xv zv, 나셀 윗면 안 xni · 바깥 xno · 높이 zn, 차인 xc zc, 바깥 벽 xw zw, 바닥 바깥 xbo · 안 xbi · 높이 zbn, 안쪽 벽 위 xi zi, 터널 천장 xtr ztr
BODY = [
    (10.0, 0.02, 0.01, 0.01, 0.015, 0.01, 0.018, 0.019, 0.005, 0.02, 0.0, 0.015, -0.01, 0.01, 0.008, -0.015, 0.005, -0.017, 0.002, -0.02),
    (9.2, 0.28, 0.11, 0.22, 0.16, 0.17, 0.2, 0.23, 0.08, 0.25, 0.02, 0.18, -0.08, 0.13, 0.09, -0.14, 0.06, -0.16, 0.03, -0.18),
    (8.4, 0.48, 0.2, 0.37, 0.3, 0.28, 0.37, 0.42, 0.14, 0.45, -0.1, 0.32, -0.15, 0.22, 0.15, -0.25, 0.1, -0.29, 0.05, -0.32),
    (7.0, 0.82, 0.38, 0.63, 0.56, 0.47, 0.7, 0.8, 0.26, 0.9, -0.18, 0.6, -0.27, 0.43, 0.3, -0.46, 0.2, -0.52, 0.1, -0.55),
    (5.5, 1.0, 0.43, 0.78, 0.62, 0.58, 0.8, 0.9, 0.32, 1.0, -0.22, 0.68, -0.33, 0.5, 0.35, -0.56, 0.24, -0.62, 0.12, -0.66),
    (4.0, 1.02, 0.45, 0.79, 0.65, 0.6, 0.84, 0.95, 0.33, 1.1, -0.24, 0.72, -0.34, 0.53, 0.37, -0.6, 0.25, -0.66, 0.12, -0.7),
    (2.5, 0.98, 0.48, 0.79, 0.78, 0.6, 0.9, 1.0, 0.33, 1.35, -0.24, 0.85, -0.35, 0.62, 0.43, -0.62, 0.3, -0.66, 0.15, -0.7),
    (0.9, 0.95, 0.49, 0.79, 0.85, 0.59, 1.0, 1.1, 0.33, 1.85, -0.15, 1.0, -0.35, 0.72, 0.5, -0.62, 0.36, -0.66, 0.18, -0.7),
    (-0.3, 0.92, 0.5, 0.78, 0.98, 0.58, 1.25, 2.1, 0.4, 2.35, 0.1, 1.0, -0.35, 0.72, 0.5, -0.62, 0.36, -0.66, 0.18, -0.7),
    (-0.9, 0.9, 0.5, 0.8, 1.0, 0.6, 1.25, 2.2, 0.55, 2.4, 0.2, 1.0, -0.35, 0.72, 0.5, -0.62, 0.36, -0.66, 0.18, -0.7),
    (-1.7, 0.88, 0.5, 0.8, 0.95, 0.66, 1.2, 2.2, 0.82, 2.37, 0.4, 0.9, -0.35, 0.68, 0.48, -0.62, 0.36, -0.62, 0.18, -0.64),
    (-2.5, 0.87, 0.5, 0.79, 0.95, 0.69, 1.2, 2.2, 0.9, 2.33, 0.56, 2.3, -0.69, 2.16, 1.28, -0.95, 1.22, -0.48, 0.6, -0.53),
    (-4.0, 0.86, 0.5, 0.78, 0.95, 0.72, 1.2, 2.2, 1.04, 2.3, 0.7, 2.3, -0.6, 2.15, 1.25, -0.88, 1.15, -0.45, 0.6, -0.5),
    (-6.5, 0.84, 0.5, 0.76, 0.95, 0.72, 1.2, 2.18, 1.04, 2.28, 0.7, 2.28, -0.58, 2.12, 1.25, -0.82, 1.15, -0.43, 0.6, -0.48),
    (-8.0, 0.74, 0.45, 0.68, 0.92, 0.66, 1.25, 2.0, 0.9, 2.2, 0.62, 2.2, -0.45, 2.0, 1.3, -0.7, 1.18, -0.35, 0.6, -0.35),
    (-9.3, 0.45, 0.4, 0.42, 0.9, 0.45, 1.42, 1.82, 0.62, 2.08, 0.38, 2.08, -0.08, 1.82, 1.42, -0.32, 1.16, -0.05, 0.6, 0.05),
]
BODY_STATIONS = [10.0, 9.6, 9.2, 8.8, 8.4, 7.7, 7.0, 6.2, 5.8, 5.2, 4.6, 4.0, 3.4, 2.9, 2.4, 1.8, 1.2, 0.6, 0.0, -0.3, -0.6, -0.9, -1.7, -2.5, -4.0, -5.2, -6.5, -7.3, -8.0, -8.7, -9.3]

# 기수(플랭커식 둥근 단면): 앞, 반폭 a, 반높이 b, 가운데 높이 zc. NOSE_BLEND 구간에서 XF-W 단면(마름모 → 나셀)으로 바뀐다 — 그 이음은 LERX가 덮는다
NOSE = [(10.0, 0.0, 0.0, 0.05), (9.6, 0.17, 0.16, 0.06), (9.2, 0.27, 0.25, 0.07), (8.4, 0.42, 0.4, 0.09), (7.0, 0.6, 0.57, 0.11),
        (5.5, 0.74, 0.72, 0.13), (4.0, 0.8, 0.79, 0.14), (2.5, 0.84, 0.83, 0.14), (1.7, 0.86, 0.85, 0.14)]
NOSE_BLEND = (1.7, 4.2)
BOATTAIL = 0.18
XS = 0.86             # 동체(나셀 · 덕트 · 노즐) 폭 배율 — XF-W 단면표보다 날씬하게(날개 · 미익 폭은 그대로)


def body_raw(fwd):
    """한 단면의 오른쪽 반 점들(x, z, 입술 비율) — 위 가운데, 어깨, 골, 나셀 윗면 안 · 바깥, 차인, 바깥 벽, 바닥 바깥 · 안, 안쪽 벽 위, 터널 천장, 아래 가운데."""
    (zt, xs, zs, xv, zv, xni, xno, zn, xc, zc, xw, zw, xbo, xbi, zbn, xi, zi, xtr, ztr) = table(BODY, fwd)
    pts = [(0.0, zt, 0.0), (xs, zs, 0.0), (xv, zv, 0.0), (xni, zn, 0.0), (xno, zn, 0.0), (xc, zc, 0.0),
           (xw, zw, 0.45), (xbo, zbn, 1.0), (xbi, zbn, 1.0), (xi, zi, 0.6), (xtr, ztr, 0.3), (0.0, ztr, 0.3)]
    pts = [(x * XS, z, r) for x, z, r in pts]
    w = smoothstep(NOSE_BLEND[0], NOSE_BLEND[1], fwd)
    if w > 0.0:
        a, b, zc_n = table(NOSE, fwd)
        zmid = (zt + ztr) * 0.5
        out = []
        for x, z, r in pts:
            ang = math.atan2(z - zmid, x)
            ex, ez = a * math.cos(ang), zc_n + b * math.sin(ang)
            out.append((lerp(x, ex, w), lerp(z, ez, w), r))
        pts = out
    # 보트테일: 나셀 점들(가운데 등 · 터널 쪽 제외)을 노즐 가운데로 모아 끝에서 82%로 — 노즐 앞에서 뚝 잘린 꼬리가 아니게
    k = 1.0 - BOATTAIL * smoothstep(-7.3, -9.3, fwd)
    if k < 1.0:
        pts = [((NOZ_X + (x - NOZ_X) * k), (NOZ_Z + (z - NOZ_Z) * k), r) if x > 0.95 else (x, z, r) for x, z, r in pts]
    return pts


def body_skin(fwd):
    """외피 단면: body_raw + LERX — 차인 점(가장 넓은 점)을 LERX 가장자리까지 끌어낸다. LERX가 따로 꽂힌 판이 아니라 외피의 날카로운 테가 된다."""
    pts = body_raw(fwd)
    if STRAKE_OUT[-1][1] <= fwd <= STRAKE_OUT[0][1]:
        e = strake_edge(fwd)
        x5, z5, r5 = pts[5]
        if e > x5:
            pts = list(pts)
            pts[5] = (e, strake_z(fwd), r5)
    return pts


def body_top(fwd):
    return body_raw(fwd)[0][1]


def chine_z(fwd):
    return body_raw(fwd)[5][1]


INTAKE_RAKE = 0.8      # 흡입구 아래 입술이 위보다 앞으로 나온 길이(m)

# 흡입구 덕트(한쪽): 앞, 가운데 x, 반폭, 위, 아래 — XF-W와 같다
DUCT = [
    (-0.3, 1.74, 0.62, 0.12, -1.3),
    (-1.0, 1.74, 0.62, 0.28, -1.24),
    (-1.8, 1.74, 0.62, 0.45, -1.12),
    (-2.6, 1.74, 0.62, 0.62, -1.0),
]


def duct_section(fwd, cx, hw, zt, zb):
    h = zt - zb
    pts = [(cx - 0.95 * hw, zt), (cx + 0.95 * hw, zt), (cx + hw, zt - 0.08 * h), (cx + 1.05 * hw, zb + 0.3 * h),
           (cx + 0.7 * hw, zb), (cx - 0.7 * hw, zb), (cx - hw, zb + 0.3 * h), (cx - hw, zt - 0.08 * h)]
    return [F(x, fwd, z) for x, z in pts]


def body_ring(fwd, rake=0.0):
    """한 단면(오른쪽 반 10점 + 위 · 아래 가운데, 왼쪽은 거울). 기수 쪽은 둥근 단면으로 바뀐다."""
    raw = body_skin(fwd)
    top, half, bot = raw[0], raw[1:-1], raw[-1]
    ring = [F(0.0, fwd, top[1])]
    ring += [F(x, fwd + rake * r, z) for x, z, r in half]
    ring.append(F(0.0, fwd + rake * bot[2], bot[1]))
    ring += [F(-x, fwd + rake * r, z) for x, z, r in reversed(half)]
    return ring


def build_body(bm):
    rings = [body_ring(f) for f in BODY_STATIONS]
    rings[0] = [F(0.0, BODY_STATIONS[0], NOSE[0][3]) for _ in rings[0]]     # 기수 끝은 한 점
    verts, _ = loft(bm, rings)
    tail = verts[-1]
    n = len(tail)
    ring_edges = [bm.edges.get((tail[i], tail[(i + 1) % n])) for i in range(n)]
    filled = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=ring_edges, normal=Vector((0.0, 1.0, 0.0)))
    for f in filled["geom"]:
        if isinstance(f, bmesh.types.BMFace):
            f.material_index = MAT_NOZZLE
    bmesh.ops.remove_doubles(bm, verts=verts[0], dist=0.001)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)


def build_duct(bm, side):
    stations = [-0.3, -0.65, -1.0, -1.4, -1.8, -2.2, -2.6]
    rings = []
    for fwd in stations:
        cx, hw, zt, zb = table(DUCT, fwd)
        r = duct_section(fwd, cx * XS, hw * XS, zt, zb)
        rings.append([Vector((p.x * side, p.y, p.z)) for p in r])
    for k, amount in ((0, INTAKE_RAKE), (1, INTAKE_RAKE * 0.5)):
        ring = rings[k]
        zt = max(p.z for p in ring)
        zb = min(p.z for p in ring)
        for p in ring:
            p.y -= amount * (zt - p.z) / (zt - zb)
    if side < 0:
        rings = [list(reversed(r)) for r in rings]
    verts, _ = loft(bm, rings, cap_back=MAT_BODY)
    inlet = verts[0]
    c = sum((v.co for v in inlet), Vector()) / len(inlet)
    lip = [bm.verts.new(c + (v.co - c) * 0.84) for v in inlet]
    deep = [bm.verts.new(c + (v.co - c) * 0.8 + Vector((0, 1.3, 0))) for v in inlet]
    n = len(inlet)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((inlet[j], inlet[i], lip[i], lip[j])).material_index = MAT_BODY
        bm.faces.new((lip[j], lip[i], deep[i], deep[j])).material_index = MAT_DARK
    bm.faces.new(deep).material_index = MAT_DARK


# ───────────── 노즐: 원형 에어로스파이크 ─────────────

NOZ_X = 1.62 * XS     # 나셀 끝 가운데(XF-W 노즐과 같은 자리)
NOZ_Z = 0.15
NOZ_N = 14
SHROUD = ((-9.0, 0.38), (-9.55, 0.37))     # 덮개 바깥(앞, 반지름) — 나셀 끝 단면 안에서 시작해 이음매를 숨긴다
SHROUD_IN = 0.31                            # 덮개 안쪽 반지름(입술 두께 6cm)
THROAT = -9.32                              # 목(덮개 안 고리 — 몸체 꼬리 마개 바로 뒤)
SPIKE = ((THROAT, 0.26), (-9.55, 0.25), (-9.7, 0.16), (-9.82, 0.07))   # 짧은 원뿔 스파이크(꼭지각 약 70°, 끝은 잘림)
SPIKE_TIP = SPIKE[-1]


def ring_at(cx, fwd, r, n=NOZ_N, squash=1.0):
    return [F(cx + math.cos(math.tau * i / n) * r, fwd, NOZ_Z + math.sin(math.tau * i / n) * r * squash) for i in range(n)]


def build_nozzles(bm):
    n = NOZ_N
    for side in (1, -1):
        cx = NOZ_X * side
        # 덮개: 바깥 통 → 입술(뒤 끝면) → 안쪽 벽(목까지)
        outer = [[bm.verts.new(p) for p in ring_at(cx, f, r)] for f, r in SHROUD]
        lip_in = [bm.verts.new(p) for p in ring_at(cx, SHROUD[-1][0], SHROUD_IN)]
        wall_in = [bm.verts.new(p) for p in ring_at(cx, THROAT, SHROUD_IN)]
        spike = [[bm.verts.new(p) for p in ring_at(cx, f, r)] for f, r in SPIKE]
        for i in range(n):
            j = (i + 1) % n
            a, b = outer
            bm.faces.new((a[i], b[i], b[j], a[j])).material_index = MAT_NOZZLE
            bm.faces.new((b[i], lip_in[i], lip_in[j], b[j])).material_index = MAT_NOZZLE
            bm.faces.new((lip_in[i], wall_in[i], wall_in[j], lip_in[j])).material_index = MAT_NOZZLE
            bm.faces.new((wall_in[i], spike[0][i], spike[0][j], wall_in[j])).material_index = MAT_DARK     # 목(어두운 고리)
            for s0, s1 in zip(spike[:-1], spike[1:]):
                bm.faces.new((s0[i], s1[i], s1[j], s0[j])).material_index = MAT_NOZZLE
        bm.faces.new(list(reversed(outer[0]))).material_index = MAT_NOZZLE
        bm.faces.new(spike[-1]).material_index = MAT_HOT          # 잘린 끝(뜨거운 색)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)


# ───────────── 레일건(XF-W와 같은 자리 · 붉은 빛) ─────────────

RAIL_BODY = [(2.6, 0.3, -0.92, -1.36), (2.2, 0.32, -0.9, -1.38), (-4.8, 0.32, -0.88, -1.38), (-6.0, 0.22, -0.88, -1.12)]
RAIL_COILS = (1.7, 0.1, -1.5)
RAIL_TIP = 4.7
RAIL_UP = (-1.0, -1.12)
RAIL_LO = (-1.26, -1.38)
RAIL_PYLONS = ((2.0, 1.1), (-2.6, -3.5))
RAIL_HW = 0.13


def build_railgun(bm):
    stations = [2.6, 2.2, 1.9, 1.5, 0.3, -0.1, -1.3, -1.7, -4.8, -6.0]
    rings = []
    for fwd in stations:
        hw, zt, zb = table(RAIL_BODY, fwd)
        grow = 1.12 if any(abs(fwd - c) < 0.25 for c in RAIL_COILS) else 1.0
        cz = (zt + zb) * 0.5
        h = (zt - zb) * 0.5 * grow
        w = hw * grow
        pts = [(-0.7 * w, cz + h), (0.7 * w, cz + h), (w, cz + 0.6 * h), (w, cz - 0.6 * h),
               (0.7 * w, cz - h), (-0.7 * w, cz - h), (-w, cz - 0.6 * h), (-w, cz + 0.6 * h)]
        rings.append([F(x, fwd, z) for x, z in pts])
    loft(bm, rings, cap_front=MAT_RAIL, cap_back=MAT_RAIL)
    for f in bm.faces:
        f.material_index = MAT_RAIL
    box(bm, -RAIL_HW, RAIL_HW, 2.5, RAIL_TIP, RAIL_UP[1], RAIL_UP[0], MAT_RAIL, {'bot': MAT_GLOW})
    box(bm, -RAIL_HW, RAIL_HW, 2.5, RAIL_TIP, RAIL_LO[1], RAIL_LO[0], MAT_RAIL, {'top': MAT_GLOW})
    for f0, f1 in RAIL_PYLONS:
        box(bm, -0.07, 0.07, f1, f0, -0.95, -0.4, MAT_RAIL)
    box(bm, -0.05, 0.05, 3.42, 3.6, -1.02, -0.55, MAT_RAIL)
    box(bm, -RAIL_HW * 0.8, RAIL_HW * 0.8, 2.5, 2.62, RAIL_LO[0], RAIL_UP[1], MAT_GLOW)
    for sx in (-1, 1):
        x0, x1 = (RAIL_HW, RAIL_HW + 0.05) if sx > 0 else (-RAIL_HW - 0.05, -RAIL_HW)
        box(bm, x0, x1, RAIL_TIP - 0.35, RAIL_TIP - 0.1, RAIL_LO[1] - 0.02, RAIL_UP[0] + 0.02, MAT_RAIL)
        box(bm, x0, x1, 3.35, 3.55, RAIL_LO[1] - 0.02, RAIL_UP[0] + 0.02, MAT_RAIL)


# ───────────── 날개 · 미익 ─────────────

# 주익(한쪽): 앞전 42° 후퇴 사다리꼴. 뿌리는 나셀 속까지(앞전, 뒷전)
WING_ROOT = ((1.2, 0.72), (1.2, -5.4))     # 앞전은 LERX 끝(2.0, 0.0)을 지나 42°
WING_ROOT_VIS = 2.0
WING_BREAK = ((6.5, -4.05), (6.5, -5.9))  # 5각형: 뒷전이 여기서 꺾여 끝 뒤 모서리를 비스듬히 잘라낸다(앞전은 끝까지 곧게)
WING_TIP = ((7.0, -4.5), (7.0, -5.45))
WING_Z = 0.22
ANHEDRAL = math.radians(-2.0)

# LERX(한쪽): 캐노피 옆(앞 6.0)에서 날개 뿌리 앞전(2.35, -0.6)까지 넓어지며 오른다. (x, 앞, z)
STRAKE_OUT = [(0.5, 5.8), (0.9, 4.6), (1.2, 3.4), (1.45, 2.4), (1.72, 1.2), (2.0, 0.0), (2.2, -0.6)]
STRAKE_IN = [(1.4, -0.6), (0.6, 0.6), (0.4, 2.6), (0.35, 4.6), (0.3, 5.8)]


def strake_z(fwd):
    """LERX 높이: 앞은 동체 가장 넓은 선(차인), 1.6 → 0에서 날개 앞전 높이로 오른다."""
    return lerp(chine_z(fwd), WING_Z, smoothstep(1.6, 0.0, fwd))     # 끝은 날개 앞전 높이 — 이음에 턱이 없게, 흡입구 윗면에 붙는다


def strake_edge(fwd):
    rows = [(f, x) for x, f in STRAKE_OUT]
    return table(rows, fwd)[0]

# 카나드(한쪽): LERX 앞쪽 가장자리에 붙는 후퇴 사다리꼴 (x, 앞)
CANARD_LE_ROOT, CANARD_TE_ROOT = 4.3, 2.55    # 뿌리 앞 · 뒤(LERX 가장자리)
CANARD_TIP = (3.15, 2.95, 2.3)                   # 끝 x, 끝 앞전 · 뒷전
CANARD_DIHEDRAL = math.radians(4.0)

# 수직미익(한쪽): 나셀 위, 바깥으로 VT_CANT 기움
VT_ROOT_LE = (1.95 * XS, -4.9)
VT_ROOT_TE = (1.95 * XS, -8.3)
VT_TIP_LE_F = -7.35
VT_TIP_TE_F = -8.55
VT_KINK = (0.4, -9.3)           # 5각형: 뒷전 꺾임(펼친 길이 비율, 앞) — 뒷전 가운데가 뒤로 나온다
VT_CANT = math.radians(12.0)
VT_SPAN = 2.95
VT_ROOT_Z = 0.95

# 수평미익(한쪽): 나셀 바깥 붐, (x, 앞)
HT = [(1.5, -5.9), (5.0, -8.35), (5.0, -8.95), (3.3, -9.8), (1.5, -9.3)]     # 5각형: 끝은 잘린 시위, 뒷전 가운데가 뒤로 꺾인다
HT_Z = 0.3
HT_ANHEDRAL = math.radians(-3.0)

# 스팅어(꼬리 가운데): (앞, 반지름)
STINGER = [(-8.4, 0.26), (-9.3, 0.2), (-9.62, 0.11), (-9.75, 0.04)]     # 스파이크 끝(-9.82)보다 짧게 — 뒤에서 세 갈래로 보이지 않게
STINGER_Z = 0.27


def build_wing(bm, side):
    """다이아몬드 날개 단면(앞전 · 가운데 능선 · 뒷전). 뿌리 두께 0.36, 가운데 0.2, 끝 0.06. 하반각 -2°."""
    mid = tuple((lerp(a[0], b[0], 0.45), lerp(a[1], b[1], 0.45)) for a, b in zip(WING_ROOT, WING_BREAK))
    sections = []
    for (le, te), thick in ((WING_ROOT, 0.36), (mid, 0.2), (WING_BREAK, 0.075), (WING_TIP, 0.06)):
        x = le[0]
        dz = (x - WING_ROOT_VIS) * math.tan(ANHEDRAL) if x > WING_ROOT_VIS else 0.0
        z = WING_Z + dz
        ridge = lerp(le[1], te[1], 0.45)
        xr = lerp(le[0], te[0], 0.45)
        sections.append((F(le[0], le[1], z), F(xr, ridge, z + thick * 0.5), F(te[0], te[1], z), F(xr, ridge, z - thick * 0.5)))
    vs = [[bm.verts.new(Vector((p.x * side, p.y, p.z))) for p in s] for s in sections]
    for a, b in zip(vs[:-1], vs[1:]):
        for i in range(4):
            j = (i + 1) % 4
            quad = (a[i], a[j], b[j], b[i]) if side > 0 else (b[i], b[j], a[j], a[i])
            bm.faces.new(quad).material_index = MAT_WING
    root = vs[0] if side > 0 else list(reversed(vs[0]))
    tip = vs[-1]
    bm.faces.new(list(reversed(root)) if side > 0 else root).material_index = MAT_WING
    bm.faces.new(tip if side > 0 else list(reversed(tip))).material_index = MAT_WING


def build_canard(bm, side):
    zr = strake_z((CANARD_LE_ROOT + CANARD_TE_ROOT) * 0.5) + 0.02
    xr0 = strake_edge(CANARD_LE_ROOT) - 0.12
    xr1 = strake_edge(CANARD_TE_ROOT) - 0.12
    tx, tle, tte = CANARD_TIP
    outline = [(xr0, CANARD_LE_ROOT), (tx, tle), (tx, tte), (xr1, CANARD_TE_ROOT)]
    top, bot = [], []
    for x, fwd in outline:
        z = zr + max(0.0, x - xr1) * math.tan(CANARD_DIHEDRAL)
        t = 0.09 if x < 2.2 else 0.04
        top.append(F(x * side, fwd, z + t * 0.5))
        bot.append(F(x * side, fwd, z - t * 0.5))
    if side < 0:
        top.reverse()
        bot.reverse()
    plate(bm, top, bot, MAT_CANARD)


def build_strake(bm, side):
    top, bot = [], []
    for k, (x, fwd) in enumerate(STRAKE_OUT + STRAKE_IN):
        z = strake_z(fwd)
        # 쐐기: 동체 속(안쪽 점)은 두껍게 · 바깥 가장자리는 얇게 — 윗면이 동체에서 가장자리로 비스듬히 내려와 선반처럼 떠 보이지 않는다
        outer = k < len(STRAKE_OUT)
        t_up, t_dn = (0.025, 0.025) if outer else (0.3, 0.16)
        if outer and k == len(STRAKE_OUT) - 1:
            t_up, t_dn = 0.1, 0.08          # 날개 뿌리 앞전과 만나는 끝
        top.append(F(x * side, fwd, z + t_up))
        bot.append(F(x * side, fwd, z - t_dn))
    if side < 0:
        top.reverse()
        bot.reverse()
    plate(bm, top, bot)


def build_vtail(bm, side):
    """나셀 위 뿌리에서 바깥으로 VT_CANT 기운 판. 펼친 길이 VT_SPAN, 두께 0.14 → 0.05."""
    out = Vector((math.sin(VT_CANT), 0.0, math.cos(VT_CANT)))
    root_le = F(VT_ROOT_LE[0], VT_ROOT_LE[1], VT_ROOT_Z)
    root_te = F(VT_ROOT_TE[0], VT_ROOT_TE[1], VT_ROOT_Z)
    tip_le = F(VT_ROOT_LE[0], VT_TIP_LE_F, VT_ROOT_Z) + out * VT_SPAN
    tip_te = F(VT_ROOT_LE[0], VT_TIP_TE_F, VT_ROOT_Z) + out * VT_SPAN
    normal = Vector((math.cos(VT_CANT), 0.0, -math.sin(VT_CANT)))
    kink = F(VT_ROOT_LE[0], VT_KINK[1], VT_ROOT_Z) + out * (VT_SPAN * VT_KINK[0])
    outline = [root_le - out * 0.4, tip_le, tip_te, kink, root_te - out * 0.4]
    th = [0.14, 0.05, 0.05, 0.09, 0.14]
    top = [p + normal * (t * 0.5) for p, t in zip(outline, th)]
    bot = [p - normal * (t * 0.5) for p, t in zip(outline, th)]
    if side < 0:
        top = [Vector((-p.x, p.y, p.z)) for p in reversed(top)]
        bot = [Vector((-p.x, p.y, p.z)) for p in reversed(bot)]
    plate(bm, top, bot, MAT_VT)


def build_htail(bm, side):
    top, bot = [], []
    for x, fwd in HT:
        z = HT_Z + max(0.0, x - 2.0) * math.tan(HT_ANHEDRAL)
        t = 0.12 if x < 2.5 else 0.05
        top.append(F(x * side, fwd, z + t * 0.5))
        bot.append(F(x * side, fwd, z - t * 0.5))
    if side < 0:
        top.reverse()
        bot.reverse()
    plate(bm, top, bot, MAT_HT)


# 나셀 위 VLS 띠(한쪽): 나셀 윗면(평평한 면) 안쪽 절반에 3cm 솟은 판 — 셀은 텍스처로. 수직미익 뿌리(x 1.68)와 떨어져 있다
VLS_F = (-1.7, -4.7)
VLS_X = (1.1, 1.78)
VLS_H = 0.03


def build_vls(bm, side):
    rings = []
    for i in range(9):
        fwd = lerp(VLS_F[0], VLS_F[1], i / 8)
        zn = body_skin(fwd)[3][1]
        x0, x1 = VLS_X
        pts = [(x0, zn - 0.06), (x1, zn - 0.06), (x1, zn + VLS_H), (x0, zn + VLS_H)]
        ring = [F(x * side, fwd, z) for x, z in pts]
        rings.append(ring if side > 0 else list(reversed(ring)))
    loft(bm, rings, cap_front=MAT_VLS, cap_back=MAT_VLS)
    for f in bm.faces:
        f.material_index = MAT_VLS


def build_stinger(bm):
    rings = [ring_at(0.0, f, r, n=10, squash=0.75) for f, r in STINGER]
    rings = [[Vector((p.x, p.y, p.z - NOZ_Z + STINGER_Z)) for p in r] for r in rings]
    loft(bm, rings, cap_front=MAT_BODY, cap_back=MAT_NOZZLE)


CANOPY = [   # 앞, 반폭, 등 위로 솟은 높이 — 플랭커식 물방울(뒤는 등 혹으로 이어진다)
    (5.65, 0.04, 0.02), (5.35, 0.24, 0.2), (4.95, 0.38, 0.4), (4.4, 0.45, 0.54), (3.7, 0.46, 0.58),
    (3.05, 0.42, 0.52), (2.55, 0.34, 0.43), (2.2, 0.22, 0.3), (1.95, 0.06, 0.05)]


def build_canopy():
    me = bpy.data.meshes.new(NAME + "_Canopy")
    c = bpy.data.objects.new(NAME + "_Canopy", me)
    bpy.context.collection.objects.link(c)
    bm = bmesh.new()
    rings = []
    for fwd, w, rise in CANOPY:
        zt = body_top(fwd)
        base = zt - 0.15
        top = zt + rise
        ring = []
        for k in range(9):
            t = math.pi * k / 8
            ring.append(F(w * math.cos(t), fwd, base + (top - base) * (math.sin(t) ** 0.75)))
        rings.append(ring)
    loft(bm, rings, cap_front=MAT_CANOPY, cap_back=MAT_CANOPY)
    for f in bm.faces:
        f.material_index = MAT_CANOPY
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    return c


# 등 혹(캐노피 뒤 → 등 가운데로 낮아지는 플랭커식 척추): (앞, 반폭, 등 위 높이)
HUMP = [(2.9, 0.08, 0.04), (2.3, 0.36, 0.4), (0.5, 0.4, 0.36), (-2.5, 0.36, 0.26), (-5.5, 0.28, 0.15), (-7.8, 0.15, 0.03)]


def build_hump(bm):
    rings = []
    for fwd, w, rise in HUMP:
        zt = body_top(fwd)
        base = zt - 0.25
        top = zt + rise
        rings.append([F(w * math.cos(math.pi * k / 6), fwd, base + (top - base) * (math.sin(math.pi * k / 6) ** 0.6)) for k in range(7)])
    loft(bm, rings, cap_front=MAT_BODY, cap_back=MAT_BODY)


def build():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    mats = [material(*m) for m in MATS]
    parts = []

    def new_obj(label, fn):
        me = bpy.data.meshes.new(label)
        ob = bpy.data.objects.new(label, me)
        bpy.context.collection.objects.link(ob)
        for m in mats:
            me.materials.append(m)
        bm = bmesh.new()
        fn(bm)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        parts.append(ob)
        return ob

    body = new_obj("Body", build_body)
    for s in (1, -1):
        tag = "R" if s > 0 else "L"
        new_obj("Wing" + tag, lambda bm, s=s: build_wing(bm, s))
        new_obj("Canard" + tag, lambda bm, s=s: build_canard(bm, s))
        new_obj("VTail" + tag, lambda bm, s=s: build_vtail(bm, s))
        new_obj("HTail" + tag, lambda bm, s=s: build_htail(bm, s))
    new_obj("Nozzles", build_nozzles)
    new_obj("Vls", lambda bm: (build_vls(bm, 1), build_vls(bm, -1)))
    new_obj("Stinger", build_stinger)
    new_obj("Hump", build_hump)
    new_obj("Railgun", build_railgun)
    ducts = new_obj("Ducts", lambda bm: (build_duct(bm, 1), build_duct(bm, -1)))
    # 덕트를 몸체와 합집합(XF-W와 같음 — 입구 둘레 이음새 없이)
    bpy.context.view_layer.objects.active = body
    mod = body.modifiers.new("U_Ducts", 'BOOLEAN')
    mod.operation = 'UNION'
    mod.solver = 'EXACT'
    mod.use_hole_tolerant = True
    mod.object = ducts
    bpy.ops.object.modifier_apply(modifier=mod.name)
    parts.remove(ducts)
    bpy.data.objects.remove(ducts, do_unlink=True)
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.003)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=0.003)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    bad = [e for e in bm.edges if len(e.link_faces) > 2]
    if bad:
        fins = {f for e in bad for f in e.link_faces if f.calc_area() < 0.02}
        bmesh.ops.delete(bm, geom=list(fins), context='FACES')
        bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(body.data)
    bm.free()
    canopy = build_canopy()
    for m in mats:
        canopy.data.materials.append(m)
    for p in canopy.data.polygons:
        p.material_index = MAT_CANOPY
    parts.append(canopy)

    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object
    ob.name = NAME
    ob.data.name = NAME
    ob.scale = (SCALE, SCALE, SCALE)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4], quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(ob.data)
    bm.free()
    for poly in ob.data.polygons:
        poly.use_smooth = False
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    print(f"[PJW2] {NAME}: 면 {len(ob.data.polygons)}, 삼각형 {tris}, 크기 {tuple(round(d, 2) for d in ob.dimensions)}")
    for side, tag in ((1, "R"), (-1, "L")):
        p = F(NOZ_X * side, SPIKE_TIP[0], NOZ_Z) * SCALE
        print(f"[PJW2] Nozzle{tag} {tuple(round(v, 3) for v in p)}")
    return ob


# ───────────── 셰이딩 ─────────────

SMOOTH_ANGLE = 32.0       # 이보다 완만하게 꺾인 면 사이는 부드럽게(동체 곡면), 날개 · 미익 앞전 같은 얇은 판 모서리는 날카롭게
HARD = (MAT_DARK, MAT_CANOPY, MAT_NOZZLE, MAT_RAIL, MAT_GLOW, MAT_HOT)


def shade(ob):
    """면은 모두 부드럽게 표시하되, SMOOTH_ANGLE보다 꺾인 모서리와 재질 경계(캐노피 · 흡입구 · 노즐 · 레일)는 날카롭게. 그 뒤 가중 노멀(큰 면 기준)."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    lim = math.radians(SMOOTH_ANGLE)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) != 2:
            e.smooth = False
            continue
        a, b = e.link_faces
        hard = a.material_index != b.material_index and (a.material_index in HARD or b.material_index in HARD)
        e.smooth = (a.normal.angle(b.normal, 0.0) < lim) and not hard
    bm.to_mesh(me)
    bm.free()
    wn = ob.modifiers.new("WeightedNormal", 'WEIGHTED_NORMAL')
    wn.mode = 'FACE_AREA'
    wn.weight = 50
    wn.keep_sharp = True
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=wn.name)


# ───────────── 미리보기 ─────────────

def preview(prefix):
    import numpy as np
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'MATERIAL'
    sh.show_cavity = True
    sh.cavity_type = 'BOTH'
    sh.show_object_outline = True
    sh.object_outline_color = (0.05, 0.05, 0.05)
    scene.render.film_transparent = False
    sh.background_type = 'VIEWPORT'
    sh.background_color = (0.42, 0.48, 0.55)
    scene.render.resolution_percentage = 100
    W = 900
    views = [
        ("top", (0, 0, 40), (0, 0, math.radians(180)), True, 31.0),
        ("side", (40, 0, 0.6), (math.radians(90), 0, math.radians(90)), True, 25.0),
        ("front", (0, -40, 0.6), (math.radians(90), 0, 0), True, 17.0),
        ("persp", (-18, -20, 11), None, False, 0),
        ("rear", (16, 27, 7), None, False, 0),
        ("below", (-17, -19, -11), None, False, 0),
        ("nozzle", (5.5, 17.5, 2.2), (1.0, 10.8, 0.3), False, 0),
    ]
    tiles = []
    for name, loc, rot, ortho, size in views:
        cam_data = bpy.data.cameras.new(name)
        cam = bpy.data.objects.new(name, cam_data)
        scene.collection.objects.link(cam)
        cam.location = loc
        if rot is not None and len(rot) == 3 and name == "nozzle":
            cam.rotation_euler = (Vector(rot) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
            cam_data.lens = 50
        elif rot is not None:
            cam.rotation_euler = rot
        else:
            d = Vector((0, 0.5, 0.4)) - Vector(loc)
            cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
            cam_data.lens = 50
        if ortho:
            cam_data.type = 'ORTHO'
            cam_data.ortho_scale = size
        cam_data.clip_end = 200
        scene.camera = cam
        h = int(W * 0.7)
        scene.render.resolution_x = W
        scene.render.resolution_y = h
        path = f"{prefix}_{name}.png"
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(path)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4)
        tiles.append(px)
    # 3x2: 위 줄 = 위에서 | 비스듬히 | 뒤, 아래 줄 = 옆 | 앞 | 아래에서(블렌더 픽셀은 아래 줄이 0)
    top_row = np.concatenate([tiles[0], tiles[3], tiles[4]], axis=1)
    bottom_row = np.concatenate([tiles[1], tiles[2], tiles[5]], axis=1)
    sheet = np.concatenate([bottom_row, top_row], axis=0)
    out = bpy.data.images.new("sheet", sheet.shape[1], sheet.shape[0])
    out.pixels = sheet.ravel()
    out.filepath_raw = f"{prefix}_sheet.png"
    out.file_format = 'PNG'
    out.save()
    print(f"[PJW2] 미리보기 {prefix}_sheet.png  노즐 근접 {prefix}_nozzle.png")


# ───────────── UV · 도장 · 내보내기 ─────────────
# 도장(참고 그림의 디테일 배치를 따른다): 윗면 검붉은색 · 아랫면 붉은색, 패널 라인 · 점검창, LERX 가장자리 · 날개 앞전의 붉은 가는 줄,
# 날개 · 카나드 · 미익 끝 붉은 띠, 붉은 왕관 라운델(날개 위 · 아래, 수직미익 양면), 기수 옆 흰 번호, 나셀 위 VLS 띠(짙은 회색 판에 검은 셀 · 붉은 테),
# 흡입구 경고 빗금, 꼬리 그을음, 밝은 회청색 캐노피. 레일건은 붉은 빛. 표식은 모두 가공이다.

import numpy as np

OUT = os.environ.get("ACO_PJW2_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "PJW2"))
TEX = 4096

TOP = np.array((0.22, 0.045, 0.055))       # 윗면 검붉은색
BOT = np.array((0.36, 0.055, 0.06))        # 아랫면 붉은색
RED = np.array((0.86, 0.07, 0.05))         # 강조(붉은 하이라이트)
WHITE = np.array((0.86, 0.86, 0.84))
DARK = np.array((0.03, 0.025, 0.028))      # 흡입구 안
GREY = np.array((0.13, 0.13, 0.14))        # VLS 판
CELL = np.array((0.02, 0.02, 0.022))
YELLOW = np.array((0.86, 0.64, 0.06))
GLASS = np.array((0.33, 0.37, 0.43))       # 캐노피(밝은 회청색)
FRAME = np.array((0.08, 0.06, 0.06))
NOZ = np.array((0.2, 0.18, 0.18))
NOZ_HEAT = np.array((0.32, 0.1, 0.06))
HOT = np.array((1.0, 0.36, 0.14))
RAIL = np.array((0.16, 0.15, 0.16))
GLOW = np.array((1.0, 0.12, 0.08))
CODE = "01"

SEG7 = {'a': ((0, 2), (1, 2)), 'b': ((1, 2), (1, 1)), 'c': ((1, 1), (1, 0)), 'd': ((0, 0), (1, 0)),
        'e': ((0, 0), (0, 1)), 'f': ((0, 1), (0, 2)), 'g': ((0, 1), (1, 1))}
DIGITS = {'0': 'abcdef', '1': 'bc', '2': 'abged', '3': 'abgcd', '4': 'fgbc', '5': 'afgcd', '6': 'afgedc', '7': 'abc', '8': 'abcdefg', '9': 'abcfgd'}

BODY_ST = (8.2, 6.6, 5.2, 3.9, 2.7, 1.5, 0.3, -1.0, -2.3, -3.6, -4.9, -6.2, -7.5, -8.6)
ACCESS = ((-1.6, -0.9, 0.12, 0.42), (2.0, 2.6, 0.12, 0.45), (-4.4, -3.7, 1.9, 2.15), (-6.4, -5.8, 0.1, 0.4), (4.6, 5.0, 0.35, 0.6))
WING_LE = ((WING_ROOT_VIS, 0.0), WING_TIP[0])
WING_TE = ((WING_ROOT_VIS, lerp(WING_ROOT[1][1], WING_BREAK[1][1], (WING_ROOT_VIS - WING_ROOT[1][0]) / (WING_BREAK[1][0] - WING_ROOT[1][0]))),
           WING_BREAK[1])
WINGTIP_X = 6.3
CROWN_WING = (4.6, -3.9, 0.62)             # 날개 라운델(|x|, 앞, 반지름)
CROWN_VT = (-7.15, 1.55, 0.5)              # 수직미익 라운델(앞, 뿌리에서 판을 따라 위, 반지름)
VLS_DOT_PITCH = 0.26                         # 지그재그 점: 줄 간격(앞뒤) — 줄마다 좌우를 번갈아
VLS_DOT_DX = 0.16                            # 점 가운데의 좌우 어긋남(띠 가운데에서)
VLS_DOT_R = 0.1                           # 점 반지름
VLS_DOT_LEAD = 0.2                         # 띠 앞 · 뒤 끝에서 첫 점까지


def hash3(p):
    h = np.sin(p[..., 0] * 127.1 + p[..., 1] * 311.7 + p[..., 2] * 74.7) * 43758.5453
    return h - np.floor(h)


def vnoise(P, scale):
    q = P * scale
    i = np.floor(q)
    f = q - i
    f = f * f * (3 - 2 * f)
    acc = 0
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                acc = acc + w * hash3(i + np.array((dx, dy, dz)))
    return acc


def near(v, stations, w):
    d = np.full(v.shape, 1e9)
    for st in stations:
        d = np.minimum(d, np.abs(v - st))
    return d < w


def segdist2(px, py, segs):
    d = np.full(px.shape, 1e9)
    for (ax, ay), (bx, by) in segs:
        dx, dy = bx - ax, by - ay
        L = max(dx * dx + dy * dy, 1e-12)
        t = np.clip(((px - ax) * dx + (py - ay) * dy) / L, 0.0, 1.0)
        d = np.minimum(d, np.hypot(px - (ax + t * dx), py - (ay + t * dy)))
    return d


def panel_lines(c, coord, stations, mask, along):
    """패널 라인: 가운데 짙은 홈 + 한쪽 옅은 그늘 · 다른 쪽 옅은 빛, 홈 옆 리벳 줄."""
    d = np.full(coord.shape, 1e9)
    sgn = np.zeros(coord.shape)
    for st in stations:
        dd = coord - st
        closer = np.abs(dd) < d
        d = np.where(closer, np.abs(dd), d)
        sgn = np.where(closer, np.sign(dd), sgn)
    core = mask & (d < 0.011)
    bevel = mask & (d >= 0.011) & (d < 0.03)
    c[bevel] *= (1.0 + 0.18 * sgn[bevel])[:, None]
    rivet = mask & (np.abs(d - 0.05) < 0.0075) & ((np.abs(along) % 0.11) < 0.015)
    c[rivet] *= 0.78
    c[core] *= 0.45
    return c


def crown(u, v):
    """왕관(반지름 1 기준 좌표, v 위): 띠 + 뾰족한 봉우리 셋(가운데가 높다) + 봉우리 끝 구슬. (속, 띠와 몸 사이 홈, 띠 위 보석)"""
    top = np.interp(u, (-0.62, -0.31, 0.0, 0.31, 0.62), (0.42, 0.02, 0.56, 0.02, 0.42))
    body = (np.abs(u) <= 0.62) & (v >= -0.58) & (v <= top)
    balls = (np.hypot(u + 0.62, v - 0.5) < 0.1) | (np.hypot(u - 0.62, v - 0.5) < 0.1) | (np.hypot(u, v - 0.66) < 0.11)
    inside = body | balls
    groove = (np.abs(u) <= 0.62) & (np.abs(v + 0.27) < 0.025)
    jewel = (np.abs(v + 0.43) < 0.075) & (np.abs(((u + 0.62) % 0.31) - 0.155) < 0.06) & (np.abs(u) < 0.56)
    return inside, groove, jewel


def paint_crown(c, mask, u, v, r):
    """붉은 왕관 + 흰 가는 테(검붉은 바탕에서 읽히게)."""
    uu, vv = u / r, v / r
    inside, groove, jewel = crown(uu, vv)
    outer, _, _ = crown(uu / 1.12, (vv + 0.02) / 1.12)
    c[mask & outer & ~inside] = WHITE
    c[mask & inside] = RED
    c[mask & inside & (groove | jewel)] = TOP * 0.8
    return c


def glyphs(tx, ty, text):
    segs = []
    for ci, ch in enumerate(text):
        ox0 = ci * 1.55
        for sname in DIGITS.get(ch, ''):
            (a0, a1), (b0, b1) = SEG7[sname]
            segs.append(((a0 + ox0, a1), (b0 + ox0, b1)))
    return segdist2(tx, ty, segs) < 0.16


def color(P, n, tag):
    k = len(P)
    D = P / SCALE
    x, y, z = D[:, 0], D[:, 1], D[:, 2]
    fwd = -y
    sx = np.abs(x)
    side = np.where(x >= 0, 1.0, -1.0)
    if tag == MAT_DARK:
        return np.tile(DARK, (k, 1)) * (0.8 + 0.4 * vnoise(P, 3.0))[:, None]
    if tag == MAT_GLOW:
        return np.tile(GLOW, (k, 1))
    if tag == MAT_HOT:
        return np.tile(HOT, (k, 1))
    if tag == MAT_RAIL:
        c = np.tile(RAIL, (k, 1)) * (0.88 + 0.24 * vnoise(P, 4.0))[:, None]
        c = panel_lines(c, fwd, (2.4, 0.8, -0.6, -2.2, -3.8), np.ones(k, bool), sx + z)
        c[near(fwd, RAIL_COILS, 0.22)] = RAIL * 1.5
        c[near(fwd, RAIL_COILS, 0.245) & ~near(fwd, RAIL_COILS, 0.2)] = GLOW * 0.85
        muzzle = fwd > RAIL_TIP - 0.45
        stripe = ((fwd + z * 0.8 + sx * 0.8) / 0.09) % 2.0 < 1.0
        c[muzzle & stripe] = RED
        c[muzzle & ~stripe] = RAIL * 0.4
        return c
    if tag == MAT_CANOPY:
        c = np.tile(GLASS, (k, 1))
        refl = np.clip(n[:, 2], 0.0, 1.0)[:, None]
        c = c * (1 - 0.4 * refl) + np.array((0.72, 0.76, 0.8)) * 0.4 * refl
        c = c + ((vnoise(P * np.array((1.0, 0.25, 1.0)), 6.0) - 0.5) * 0.05)[:, None]
        c[near(fwd, (4.95, 3.3), 0.04)] = FRAME
        c[(sx < 0.035) & (fwd > 4.95)] = FRAME
        return c
    if tag == MAT_NOZZLE:
        c = np.tile(NOZ, (k, 1)) * (0.8 + 0.35 * vnoise(P, 5.0))[:, None]
        heat = np.clip((-9.3 - fwd) / 0.5, 0.0, 1.0)[:, None]          # 스파이크 끝으로 갈수록 붉게 달군 금속
        c = c * (1 - 0.75 * heat) + NOZ_HEAT * 0.75 * heat
        ang = np.arctan2(z - NOZ_Z, x - np.where(x > 0, NOZ_X, -NOZ_X))
        ring = near(fwd, (-9.25,), 0.03)
        c[ring] *= 0.5
        petal = (np.abs(((ang / (2 * math.pi) * NOZ_N) % 1.0) - 0.5) > 0.44) & (fwd > -9.6) & (fwd < -9.0)
        c[petal] *= 0.6
        return c
    if tag == MAT_VLS:
        # 노란 바탕에 검은 발사구 점을 지그재그로(줄마다 좌우를 번갈아) — 멀리서도 발사기로 읽히게
        c = np.tile(YELLOW, (k, 1)) * (0.85 + 0.25 * vnoise(P, 4.0))[:, None]
        top = n[:, 2] > 0.6
        cx = (VLS_X[0] + VLS_X[1]) * 0.5
        f0 = VLS_F[0] - VLS_DOT_LEAD
        i = np.round((f0 - fwd) / VLS_DOT_PITCH)
        fc = f0 - i * VLS_DOT_PITCH
        xc = cx + np.where(i % 2 == 0, -VLS_DOT_DX, VLS_DOT_DX)
        dot = top & (i >= 0) & (fc > VLS_F[1] + VLS_DOT_LEAD * 0.9) & (np.hypot(fwd - fc, sx - xc) < VLS_DOT_R)
        c[dot] = CELL
        rim = dot & (np.hypot(fwd - fc, sx - xc) > VLS_DOT_R - 0.012)
        c[rim] = GREY * 0.7
        edge = top & ((np.abs(sx - VLS_X[0]) < 0.02) | (np.abs(sx - VLS_X[1]) < 0.02) | (np.abs(fwd - VLS_F[0]) < 0.02) | (np.abs(fwd - VLS_F[1]) < 0.02))
        c[edge] = CELL
        c[~top] = GREY * 0.8
        return c

    # ── 바탕: 윗면 검붉은색, 아래를 보는 면은 붉은색(경계는 좁게) + 얼룩 · 판마다 다른 톤 · 기류 방향 때
    t = np.clip((n[:, 2] + 0.35) / 0.22, 0.0, 1.0)[:, None]
    c = BOT * (1 - t) + TOP * t
    c = c * (1.0 + ((vnoise(P, 0.5) - 0.5) * 0.18 + (vnoise(P, 2.5) - 0.5) * 0.08 + (vnoise(P, 9.0) - 0.5) * 0.05))[:, None]
    cell = np.stack((np.floor(fwd / 1.1), np.floor(sx / 0.9), np.floor(z / 0.7)), 1)
    c = c * (1.0 + (hash3(cell) - 0.5) * 0.12)[:, None]
    streak = vnoise(P * np.array((3.0, 0.22, 3.0)), 1.0)
    c = c * (1.0 - np.clip(streak - 0.45, 0, 1) * 0.35)[:, None]
    top = n[:, 2] > 0.45
    low = n[:, 2] < -0.3

    if tag == MAT_BODY:
        sidef = np.abs(n[:, 0]) > 0.55
        c = panel_lines(c, fwd, BODY_ST, fwd < 8.9, sx + z)
        c = panel_lines(c, sx, (0.42, 0.95), top & (fwd < 2.0) & (fwd > -8.9), fwd)
        c = panel_lines(c, z, (0.0, -0.45), sidef & (fwd < 0.5) & (fwd > -8.5), fwd)
        for (f0, f1, x0, x1) in ACCESS:
            inside = (fwd > f0) & (fwd < f1) & (sx > x0) & (sx < x1) & (n[:, 2] > 0.3)
            edge = inside & ((np.abs(fwd - f0) < 0.011) | (np.abs(fwd - f1) < 0.011) | (np.abs(sx - x0) < 0.011) | (np.abs(sx - x1) < 0.011))
            c[edge] *= 0.45
            for fc in (f0 + 0.06, f1 - 0.06):
                for xc in (x0 + 0.06, x1 - 0.06):
                    c[inside & (np.hypot(fwd - fc, sx - xc) < 0.017)] *= 0.7
        # LERX 가장자리 붉은 가는 줄(윗면, 가장자리 안쪽 7~11cm)
        e = np.interp(fwd, [f for _, f in reversed(STRAKE_OUT)], [xx for xx, _ in reversed(STRAKE_OUT)])
        # LERX 윗면 높이 아래에서만 칠한다 — LERX가 동체에 묻히는 앞쪽에서 줄이 기수 옆면을 타고 캐노피 쪽으로 오르지 않게
        fz = np.linspace(-0.6, 5.8, 65)
        sz = np.interp(fwd, fz, [F(0.0, f, strake_z(f)).z for f in fz])
        lerx = (fwd < 5.4) & (fwd > -0.5) & (n[:, 2] > 0.2) & ((e - sx) > 0.07) & ((e - sx) < 0.11) & (z < sz + 0.1)
        c[lerx] = RED
        # 기수 옆 흰 번호(7세그먼트) — 밖에서 왼쪽 → 오른쪽으로 읽힌다
        nose = sidef & (fwd > 6.0) & (fwd < 7.6) & (side * n[:, 0] > 0.5)
        if nose.any():
            unit = 0.13
            u = (y[nose] + 6.85) * side[nose]
            tx = u / unit + (len(CODE) * 1.0 + (len(CODE) - 1) * 0.55) * 0.5
            ty = (z[nose] + 0.02) / unit + 1.0
            sub = c[nose]
            sub[glyphs(tx, ty, CODE)] = WHITE
            c[nose] = sub
        # 흡입구 경고 빗금(입구 바로 뒤 바깥 옆면, 붉은색 · 밝은 회색)
        lip = -0.3 + INTAKE_RAKE * np.clip((0.12 - z) / 1.42, 0.0, 1.0)
        dx = (DUCT[0][1] + DUCT[0][2]) * XS
        warn = (sx > dx - 0.25) & (side * n[:, 0] > 0.5) & (fwd < lip) & (fwd > lip - 0.28) & (z < 0.1) & (z > -1.32)
        stripe = ((fwd - z) / 0.1) % 2.0 < 1.0
        c[warn & stripe] = RED
        c[warn & ~stripe] = WHITE * 0.8
        # 꼬리 그을음
        soot = np.clip((-8.0 - fwd) / 1.3, 0.0, 1.0) * (0.55 + 0.45 * vnoise(P, 2.0))
        c = c * (1 - 0.55 * soot)[:, None]
    if tag == MAT_WING:
        c = panel_lines(c, sx, (2.9, 3.8, 4.7, 5.5), np.ones(k, bool), fwd)
        c = panel_lines(c, fwd, (-1.4, -2.8, -4.2), sx < WINGTIP_X, sx)
        dte = segdist2(sx, fwd, (WING_TE,))
        c[(np.abs(dte - 0.6) < 0.011) & (sx < WINGTIP_X)] *= 0.45            # 플래퍼론 경첩선
        c[(dte < 0.6) & near(sx, (4.3, 6.0), 0.011)] *= 0.45
        dle = segdist2(sx, fwd, (WING_LE,))
        c[top & (dle > 0.13) & (dle < 0.165) & (sx < WINGTIP_X)] = RED       # 앞전 뒤 붉은 가는 줄
        ix, ifw, r = CROWN_WING
        c = paint_crown(c, top | low, (sx - ix) * side * np.where(low, -1.0, 1.0), fwd - ifw, r)
        tip = sx > WINGTIP_X
        c[tip] = RED * (0.9 + 0.15 * vnoise(P[tip], 1.5))[:, None]
        c[np.abs(sx - WINGTIP_X) < 0.025] *= 0.4
    if tag == MAT_CANARD:
        c = panel_lines(c, sx, (2.2,), np.ones(k, bool), fwd)
        c[sx > CANARD_TIP[0] - 0.45] = RED
    if tag == MAT_HT:
        c = panel_lines(c, sx, (2.6, 3.6), np.ones(k, bool), fwd)
        c[sx > HT[1][0] - 0.45] = RED
    if tag == MAT_VT:
        ox, oz = math.sin(VT_CANT), math.cos(VT_CANT)
        v = (sx - VT_ROOT_LE[0]) * ox + (z - VT_ROOT_Z) * oz                    # 뿌리에서 판을 따라 위로
        c = panel_lines(c, v, (0.8, 1.6, 2.3), np.ones(k, bool), fwd)
        vk = VT_SPAN * VT_KINK[0]
        te = np.where(v < vk, lerp(VT_ROOT_TE[1], VT_KINK[1], np.clip(v / vk, 0, 1)),
                      lerp(VT_KINK[1], VT_TIP_TE_F, np.clip((v - vk) / (VT_SPAN - vk), 0, 1)))
        c[(np.abs(fwd - te - 0.75) < 0.011) & (v > 0.3) & (v < VT_SPAN - 0.42)] *= 0.45   # 방향타 경첩(뒷전에서 0.75m 앞)
        fc, vc, r = CROWN_VT
        u = (fwd - fc) * side * np.where(side * n[:, 0] > 0, -1.0, 1.0)
        c = paint_crown(c, np.abs(n[:, 0]) > 0.5, u, v - vc, r)
        c[v > VT_SPAN - 0.42] = RED
        c[np.abs(v - (VT_SPAN - 0.42)) < 0.02] = WHITE * 0.85
    return np.clip(c, 0.0, 1.0)


def unwrap(ob):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    me = ob.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(55.0), island_margin=0.006, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.006, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')


def paint(ob):
    me = ob.data
    me.calc_loop_triangles()
    uv = me.uv_layers.active.data
    tags = [p.material_index for p in me.polygons]
    img = np.zeros((TEX, TEX, 3), np.float32)
    filled = np.zeros((TEX, TEX), bool)
    for tri in me.loop_triangles:
        tag = tags[tri.polygon_index]
        n = np.array(me.polygons[tri.polygon_index].normal[:])
        U = np.array([uv[l].uv[:] for l in tri.loops]) * TEX - 0.5
        P = np.array([me.vertices[v].co[:] for v in tri.vertices])
        x0, y0 = np.floor(U.min(0)).astype(int) - 1
        x1, y1 = np.ceil(U.max(0)).astype(int) + 1
        x0, y0 = max(x0, 0), max(y0, 0)
        x1, y1 = min(x1, TEX - 1), min(y1, TEX - 1)
        if x1 < x0 or y1 < y0:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        px = gx.ravel().astype(np.float64)
        py = gy.ravel().astype(np.float64)
        (ax, ay), (bx, by), (cx, cy) = U
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12:
            continue
        l0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den
        l1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den
        l2 = 1 - l0 - l1
        m = (l0 >= -0.02) & (l1 >= -0.02) & (l2 >= -0.02)
        if not m.any():
            continue
        Pw = np.stack((l0[m], l1[m], l2[m]), 1) @ P
        col = color(Pw, np.tile(n, (len(Pw), 1)), tag)
        ix = px[m].astype(int)
        iy = py[m].astype(int)
        img[iy, ix] = col
        filled[iy, ix] = True
    for _ in range(10):        # 섬 둘레 번짐(밉맵 · 이음매)
        if filled.all():
            break
        acc = np.zeros_like(img)
        cnt = np.zeros(filled.shape, np.float32)
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sf = np.roll(filled, (dy, dx), (0, 1))
            acc += np.roll(img, (dy, dx), (0, 1)) * sf[..., None]
            cnt += sf
        grow = (~filled) & (cnt > 0)
        img[grow] = acc[grow] / cnt[grow][:, None]
        filled |= grow
    img[~filled] = TOP
    im = bpy.data.images.new(NAME + "_Albedo", TEX, TEX, alpha=False)
    rgba = np.ones((TEX, TEX, 4), np.float32)
    rgba[..., :3] = np.clip(img, 0, 1)
    im.pixels.foreach_set(rgba.ravel())
    im.filepath_raw = os.path.join(os.environ.get("ACO_PJW2_TEXDIR", OUT), NAME + "_Albedo.png")
    im.file_format = 'PNG'
    os.makedirs(os.path.dirname(im.filepath_raw), exist_ok=True)
    im.save()
    return im


def textured_materials(ob, im):
    """내보낼 재질 두 칸: 0 몸체(날개 · 미익 · 흡입구 · 노즐 · 레일 포함), 1 유리. 둘 다 같은 텍스처."""
    me = ob.data
    glass = [p.material_index == MAT_CANOPY for p in me.polygons]
    me.materials.clear()
    for nm in (NAME + "_Body", NAME + "_Glass"):
        mat = bpy.data.materials.get(nm) or bpy.data.materials.new(nm)
        mat.use_nodes = True
        nt = mat.node_tree
        tex = nt.nodes.get("Albedo") or nt.nodes.new("ShaderNodeTexImage")
        tex.name = "Albedo"
        tex.image = im
        bsdf = nt.nodes.get("Principled BSDF")
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        me.materials.append(mat)
    for p, g in zip(me.polygons, glass):
        p.material_index = 1 if g else 0


def write_fbx(ob):
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, NAME + ".fbx"), use_selection=True, object_types={'MESH'},
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True, mesh_smooth_type='OFF',   # XF-W · LUNA와 같게
                             path_mode='RELATIVE', add_leaf_bones=False, bake_anim=False)
    print(f"[PJW2] 내보냄 {os.path.join(OUT, NAME + '.fbx')}")


def preview_textured(prefix):
    """도장 미리보기 3x2: 비스듬히 앞 · 비스듬히 뒤 · 참고 그림 각도 / 위 · 아래 · 옆."""
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    sh = scene.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'TEXTURE'
    sh.show_cavity = False
    sh.show_shadows = True
    sh.shadow_intensity = 0.25
    sh.show_object_outline = False
    sh.background_type = 'VIEWPORT'
    sh.background_color = (0.55, 0.62, 0.7)
    W, H = 900, 630
    shots = [("p_front", (-15, -19, 8), (0, 0.5, 0.3), False, 0),
             ("p_rear", (14, 19, 7), (0, 0.5, 0.4), False, 0),
             ("p_ref", (-9, 26, 13), (0, -1, 0), False, 0),
             ("p_top", (0, 0, 40), None, True, 30.0),
             ("p_below", (0, 0, -40), None, True, 30.0),
             ("p_side", (40, 0, 0.6), "side", True, 25.0)]
    tiles = []
    for name, loc, tgt, ortho, size in shots:
        cd = bpy.data.cameras.new(name)
        cam = bpy.data.objects.new(name, cd)
        scene.collection.objects.link(cam)
        cam.location = loc
        if tgt is None:
            cam.rotation_euler = (0, 0, math.radians(180)) if loc[2] > 0 else (math.radians(180), 0, 0)
        elif tgt == "side":
            cam.rotation_euler = (math.radians(90), 0, math.radians(90))
        else:
            cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
            cd.lens = 50
        if ortho:
            cd.type = 'ORTHO'
            cd.ortho_scale = size
        cd.clip_end = 200
        scene.camera = cam
        scene.render.resolution_x, scene.render.resolution_y = W, H
        path = f"{prefix}_{name}.png"
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(path)
        tiles.append(np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4))
    top_row = np.concatenate(tiles[0:3], axis=1)
    bottom_row = np.concatenate(tiles[3:6], axis=1)
    sheet = np.concatenate([bottom_row, top_row], axis=0)
    out = bpy.data.images.new("psheet", sheet.shape[1], sheet.shape[0])
    out.pixels = sheet.ravel()
    out.filepath_raw = f"{prefix}_paint.png"
    out.file_format = 'PNG'
    out.save()
    print(f"[PJW2] 도장 미리보기 {prefix}_paint.png")


if __name__ == "__main__" and os.environ.get("ACO_PJW2_PAINT"):
    ob = build()
    shade(ob)
    unwrap(ob)
    im = paint(ob)
    textured_materials(ob, im)
    if os.environ.get("ACO_PJW2_EXPORT"):
        write_fbx(ob)
    pv = os.environ.get("ACO_PJW2_PREVIEW")
    if pv:
        preview_textured(pv)
    bl = os.environ.get("ACO_PJW2_BLEND")
    if bl:
        bpy.ops.wm.save_as_mainfile(filepath=bl)
elif __name__ == "__main__":
    shade(build())
    pv = os.environ.get("ACO_PJW2_PREVIEW")
    if pv:
        preview(pv)
    bl = os.environ.get("ACO_PJW2_BLEND")
    if bl:
        bpy.ops.wm.save_as_mainfile(filepath=bl)
