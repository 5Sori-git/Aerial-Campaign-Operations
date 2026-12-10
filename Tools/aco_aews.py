# -*- coding: utf-8 -*-
"""AEWS(발전형 전자전 시스템, 프레스티지 ★4) 파일런 모델 — 특수무장 바깥 파일런 좌우에 같은 포드 하나씩.
추가 무장 포드(aco_weapon_pod.py)와 같은 각진 육각 단면(윗면 ─ 어깨 ─ 좁은 아랫면)에 앞뒤가 뾰족하게 모이는 모양을 줄여 쓴다
(2026-12-09 사용자: "프로펠러는 빼고 아예 새로 — 무장포드처럼 각진 형태로").
 - 어깨 아래 경사면(좌우)에 톱니 가장자리 배열 안테나 창(텍스처) 앞뒤 둘씩, 창 위 가장자리에 켜져 있을 때만 빛나는 띠(ACO_AEWS_Glow).
 - 앞 끝 뾰족한 부분은 어두운 레이돔(텍스처), 아랫면에 비스듬한 블레이드 안테나 둘.
 - 윗면 걸이 받침 · 걸이는 GPOD와 같은 자리 · 모양(파일런 좌표 그대로).
GPOD(aco_gpod.py)와 같은 틀(Mesh · 면 방향 검사 · FBX 내보내기)을 쓴다. 면은 모두 평평하게(각진 모양). 표기는 모두 텍스처에 직접 그리고 가공이다.
실행: blender --background --factory-startup --python Tools/aco_aews.py -- [미리보기 폴더]   (ACO_AEWS_OUT으로 다른 폴더에 만들 수 있다)
좌표: 바깥 파일런 로컬. +y 기수, +z 위, +x 오른쪽, 단위 m. Unity에서 파일런 아래에 Transform 0으로 넣으면 제자리다."""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import aco_rgp_pod as rgp  # noqa: E402
import aco_gpod as g  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_AEWS_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "AEWS"))
rgp.OUT = OUT
NAME = "ACO_AEWS"
g.BODY_DY = 0.0

TOP, SB_H = g.TOP, g.SB_H
Z_TOP = TOP - SB_H        # 몸통 윗면
KIND_PLAIN, KIND_DARK = g.KIND_PLAIN, g.KIND_DARK
KIND_GLOW = 5
g.PATCH[KIND_GLOW] = (2.0, 1.75)

# 단면 자리(y, 폭, 높이, 윗면 내림) — 무장 포드 STATIONS를 줄인 것
STATIONS = [
    (-1.05, 0.05, 0.03, 0.16),
    (-0.80, 0.32, 0.27, 0.045),
    (-0.60, 0.42, 0.36, 0.0),
    (1.50, 0.42, 0.36, 0.0),
    (1.70, 0.31, 0.26, 0.045),
    (1.95, 0.05, 0.03, 0.16),
]
FULL = STATIONS[2]
ARRAYS = ((-0.42, 0.42), (0.58, 1.34))    # 배열 창 앞뒤(좌우 경사면마다 둘)
ARRAY_F = (0.16, 0.92)                    # 창: 경사면 어깨(0) → 아랫면(1) 사이
GLOW_F = (0.05, 0.11)                     # 빛 띠: 창 위
FINS = (1.18, -0.28)                      # 아랫면 블레이드 안테나 뿌리 앞끝 y
TOOTH = 0.05                              # 창 앞뒤 톱니(텍스처)

ATLAS_W, ATLAS_H = 4.0, 2.0
TEX_W, TEX_H = 2048, 1024
U0, V0 = 0.05, 0.05


def section(y, w, h, drop):
    """윗면 ─ 어깨 ─ 아랫면의 육각 단면 + 아랫면 가운데(이음). 아랫면 가운데에서 오른쪽 → 위 → 왼쪽 → 다시 아랫면 가운데."""
    zt = Z_TOP - drop
    zs, zb = zt - h * 0.42, zt - h
    return [(0.0, y, zb), (w * 0.27, y, zb), (w * 0.5, y, zs), (w * 0.33, y, zt),
            (-w * 0.33, y, zt), (-w * 0.5, y, zs), (-w * 0.27, y, zb), (0.0, y, zb)]


def perim():
    pts = section(*FULL)
    v = [0.0]
    for a, b in zip(pts, pts[1:]):
        v.append(v[-1] + math.dist(a, b))
    return v


PER = perim()


def centre(st):
    y, w, h, drop = st
    zt = Z_TOP - drop
    return (0.0, y, zt - h * 0.5)


def uv(y, v):
    # u는 기수 → 꼬리로 는다(2026-12-10: 꼬리 → 기수로 늘면 Unity에서 옆면 글자가 거울상 — 파일런 로컬 +x가 기체 왼쪽)
    return (U0 + (STATIONS[-1][0] - y), V0 + v)


def facet_pt(side, f, y, off=0.0):
    """어깨 아래 경사면(side = +1 오른쪽, -1 왼쪽) 위 점: f = 0 어깨, 1 아랫면 모서리. off = 바깥으로 띄움."""
    pts = section(*FULL)
    s_, b_ = (pts[2], pts[1]) if side > 0 else (pts[5], pts[6])
    x = s_[0] + (b_[0] - s_[0]) * f
    z = s_[2] + (b_[2] - s_[2]) * f
    dx, dz = b_[0] - s_[0], b_[2] - s_[2]
    l = math.hypot(dx, dz)
    nx, nz = dz / l, -dx / l
    if nx * side < 0:
        nx, nz = -nx, -nz
    return (x + nx * off, y, z + nz * off)


def build_body():
    m = g.Mesh(NAME)
    rings = [section(*st) for st in STATIONS]
    for i in range(len(STATIONS) - 1):
        c = centre(((STATIONS[i][0] + STATIONS[i + 1][0]) / 2,) + tuple((STATIONS[i][k] + STATIONS[i + 1][k]) / 2 for k in (1, 2, 3)))
        for j in range(len(PER) - 1):
            q = [rings[i][j], rings[i][j + 1], rings[i + 1][j + 1], rings[i + 1][j]]
            uvs = [uv(STATIONS[i][0], PER[j]), uv(STATIONS[i][0], PER[j + 1]), uv(STATIONS[i + 1][0], PER[j + 1]), uv(STATIONS[i + 1][0], PER[j])]
            mid = [sum(p[k] for p in q) / 4 for k in range(3)]
            pts, uvv = g.oriented(q, (mid[0] * 4, mid[1], c[2] + (mid[2] - c[2]) * 4), uvs)
            m.face(pts, uvv)
    for ring, st, s in ((rings[0], STATIONS[0], -1), (rings[-1], STATIONS[-1], 1)):
        m.facing(ring[0:7], (0.0, st[0] + s, centre(st)[2]), KIND_DARK if s > 0 else KIND_PLAIN)

    # 아랫면 블레이드 안테나: 뒤로 젖힌 얇은 판
    zb = section(*FULL)[0][2]
    for y0 in FINS:
        prof = [(y0, zb + 0.01), (y0 - 0.15, zb + 0.01), (y0 - 0.19, zb - 0.10), (y0 - 0.11, zb - 0.10)]
        t = 0.006
        A = [(-t, y, z) for y, z in prof]
        B = [(t, y, z) for y, z in prof]
        polys = [A, B] + [[A[k], A[(k + 1) % 4], B[(k + 1) % 4], B[k]] for k in range(4)]
        m.solid(polys, KIND_PLAIN)

    # 걸이 받침 · 걸이(GPOD와 같은 자리 · 모양)
    m.group = g.MOUNT
    m.box((0, (g.SB_Y[0] + g.SB_Y[1]) / 2, TOP - SB_H / 2 - 0.004), (g.SB_W, g.SB_Y[1] - g.SB_Y[0], SB_H + 0.008))
    for y in g.LUGS:
        m.box((0, y, TOP + 0.006), (0.075, 0.14, 0.02))
        cz = TOP + 0.026
        steps = 9
        L = lambda r, k, x: (x, y + r * math.cos(math.radians(-20 + k * 220 / steps)), cz + r * math.sin(math.radians(-20 + k * 220 / steps)))
        mid = lambda k: L(0.039, k, 0.0)
        for k in range(steps):
            c = mid(k + 0.5)
            m.facing([L(0.049, k, -0.016), L(0.049, k + 1, -0.016), L(0.049, k + 1, 0.016), L(0.049, k, 0.016)],
                     (0.0, y + (c[1] - y) * 3, cz + (c[2] - cz) * 3), KIND_PLAIN, True)
            m.facing([L(0.029, k, -0.016), L(0.029, k + 1, -0.016), L(0.029, k + 1, 0.016), L(0.029, k, 0.016)], (0.0, y, cz), KIND_PLAIN, True)
            for x in (-0.016, 0.016):
                m.facing([L(0.029, k, x), L(0.049, k, x), L(0.049, k + 1, x), L(0.029, k + 1, x)], (x * 4, c[1], c[2]), KIND_PLAIN)
        for k, kn in ((0, 1), (steps, steps - 1)):
            here, nb = mid(k), mid(kn)
            m.facing([L(0.029, k, -0.016), L(0.049, k, -0.016), L(0.049, k, 0.016), L(0.029, k, 0.016)],
                     tuple(2 * here[i] - nb[i] for i in range(3)), KIND_PLAIN)
    m.group = 0
    return m.finish()


def build_glow():
    """켜져 있을 때 빛나는 띠: 경사면 배열 창 위(좌우 앞뒤 넷). 경사면에서 3mm 솟은 얇은 판(아랫면은 몸통 속 1mm)."""
    m = g.Mesh(NAME + "_Glow")
    f0, f1 = GLOW_F
    for side in (1, -1):
        for y0, y1 in ARRAYS:
            lo = [facet_pt(side, f, y, -0.001) for f, y in ((f0, y0), (f1, y0), (f1, y1), (f0, y1))]
            hi = [facet_pt(side, f, y, 0.003) for f, y in ((f0, y0), (f1, y0), (f1, y1), (f0, y1))]
            polys = [lo, hi] + [[lo[k], lo[(k + 1) % 4], hi[(k + 1) % 4], hi[k]] for k in range(4)]
            m.solid(polys, KIND_GLOW)
    return m.finish()


# ───────────── 텍스처 ─────────────

INK, LINE, RED, YELLOW, PAINT = rgp.INK, rgp.LINE, rgp.RED, rgp.YELLOW, rgp.PAINT
ARRAY_COL = (0.43, 0.455, 0.465)
RADOME = (0.25, 0.27, 0.27)


def fv(side, f):
    """경사면 f 자리의 v."""
    if side > 0:
        return V0 + PER[2] - (PER[2] - PER[1]) * f
    return V0 + PER[5] + (PER[6] - PER[5]) * f


def draw(pen):
    u = lambda y: uv(y, 0)[0]
    vlen = PER[-1]
    vmid = V0 + vlen / 2
    # 앞 끝 레이돔(앞 경사 전체)
    pen.rect(abs(u(STATIONS[-1][0]) - u(STATIONS[3][0])) + 0.02, vlen, (u(STATIONS[3][0]) + u(STATIONS[-1][0])) / 2 + 0.01, vmid, RADOME)
    # 이음선 · 리벳
    for y in (STATIONS[1][0], STATIONS[2][0], 0.50, STATIONS[3][0]):
        pen.rect(0.004, vlen, u(y), vmid, LINE)
        for i in range(int(vlen / rgp.RIVET_STEP)):
            pen.rect(0.007, 0.007, u(y) - 0.018, V0 + 0.02 + i * rgp.RIVET_STEP, LINE)
    # 배열 창: 앞뒤 가장자리가 톱니(무장 포드 도어처럼)
    for side in (1, -1):
        va, vb = fv(side, ARRAY_F[0]), fv(side, ARRAY_F[1])
        vlo, vhi = min(va, vb), max(va, vb)
        for y0, y1 in ARRAYS:
            n = max(2, int(round((vhi - vlo) / (TOOTH * 2))))
            step = (vhi - vlo) / n
            front, rear = [], []
            for k in range(n * 2 + 1):
                v = vlo + step / 2 * k
                d = TOOTH * (0.5 if k % 2 else 0.0)
                front.append((u(y1) - d, v))
                rear.append((u(y0) + TOOTH * 0.5 - d, v))
            poly = rear + list(reversed(front))
            uc, vc = (u(y0) + u(y1)) / 2, (vlo + vhi) / 2
            pen.poly([(x - uc, v - vc) for x, v in poly], uc, vc, LINE)
            inner = [(x + (0.006 if x < uc else -0.006), v + (0.006 if v < vc else -0.006)) for x, v in poly]
            pen.poly([(x - uc, v - vc) for x, v in inner], uc, vc, ARRAY_COL)
            for i in range(1, 10):
                pen.rect(0.002, vhi - vlo - 0.03, min(u(y0), u(y1)) + 0.02 + (abs(u(y1) - u(y0)) - 0.04) * i / 10, vc, (0.39, 0.41, 0.42))

    def side_text(side):
        rot = 0.0 if side > 0 else math.pi
        s = 1 if side > 0 else -1
        vc = V0 + ((PER[2] + PER[3]) / 2 if side > 0 else (PER[4] + PER[5]) / 2)
        pen.text("AEWS", u(0.05), vc + s * 0.03, 0.07, INK, 1.1, rot)
        pen.text("ADV ELECTRONIC WARFARE SUITE", u(0.05), vc - s * 0.025, 0.016, INK, 1.05, rot)
        pen.rect(0.17, 0.04, u(1.05), vc, YELLOW)
        pen.text("RF HAZARD", u(1.05), vc + s * 0.007, 0.016, INK, 1.1, rot)
        pen.text("KEEP 3 M CLEAR", u(1.05), vc - s * 0.009, 0.009, INK, 1.05, rot)
        cu = u(-0.45)
        pen.rect(0.15, 0.055, cu, vc, INK)
        pen.rect(0.144, 0.049, cu, vc, PAINT)
        for k, line in enumerate(("POD  AEWS-4", "SER  1209-E", "WT  340 KG")):
            pen.text(line, cu - 0.01, vc + s * (0.016 - k * 0.016), 0.009, INK, 1.0, rot)
        pen.text("RADOME", u(1.72), vc + s * 0.005, 0.016, (0.75, 0.77, 0.77), 1.05, rot)
        pen.text("NO PAINT", u(1.72), vc - s * 0.014, 0.010, (0.75, 0.77, 0.77), 1.05, rot)
    side_text(1)
    side_text(-1)
    # 윗면 · 아랫면
    vt = V0 + (PER[3] + PER[4]) / 2
    pen.poly([(0.05, -0.02), (-0.02, -0.02), (-0.02, -0.045), (-0.07, 0.0), (-0.02, 0.045), (-0.02, 0.02), (0.05, 0.02)], u(1.25), vt, INK)   # 기수(−u) 쪽
    pen.text("FWD", u(1.10), vt, 0.03, INK)
    pen.text("NO STEP", u(-0.35), vt, 0.022, RED, 1.05)
    for vb in (V0 + 0.04, V0 + vlen - 0.04):
        pen.text("ANT", u(0.30), vb, 0.016, INK)
    # 꼬리 냉각 배기 루버
    for k in range(5):
        for side in (1, -1):
            v = V0 + (PER[2] + PER[3]) / 2 if side > 0 else V0 + (PER[4] + PER[5]) / 2
            pen.rect(0.012, 0.07, u(-0.74 + k * 0.022), v, (0.1, 0.105, 0.11))


def make_texture():
    import numpy as np
    rgp.TEX_W, rgp.TEX_H = TEX_W, TEX_H
    rgp.ATLAS_W, rgp.ATLAS_H = ATLAS_W, ATLAS_H
    rgp.STRIPS = {}
    base = np.array(PAINT, dtype=np.float32)
    img = np.tile(base[None, None, :], (TEX_H, TEX_W, 1))
    img *= 1 + ((rgp.noise(TEX_W, 36, 31) - 0.5) * 0.1)[:TEX_H, :, None] + ((rgp.noise(TEX_W, 160, 33) - 0.5) * 0.04)[:TEX_H, :, None]

    def patch(uv_, col, r=0.1):
        x0, x1 = int((uv_[0] - r) / ATLAS_W * TEX_W), int((uv_[0] + r) / ATLAS_W * TEX_W)
        y0, y1 = int((uv_[1] - r) / ATLAS_H * TEX_H), int((uv_[1] + r) / ATLAS_H * TEX_H)
        img[y0:y1, x0:x1] = col
    patch(g.PLAIN, PAINT)
    patch(g.DARK, RADOME)
    patch(g.PATCH[KIND_GLOW], (0.55, 0.9, 1.0))
    page = rgp.render_page(draw)
    alpha = page[..., 3:4] * 0.92
    img = img * (1 - alpha) + page[..., :3] * alpha
    out = np.ones((TEX_H, TEX_W, 4), dtype=np.float32)
    out[..., :3] = np.clip(img, 0, 1)
    im = bpy.data.images.new(NAME + "_Albedo", TEX_W, TEX_H, alpha=False)
    im.pixels.foreach_set(out.ravel())
    path = os.path.join(OUT, NAME + "_Albedo.png")
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    return path


def preview(folder, objs, tex):
    import mathutils
    os.makedirs(folder, exist_ok=True)
    scene = bpy.context.scene
    mat = bpy.data.materials.new("body")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    img = nt.nodes.new('ShaderNodeTexImage')
    img.image = bpy.data.images.load(tex)
    nt.links.new(img.outputs['Color'], bsdf.inputs['Base Color'])
    glow = bpy.data.materials.new("glow")
    glow.diffuse_color = (0.55, 0.9, 1.0, 1.0)
    M = mathutils.Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
    root = bpy.data.objects.new("root", None)
    scene.collection.objects.link(root)
    root.matrix_world = M
    for o in objs:
        o.parent = root
        o.data.materials.clear()
        o.data.materials.append(glow if o.name.endswith("_Glow") else mat)
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'TEXTURE'
    scene.display.shading.show_cavity = True
    scene.display.shading.show_backface_culling = True
    scene.display.render_aa = '16'
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.world = bpy.data.worlds.new("w")
    scene.world.color = (0.42, 0.45, 0.5)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 45
    shots = {
        "front_left_low": ((-2.4, 3.6, -1.3), (0.0, 0.45, -0.62)),
        "side_right": ((4.6, 0.45, -0.7), (0.0, 0.45, -0.62)),
        "side_left": ((-4.6, 0.45, -0.7), (0.0, 0.45, -0.62)),
        "rear_low": ((2.2, -3.2, -2.0), (0.0, 0.2, -0.7)),
        "front": ((0.9, 4.6, -0.55), (0.0, 1.2, -0.72)),
        "front_high": ((2.2, 3.2, 0.9), (0.0, 0.6, -0.7)),
    }
    for name, (pos, at) in shots.items():
        cam.location = pos
        d = mathutils.Vector(at) - mathutils.Vector(pos)
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(folder, "aews_" + name + ".png")
        bpy.ops.render.render(write_still=True)
        print("PREVIEW", scene.render.filepath)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex = make_texture()
    objs = [build_body(), build_glow()]
    for o in objs:
        for loop_uv in o.data.uv_layers[0].data:
            loop_uv.uv = (loop_uv.uv[0] / ATLAS_W, loop_uv.uv[1] / ATLAS_H)
    print("AEWS TRIS", g.tris(objs), [(o.name, g.tris([o])) for o in objs])
    for o in objs:
        g.check_normals(o)
    rgp.write_fbx(os.path.join(OUT, NAME + ".fbx"), objs)
    print("BOTTOM z %.3f" % (section(*FULL)[0][2]))
    if argv:
        preview(argv[0], objs, tex)
    print("DONE")
