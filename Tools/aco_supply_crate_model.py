# -*- coding: utf-8 -*-
"""격납고 보급 상자(도장 가챠, DESIGN 6-367) — 대형 플라스틱 운반 케이스(펠리컨 케이스 느낌), 가까이서 보는 소품.
 - 몸통 1.54 x 0.99m(테두리 포함), 높이 0.48m + 뚜껑 0.26m. 둥근 모서리, 위아래가 만나는 테두리(플랜지), 몸통 가로 줄.
 - 뚜껑(Lid): 원점 = 뒤 긴 경첩 축. 열기 = X축 -100도.
 - 걸쇠: 앞 2개(LatchF1/F2, X축 +150도로 아래로 젖힘), 양끝 1개씩(LatchL = Y축 -150도, LatchR = Y축 +150도). 홈 양옆 칸막이.
 - 양끝 접이 손잡이, 뒤 바퀴 2개, 앞 발 2개, 앞 압력 밸브.
 - 상태등(Lamp): 몸통 앞 테두리 가운데 흰 창 — 유니티에서 등급 색으로 빛나게.
 - 안: 몸통은 큐브 폼(윗면 z 0.36), 뚜껑은 계란판 폼.
 - 표기는 텍스처에 직접(markings-in-texture). 아틀라스 4m = 2048px.
좌표: 블렌더 z 위, 앞 = -Y. 내보내기 축은 다른 ACO 모델과 같음(-Z 앞, Y 위).
실행: blender --background --factory-startup --python Tools/aco_supply_crate_model.py -- [미리보기 경로접두]"""
import math
import os
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "SupplyCrate")
NAME = "ACO_SupplyCrate"
N = 2048
A = 4.0                      # 아틀라스 한 변(m)
STENCIL = "C:/Windows/Fonts/STENCIL.TTF"
BOLD = "C:/Windows/Fonts/arialbd.ttf"

SHELL = np.array((0.15, 0.155, 0.16), np.float32)     # 몸 플라스틱
RUBBER = np.array((0.075, 0.077, 0.08), np.float32)    # 걸쇠 · 손잡이 · 바퀴
FOAM = np.array((0.13, 0.135, 0.14), np.float32)
PALE = (0.86, 0.86, 0.82)
YELLOW = (0.92, 0.74, 0.12)
INK = (0.06, 0.06, 0.06)

HX, HY, R = 0.745, 0.47, 0.08   # 몸 벽 반폭 · 반깊이 · 모서리 반지름
FL = 0.025                      # 테두리 돌출
ZP = 0.481                      # 몸통 · 뚜껑 경계
PIVOT = Vector((0.0, HY + FL + 0.009, ZP))
LATCH_X = 0.42

# 칸: 이름 -> (아틀라스 x0, y0, 기준 a0, b0, 폭, 높이, 방식)
CELLS = {
    "TOP": (0.0, 2.95, -0.8, -0.5, 1.6, 1.0, "metric"),
    "FRONT": (0.0, 2.35, -0.8, 0.0, 1.6, 0.5, "metric"),
    "BACK": (0.0, 1.75, -0.8, 0.0, 1.6, 0.5, "metric"),
    "LIDF": (0.0, 1.35, -0.8, 0.48, 1.6, 0.28, "metric"),
    "LIDB": (0.0, 0.95, -0.8, 0.48, 1.6, 0.28, "metric"),
    "SIDEL": (1.7, 2.35, -0.5, 0.0, 1.0, 0.5, "metric"),
    "SIDER": (1.7, 1.75, -0.5, 0.0, 1.0, 0.5, "metric"),
    "LIDL": (1.7, 1.35, -0.5, 0.48, 1.0, 0.28, "metric"),
    "LIDR": (1.7, 0.95, -0.5, 0.48, 1.0, 0.28, "metric"),
    "LIDFOAM": (0.0, 0.0, -0.8, -0.5, 1.6, 0.9, "fitx"),
    "GEN": (2.95, 2.95, 0, 0, 1.0, 1.0, "fit"),
    "DARK": (2.95, 1.85, 0, 0, 1.0, 1.0, "fit"),
    "INNER": (2.95, 0.80, 0, 0, 1.0, 1.0, "fit"),
    "LAMP": (2.8, 1.85, 0, 0, 0.1, 0.1, "fit"),
}
BODY_CELLS = {"-y": "FRONT", "+y": "BACK", "-x": "SIDEL", "+x": "SIDER", "+z": "TOP", "-z": "DARK"}
LID_CELLS = {"-y": "LIDF", "+y": "LIDB", "-x": "LIDL", "+x": "LIDR", "+z": "TOP", "-z": "DARK"}
NORMALS = {"-x": (-1, 0, 0), "+x": (1, 0, 0), "-y": (0, -1, 0), "+y": (0, 1, 0), "-z": (0, 0, -1), "+z": (0, 0, 1)}


def plane(side, p):
    """면 좌표(a = 밖에서 볼 때 오른쪽, b = 위)."""
    x, y, z = p
    return {"-y": (x, z), "+y": (-x, z), "-x": (-y, z), "+x": (y, z), "+z": (x, y), "-z": (x, -y)}[side]


def side_of(nrm):
    ax = max(range(3), key=lambda i: abs(nrm[i]))
    return ("-" if nrm[ax] < 0 else "+") + "xyz"[ax]


class Part:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.k = 0

    def map_uv(self, f, cell, side=None):
        side = side or side_of(f.normal)
        ax0, ay0, a0, b0, cw, ch, mode = CELLS[cell]
        ab = [plane(side, l.vert.co) for l in f.loops]
        amin = min(a for a, b in ab)
        bmin = min(b for a, b in ab)
        ra = max(a for a, b in ab) - amin
        rb = max(b for a, b in ab) - bmin
        self.k += 1
        for l, (a, b) in zip(f.loops, ab):
            if mode == "metric":
                u, v = ax0 + a - a0, ay0 + b - b0
            elif mode == "fitx":           # 기준 칸 비율 그대로 줄임(뚜껑 안 폼 한 장)
                s = min(cw / 1.6, ch / 1.0)
                u, v = ax0 + (a - a0) * s, ay0 + (b - b0) * s
            else:
                s = min(1.0, (cw - 0.02) / max(ra, 1e-4), (ch - 0.02) / max(rb, 1e-4))
                ox = ((self.k * 0.37) % 1.0) * max(cw - 0.02 - ra * s, 0)
                oy = ((self.k * 0.61) % 1.0) * max(ch - 0.02 - rb * s, 0)
                u, v = ax0 + 0.01 + ox + (a - amin) * s, ay0 + 0.01 + oy + (b - bmin) * s
            l[self.uv].uv = (u / A, v / A)

    def box(self, x0, x1, y0, y1, z0, z1, cells, skip=()):
        """cells: 면 -> 칸 이름('*' = 나머지, 없으면 'GEN'). skip: 숨는 면."""
        x0, x1 = min(x0, x1), max(x0, x1)
        y0, y1 = min(y0, y1), max(y0, y1)
        z0, z1 = min(z0, z1), max(z0, z1)
        quads = {
            "-x": [(x0, y0, z0), (x0, y1, z0), (x0, y1, z1), (x0, y0, z1)],
            "+x": [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)],
            "-y": [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
            "+y": [(x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1)],
            "-z": [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)],
            "+z": [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
        }
        default = cells.get("*", "GEN")
        for side, pts in quads.items():
            if side in skip:
                continue
            f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
            f.normal_update()
            if f.normal.dot(Vector(NORMALS[side])) < 0:
                f.normal_flip()
            self.map_uv(f, cells.get(side, default), side)

    def cyl(self, c, axis, r, half, segs=12, cell="DARK", caps=(True, True)):
        """축('x' / 'y') 원통."""
        bm = self.bm
        c = Vector(c)

        def pt(s, k):
            ang = k * math.tau / segs
            if axis == "x":
                return c + Vector((s * half, r * math.cos(ang), r * math.sin(ang)))
            return c + Vector((r * math.cos(ang), s * half, r * math.sin(ang)))

        ring = [[bm.verts.new(pt(s, k)) for k in range(segs)] for s in (-1, 1)]
        faces = [bm.faces.new([ring[0][k], ring[0][(k + 1) % segs], ring[1][(k + 1) % segs], ring[1][k]]) for k in range(segs)]
        ai = 0 if axis == "x" else 1
        for f in faces:
            f.normal_update()
            if f.normal.dot(f.calc_center_median() - c) < 0:
                f.normal_flip()
        for s, on in zip((0, 1), caps):
            if on:
                f = bm.faces.new(ring[s])
                f.normal_update()
                if f.normal[ai] * (1 if s else -1) < 0:
                    f.normal_flip()
                faces.append(f)
        for f in faces:
            self.map_uv(f, cell)

    def loft(self, rings, cells, first_cap=None, last_cap=None, seg=5):
        """둥근 사각 고리를 이어 붙인다. rings: (z, 반폭, 반깊이, 반지름, 띠 칸 | None).
        아래 · 바깥에서 시작해 위 · 안으로 가는 순서면 법선이 밖을 본다."""
        bm = self.bm
        vs = []
        for z, hx, hy, r, _ in rings:
            r = max(min(r, hx - 0.001, hy - 0.001), 0.005)
            pts = []
            for cx, cy, a0 in ((hx - r, hy - r, 0), (-hx + r, hy - r, 90), (-hx + r, -hy + r, 180), (hx - r, -hy + r, 270)):
                for k in range(seg):
                    ang = math.radians(a0 + 90 * k / (seg - 1))
                    pts.append(bm.verts.new((cx + r * math.cos(ang), cy + r * math.sin(ang), z)))
            vs.append(pts)
        n = len(vs[0])
        for i in range(len(vs) - 1):
            tag = rings[i + 1][4]
            for k in range(n):
                k2 = (k + 1) % n
                if (vs[i][k].co - vs[i][k2].co).length < 1e-7:
                    continue
                f = bm.faces.new([vs[i][k], vs[i][k2], vs[i + 1][k2], vs[i + 1][k]])
                f.normal_update()
                self.map_uv(f, tag or cells[side_of(f.normal)])
        if first_cap:
            f = bm.faces.new(vs[0][::-1])
            f.normal_update()
            self.map_uv(f, first_cap, side_of(f.normal))
        if last_cap:
            f = bm.faces.new(vs[-1])
            f.normal_update()
            self.map_uv(f, last_cap, side_of(f.normal))

    def finish(self, origin=Vector((0, 0, 0))):
        # 셰이드 스무스(사용자 "곡선 부분은 셰이드 스무스로 자연스럽게"): 둥근 모서리 · 원통처럼 이웃 면이 40도 미만으로 꺾이는 곳만 부드럽게,
        # 테두리 · 모따기 · 윗면 경계(40도 넘게 꺾임)는 날카롭게 둔다. 상자(box)는 면마다 정점이 따로라 그대로 평평하다.
        for f in self.bm.faces:
            f.smooth = True
        for e in self.bm.edges:
            if len(e.link_faces) == 2:
                e.smooth = e.calc_face_angle(math.pi) < math.radians(40)
        for v in self.bm.verts:
            v.co -= origin
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        o = bpy.data.objects.new(self.name, me)
        o.location = origin
        bpy.context.scene.collection.objects.link(o)
        return o


def ring(z, d, tag=None):
    return (z, HX + d, HY + d, R + d, tag)


def make_body():
    p = Part("Body")
    p.loft([
        ring(0.022, -0.035),
        ring(0.055, 0.0),
        ring(0.135, 0.0), ring(0.140, 0.008), ring(0.170, 0.008), ring(0.175, 0.0),     # 가로 줄
        ring(0.400, 0.0),
        ring(0.412, FL), ring(0.474, FL), ring(ZP, FL - 0.007),                          # 테두리
        ring(ZP, -0.03, "GEN"),                                                          # 테두리 윗면
        ring(0.36, -0.03, "DARK"),                                                       # 안 벽 → 폼 윗면
    ], BODY_CELLS, first_cap="DARK", last_cap="INNER")
    yf = HY + FL
    # 앞 걸쇠 홈 칸막이(몸통 쪽) · 걸쇠 받침
    for x in (-LATCH_X, LATCH_X):
        for s in (-1, 1):
            xc = x + s * 0.064
            p.box(xc - 0.007, xc + 0.007, -yf - 0.03, -HY, 0.395, ZP, {"*": "GEN"}, skip=("+y",))
        p.box(x - 0.05, x + 0.05, -yf - 0.006, -yf, 0.40, 0.44, {"*": "DARK"}, skip=("+y",))
    # 양끝 걸쇠 칸막이
    for sx in (-1, 1):
        xo = sx * (HX + FL + 0.03)
        for y in (-0.064, 0.064):
            p.box(sx * HX, xo, y - 0.007, y + 0.007, 0.395, ZP, {"*": "GEN"}, skip=("-x" if sx > 0 else "+x",))
        # 접이 손잡이: 받침 2 · 팔 2 · 손잡이(접힌 상태로 아래에 걸림)
        xi = "-x" if sx > 0 else "+x"
        for y in (-0.17, 0.17):
            p.box(sx * HX, sx * (HX + 0.035), y - 0.022, y + 0.022, 0.30, 0.355, {"*": "GEN"}, skip=(xi,))
            p.box(sx * (HX + 0.012), sx * (HX + 0.028), y - 0.012, y + 0.012, 0.215, 0.30, {"*": "DARK"}, skip=("+z",))
        p.box(sx * (HX + 0.006), sx * (HX + 0.036), -0.182, 0.182, 0.185, 0.218, {"*": "DARK"})
    # 앞 발 2개
    for x in (-0.55, 0.55):
        p.box(x - 0.06, x + 0.06, -0.40, -0.28, 0.0, 0.024, {"*": "DARK"}, skip=("+z",))
    # 뒤 바퀴 2개 + 바퀴 집
    for x in (-0.56, 0.56):
        p.box(x - 0.055, x + 0.055, HY - 0.10, HY + 0.035, 0.022, 0.13, {"*": "GEN", "-z": "DARK"})
        p.cyl((x, HY + 0.0, 0.055), "x", 0.055, 0.03, segs=14, cell="DARK")
        p.cyl((x, HY + 0.0, 0.055), "x", 0.022, 0.034, segs=10, cell="GEN")
    # 압력 밸브(앞 오른쪽)
    p.cyl((0.50, -HY - 0.006, 0.28), "y", 0.034, 0.006, segs=16, cell="DARK")
    p.cyl((0.50, -HY - 0.018, 0.28), "y", 0.02, 0.008, segs=12, cell="GEN")
    # 경첩 몸통 쪽 잎(테두리 아래)
    for x in (-0.55, 0.0, 0.55):
        p.box(x - 0.10, x + 0.10, HY + FL, HY + FL + 0.005, 0.44, ZP - 0.003, {"*": "DARK"}, skip=("-y",))
    return p.finish()


def make_lid():
    p = Part("Lid")
    zt = 0.745
    p.loft([
        ring(0.685, -0.03),                                                              # 안 천장(계란판 폼)
        ring(0.484, -0.03, "DARK"),                                                      # 안 벽
        ring(0.484, FL - 0.007, "DARK"), ring(0.491, FL), ring(0.552, FL),               # 테두리
        ring(0.564, 0.0),
        ring(0.705, -0.006),
        ring(0.732, -0.03), ring(zt, -0.055),
    ], LID_CELLS, first_cap="LIDFOAM", last_cap="TOP")
    # 위 돋움판(쌓기 · 라벨 자리)
    p.loft([
        (zt, HX - 0.15, HY - 0.12, 0.05, None),
        (zt + 0.014, HX - 0.16, HY - 0.13, 0.045, None),
    ], LID_CELLS, last_cap="TOP")
    yf = HY + FL
    # 앞 걸쇠 홈 칸막이(뚜껑 쪽) · 걸쇠가 걸리는 턱
    for x in (-LATCH_X, LATCH_X):
        for s in (-1, 1):
            xc = x + s * 0.064
            p.box(xc - 0.007, xc + 0.007, -yf - 0.03, -HY, 0.483, 0.57, {"*": "GEN"}, skip=("+y",))
        p.box(x - 0.04, x + 0.04, -yf - 0.01, -yf, 0.535, 0.55, {"*": "DARK"}, skip=("+y",))
    for sx in (-1, 1):
        xo = sx * (HX + FL + 0.03)
        for y in (-0.064, 0.064):
            p.box(sx * HX, xo, y - 0.007, y + 0.007, 0.483, 0.57, {"*": "GEN"}, skip=("-x" if sx > 0 else "+x",))
        p.box(sx * (HX + FL), sx * (HX + FL + 0.01), -0.04, 0.04, 0.535, 0.55, {"*": "DARK"}, skip=("-x" if sx > 0 else "+x",))
    # 긴 경첩 통 + 뚜껑 쪽 잎
    p.cyl(tuple(PIVOT), "x", 0.011, 0.66, segs=10, cell="DARK")
    for x in (-0.55, 0.0, 0.55):
        p.box(x - 0.10, x + 0.10, HY + FL, HY + FL + 0.005, ZP + 0.003, 0.53, {"*": "DARK"}, skip=("-y",))
    return p.finish(PIVOT)


def make_latch(name, x, y, axis_side):
    """걸쇠: 몸통 테두리 받침에서 뚜껑 턱까지. axis_side: '-y'(앞) · '-x' · '+x'(양끝)."""
    p = Part(name)
    yf = HY + FL
    if axis_side == "-y":
        p.box(x - 0.05, x + 0.05, -yf - 0.030, -yf - 0.008, 0.405, 0.562, {"*": "DARK"})
        p.box(x - 0.045, x + 0.045, -yf - 0.030, -yf + 0.004, 0.552, 0.566, {"*": "DARK"}, skip=("+y",))
        pivot = Vector((x, -yf - 0.019, 0.42))
    else:
        sx = 1 if axis_side == "+x" else -1
        xf = HX + FL
        p.box(sx * (xf + 0.008), sx * (xf + 0.030), y - 0.05, y + 0.05, 0.405, 0.562, {"*": "DARK"})
        p.box(sx * (xf - 0.004), sx * (xf + 0.030), y - 0.045, y + 0.045, 0.552, 0.566, {"*": "DARK"},
              skip=("-x" if sx > 0 else "+x",))
        pivot = Vector((sx * (xf + 0.019), y, 0.42))
    return p.finish(pivot)


def make_lamp():
    p = Part("Lamp")
    yf = HY + FL
    p.box(-0.09, 0.09, -yf - 0.004, -yf, 0.428, 0.458, {"*": "LAMP"}, skip=("+y",))
    return p.finish(Vector((0, -yf - 0.002, 0.443)))


# ── 텍스처 ──

def wrap_noise(size, cells, seed):
    rng = np.random.default_rng(seed)
    g = rng.random((cells, cells))
    xs = np.linspace(0, cells, size, endpoint=False)
    xi = xs.astype(int)
    t = xs - xi
    t = t * t * (3 - 2 * t)
    x1 = (xi + 1) % cells
    a = g[np.ix_(xi, xi)]
    b = g[np.ix_(xi, x1)]
    c = g[np.ix_(x1, xi)]
    d = g[np.ix_(x1, x1)]
    top = a * (1 - t) + b * t
    bot = c * (1 - t) + d * t
    return (top * (1 - t[:, None]) + bot * t[:, None]).astype(np.float32)


def fbm(cells, seed):
    return wrap_noise(N, cells, seed) * 0.55 + wrap_noise(N, cells * 2, seed + 1) * 0.3 + wrap_noise(N, cells * 4, seed + 2) * 0.15


def at(cell, a, b):
    ax0, ay0, a0, b0 = CELLS[cell][:4]
    return ax0 + a - a0, ay0 + b - b0


def render_page(items):
    """글자 · 기호를 아틀라스 좌표(m)에 놓고 렌더 → RGBA."""
    page = bpy.data.scenes.new("page")
    page.render.engine = 'BLENDER_WORKBENCH'
    page.display.shading.light = 'FLAT'
    page.display.shading.color_type = 'MATERIAL'
    page.display.shading.show_shadows = False
    page.display.render_aa = '32'
    page.render.film_transparent = True
    page.render.resolution_x = N
    page.render.resolution_y = N
    page.render.image_settings.file_format = 'PNG'
    page.render.image_settings.color_mode = 'RGBA'
    page.view_settings.view_transform = 'Standard'
    tmp = os.path.join(OUT, "_page.png")
    page.render.filepath = tmp
    cam = bpy.data.objects.new("pcam", bpy.data.cameras.new("pcam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = A
    cam.location = (A / 2, A / 2, 5)
    page.collection.objects.link(cam)
    page.camera = cam
    fonts = {"s": bpy.data.fonts.load(STENCIL), "b": bpy.data.fonts.load(BOLD)}
    mats = {}
    z = [0.0]

    def material(col):
        if col not in mats:
            m = bpy.data.materials.new("m")
            m.diffuse_color = tuple(c ** 2.2 for c in col) + (1,)
            mats[col] = m
        return mats[col]

    def place(o, cell, a, b, col):
        z[0] += 0.001
        u, v = at(cell, a, b)
        o.location = (u, v, z[0])
        o.data.materials.append(material(col))
        page.collection.objects.link(o)

    def text(body, cell, a, b, size, col=PALE, font="b", spacing=1.05):
        c = bpy.data.curves.new("t", 'FONT')
        c.body = body
        c.font = fonts[font]
        c.size = size
        c.align_x = 'CENTER'
        c.align_y = 'CENTER'
        c.space_character = spacing
        place(bpy.data.objects.new("t", c), cell, a, b, col)

    def poly(points, cell, a, b, col=PALE):
        bm = bmesh.new()
        bm.faces.new([bm.verts.new((x, y, 0)) for x, y in points])
        me = bpy.data.meshes.new("p")
        bm.to_mesh(me)
        bm.free()
        place(bpy.data.objects.new("p", me), cell, a, b, col)

    def rect(w, h, cell, a, b, col=PALE):
        poly([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], cell, a, b, col)

    def arrow(cell, a, b, h, col=PALE):
        """위쪽 화살표(THIS SIDE UP)."""
        w = h * 0.22
        poly([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h * 0.12), (w * 1.4, h * 0.12), (0, h / 2),
              (-w * 1.4, h * 0.12), (-w / 2, h * 0.12)], cell, a, b, col)

    def star(r, cell, a, b, col=PALE):
        pts = []
        for k in range(10):
            rr = r if k % 2 == 0 else r * 0.40
            ang = math.pi / 2 + k * math.pi / 5
            pts.append((rr * math.cos(ang), rr * math.sin(ang)))
        poly(pts, cell, a, b, col)

    items(text, rect, arrow, star)
    bpy.ops.render.render(write_still=True, scene="page")
    img = bpy.data.images.load(tmp)
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    bpy.data.scenes.remove(page)
    os.remove(tmp)
    return px.reshape(h, w, 4)


def marks(text, rect, arrow, star):
    # 뚜껑 위 돋움판(x ±0.585, y ±0.35): 흰 스텐실
    text("ACO SUPPLY", "TOP", 0.0, 0.10, 0.17, font="s", spacing=1.15)
    text("AIRCRAFT PAINT SCHEME", "TOP", 0.0, -0.05, 0.055, font="s", spacing=1.25)
    # 노란 식별 스티커
    rect(0.40, 0.11, "TOP", 0.0, -0.215, YELLOW)
    text("NSN 8010-01-ACO-0200", "TOP", 0.0, -0.195, 0.030, INK)
    text("LOT 26-11   QTY 1   48 KG", "TOP", 0.0, -0.237, 0.026, INK)
    # 몸통 앞(테두리 아래 z 0.18 ~ 0.40)
    text("ACO SUPPLY", "FRONT", 0.0, 0.29, 0.095, font="s", spacing=1.12)
    rect(0.22, 0.06, "FRONT", -0.50, 0.09, YELLOW)
    text("SC-0200", "FRONT", -0.50, 0.09, 0.034, INK)
    # 몸통 뒤
    text("ACO SUPPLY", "BACK", 0.0, 0.29, 0.11, font="s", spacing=1.15)
    # 양끝
    for cell in ("SIDEL", "SIDER"):
        for a in (-0.33, 0.33):
            arrow(cell, a, 0.29, 0.12)
        text("THIS SIDE UP", cell, 0.0, 0.09, 0.034)
    # 뚜껑 앞 · 뒤 · 옆 벽(z 0.57 ~ 0.70)
    star(0.035, "LIDF", -0.55, 0.635)
    text("PRESS & PULL LATCHES TO OPEN", "LIDF", 0.0, 0.635, 0.030)
    star(0.035, "LIDF", 0.55, 0.635)
    text("ACO LOGISTICS", "LIDB", 0.0, 0.635, 0.040, font="s", spacing=1.2)
    for cell in ("LIDL", "LIDR"):
        text("DO NOT STACK OVER 3", cell, 0.0, 0.635, 0.030)


def paint():
    xs = (np.arange(N, dtype=np.float32) + 0.5) / N * A
    X, Y = np.meshgrid(xs, xs)
    n1 = fbm(6, 11)
    n2 = fbm(40, 21)
    n3 = fbm(160, 31)
    n4 = fbm(24, 51)
    img = np.tile(SHELL[None, None, :], (N, N, 1))
    # 성형 플라스틱: 아주 약한 얼룩 + 고운 결
    img *= (1 + (n1 - 0.5) * 0.10 + (n3 - 0.5) * 0.10)[..., None]
    page = render_page(marks)

    for name, (ax0, ay0, a0, b0, cw, ch, mode) in CELLS.items():
        m = (X >= ax0) & (X < ax0 + cw) & (Y >= ay0) & (Y < ay0 + ch)
        la, lb = X - ax0 + a0, Y - ay0 + b0
        if name == "DARK":
            img[m] = (RUBBER[None, None, :] * (1 + (n3 - 0.5) * 0.25)[..., None])[m]
        elif name == "INNER":
            # 큐브 폼: 1.4cm 칸 사이 어두운 틈
            g = np.minimum(((la - 0.007) / 0.014) % 1.0, ((lb - 0.007) / 0.014) % 1.0)
            col = FOAM[None, None, :] * (1 + (n3 - 0.5) * 0.4)[..., None]
            col = np.where((g < 0.12)[..., None], col * 0.35, col)
            img[m] = col[m]
            continue
        elif name == "LIDFOAM":
            # 계란판 폼: 물결 높낮이를 밝기로
            h = np.cos(la / 0.035 * math.pi) * np.cos(lb / 0.035 * math.pi)
            col = FOAM[None, None, :] * (0.75 + 0.35 * h + (n3 - 0.5) * 0.3)[..., None]
            img[m] = col[m]
            continue
        elif name == "LAMP":
            img[m] = 0.95
            continue
        if mode == "metric" and name in ("FRONT", "BACK", "SIDEL", "SIDER"):
            # 바닥 쪽 먼지
            g = (1 - np.clip((lb - 0.02) / 0.16, 0, 1)) * m * (0.6 + 0.4 * n1)
            img += (g * 0.25)[..., None] * (np.array((0.30, 0.28, 0.24), np.float32) - img)
        # 표기(조금 바랜)
        pa = page[..., 3] * m
        if pa.any():
            wear = np.clip((n3 - 0.25) / 0.2, 0, 1) * 0.85 + 0.15
            a3 = (pa * (1 - 0.25 * (1 - wear)))[..., None]
            img = img * (1 - a3) + page[..., :3] * a3
        # 쓸림 자국: 밝은 회색 얼룩(드물게)
        if mode == "metric" or name == "GEN":
            sc = m & (n4 > 0.70) & (n2 > 0.62)
            img[sc] = img[sc] * 0.55 + np.array((0.24, 0.245, 0.25), np.float32) * 0.45
    rng = np.random.default_rng(7)
    # 가는 긁힘(밝게)
    for name in ("FRONT", "BACK", "SIDEL", "SIDER", "TOP", "LIDF", "LIDL", "LIDR"):
        ax0, ay0, a0, b0, cw, ch, mode = CELLS[name]
        for _ in range(14):
            x0, y0 = ax0 + rng.random() * cw, ay0 + rng.random() * ch
            ang = rng.random() * math.pi
            ln = 0.03 + rng.random() * 0.09
            x1, y1 = x0 + math.cos(ang) * ln, y0 + math.sin(ang) * ln
            i0 = max(int(min(y0, y1) * N / A) - 3, 0)
            i1 = min(int(max(y0, y1) * N / A) + 4, N)
            j0 = max(int(min(x0, x1) * N / A) - 3, 0)
            j1 = min(int(max(x0, x1) * N / A) + 4, N)
            sx, sy = X[i0:i1, j0:j1], Y[i0:i1, j0:j1]
            dx, dy = x1 - x0, y1 - y0
            t = np.clip(((sx - x0) * dx + (sy - y0) * dy) / (dx * dx + dy * dy), 0, 1)
            d = np.hypot(sx - x0 - t * dx, sy - y0 - t * dy)
            inm = (sx >= ax0) & (sx < ax0 + cw) & (sy >= ay0) & (sy < ay0 + ch)
            s = (d < 0.0012) & inm
            sub = img[i0:i1, j0:j1]
            sub[s] = sub[s] * 0.5 + np.array((0.28, 0.28, 0.29), np.float32) * 0.5
    im = bpy.data.images.new(NAME + "_Albedo", N, N, alpha=False)
    rgba = np.ones((N, N, 4), np.float32)
    rgba[..., :3] = np.clip(img, 0, 1)
    im.pixels.foreach_set(rgba.ravel())
    im.filepath_raw = os.path.join(OUT, NAME + "_Albedo.png")
    im.file_format = 'PNG'
    im.save()
    return im


def material(objs, im):
    mat = bpy.data.materials.new(NAME)
    mat.use_nodes = True
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = im
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    for o in objs:
        o.data.materials.append(mat)


def write_fbx(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, NAME + ".fbx"), use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', bake_space_transform=False, mesh_smooth_type='OFF',
                             path_mode='RELATIVE', add_leaf_bones=False, bake_anim=False)


def set_open(objs, opened):
    for o in objs:
        if o.name == "Lid":
            o.rotation_euler = (math.radians(-100) if opened else 0, 0, 0)
        elif o.name.startswith("LatchF"):
            o.rotation_euler = (math.radians(150) if opened else 0, 0, 0)
        elif o.name == "LatchL":
            o.rotation_euler = (0, math.radians(-150) if opened else 0, 0)
        elif o.name == "LatchR":
            o.rotation_euler = (0, math.radians(150) if opened else 0, 0)


def preview(objs, path):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_shadows = True
    sc.display.shading.shadow_intensity = 0.35
    sc.display.shading.show_cavity = True
    sc.display.shading.cavity_type = 'WORLD'
    sc.display.render_aa = '16'
    sc.render.resolution_x, sc.render.resolution_y = 1400, 1000
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.40, 0.42, 0.45)
    floor = bpy.data.objects.new("floor", bpy.data.meshes.new("floor"))
    bm = bmesh.new()
    bm.faces.new([bm.verts.new(v) for v in ((-6, -6, 0), (6, -6, 0), (6, 6, 0), (-6, 6, 0))])
    bm.to_mesh(floor.data)
    bm.free()
    sc.collection.objects.link(floor)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.lens = 50
    shots = {
        "front": ((-1.9, -3.0, 1.55), (0.0, 0.0, 0.40), False),
        "back": ((2.2, 2.8, 1.5), (0.0, 0.0, 0.40), False),
        "open": ((-1.3, -2.9, 2.1), (0.0, 0.1, 0.55), True),
        "top": ((0.0, -0.35, 3.6), (0.0, 0.0, 0.8), False),
        "latch": ((-0.95, -1.35, 0.85), (-0.42, -0.5, 0.48), False),
        "side": ((-3.1, -0.9, 0.9), (0.0, 0.0, 0.40), False),
    }
    for nm, (e, a, opened) in shots.items():
        set_open(objs, opened)
        cam.location = Vector(e)
        cam.rotation_euler = (Vector(a) - Vector(e)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = path + "_" + nm + ".png"
        bpy.ops.render.render(write_still=True)
    set_open(objs, False)
    bpy.data.objects.remove(floor, do_unlink=True)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(OUT, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    objs = (make_body(), make_lid(),
            make_latch("LatchF1", -LATCH_X, 0, "-y"), make_latch("LatchF2", LATCH_X, 0, "-y"),
            make_latch("LatchL", 0, 0, "-x"), make_latch("LatchR", 0, 0, "+x"), make_lamp())
    im = paint()
    material(objs, im)
    for o in objs:
        print("TRIS", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons))
    if args:
        preview(objs, args[0])
    write_fbx(objs)
    print("DONE")
