"""에이스 전략폭격기(가공 기체 — 사용자 스케치: 긴 동체 + 카나드 + 델타익 + 아래로 꺾인 날개 끝 + 엔진 10기를 한 덕트에 묶음).
크기: 길이 약 180m, 날개 폭 약 144m(꺾이기 전). F/A-18의 약 10배 길이.
부품(오브젝트):
 - StratBomber_Body: 동체 · 안쪽 날개 · 수직 꼬리 둘 · 엔진 덕트(흡입구 · 안쪽 팬 면 · 가름판) · 노즐 10개 · 조종석 창 · 기수 피토관 · 꺾임 경첩 덮개
 - StratBomber_Tip_L/R: 바깥 날개(꺾인 채 65° 아래 — 원점 = 경첩 축 위, 경첩 축 = 로컬 Z. 펴려면 로컬 Z로 되돌린다)
 - StratBomber_Canard_L/R: 카나드(원점 = 뿌리 회전축, 축 = 로컬 X — 통째로 움직이는 카나드)
 - StratBomber_Bay_L/R: 폭탄창 문(덕트 아래 가운데, 원점 = 바깥 경첩)
 - StratBomber_GlowL / _GlowR(좌 · 우 엔진 묶음 — 묶음이 부서지면 Unity가 한쪽만 끈다): 노즐 안쪽 불꽃 면(엔진 빛 — Unity에서 빛나는 재질)
텍스처 4096²: 윗면 투영(u 0~0.5, v 0~0.5) · 아랫면 투영(u 0.5~1, v 0~0.5) · 옆 투영(z-y, v 0.5~0.75) · 색 칸(v 0.85 줄).
 도장: 짙은 건메탈 윗면 · 옆, 밝은 회색 아랫면, 에이스 붉은 강조(기수 띠 · 카나드 끝 · 꼬리 위 띠 · 꺾인 날개 앞전 · 끝), 촘촘한 패널선 + 리벳 줄 · 조종면 · 흡입구 경고 빗금 · 노즐 둘레 그을음. 국적 마크 · 문장 · 글자 없음.
좌표: 유니티 좌표(x 오른쪽, y 위, z 앞 = 기수), 단위 m.
실행: blender --background --factory-startup --python Tools/aco_strat_bomber_model.py   (ACO_SB_OUT = 다른 폴더, ACO_SB_PREVIEW = 미리보기 렌더 경로 접두어)"""
import math
import os

import bmesh
import bpy
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_SB_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "StratBomber"))
NAME = "ACO_StratBomber"
TEX = 4096

TOP_COL = (0.31, 0.33, 0.36)        # 윗면 · 옆(건메탈)
BOT_COL = (0.5, 0.52, 0.55)        # 아랫면
RED = (0.62, 0.06, 0.05)
WHITE = (0.82, 0.82, 0.8)
PATCH = {   # 색 칸(v 0.85 줄)
    "dark": ((0.02, 0.86), (0.035, 0.037, 0.042)),
    "metal": ((0.06, 0.86), (0.42, 0.41, 0.39)),
    "hot": ((0.10, 0.86), (0.22, 0.17, 0.14)),
    "glass": ((0.14, 0.86), (0.07, 0.1, 0.14)),
    "glow": ((0.18, 0.86), (1.0, 0.62, 0.3)),
    "fan": ((0.22, 0.86), (0.3, 0.31, 0.33)),
    "plain": ((0.26, 0.86), (0.29, 0.31, 0.34)),   # 무늬 없는 몸 색(옆 투영이 덕트 옆 경고 빗금과 겹치는 면)
    "red": ((0.30, 0.86), RED),                      # 포대 강조(Tools/aco_hydra_turrets_model.py)
    "light": ((0.34, 0.86), BOT_COL),                # 배 쪽 포대 몸 색
    "white": ((0.42, 0.86), WHITE),                   # 디코이 띠
}
PATCH_SIZE = 0.025
STRIPE = (0.38, 0.86)   # 경고 빗금 칸 가운데(한 변 PATCH_SIZE — 포대 VLS 판 테두리가 칸 전체를 펼쳐 쓴다)


def to_blender(p):
    return (-p[0], -p[2], p[1])


def uv_top(x, z):
    return 0.25 - x / 300.0, (z + 95.0) / 190.0 * 0.5


def uv_bottom(x, z):
    return 0.75 - x / 300.0, (z + 95.0) / 190.0 * 0.5


def uv_side(z, y):
    return (z + 95.0) / 190.0, 0.5 + (y + 12.0) / 32.0 * 0.25


SKIN_C = 30.0     # 동체 펼침 줄의 둘레 단위(m — 가장 굵은 곳 둘레쯤). 아래 가운데가 이음매(0)


def uv_skin(z, a):
    """동체 펼침(사용자 "리벳이 늘어나 보이는 곳" — 윗면 · 옆 투영 경계가 없게): u = 길이, v = 둘레(아래 0 → 오른쪽 → 위 → 왼쪽 → 아래 SKIN_C)."""
    return (z + 95.0) / 190.0, 0.88 + a / SKIN_C * 0.115


def uv_tip(z, y):
    """꺾인 바깥 날개(옆 투영 — 덕트 옆면과 겹치지 않게 따로 줄): y WING_Y(경첩) ~ -26."""
    return (z + 95.0) / 190.0, 0.755 + (-0.6 - y) / 26.0 * 0.085


# ───────────── 메시 ─────────────

class Mesh:
    def __init__(self, proj=None):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()
        self.kind = {}
        self.proj = proj      # "tip" = 모든 도장면을 꺾인 날개 줄로
        self.fixed_uv = {}    # 면 → {꼭짓점: uv} (동체 펼침처럼 투영이 아닌 면)

    def verts(self, pts):
        return [self.bm.verts.new(to_blender(p)) for p in pts]

    def face(self, vs, kind="body", smooth=True):
        f = self.bm.faces.new(vs)
        f.smooth = smooth
        self.kind[f] = kind
        return f

    def loft(self, rings, kind="body", closed=True, caps=True, smooth=True, cap_kind=None):
        vs = [self.verts(r) for r in rings]
        n = len(rings[0])
        for a, b in zip(vs, vs[1:]):
            for k in range(n if closed else n - 1):
                m = (k + 1) % n
                self.face((a[k], a[m], b[m], b[k]), kind, smooth)
        if caps and closed:
            self.face(vs[0], cap_kind or kind, False)
            self.face(list(reversed(vs[-1])), cap_kind or kind, False)
        return vs

    def tube(self, c, axis, r, l0, l1, n=16, kind="metal", caps=True, smooth=True):
        """축(x/y/z 문자)을 따라 원통."""
        rings = []
        for l in (l0, l1):
            ring = []
            for k in range(n):
                t = k * math.tau / n
                a, b = r * math.cos(t), r * math.sin(t)
                if axis == "z":
                    ring.append((c[0] + a, c[1] + b, c[2] + l))
                elif axis == "x":
                    ring.append((c[0] + l, c[1] + a, c[2] + b))
                else:
                    ring.append((c[0] + a, c[1] + l, c[2] + b))
            rings.append(ring)
        return self.loft(rings, kind, True, caps, smooth)

    def finish(self, name, offset=(0, 0, 0)):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        for f in self.bm.faces:
            kind = self.kind.get(f, "body")
            if f in self.fixed_uv:
                table = self.fixed_uv[f]
                for loop in f.loops:
                    loop[self.uv].uv = table[loop.vert]
            elif kind == "body":
                n = f.normal
                ny = n.z
                for loop in f.loops:
                    c = loop.vert.co
                    x, y, z = -c.x + offset[0], c.z + offset[1], -c.y + offset[2]
                    if self.proj == "tip":
                        loop[self.uv].uv = uv_tip(z, y)
                    elif ny > 0.55:
                        loop[self.uv].uv = uv_top(x, z)
                    elif ny < -0.55:
                        loop[self.uv].uv = uv_bottom(x, z)
                    else:
                        loop[self.uv].uv = uv_side(z, y)
            else:
                (u, v), _ = PATCH[kind]
                for loop in f.loops:
                    loop[self.uv].uv = (u, v)
        for e in self.bm.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(35):
                e.smooth = False
        me = bpy.data.meshes.new(name)
        self.bm.to_mesh(me)
        self.bm.free()
        return me


# ───────────── 동체 ─────────────
FUS = [(95.0, 0.05, 0.05, 0.3), (90.0, 0.7, 0.6, 0.3), (86.0, 1.5, 1.3, 0.32), (81.0, 2.4, 2.1, 0.36), (75.0, 3.3, 2.95, 0.42), (68.0, 4.1, 3.75, 0.5),
       (61.0, 4.6, 4.3, 0.58), (54.0, 4.8, 4.5, 0.6), (40.0, 4.8, 4.45, 0.6), (20.0, 4.8, 4.35, 0.6), (0.0, 4.7, 4.15, 0.62), (-20.0, 4.5, 3.95, 0.7),
       (-45.0, 4.2, 3.6, 0.85), (-65.0, 3.7, 3.1, 0.9), (-80.0, 3.0, 2.5, 0.9), (-87.0, 2.1, 1.75, 0.9), (-90.0, 1.5, 1.25, 0.9)]
FUS_N = 32
FUS_E = 2.5    # 초타원 지수(2 = 타원, 클수록 옆이 곧다)


def se(t, e):
    c, s = math.cos(t), math.sin(t)
    return math.copysign(abs(c) ** (2.0 / e), c), math.copysign(abs(s) ** (2.0 / e), s)


def fus_at(z):
    for (z0, w0, h0, c0), (z1, w1, h1, c1) in zip(FUS, FUS[1:]):
        if z1 <= z <= z0:
            t = (z0 - z) / (z0 - z1)
            return w0 + (w1 - w0) * t, h0 + (h1 - h0) * t, c0 + (c1 - c0) * t
    return FUS[-1][1:]


def fus_pt(t_deg, z, k=1.0):
    w, h, cy = fus_at(z)
    a, b = se(math.radians(t_deg), FUS_E)
    return (w * k * a, cy + h * k * b, z)


def fuselage(m):
    rings = [[(w * a, cy + h * b, z) for a, b in (se(i * math.tau / FUS_N, FUS_E) for i in range(FUS_N))] for z, w, h, cy in FUS]
    vs = [m.verts(r) for r in rings]
    # 둘레 자리: 점 i의 각 = i/N 바퀴(0 = 오른쪽) → 아래(3/4 바퀴)를 0으로
    sfrac = [((i / FUS_N) + 0.25) % 1.0 for i in range(FUS_N)]
    for (za, *_), (zb, *_), a, b in zip(FUS, FUS[1:], vs, vs[1:]):
        for k in range(FUS_N):
            j = (k + 1) % FUS_N
            s0, s1 = sfrac[k], sfrac[j]
            if s1 < s0:
                s1 += 1.0          # 아래 이음매를 넘는 면
            f = m.face((a[k], a[j], b[j], b[k]), "body", True)
            m.fixed_uv[f] = {a[k]: uv_skin(za, s0 * SKIN_C), a[j]: uv_skin(za, s1 * SKIN_C), b[j]: uv_skin(zb, s1 * SKIN_C), b[k]: uv_skin(zb, s0 * SKIN_C)}
    m.face(vs[0], "body", False)
    m.face(list(reversed(vs[-1])), "body", False)
    # 꼬리 끝 막이(낙하산 함) — 어두운 판
    m.tube((0, 0.9, -90.0), "z", 1.0, -0.6, 0.0, 20, "dark")
    # 기수 피토관
    m.loft([[(0.18 * math.cos(t), 0.3 + 0.18 * math.sin(t), z) for t in [k * math.tau / 10 for k in range(10)]] for z in (94.5, 99.0)], "metal", True, True)
    m.loft([[(0.07 * math.cos(t), 0.3 + 0.07 * math.sin(t), z) for t in [k * math.tau / 8 for k in range(8)]] for z in (98.9, 101.0)], "metal", True, True)


def window(m, t0, t1, z0, z1, n=3):
    """동체 면을 따라 휜 창(유리 1cm 위 + 둘레 테 4cm)."""
    def grid(k, ins):
        pts = []
        for j in range(n + 1):
            z = z0 + (z1 - z0) * j / n
            row = []
            for i in range(n + 1):
                t = t0 + (t1 - t0) * i / n
                row.append(fus_pt(t, z, k))
            pts.append(row)
        return pts
    g = grid(1.003, 0)
    vs = [m.verts(r) for r in g]
    for j in range(n):
        for i in range(n):
            m.face((vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]), "glass", True)
    # 테: 네 변을 따라 얇은 띠
    w = 0.12
    edges = [[fus_pt(t0 + (t1 - t0) * i / n, z0, 1.0) for i in range(n + 1)], [fus_pt(t1, z0 + (z1 - z0) * j / n, 1.0) for j in range(n + 1)],
             [fus_pt(t1 - (t1 - t0) * i / n, z1, 1.0) for i in range(n + 1)], [fus_pt(t0, z1 - (z1 - z0) * j / n, 1.0) for j in range(n + 1)]]
    for line in edges:
        for p0, p1 in zip(line, line[1:]):
            dz = p1[2] - p0[2]
            d = (0.0, 0.0, 0.0)
            # 바깥 법선(대충 중심에서 밖으로)
            _, _, cy = fus_at(p0[2])
            nx, ny = p0[0], p0[1] - cy
            L = math.hypot(nx, ny) or 1.0
            nx, ny = nx / L, ny / L
            up = [(p[0] + nx * 0.06, p[1] + ny * 0.06, p[2]) for p in (p0, p1)]
            lo = [(p[0] - nx * 0.02, p[1] - ny * 0.02, p[2]) for p in (p0, p1)]
            a = m.verts([lo[0], lo[1], up[1], up[0]])
            m.face(a, "metal", False)


def antennas(m):
    """등 · 배 안테나 날(작은 사다리꼴 판)."""
    for z, up in ((30.0, True), (-10.0, True), (45.0, False)):
        _, h, cy = fus_at(z)
        y0 = cy + h - 0.1 if up else cy - h + 0.1
        s = 1 if up else -1
        m.loft([[(-0.08, y0, z + 1.2), (-0.08, y0 + s * 1.6, z - 0.2), (-0.08, y0 + s * 1.6, z - 0.8), (-0.08, y0, z - 1.2)],
                [(0.08, y0, z + 1.2), (0.08, y0 + s * 1.6, z - 0.2), (0.08, y0 + s * 1.6, z - 0.8), (0.08, y0, z - 1.2)]], "metal", True, True, False)


def cockpit(m):
    window(m, 58, 86, 74.5, 70.0)
    window(m, 94, 122, 74.5, 70.0)
    for za, zb in ((68.6, 66.2), (65.4, 63.0), (62.2, 59.8)):
        window(m, 28, 46, za, zb, 2)
        window(m, 134, 152, za, zb, 2)


# ───────────── 날개 ─────────────
WING_Y = -0.6
ROOT_X, FOLD_X, TIP_X = 4.8, 45.0, 72.0
ROOT_LE, TIP_LE, TE_Z = 18.0, -69.0, -84.0
FS = [0.0, 0.025, 0.08, 0.17, 0.3, 0.45, 0.6, 0.75, 0.88, 0.96, 1.0]


def le_z(x):
    return ROOT_LE - (abs(x) - ROOT_X) / (TIP_X - ROOT_X) * (ROOT_LE - TIP_LE)


def wing_th(x):
    return (le_z(x) - TE_Z) * 0.011


def wing_section(x, y0=WING_Y):
    """양면 볼록 얇은 날개 단면(앞 · 뒷전 날카롭다) — 윗면 앞 → 뒤, 아랫면 뒤 → 앞."""
    L, c, th = le_z(x), le_z(x) - TE_Z, max(wing_th(x), 0.05)
    top = [(x, y0 + th * 4 * f * (1 - f), L - f * c) for f in FS]
    bot = [(x, y0 - th * 4 * f * (1 - f), L - f * c) for f in reversed(FS[1:-1])]
    return top + bot


def wings(m):
    xs = [3.0, 8.0, 14.0, 20.0, 27.0, 34.0, 40.0, FOLD_X]
    for side in (1, -1):
        rings = [wing_section(side * x) for x in xs]
        m.loft(rings, "body", True, True)
        # 경첩 덮개(꺾이는 선을 따라 둥근 막대)
        r = max(wing_th(FOLD_X), 0.3) * 1.1
        m.tube((side * FOLD_X, WING_Y, TE_Z + 0.5), "z", r, 0.0, le_z(FOLD_X) - TE_Z - 1.5, 12, "body")


def tip(side):
    """바깥 날개: 경첩(x = FOLD_X, y = WING_Y) 둘레로 65° 아래로 꺾은 채. 원점 = 경첩 축 위(z 가운데)."""
    m = Mesh("tip")
    zc = (le_z(FOLD_X) + TE_Z) * 0.5
    a = math.radians(65.0)
    xs = [FOLD_X, 52.0, 59.0, 66.0, TIP_X]

    def fold(p):
        d = abs(p[0]) - FOLD_X
        dy = p[1] - WING_Y
        # 꺾임: (d, dy)를 아래로 a만큼 돌린다
        nx = d * math.cos(a) + dy * math.sin(a)
        ny = -d * math.sin(a) + dy * math.cos(a)
        return (side * (FOLD_X + nx), WING_Y + ny, p[2])
    rings = [[fold(p) for p in wing_section(side * x)] for x in xs]
    m.loft(rings, "body", True, True)
    pivot = (side * FOLD_X, WING_Y, zc)
    me = m.finish(f"{NAME}_Tip{'R' if side > 0 else 'L'}")
    pb = to_blender(pivot)
    for v in me.vertices:
        v.co.x -= pb[0]
        v.co.y -= pb[1]
        v.co.z -= pb[2]
    return me, pivot


CANARD = (4.0, 54.0, 39.0, 18.0, 43.5, 37.5, 0.9)   # 뿌리 x, 뿌리 앞 · 뒤 z, 끝 x, 끝 앞 · 뒤 z, 높이


def canard(side):
    m = Mesh()
    rx, rl, rt, tx, tl, tt, y0 = CANARD
    rings = []
    for x, L, T in ((rx, rl, rt), (rx + (tx - rx) * 0.5, (rl + tl) * 0.5, (rt + tt) * 0.5), (tx, tl, tt)):
        c = L - T
        th = c * 0.016
        top = [(side * x, y0 + th * 4 * f * (1 - f), L - f * c) for f in FS]
        bot = [(side * x, y0 - th * 4 * f * (1 - f), L - f * c) for f in reversed(FS[1:-1])]
        rings.append(top + bot)
    m.loft(rings, "body", True, True)
    pivot = (side * rx, y0, (rl + rt) * 0.5 - 1.0)
    me = m.finish(f"{NAME}_Canard{'R' if side > 0 else 'L'}")
    pb = to_blender(pivot)
    for v in me.vertices:
        v.co.x -= pb[0]
        v.co.y -= pb[1]
        v.co.z -= pb[2]
    return me, pivot


def fins(m):
    for side in (1, -1):
        x = side * 12.0
        y0 = WING_Y + 0.3
        rings = []
        for y, L, T in ((y0 - 0.6, -58.0, -88.5), (y0 + 9.0, -70.0, -88.5), (18.0, -80.5, -88.5)):
            c = L - T
            th = c * 0.02
            top = [(x + th * 4 * f * (1 - f), y, L - f * c) for f in FS]
            bot = [(x - th * 4 * f * (1 - f), y, L - f * c) for f in reversed(FS[1:-1])]
            rings.append(top + bot)
        m.loft(rings, "body", True, True)


# ───────────── 엔진 덕트 · 노즐 ─────────────
BOX_W = 19.5                 # 반폭(엔진 10기 × 3.9m)
BOX_TOP, BOX_BOT = -0.5, -8.1
BOX_FRONT_TOP, BOX_FRONT_BOT, BOX_REAR = -12.0, -21.0, -86.0
# 뒤쪽 다듬기(사용자 "박스 부분을 엔진 노즐에 좁히거나 해서 자연스럽게 이어지게"): 덕트 상자 단면이 BOX_TAPER부터 뒤로 갈수록
# 노즐 10개를 감싸는 모양(위아래는 노즐을 따라 물결, 양 끝은 반원)으로 바뀌어 BOX_REAR(노즐 뿌리)에서 노즐에 맞게 오므라든다
BOX_TAPER = -66.0
WRAP_R = 1.95          # 감싸는 반지름(노즐 덮개 1.84보다 조금 크게)
WRAP_VALLEY = 1.25     # 노즐 사이 골의 깊이 한도(노즐 가운데 높이에서 위아래로) — 골이 너무 깊으면 노즐마다 갈라져 보인다
WRAP_K, WRAP_S = 61, 9  # 단면 점 수(위 · 아래 변 K, 양 끝 S)
NOZ_R, NOZ_Y = 1.72, -4.3
NOZ_X = [-BOX_W + 1.95 + i * 3.9 for i in range(10)]


def engine_box(m, glows):
    bev = 0.9
    # 바깥 껍데기: 단면(앞에서 본 모양 — 아래 모서리 모따기) 을 z로 늘인다. 앞은 비스듬한 입구(위가 앞)
    def sec(z, inset=0.0, bot=None, bv=None):
        w, t, b = BOX_W - inset, BOX_TOP, (BOX_BOT if bot is None else bot) + inset
        e = bev if bv is None else bv
        return [(-w, t, z), (w, t, z), (w, b + e, z), (w - e, b, z), (-w + e, b, z), (-w, b + e, z)]
    # 앞 끝은 비스듬 — 단면 점마다 z를 높이에 따라
    def front_z(y):
        t = (BOX_TOP - y) / (BOX_TOP - BOX_BOT)
        return BOX_FRONT_TOP + (BOX_FRONT_BOT - BOX_FRONT_TOP) * t
    lip = [(p[0], p[1], front_z(p[1])) for p in sec(0)]
    mid = [(p[0], p[1], -40.0) for p in sec(0)]
    taper = [(p[0], p[1], BOX_TAPER) for p in sec(0)]
    vs = m.loft([lip, mid, taper], "body", True, False)
    # 보트테일: 상자 단면(같은 점 수로 다시 잰 것) → 노즐을 감싸는 단면
    xe = abs(NOZ_X[0])
    def env(x):
        best = WRAP_VALLEY
        for nx in NOZ_X:
            d = x - nx
            if abs(d) < WRAP_R:
                best = max(best, math.sqrt(WRAP_R * WRAP_R - d * d))
        return best
    def wrap_ring(z):
        pts = []
        for i in range(WRAP_K):                         # 위: +x → -x
            x = xe - 2 * xe * i / (WRAP_K - 1)
            pts.append((x, NOZ_Y + env(x), z))
        for j in range(1, WRAP_S + 1):                  # 왼쪽 끝 반원(위 → 아래)
            a = math.pi / 2 + math.pi * j / (WRAP_S + 1)
            pts.append((-xe + WRAP_R * math.cos(a), NOZ_Y + WRAP_R * math.sin(a), z))
        for i in range(WRAP_K):                         # 아래: -x → +x
            x = -xe + 2 * xe * i / (WRAP_K - 1)
            pts.append((x, NOZ_Y - env(x), z))
        for j in range(1, WRAP_S + 1):                  # 오른쪽 끝 반원(아래 → 위)
            a = -math.pi / 2 + math.pi * j / (WRAP_S + 1)
            pts.append((xe + WRAP_R * math.cos(a), NOZ_Y + WRAP_R * math.sin(a), z))
        return pts
    def box_ring(z):
        w, t, bt = BOX_W, BOX_TOP, BOX_BOT
        pts = []
        for i in range(WRAP_K):
            pts.append((w - 2 * w * i / (WRAP_K - 1), t, z))
        def side(p0, p1, p2, n):
            # p0 → p1 → p2 꺾인 길 위 n점(양 끝 빼고, 길이 따라 고르게)
            l1 = math.dist(p0, p1); l2 = math.dist(p1, p2); L = l1 + l2
            out = []
            for j in range(1, n + 1):
                d = L * j / (n + 1)
                if d <= l1:
                    k = d / l1; out.append((p0[0] + (p1[0] - p0[0]) * k, p0[1] + (p1[1] - p0[1]) * k, z))
                else:
                    k = (d - l1) / l2; out.append((p1[0] + (p2[0] - p1[0]) * k, p1[1] + (p2[1] - p1[1]) * k, z))
            return out
        pts += side((-w, t), (-w, bt + bev), (-w + bev, bt), WRAP_S)
        for i in range(WRAP_K):
            pts.append((-(w - bev) + 2 * (w - bev) * i / (WRAP_K - 1), bt, z))
        pts += side((w - bev, bt), (w, bt + bev), (w, t), WRAP_S)
        return pts
    def blend(z, k):
        k = k * k * (3 - 2 * k)
        a, b = box_ring(z), wrap_ring(z)
        return [(pa[0] + (pb[0] - pa[0]) * k, pa[1] + (pb[1] - pa[1]) * k, z) for pa, pb in zip(a, b)]
    zs = [BOX_TAPER, -71.0, -76.0, -80.5, -84.0, BOX_REAR]
    rings = [blend(z, (BOX_TAPER - z) / (BOX_TAPER - BOX_REAR)) for z in zs]
    tail = m.loft(rings, "body", True, False, True)
    # 뒤 끝 막이(노즐 뿌리 뒤 — 노즐 덮개가 덮는다): 가운데에서 부채꼴(단면이 가운데에서 보이는 모양)
    c = m.verts([(0.0, NOZ_Y, BOX_REAR)])[0]
    last = tail[-1]
    for k in range(len(last)):
        m.face((last[(k + 1) % len(last)], last[k], c), "hot", False)
    # 입구 립 → 안쪽 덕트(가름판 좌우 둘): 립 두께 0.5, 덕트 깊이 12m, 끝에 팬 면 5개씩
    ins = 0.5
    inner_lip = [(p[0] * (BOX_W - ins) / BOX_W, min(max(p[1], BOX_BOT + ins), BOX_TOP - ins), front_z(p[1]) - 0.2) for p in sec(0)]
    iv = m.verts(inner_lip)
    n = len(lip)
    for k in range(n):
        j = (k + 1) % n
        m.face((vs[0][k], vs[0][j], iv[j], iv[k]), "metal", False)
    z_deep = BOX_FRONT_BOT - 10.0          # 덕트 끝 판은 세로(팬 면이 판 앞에 온전히 보이게)
    deep = [(p[0], p[1], z_deep) for p in inner_lip]
    dv = m.verts(deep)
    for k in range(n):
        j = (k + 1) % n
        m.face((iv[k], iv[j], dv[j], dv[k]), "dark", False)
    m.face(list(reversed(dv)), "dark", False)
    # 가운데 가름 덮개: 동체 배가 덕트 입구 한가운데로 파고들어(배 아래 끝 y 약 -3.3) 입구 속에 동체가 보였다 —
    # 위는 동체 폭(±5), 아래는 좁은(±0.4) 사다리꼴 덮개가 동체 배를 감싸 아래 덕트 바닥까지 내려가 좌우 입구를 가른다.
    # 앞면은 입구 면을 따라 비스듬(입구보다 0.4m 뒤), 뒤는 덕트 끝 판까지.
    fw_top, fw_bot = 5.0, 0.4
    yt, yb = BOX_TOP - 0.05, BOX_BOT + ins + 0.02
    def fair(z_of):
        return [(-fw_top, yt, z_of(yt)), (fw_top, yt, z_of(yt)), (fw_bot, yb, z_of(yb)), (-fw_bot, yb, z_of(yb))]
    # 앞: 아래 가운데가 뾰족하게 앞으로 나온 뱃머리(사용자 "아래에서 봤을 때 덮개 가운데가 뾰족하게") — 위 두 모서리는 입구 면 바로 뒤,
    # 아래 두 모서리는 조금 더 뒤, 아래 가운데 점은 아래 립보다 4m 앞. 앞 막이는 세 장의 삼각형(평평)
    # 뾰족한 끝은 위에서 앞으로, 끝점은 동체 배 속 0.8m(떠 보이지 않게 — 사용자 "끝이 동체 안으로 들어가게") — 사용자 "아래쪽이 아니라 위쪽이 튀어나와야지". 앞날은 끝에서 덕트 바닥 쪽으로 뒤로 비스듬히 내려간다
    tip_z = front_z(yt) + 5.0
    _, fh, fcy = fus_at(tip_z)
    front = [(-fw_top, yt, front_z(yt) - 0.4), (fw_top, yt, front_z(yt) - 0.4), (fw_bot, yb, front_z(yb) - 0.6), (0.0, fcy - fh + 0.8, tip_z), (-fw_bot, yb, front_z(yb) - 0.6)]
    def fair5(z_of):
        r = fair(z_of)
        return [r[0], r[1], r[2], (0.0, yb, z_of(yb)), r[3]]
    vs = m.loft([front, fair5(lambda y: front_z(y) - 4.0), fair5(lambda y: z_deep + 0.02)], "plain", True, False, True)
    f0 = vs[0]
    m.face((f0[0], f0[1], f0[3]), "metal", False)
    m.face((f0[1], f0[2], f0[3]), "metal", False)
    m.face((f0[4], f0[0], f0[3]), "metal", False)
    m.face(list(reversed(vs[-1])), "metal", False)
    # 팬 면(덕트 끝 판 바로 앞): 원판 + 가운데 원뿔
    zfan = z_deep + 0.05
    for x in NOZ_X:
        m.tube((x, NOZ_Y + 0.4, zfan), "z", 1.55, 0.0, 0.15, 20, "fan")
        cone = [[(x + r * math.cos(t), NOZ_Y + 0.4 + r * math.sin(t), zfan + 0.15 + dz) for t in [k * math.tau / 12 for k in range(12)]] for r, dz in ((0.5, 0.0), (0.05, 0.9))]
        m.loft(cone, "metal", True, True)
    # 노즐 10개: 바깥 덮개(꽃잎 16장 — 반지름을 번갈아) → 립 → 안쪽 벽(어두움) → 불꽃 면(_Glow)
    for x in NOZ_X:
        def ring(r, z, petal=0.0, n=16):
            return [(x + (r + (petal if k % 2 else 0.0)) * math.cos(k * math.tau / n), NOZ_Y + (r + (petal if k % 2 else 0.0)) * math.sin(k * math.tau / n), z) for k in range(n)]
        m.loft([ring(NOZ_R + 0.12, BOX_REAR + 0.3), ring(NOZ_R + 0.08, BOX_REAR - 1.2), ring(NOZ_R - 0.02, BOX_REAR - 3.2, -0.06), ring(NOZ_R - 0.1, BOX_REAR - 4.6, -0.06)],
               "metal", True, False, True)
        m.loft([ring(NOZ_R - 0.1, BOX_REAR - 4.6, -0.06), ring(NOZ_R - 0.28, BOX_REAR - 4.6), ring(NOZ_R - 0.32, BOX_REAR - 2.5), ring(NOZ_R - 0.45, BOX_REAR - 0.5)],
               "hot", True, False, False)
        m.loft([ring(NOZ_R - 0.45, BOX_REAR - 0.5), ring(0.35, BOX_REAR - 0.5)], "dark", True, False, False)
        m.tube((x, NOZ_Y, BOX_REAR - 0.5), "z", 0.35, 0.0, -1.2, 12, "dark")
        glow = glows[0] if x < 0 else glows[1]
        g = glow.verts(ring(NOZ_R - 0.4, BOX_REAR - 0.65, 0.0, 20))
        glow.face(list(reversed(g)), "glow", False)


BAY = (0.5, 4.5, -58.0, -32.0)   # 안쪽 x, 바깥 x(경첩), 뒤 z, 앞 z — 덕트 아랫면 가운데


def bay_door(side):
    m = Mesh()
    xi, xo, z0, z1 = BAY
    y = BOX_BOT - 0.02
    pts_o = [(side * xi, y - 0.15, z0), (side * xo, y - 0.15, z0), (side * xo, y - 0.15, z1), (side * xi, y - 0.15, z1)]
    pts_i = [(p[0], y, p[2]) for p in pts_o]
    m.loft([pts_i, pts_o], "body", True, True, False)
    hinge = (side * xo, y, (z0 + z1) * 0.5)
    me = m.finish(f"{NAME}_Bay{'R' if side > 0 else 'L'}")
    hb = to_blender(hinge)
    for v in me.vertices:
        v.co.x -= hb[0]
        v.co.y -= hb[1]
        v.co.z -= hb[2]
    return me, hinge


# ───────────── 텍스처 ─────────────

def _box_blur(a, r):
    if r <= 0:
        return a
    for ax in (0, 1):
        c = np.cumsum(np.pad(a, [(r + 1, r) if i == ax else (0, 0) for i in range(2)], mode='edge'), axis=ax)
        a = (np.take(c, range(2 * r + 1, c.shape[ax]), axis=ax) - np.take(c, range(0, c.shape[ax] - 2 * r - 1), axis=ax)) / (2 * r + 1)
    return a


class Painter:
    def __init__(self, img):
        self.img = img
        self.N = img.shape[0]
        self.lines = np.zeros(img.shape[:2], np.float32)
        self.hl = np.zeros(img.shape[:2], np.float32)
        self.uvf = {"top": uv_top, "bottom": uv_bottom, "side": uv_side, "tip": uv_tip, "skin": uv_skin}

    def px(self, region, a, b):
        u, v = self.uvf[region](a, b)
        return u * self.N, v * self.N

    def _seg(self, x0, y0, x1, y1, w):
        pad = w + 2
        c0, c1 = max(int(min(x0, x1) - pad), 0), min(int(max(x0, x1) + pad) + 1, self.N)
        r0, r1 = max(int(min(y0, y1) - pad), 0), min(int(max(y0, y1) + pad) + 1, self.N)
        if c0 >= c1 or r0 >= r1:
            return None, None
        yy, xx = np.mgrid[r0:r1, c0:c1].astype(np.float32) + 0.5
        dx, dy = x1 - x0, y1 - y0
        L2 = dx * dx + dy * dy
        tt = np.clip(((xx - x0) * dx + (yy - y0) * dy) / L2, 0, 1) if L2 > 1e-9 else np.zeros_like(xx)
        d = np.hypot(xx - (x0 + tt * dx), yy - (y0 + tt * dy))
        return (slice(r0, r1), slice(c0, c1)), np.clip(w * 0.5 + 0.5 - d, 0, 1)

    def line(self, region, p0, p1, w=3.0, k=1.0, rv=0.8):
        """패널 이음매(어두운 홈 + 한쪽 옅은 빛). rv > 0이면 이음매 양옆 0.35m에 rv 간격 리벳 줄."""
        x0, y0 = self.px(region, *p0)
        x1, y1 = self.px(region, *p1)
        sl, c = self._seg(x0, y0, x1, y1, w)
        if sl is None:
            return
        np.maximum(self.lines[sl], c * k, out=self.lines[sl])
        sl2, c2 = self._seg(x0 + 1.6, y0 + 1.6, x1 + 1.6, y1 + 1.6, w * 0.8)
        if sl2 is not None:
            np.maximum(self.hl[sl2], c2, out=self.hl[sl2])
        if rv > 0:
            L = math.dist(p0, p1)
            if L < 1e-6:
                return
            da, db = (p1[0] - p0[0]) / L, (p1[1] - p0[1]) / L
            na, nb = -db, da
            n = max(int(L / rv), 1)
            for i in range(n + 1):
                t = i / n
                for sg in (1, -1):
                    self.dot(region, (p0[0] + da * L * t + na * 0.35 * sg, p0[1] + db * L * t + nb * 0.35 * sg))

    def dot(self, region, c, r_px=1.6, k=0.85):
        x, y = self.px(region, *c)
        sl, cov = self._seg(x, y, x, y, r_px * 2)
        if sl is not None:
            np.maximum(self.lines[sl], cov * k, out=self.lines[sl])
            sl2, c2 = self._seg(x + 1.0, y + 1.0, x + 1.0, y + 1.0, r_px * 1.2)
            if sl2 is not None:
                np.maximum(self.hl[sl2], c2 * 0.8, out=self.hl[sl2])

    def poly(self, region, pts, w=2.0, k=1.0, closed=True):
        for a, b in zip(pts, pts[1:] + (pts[:1] if closed else [])):
            self.line(region, a, b, w, k)

    def dashed(self, region, p0, p1, dash=1.2, w=1.8, k=0.7):
        n = max(int(math.dist(p0, p1) / dash), 1)
        for i in range(0, n, 2):
            a = [p0[j] + (p1[j] - p0[j]) * i / n for j in range(2)]
            b = [p0[j] + (p1[j] - p0[j]) * min(i + 1, n) / n for j in range(2)]
            self.line(region, a, b, w, k, 0.0)

    def _cover(self, region, poly, ss=3):
        xs = [self.px(region, *q) for q in poly]
        c0, c1 = max(int(min(x for x, _ in xs)) - 1, 0), min(int(max(x for x, _ in xs)) + 2, self.N)
        r0, r1 = max(int(min(y for _, y in xs)) - 1, 0), min(int(max(y for _, y in xs)) + 2, self.N)
        if c0 >= c1 or r0 >= r1:
            return None, None
        yy, xx = np.mgrid[r0 * ss:r1 * ss, c0 * ss:c1 * ss].astype(np.float32)
        yy, xx = (yy + 0.5) / ss, (xx + 0.5) / ss
        inside = np.zeros(xx.shape, dtype=bool)
        for (xa, ya), (xb, yb) in zip(xs, xs[1:] + xs[:1]):
            cond = (ya > yy) != (yb > yy)
            xi = xa + (yy - ya) * (xb - xa) / np.where(yb - ya == 0, 1e-9, yb - ya)
            inside ^= cond & (xx < xi)
        cov = inside.reshape(r1 - r0, ss, c1 - c0, ss).mean(axis=(1, 3)).astype(np.float32)
        return (slice(r0, r1), slice(c0, c1)), cov

    def fill(self, region, poly, col, alpha=1.0):
        sl, cov = self._cover(region, poly)
        if sl is None:
            return
        a = (cov * alpha)[..., None]
        self.img[sl] = self.img[sl] * (1 - a) + np.array(col, np.float32) * a

    def tone(self, region, poly, k, ss=2):
        sl, cov = self._cover(region, poly, ss)
        if sl is not None:
            self.img[sl] *= (1 + k * cov)[..., None]

    def disk(self, region, c, r, col, n=48):
        self.fill(region, [(c[0] + math.cos(a) * r, c[1] + math.sin(a) * r) for a in (i * math.tau / n for i in range(n))], col)

    def finish(self):
        # 사용자 "리벳 · 패널 라인 잘 보이게": 홈은 진하게(0.32 → 0.6), 옆 빛도 밝게
        self.img *= (1 - 0.6 * np.clip(self.lines, 0, 1))[..., None]
        self.img += (0.09 * np.clip(self.hl, 0, 1) * (1 - np.clip(self.lines, 0, 1)))[..., None]


def paint(img):
    """패널선 · 리벳 · 조종면 · 붉은 강조 · 경고 빗금 · 그을음. 국적 마크 · 문장 · 스텐실 · 걷는 길은 없다(사용자 "라운델이나 마크는 다 지워")."""
    P = Painter(img)
    for region in ("top", "bottom"):
        for side in (1, -1):
            # 날개: 앞전 띠 · 시위 방향 이음매(6m) · 스팬 이음매(10m)
            P.poly(region, [(side * ROOT_X, le_z(ROOT_X) - 3.0), (side * FOLD_X, le_z(FOLD_X) - 3.0)], 3.0, 1.0, False)
            # 아랫면에서는 엔진 덕트(|x| < BOX_W, z < BOX_FRONT_TOP)가 같은 투영 자리를 쓴다 — 날개 이음매가 덕트 이음매와 겹치지 않게 덕트 자리는 건너뛴다
            under_box = region == "bottom"
            for x in range(8, int(FOLD_X), 6):
                z_end = BOX_FRONT_TOP + 1.0 if (under_box and x < BOX_W) else TE_Z + 6.0
                if le_z(x) - 3.0 > z_end + 1.0:
                    P.line(region, (side * x, le_z(x) - 3.0), (side * x, z_end))
            for z in range(10, -80, -10):
                xa = BOX_W + 0.6 if (under_box and z < BOX_FRONT_TOP) else ROOT_X + 0.6
                xb = min(ROOT_X + (ROOT_LE - z) / (ROOT_LE - TIP_LE) * (TIP_X - ROOT_X) - 3.5, FOLD_X - 0.6)
                if xb > xa + 1.0:
                    P.line(region, (side * xa, z), (side * xb, z))
            # 조종면(엘러본 셋) · 경첩 줄
            for x0, x1 in ((6.0, 18.0), (19.0, 31.0), (32.0, FOLD_X - 1.0)):
                P.poly(region, [(side * x0, TE_Z + 6.0), (side * x1, TE_Z + 6.0), (side * x1, TE_Z + 0.2), (side * x0, TE_Z + 0.2)], 3.4, 1.0)
            P.line(region, (side * FOLD_X, le_z(FOLD_X)), (side * FOLD_X, TE_Z), 4.0, 1.0, 0.6)
            # 카나드: 이음매 둘 + 붉은 끝
            P.line(region, (side * 9.0, 50.5), (side * 9.0, 38.6))
            P.line(region, (side * 13.5, 47.5), (side * 13.5, 38.0))
            P.fill(region, [(side * 16.3, 45.0), (side * 18.3, 45.0), (side * 18.3, 36.5), (side * 16.3, 36.5)], RED)
            # 판 색조
            rng = np.random.default_rng((7 if side > 0 else 9) + (0 if region == "top" else 20))
            for x0, x1 in ((5.0, 14.0), (14.0, 26.0), (26.0, 38.0), (38.0, FOLD_X)):
                for z0, z1 in ((10.0, -10.0), (-10.0, -30.0), (-30.0, -50.0), (-50.0, -70.0), (-70.0, -84.0)):
                    P.tone(region, [(side * x0, z0), (side * x1, z0), (side * x1, z1), (side * x0, z1)], float(rng.uniform(-0.08, 0.08)))
    # ── 아랫면만: 덕트 · 폭탄창 · 그을음 · 흡입구 경고 ──
    for side in (1, -1):
        for x in (5.5, 10.0, 15.0):
            P.line("bottom", (side * x, BOX_FRONT_BOT - 1.0), (side * x, BOX_REAR + 1.0))
        for z in range(-28, -86, -8):
            P.line("bottom", (side * 0.6, z), (side * (BOX_W - 1.0), z))
        xi, xo, z0, z1 = BAY
        P.poly("bottom", [(side * xi, z0), (side * xo, z0), (side * xo, z1), (side * xi, z1)], 3.6, 1.0)
        P.tone("bottom", [(side * 0.5, -70.0), (side * BOX_W, -70.0), (side * BOX_W, BOX_REAR), (side * 0.5, BOX_REAR)], -0.25)
        for i in range(8):
            x0 = 5.5 + i * 1.8
            P.fill("bottom", [(side * x0, BOX_FRONT_BOT + 2.5), (side * (x0 + 0.9), BOX_FRONT_BOT + 2.5), (side * (x0 + 0.9 + 0.8), BOX_FRONT_BOT + 0.3), (side * (x0 + 0.8), BOX_FRONT_BOT + 0.3)],
                   RED if i % 2 == 0 else WHITE)
    # ── 옆(동체 옆 · 덕트 옆 · 꼬리) ──
    # ── 동체(펼침): 고리 이음매 6m · 세로 이음매(아래 이음매 자리는 피한다) · 점검판 · 붉은 기수 띠 ──
    C = SKIN_C
    for z in range(-84, 90, 6):
        P.line("skin", (z, 0.6), (z, C - 0.6))
    for frac in (0.12, 0.25, 0.38, 0.5, 0.62, 0.75, 0.88):
        P.line("skin", (88.0, frac * C), (-89.0, frac * C))
    rng = np.random.default_rng(31)
    for z0 in range(-84, 84, 6):
        for f0, f1 in ((0.0, 0.12), (0.12, 0.25), (0.25, 0.38), (0.38, 0.5), (0.5, 0.62), (0.62, 0.75), (0.75, 0.88), (0.88, 1.0)):
            P.tone("skin", [(z0, f0 * C), (z0 + 6, f0 * C), (z0 + 6, f1 * C), (z0, f1 * C)], float(rng.uniform(-0.07, 0.07)))
    for z, frac in ((50.0, 0.3), (50.0, 0.7), (20.0, 0.31), (20.0, 0.69), (-10.0, 0.44), (-40.0, 0.56), (-60.0, 0.3), (-60.0, 0.7)):
        P.poly("skin", [(z + 1.6, frac * C - 0.9), (z - 1.6, frac * C - 0.9), (z - 1.6, frac * C + 0.9), (z + 1.6, frac * C + 0.9)], 2.4, 0.9)
    P.fill("skin", [(79.0, -0.5), (76.5, -0.5), (76.5, C + 0.5), (79.0, C + 0.5)], RED)          # 붉은 기수 띠
    for z in range(-27, -86, -7):
        P.line("side", (z, BOX_TOP - 0.2), (z, BOX_BOT + 0.9))
    P.line("side", (-22.0, -4.3), (-85.0, -4.3))
    for i in range(6):
        z0 = BOX_FRONT_TOP - 2.0 - i * 1.4
        P.fill("side", [(z0 - 0.8, -3.9), (z0 - 1.5, -3.9), (z0 - 2.3, -7.0), (z0 - 1.6, -7.0)], RED if i % 2 == 0 else WHITE)   # 동체 옆(배 아래 끝 -3.3 위)에 묻지 않게
    P.tone("side", [(-72.0, BOX_TOP), (BOX_REAR, BOX_TOP), (BOX_REAR, BOX_BOT), (-72.0, BOX_BOT)], -0.3)
    # 수직 꼬리: 방향타 · 이음매(동체 옆과 겹치지 않게 y 5.5 위) · 붉은 위 띠
    P.poly("side", [(-82.0, 5.5), (-88.3, 5.5), (-88.3, 16.5), (-84.5, 16.5)], 3.4, 1.0)
    for y in (9.0, 13.0):
        P.line("side", (-58.0 - (y + 0.3) * 1.2 - 1.0, y), (-82.0, y))
    for z in (-70.0, -76.0):
        P.line("side", (z, 5.5), (z, 15.0 if z < -72 else 11.0))
    P.fill("side", [(-79.5, 16.0), (-88.5, 16.0), (-88.5, 18.2), (-80.5, 18.2)], RED)
    # 꺾인 날개(옆 투영): 앞전 붉은 띠 · 조종면 · 날개 끝 붉은 끝 · 이음매
    zf, a65 = le_z(FOLD_X), math.radians(65.0)
    ytip = WING_Y - (TIP_X - FOLD_X) * math.sin(a65)
    P.fill("tip", [(zf + 0.3, WING_Y - 0.2), (TIP_LE + 0.3, ytip + 0.4), (TIP_LE - 2.0, ytip + 0.4), (zf - 2.0, WING_Y - 0.2)], RED)
    P.fill("tip", [(TIP_LE + 0.3, ytip + 2.2), (TE_Z - 0.3, ytip + 2.2), (TE_Z - 0.3, ytip - 0.5), (TIP_LE + 0.3, ytip - 0.5)], RED)
    P.poly("tip", [(TE_Z + 5.0, WING_Y - 2.0), (TE_Z + 0.2, WING_Y - 2.0), (TE_Z + 0.2, ytip + 3.5), (TE_Z + 5.0, ytip + 3.5)], 3.4, 1.0)
    for d in (6.0, 12.0, 18.0):
        y = WING_Y - d * math.sin(a65)
        P.line("tip", (zf - d / (TIP_X - FOLD_X) * (zf - TIP_LE) - 2.5, y), (TE_Z + 5.5, y))
    for z in (-45.0, -55.0, -65.0, -75.0):
        # 이 z에서 앞전까지의 꺾인 날개 아래 끝(앞전이 z보다 앞인 동안)
        d_le = (zf - z) / (zf - TIP_LE) * (TIP_X - FOLD_X) if z < zf else 0.0
        y_bot = WING_Y - min(d_le, TIP_X - FOLD_X) * math.sin(a65) + 2.5
        if y_bot < WING_Y - 2.0:
            P.line("tip", (z, WING_Y - 1.0), (z, y_bot))
    P.finish()
    # 노즐 앞 위 날개 면 그을음(윗면, 흐린 가장자리)
    soot = np.zeros(img.shape[:2], np.float32)
    S = Painter(np.zeros_like(img))
    S.img = np.zeros_like(img)
    sl, cov = S._cover("top", [(-BOX_W, -74.0), (BOX_W, -74.0), (BOX_W, TE_Z - 1.0), (-BOX_W, TE_Z - 1.0)])
    if sl is not None:
        soot[sl] = cov
    soot = _box_blur(soot, 30)
    img *= (1 - 0.35 * soot)[..., None]


def make_texture():
    N = TEX
    img = np.zeros((N, N, 3), np.float32)
    img[:, : N // 2] = TOP_COL
    img[:, N // 2:] = BOT_COL
    img[N // 2:, :] = TOP_COL           # 옆 투영 · 색 칸 줄
    rng = np.random.default_rng(13)
    big = _box_blur(rng.random((N // 4, N // 4)).astype(np.float32), 12)
    big = np.kron(big, np.ones((4, 4), np.float32))
    big = (big - big.mean()) / max(big.std(), 1e-6)
    fine = _box_blur(rng.random((N, N)).astype(np.float32), 2)
    fine = (fine - fine.mean()) / max(fine.std(), 1e-6)
    img *= (1 + 0.045 * big + 0.015 * fine)[..., None]
    paint(img)
    q = int(PATCH_SIZE * N)
    for (u, v), col in PATCH.values():
        x, y = int(u * N) - q // 2, int(v * N) - q // 2
        img[y:y + q, x:x + q, :] = col
    # 경고 빗금 칸: 노랑 · 검정 45° 띠 4쌍
    x0, y0 = int(STRIPE[0] * N) - q // 2, int(STRIPE[1] * N) - q // 2
    yy, xx = np.mgrid[0:q, 0:q]
    band = ((xx + yy) * 8 // (2 * q)) % 2 == 0
    img[y0:y0 + q, x0:x0 + q, :] = np.where(band[..., None], np.array((0.85, 0.66, 0.08), np.float32), np.array((0.05, 0.05, 0.05), np.float32))
    out = np.ones((N, N, 4), np.float32)
    out[..., :3] = np.clip(img, 0, 1)
    im = bpy.data.images.new(NAME + "_Albedo", N, N, alpha=False)
    im.pixels.foreach_set(out.ravel())
    im.filepath_raw = os.path.join(OUT, NAME + "_Albedo.png")
    im.file_format = 'PNG'
    im.save()
    return im


# ───────────── 내보내기 · 미리보기 ─────────────

def link(me, loc=(0, 0, 0)):
    o = bpy.data.objects.new(me.name, me)
    o.location = to_blender(loc)
    bpy.context.scene.collection.objects.link(o)
    return o


def write_fbx(path, objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, mesh_smooth_type='FACE', path_mode='RELATIVE', add_leaf_bones=False, bake_anim=False)


def preview(objs, im, path):
    import mathutils
    mat = bpy.data.materials.new("Prev")
    mat.use_nodes = True
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = im
    mat.node_tree.links.new(tex.outputs["Color"], mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    for o in objs:
        o.data.materials.append(mat)
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_cavity = True
    sc.display.shading.cavity_type = 'BOTH'
    sc.display.shading.curvature_ridge_factor = 0.0
    sc.display.shading.cavity_ridge_factor = 0.0
    sc.display.shading.show_shadows = True
    sc.display.shading.shadow_intensity = 0.3
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.55, 0.6, 0.68)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.clip_end = 2000
    shots = {
        "persp": ((150, 70, 160), (0, -3, -6), 40),
        "rear34": ((-120, 50, -200), (0, -3, -40), 40),
        "top": ((0, 400, 0.01), (0, 0, 0), 50),
        "side": ((330, 0, 0), (0, 0, 0), 50),
        "front": ((0, 0, 380), (0, -2, 0), 50),
        "below": ((90, -120, 120), (0, -4, -20), 40),
        "nose": ((22, 8, 105), (0, 2, 70), 45),
        "intake": ((30, -12, 15), (0, -4, -14), 35),
        "nozzle": ((-30, -6, -120), (0, -4.3, -88), 35),
        "fin": ((40, 25, -60), (12, 8, -78), 40),
        "intake_front": ((0, -10.5, 32), (0, -4.5, -16), 30),
        "intake_below": ((6, -45, 2), (0, -5, -17), 30),
        "intake_under": ((0, -70, -16.9), (0, -5, -17), 35),
        "intake_side": ((40, -5, -14), (0, -4.5, -14), 35),
    }
    for name, (eye_u, at_u, lens) in shots.items():
        cam.data.lens = lens
        eye = mathutils.Vector(to_blender(eye_u))
        at = mathutils.Vector(to_blender(at_u))
        cam.location = eye
        cam.rotation_euler = (at - eye).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = path + "_" + name + ".png"
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    im = make_texture()
    body = Mesh()
    glows = (Mesh(), Mesh())
    fuselage(body)
    cockpit(body)
    antennas(body)
    wings(body)
    fins(body)
    engine_box(body, glows)
    objs = [link(body.finish(NAME + "_Body")), link(glows[0].finish(NAME + "_GlowL")), link(glows[1].finish(NAME + "_GlowR"))]
    for side in (1, -1):
        for fn in (tip, canard, bay_door):
            me, pivot = fn(side)
            objs.append(link(me, pivot))
            print("PART", me.name, "pivot (unity)", tuple(round(c, 3) for c in pivot))
    print("TRIS", sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons))
    write_fbx(os.path.join(OUT, NAME + ".fbx"), objs)
    if os.environ.get("ACO_SB_PREVIEW"):
        preview(objs, im, os.environ["ACO_SB_PREVIEW"])
    print("DONE")
