# -*- coding: utf-8 -*-
"""자판기 음료 캔(6-452 · 6-454). 330ml 캔 하나(지름 6.6cm, 높이 12.2cm)와 다 마신 뒤의 찌그러진 캔, 상품 3종 도색 텍스처, 화면용 캔 아이콘.
실행: blender --background --factory-startup --python Tools/aco_drink_can.py
좌표: Unity 로컬 그대로. +y 위(캔 축), 원점은 바닥 가운데, 단위 m.
UV: 둘레를 가로(텍스처 한 변 = ATLAS m), 옆선 길이를 세로(바닥 → 뚜껑 테)로 편다. 도색은 옆면 전체(아래 경사 ~ 목) — 바닥 · 위 테두리 · 뚜껑은 은색 금속.
뚜껑(6-454): 마시는 구멍이 실제로 뚫려 있고(안은 어두운 통), 따는 고리(Tab)와 구멍 덮개(Mouth)는 따로 움직이는 메시다.
  - Tab: 피벗 = 리벳(0, TAB_Y, 0). 고리 끝이 -z, 코가 +z. Unity에서 x축으로 +각도 돌리면 고리 끝이 들리고 코가 덮개를 누른다.
  - Mouth: 피벗 = 경첩(0, LID_Y, HINGE_Z). 덮개는 +z로 뻗는다. x축 +각도로 캔 안으로 꺾여 들어간다.
찌그러진 캔: 몸통을 잘게 나눠(링 BODY_RINGS개) 손으로 쥐어 누른 것처럼 — 아코디언 주름(다이아몬드 좌굴) · 가운데 옆으로 눌림 · 위가 기울고 · 잔주름. 고리 · 덮개는 딴 자세로 붙여 같이 찌그러뜨린다.
상품: 0 ACO LAGER(맥주, 남색 · 금색), 1 AFTERBURNER(에너지 드링크, 검정 → 주황 불꽃), 2 ICE COLD(탄산음료, 청록). 모두 가공의 상표다.
결과(Models/Drinks): ACO_DrinkCan.fbx(메시 ACO_DrinkCan · ACO_DrinkCan_Tab · ACO_DrinkCan_Mouth · ACO_DrinkCan_Crushed), ACO_DrinkCan_{0,1,2}_Albedo.png, ACO_DrinkIcon_{0,1,2}.png.
미리보기: ACO_DRINK_PREVIEW=폴더 를 주면 닫힘 · 따는 중 · 딴 뒤 · 찌그러짐 렌더를 그 폴더에 쓴다."""
import math
import os
import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_DRINK_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "Drinks"))
PREVIEW = os.environ.get("ACO_DRINK_PREVIEW", "")
NAME = "ACO_DrinkCan"
FONT = "C:/Windows/Fonts/arialbd.ttf"
FONT_BLACK = "C:/Windows/Fonts/ariblk.ttf"
TEX = 1024
ATLAS = 0.22        # 텍스처 한 변(m)
N = 40              # 둘레 칸 수
R = 0.033           # 몸통 반지름
CIRC = math.tau * R
U0 = 0.004          # 둘레 시작(가로)
V0 = 0.004          # 옆선 시작(세로)
BODY = (0.013, 0.104)   # 곧은 몸통(높이 y) — 글자 · 무늬는 여기에
BODY_RINGS = 30         # 찌그러진 캔의 몸통 나눔
# 옆선(y, 반지름): 오목한 바닥 가운데 → 바닥 테 → 아래 경사 → 몸통 → 어깨 → 목 → 위 테두리 → 뚜껑 가장자리(뚜껑 판은 따로)
PROFILE = (
    (0.010, 0.0),
    (0.009, 0.012),
    (0.004, 0.021),
    (0.000, 0.0245),
    (0.000, 0.0262),
    (0.004, 0.0295),
    (0.010, 0.0322),
    (0.013, R),
    (0.104, R),
    (0.110, 0.0318),
    (0.116, 0.0284),
    (0.1185, 0.0276),
    (0.1210, 0.0283),
    (0.1222, 0.0280),
    (0.1218, 0.0266),
    (0.1194, 0.0260),
)
PAINT = (5, 11)          # 도색: PROFILE 5번(아래 경사 시작) ~ 11번(목 끝, 위 테두리 시작)
LID_Y = 0.1194           # 뚜껑 판 높이
LID_R = 0.0260
WELL_Y = 0.1140          # 구멍 아래 어두운 통 바닥
TAB_Y = LID_Y + 0.0003   # 고리 피벗(리벳) 높이
HINGE_Z = 0.0050         # 덮개 경첩
MOUTH_TIP = 0.0200       # 덮개 바깥 끝(z)
SCORE = 0.0004           # 구멍이 덮개보다 이만큼 크다(어두운 금 = 따는 선)
METAL = (0.205, 0.185)   # 은색 한 점(UV, m)
DARK = (0.205, 0.207)    # 어두운 한 점(캔 안)
TAB_UV = (0.190, 0.196)  # 고리: 뚜껑보다 밝은 금속(뚜껑 위에서 구분되게)
OPEN_TAB = 10.0          # 딴 뒤 고리 각도(도)
OPEN_MOUTH = 85.0        # 딴 뒤 덮개 각도(도)


def to_blender(p):
    return (-p[0], -p[2], p[1])


def from_blender(v):
    return (-v[0], v[2], -v[1])


def ring(y, r, n=N):
    """둘레 점(Unity): 각도 0이 +z, 늘수록 -x(밖에서 보면 오른쪽) — 글자가 거울처럼 뒤집히지 않는다."""
    return [(-r * math.sin(k * math.tau / n), y, r * math.cos(k * math.tau / n)) for k in range(n)]


def profile_lengths():
    out = [0.0]
    for (y0, r0), (y1, r1) in zip(PROFILE, PROFILE[1:]):
        out.append(out[-1] + math.hypot(y1 - y0, r1 - r0))
    return out


LENGTHS = profile_lengths()


def profile_v(y):
    """옆선에서 높이 y(곧은 몸통 안)의 세로 좌표."""
    for i, ((y0, r0), (y1, r1)) in enumerate(zip(PROFILE, PROFILE[1:])):
        if y1 > y0 and y0 <= y <= y1 and abs(r1 - r0) < 1e-9:
            return V0 + LENGTHS[i] + (LENGTHS[i + 1] - LENGTHS[i]) * (y - y0) / (y1 - y0)
    return V0 + LENGTHS[-1]


def set_uv(bm, faces, uvpt):
    uv = bm.loops.layers.uv.verify()
    for f in faces:
        for loop in f.loops:
            loop[uv].uv = (uvpt[0] / ATLAS, uvpt[1] / ATLAS)


def teardrop(grow=0.0, n=28):
    """덮개 윤곽(Unity x, z): 경첩(HINGE_Z) 쪽이 좁고 가장자리 쪽이 넓은 물방울."""
    zc = (HINGE_Z + MOUTH_TIP) / 2
    hl = (MOUTH_TIP - HINGE_Z) / 2 + grow
    pts = []
    for k in range(n):
        t = k * math.tau / n
        z = zc + hl * math.cos(t)
        f = (z - (HINGE_Z - grow)) / (MOUTH_TIP - HINGE_Z + 2 * grow)
        w = 0.0040 + (0.0068 - 0.0040) * max(0.0, min(1.0, f)) ** 0.7 + grow
        pts.append((w * math.sin(t), z))
    return pts


def tab_outline():
    """고리 윤곽(Unity x, z — 리벳 기준)과 손가락 구멍."""
    outer = []
    # 코(+z): 둥근 끝, 몸통, 고리 끝(-z): 넓고 둥근 끝
    for k in range(13):
        t = math.pi * k / 12
        outer.append((0.0040 * math.cos(t), 0.0060 + 0.0028 * math.sin(t)))
    for k in range(13):
        t = math.pi + math.pi * k / 12
        outer.append((0.0064 * math.cos(t), -0.0112 + 0.0058 * math.sin(t)))
    hole = []
    for k in range(16):
        t = -k * math.tau / 16
        hole.append((0.0040 * math.cos(t), -0.0110 + 0.0034 * math.sin(t)))
    return outer, hole


def plate(bm, outer, hole, y, thick, at=(0.0, 0.0, 0.0)):
    """윤곽(+구멍) 판: 위 · 아래 면 + 옆면. 점은 Unity (x, z), 높이 y. at = 더할 자리(Unity)."""
    def vert(x, z, yy):
        return bm.verts.new(to_blender((x + at[0], yy + at[1], z + at[2])))
    loops = [outer] + ([hole] if hole else [])
    tops, bots = [], []
    for pts in loops:
        tops.append([vert(x, z, y + thick) for x, z in pts])
        bots.append([vert(x, z, y) for x, z in pts])
    edges = []
    for vs in tops:
        edges += [bm.edges.new((vs[k], vs[(k + 1) % len(vs)])) for k in range(len(vs))]
    top_faces = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges)["geom"]
    edges = []
    for vs in bots:
        edges += [bm.edges.new((vs[k], vs[(k + 1) % len(vs)])) for k in range(len(vs))]
    bot_faces = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges)["geom"]
    faces = [f for f in top_faces + bot_faces if isinstance(f, bmesh.types.BMFace)]
    for t, b in zip(tops, bots):
        for k in range(len(t)):
            j = (k + 1) % len(t)
            faces.append(bm.faces.new((t[k], b[k], b[j], t[j])))
    return faces


def lathe(bm, body_rings):
    """옆선을 돌린 몸통(UV 포함). body_rings > 1이면 곧은 몸통을 그만큼 나눈다."""
    uv = bm.loops.layers.uv.verify()
    prof = []
    for i, (y, r) in enumerate(PROFILE):
        prof.append((y, r, V0 + LENGTHS[i]))
        if i + 1 < len(PROFILE) and (y, r) == (BODY[0], R) and body_rings > 1:
            y1 = PROFILE[i + 1][0]
            for k in range(1, body_rings):
                yy = y + (y1 - y) * k / body_rings
                prof.append((yy, R, V0 + LENGTHS[i] + (LENGTHS[i + 1] - LENGTHS[i]) * k / body_rings))
    rings = []
    for y, r, v in prof:
        if r <= 0.0:
            vv = bm.verts.new(to_blender((0.0, y, 0.0)))
            rings.append(([vv] * (N + 1), v))
        else:
            vs = [bm.verts.new(to_blender(p)) for p in ring(y, r)]
            rings.append((vs + [vs[0]], v))
    faces = []
    for i in range(len(rings) - 1):
        (a, va), (b, vb) = rings[i], rings[i + 1]
        for k in range(N):
            quad = []
            for v_ in (a[k], a[k + 1], b[k + 1], b[k]):
                if v_ not in quad:
                    quad.append(v_)
            if len(quad) < 3:
                continue
            f = bm.faces.new(quad)
            f.smooth = True
            table = {a[k]: (k, va), a[k + 1]: (k + 1, va), b[k + 1]: (k + 1, vb), b[k]: (k, vb)}
            for loop in f.loops:
                col, v = table[loop.vert]
                loop[uv].uv = ((U0 + CIRC * col / N) / ATLAS, v / ATLAS)
            faces.append(f)
    return rings[-1][0][:N]


def lid(bm, rim):
    """뚜껑 판(구멍 뚫림) · 리벳 · 구멍 아래 어두운 통."""
    hole = teardrop(SCORE)
    hv = [bm.verts.new(to_blender((x, LID_Y, z))) for x, z in hole]
    edges = [bm.edges.get((rim[k], rim[(k + 1) % len(rim)])) or bm.edges.new((rim[k], rim[(k + 1) % len(rim)])) for k in range(len(rim))]
    edges += [bm.edges.new((hv[k], hv[(k + 1) % len(hv)])) for k in range(len(hv))]
    geom = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges)["geom"]
    lid_faces = [f for f in geom if isinstance(f, bmesh.types.BMFace)]
    for f in lid_faces:
        f.smooth = False
    set_uv(bm, lid_faces, METAL)
    # 리벳: 납작한 원기둥
    rv = plate(bm, [(0.0021 * math.cos(t), 0.0021 * math.sin(t)) for t in [k * math.tau / 12 for k in range(12)]], None, LID_Y, 0.0005)
    set_uv(bm, rv, METAL)
    # 어두운 통: 구멍 둘레를 따라 내려가는 벽 + 바닥(안쪽을 본다)
    lo = [bm.verts.new(to_blender((x * 1.15, WELL_Y, z if z < 0.012 else 0.012 + (z - 0.012) * 1.15))) for x, z in hole]
    well = []
    for k in range(len(hv)):
        j = (k + 1) % len(hv)
        well.append(bm.faces.new((hv[k], hv[j], lo[j], lo[k])))
    well.append(bm.faces.new(lo))
    set_uv(bm, well, DARK)
    return lid_faces + rv + well


def build_tab(bm, at=(0.0, 0.0, 0.0)):
    outer, hole = tab_outline()
    faces = plate(bm, outer, hole, 0.0, 0.0006, at)
    set_uv(bm, faces, TAB_UV)
    return faces


def build_mouth(bm, at=(0.0, 0.0, 0.0)):
    pts = [(x, z - HINGE_Z) for x, z in teardrop(0.0)]
    faces = plate(bm, pts, None, -0.0003, 0.0003, at)
    set_uv(bm, faces, METAL)
    return faces


def finish(bm, name):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    return me


def build_body(name, body_rings=1):
    bm = bmesh.new()
    rim = lathe(bm, body_rings)
    lid(bm, rim)
    return finish(bm, name)


def build_part(name, fn):
    bm = bmesh.new()
    fn(bm)
    return finish(bm, name)


def rotate_x(me, deg, pivot):
    """Unity x축 +deg 회전(Quaternion.Euler(deg, 0, 0)과 같은 방향) 뒤 pivot(Unity)으로 옮김."""
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    for v in me.vertices:
        x, y, z = from_blender(v.co)
        y, z = y * c - z * s, y * s + z * c
        v.co = to_blender((x + pivot[0], y + pivot[1], z + pivot[2]))


def merge(name, meshes):
    bm = bmesh.new()
    for me in meshes:
        bm.from_mesh(me)
    return finish(bm, name)


def hash01(a, b):
    return (math.sin(a * 127.1 + b * 311.7) * 43758.5453) % 1.0


def crush(me):
    """손으로 쥐어 누른 빈 캔: 몸통이 위아래로 약 55%로 줄며 아코디언 주름(다이아몬드 좌굴)이 생기고, 가운데가 한쪽으로 납작하게 눌리고,
    위가 기울어 비틀린다. 바닥 · 어깨 위는 형태를 거의 유지(따로 내려오고 기운다). UV는 그대로."""
    H0, H1 = BODY
    squash = 0.55
    top_drop = (H1 - H0) * (1 - squash)
    tilt = math.radians(9.0)
    for v in me.vertices:
        x, y, z = from_blender(v.co)
        r = math.hypot(x, z)
        a = math.atan2(-x, z)
        if y <= H0:
            nx, ny, nz = x, y, z
        elif y >= H1:
            nx, ny, nz = x, y - top_drop, z
        else:
            t = (y - H0) / (H1 - H0)
            env = math.sin(t * math.pi)                      # 몸통 가운데가 가장 크게
            # 아코디언 주름 4줄: 줄마다 둘레 5마디 다이아몬드(위아래 줄이 엇갈림)
            folds = 4.0
            band = t * folds
            phase = math.pi * math.floor(band)
            dia = math.cos(5 * a + phase + 0.6 * math.sin(band * 2.1))
            crease = math.sin(band * math.pi)                # 줄 가운데에서 가장 깊다
            dent = (0.0034 * max(dia, -0.35) * crease + 0.0016 * crease) * (0.55 + 0.45 * env)
            # 잔주름(고른 무작위)
            dent += 0.0007 * (hash01(round(a, 3), round(t, 3)) - 0.5) * env
            rr = max(r - dent, 0.004)
            nx, nz = -rr * math.sin(a), rr * math.cos(a)
            # 가운데를 옆(x)으로 눌러 납작하게, 앞뒤(z)는 조금 퍼짐
            nx *= 1.0 - 0.42 * env
            nz *= 1.0 + 0.10 * env
            # 높이: 주름마다 접혀 들어가며 줄어든다
            ny = H0 + (y - H0) * squash + 0.0018 * math.sin(band * math.tau) * env * dia
        # 위로 갈수록 기울고(x 쪽으로) 조금 비튼다
        if y > H0:
            k = min((y - H0) / (H1 - H0), 1.0)
            ang = tilt * k
            yy = ny - H0
            nx, ny = nx * math.cos(ang) - yy * math.sin(ang), H0 + nx * math.sin(ang) + yy * math.cos(ang)
            tw = math.radians(14.0) * k
            nx, nz = nx * math.cos(tw) - nz * math.sin(tw), nx * math.sin(tw) + nz * math.cos(tw)
        v.co = to_blender((nx, ny, nz))


def noise(size, cells, seed):
    rng = np.random.RandomState(seed)
    g = rng.rand(cells + 1, cells + 1)
    g[-1, :] = g[0, :]
    g[:, -1] = g[:, 0]
    t = (np.arange(size) + 0.5) / size * cells
    i = t.astype(int)
    f = t - i
    f = f * f * (3 - 2 * f)
    a, b = g[i][:, i], g[i + 1][:, i]
    c, d = g[i][:, i + 1], g[i + 1][:, i + 1]
    fy, fx = f[:, None], f[None, :]
    return (a * (1 - fy) + b * fy) * (1 - fx) + (c * (1 - fy) + d * fy) * fx


def page_scene(name):
    page = bpy.data.scenes.new(name)
    page.render.engine = 'BLENDER_WORKBENCH'
    page.display.shading.light = 'FLAT'
    page.display.shading.color_type = 'MATERIAL'
    page.display.shading.show_shadows = False
    page.display.render_aa = '32'
    page.render.film_transparent = True
    page.render.resolution_x = TEX
    page.render.resolution_y = TEX
    page.render.image_settings.file_format = 'PNG'
    page.render.image_settings.color_mode = 'RGBA'
    page.view_settings.view_transform = 'Standard'
    cam = bpy.data.objects.new("pcam", bpy.data.cameras.new("pcam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = ATLAS
    cam.location = (ATLAS / 2, ATLAS / 2, 5)
    page.collection.objects.link(cam)
    page.camera = cam
    return page


def render_page(kind):
    """라벨 글자 · 도형(투명 바탕). 같은 무늬를 둘레 앞 · 뒤 두 번 찍는다."""
    page = page_scene("page%d" % kind)
    fonts = {"b": bpy.data.fonts.load(FONT), "k": bpy.data.fonts.load(FONT_BLACK)}
    mats = {}
    depth = [0.0]

    def place(o, u, v, col, rot=0.0, sx=1.0):
        depth[0] += 0.0002
        o.location = (u, v, depth[0])
        o.rotation_euler = (0.0, 0.0, rot)
        o.scale = (sx, 1.0, 1.0)
        if col not in mats:
            m = bpy.data.materials.new("m")
            m.diffuse_color = tuple(c ** 2.2 for c in col) + (1,)
            mats[col] = m
        o.data.materials.append(mats[col])
        page.collection.objects.link(o)

    def text(body, u, v, size, col, spacing=1.0, font="b", rot=0.0, sx=1.0):
        c = bpy.data.curves.new("t", 'FONT')
        c.body = body
        c.font = fonts[font]
        c.size = size
        c.align_x = 'CENTER'
        c.align_y = 'CENTER'
        c.space_character = spacing
        place(bpy.data.objects.new("t", c), u, v, col, rot, sx)

    def poly(points, u, v, col, rot=0.0):
        bm = bmesh.new()
        bm.faces.new([bm.verts.new((x, y, 0)) for x, y in points])
        me = bpy.data.meshes.new("p")
        bm.to_mesh(me)
        bm.free()
        place(bpy.data.objects.new("p", me), u, v, col, rot)

    def rect(w, h, u, v, col):
        poly([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], u, v, col)

    def star(cx, cy, Rr, rr, col, n=5):
        pts = []
        for k in range(n * 2):
            t = math.radians(90 + k * 180.0 / n)
            q = Rr if k % 2 == 0 else rr
            pts.append((math.cos(t) * q, math.sin(t) * q))
        poly(pts, cx, cy, col)

    vb, vt = profile_v(BODY[0]), profile_v(BODY[1])
    vm = (vb + vt) / 2
    WHITE = (0.97, 0.97, 0.95)
    GOLD = (0.93, 0.74, 0.27)
    for q in (0.25, 0.75):
        u = U0 + CIRC * q
        if kind == 0:
            # ACO LAGER: 금 테 사이 남색, 위에 날개 달린 별, 가운데 큰 ACO, 아래 LAGER
            star(u, vm + 0.026, 0.0062, 0.0026, GOLD)
            for sd in (-1, 1):
                poly([(0.0, 0.0), (0.018 * sd, 0.004), (0.022 * sd, 0.0015), (0.016 * sd, -0.0015), (0.0, -0.002)], u + 0.007 * sd, vm + 0.025, GOLD)
            text("ACO", u, vm + 0.006, 0.026, GOLD, 1.0, "k")
            rect(0.072, 0.0012, u, vm - 0.0105, GOLD)
            text("LAGER", u, vm - 0.0175, 0.0115, WHITE, 1.25, "b")
            text("PREMIUM  •  BREWED FOR PILOTS", u, vm - 0.0285, 0.0042, (0.75, 0.8, 0.95), 1.05)
            text("330 ml   5.0% ALC.", u, vb + 0.0055, 0.0036, (0.75, 0.8, 0.95), 1.05)
            text("SINCE 2026", u, vt - 0.0055, 0.0036, GOLD, 1.2)
        elif kind == 1:
            # AFTERBURNER: 번개, 기울인 큰 글자, 주황 부제
            poly([(0.002, 0.012), (-0.006, -0.001), (-0.0005, -0.001), (-0.003, -0.012), (0.006, 0.002), (0.0005, 0.002)], u, vm + 0.026, (1.0, 0.85, 0.2))
            text("AFTER", u, vm + 0.0095, 0.0155, WHITE, 1.0, "k", 0.0, 1.0)
            text("BURNER", u, vm - 0.0055, 0.0155, WHITE, 1.0, "k", 0.0, 1.0)
            rect(0.074, 0.0175, u, vm - 0.0225, (0.04, 0.04, 0.05))
            text("ENERGY DRINK", u, vm - 0.0185, 0.0062, (1.0, 0.62, 0.12), 1.15)
            text("MAX THRUST  •  ZERO LAG", u, vm - 0.0265, 0.0036, (1.0, 0.85, 0.55), 1.05)
            rect(0.06, 0.0062, u, vb + 0.0055, (0.04, 0.04, 0.05))
            text("330 ml   CAFFEINE 80 mg", u, vb + 0.0055, 0.0036, (1.0, 0.85, 0.6), 1.05)
        else:
            # ICE COLD: 눈송이, 큰 글자, 남색 SODA 알약
            for k in range(3):
                poly([(-0.00875, -0.00065), (0.00875, -0.00065), (0.00875, 0.00065), (-0.00875, 0.00065)], u, vt - 0.016, WHITE, k * math.pi / 3)
            text("ICE", u, vm + 0.0075, 0.0175, WHITE, 1.1, "k")
            text("COLD", u, vm - 0.0085, 0.0175, WHITE, 1.1, "k")
            rect(0.040, 0.0085, u, vm - 0.0225, (0.04, 0.14, 0.3))
            text("SODA", u, vm - 0.0225, 0.0062, (0.6, 0.92, 1.0), 1.4)
            text("330 ml   EXTRA FIZZ", u, vb + 0.0055, 0.0036, (0.85, 0.96, 1.0), 1.05)
    temp = os.path.join(OUT, "_page.png")
    page.render.filepath = temp
    bpy.ops.render.render(write_still=True, scene=page.name)
    img = bpy.data.images.load(temp)
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    bpy.data.scenes.remove(page)
    os.remove(temp)
    return px.reshape(h, w, 4)


def make_texture(kind):
    silver = np.array([0.74, 0.75, 0.76], dtype=np.float32)
    img = np.tile(silver[None, None, :], (TEX, TEX, 1))
    img *= 1 + ((noise(TEX, 40, 31 + kind) - 0.5) * 0.05)[:, :, None]
    rows = (np.arange(TEX) + 0.5) / TEX * ATLAS          # 세로(m)
    cols = (np.arange(TEX) + 0.5) / TEX * ATLAS          # 가로(m)
    V, U = np.meshgrid(rows, cols, indexing="ij")
    # 도색 영역: 아래 경사 ~ 목 전체(바닥 · 위 테두리 · 뚜껑 제외)
    pb, pt = V0 + LENGTHS[PAINT[0]], V0 + LENGTHS[PAINT[1]]
    vb, vt = profile_v(BODY[0]), profile_v(BODY[1])
    band = (V >= pb - 0.0004) & (V <= pt + 0.0004) & (U >= U0 - 0.002) & (U <= U0 + CIRC + 0.002)
    tp = np.clip((V - pb) / (pt - pb), 0, 1)              # 도색 안 높이 0(아래) ~ 1(위)
    tb = (V - vb) / (vt - vb)                              # 곧은 몸통 안 높이(밖은 0 아래 · 1 위)
    ang = (U - U0) / CIRC * math.tau
    if kind == 0:
        bg = np.array((0.05, 0.09, 0.25), dtype=np.float32) * (0.85 + 0.3 * np.abs(np.sin(ang))[..., None])
        gold = np.array((0.93, 0.74, 0.27), dtype=np.float32)
        edge = ((tb > -0.03) & (tb < 0.045)) | ((tb > 0.955) & (tb < 1.03))
        line = ((tb > 0.07) & (tb < 0.085)) | ((tb > 0.915) & (tb < 0.93))
        neck = (tp > 0.985) | (tp < 0.015)
        col = np.where((edge | line | neck)[..., None], gold, bg)
    elif kind == 1:
        fl = noise(TEX, 18, 77)
        flame = np.clip((0.5 - tp) * 2.0 + (fl - 0.5) * 0.9 + 0.12 * np.sin(ang * 6 + tp * 8), 0, 1)[..., None]
        black = np.array((0.04, 0.04, 0.05), dtype=np.float32)
        orange = np.array((0.98, 0.42, 0.05), dtype=np.float32)
        yellow = np.array((1.0, 0.82, 0.25), dtype=np.float32)
        col = black * (1 - flame) + (orange * (1 - flame ** 3) + yellow * flame ** 3) * flame
        stripe = ((tb > 0.93) & (tb < 0.955)) | (tp > 0.975)
        col = np.where(stripe[..., None], orange, col)
    else:
        top = np.array((0.02, 0.2, 0.34), dtype=np.float32)
        bot = np.array((0.1, 0.55, 0.72), dtype=np.float32)
        col = bot * (1 - tp[..., None]) + top * tp[..., None]
        bub = noise(TEX, 90, 55)
        col = col + (np.clip((bub - 0.82) * 8, 0, 1) * (1 - tp) * 0.18)[..., None]
        ice = np.array((0.78, 0.94, 1.0), dtype=np.float32)
        col = np.where(((tp < 0.025) | (tp > 0.975) | ((tb > 0.955) & (tb < 0.98)))[..., None], ice, col)
    img = np.where(band[..., None], col, img)
    # 캔 안(어두운 점)
    dark = (np.abs(V - DARK[1]) < 0.006) & (np.abs(U - DARK[0]) < 0.006)
    img = np.where(dark[..., None], np.array((0.035, 0.035, 0.04), dtype=np.float32), img)
    tabc = (np.abs(V - TAB_UV[1]) < 0.005) & (np.abs(U - TAB_UV[0]) < 0.005)
    img = np.where(tabc[..., None], np.array((0.93, 0.93, 0.92), dtype=np.float32), img)
    page = render_page(kind)
    alpha = page[..., 3:4]
    img = img * (1 - alpha) + page[..., :3] * alpha
    out = np.ones((TEX, TEX, 4), dtype=np.float32)
    out[..., :3] = np.clip(img, 0, 1)
    nm = "%s_%d_Albedo" % (NAME, kind)
    im = bpy.data.images.new(nm, TEX, TEX, alpha=False)
    im.pixels.foreach_set(out.ravel())
    path = os.path.join(OUT, nm + ".png")
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    return im


def tex_material(image, name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    node = mat.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = image
    mat.node_tree.links.new(node.outputs["Color"], mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
    mat.node_tree.nodes.active = node
    return mat


def shot(meshes, image, path, w, h, ortho, cam_loc, cam_rot, yaw=-90.0):
    """메시들(Unity 원점 기준)을 한 장으로: 스튜디오 조명, 투명 바탕."""
    sc = bpy.data.scenes.new("shot")
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_specular_highlight = True
    sc.display.render_aa = '16'
    sc.render.film_transparent = True
    sc.render.resolution_x = w
    sc.render.resolution_y = h
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.view_settings.view_transform = 'Standard'
    mat = tex_material(image, "shot")
    for me in meshes:
        m2 = me.copy()
        m2.materials.clear()
        m2.materials.append(mat)
        o = bpy.data.objects.new("o", m2)
        o.rotation_euler = (0, 0, math.radians(yaw))   # 라벨 앞(둘레 1/4 = 블렌더 +x)이 카메라(-y) 쪽
        sc.collection.objects.link(o)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = ortho
    cam.location = cam_loc
    cam.rotation_euler = cam_rot
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True, scene=sc.name)
    for o in list(sc.collection.objects):
        bpy.data.objects.remove(o)
    bpy.data.scenes.remove(sc)


def render_icon(meshes, image, kind):
    """화면 상품 카드의 캔 그림(256 x 384, 투명 바탕): 조금 위에서 본 캔."""
    shot(meshes, image, os.path.join(OUT, "ACO_DrinkIcon_%d.png" % kind), 256, 384, 0.138,
         (0.0, -0.5, 0.061 + 0.5 * math.tan(math.radians(9))), (math.radians(81), 0, 0))


def posed(tab_deg, mouth_deg):
    t = TAB.copy()
    rotate_x(t, tab_deg, (0.0, TAB_Y, 0.0))
    m = MOUTH.copy()
    rotate_x(m, mouth_deg, (0.0, LID_Y, HINGE_Z))
    return t, m


def write_fbx(path):
    bpy.ops.export_scene.fbx(filepath=path, object_types={'MESH'}, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, mesh_smooth_type='FACE', path_mode='RELATIVE', add_leaf_bones=False, bake_anim=False)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    images = [make_texture(k) for k in range(3)]
    BODYMESH = build_body(NAME)
    TAB = build_part(NAME + "_Tab", build_tab)
    MOUTH = build_part(NAME + "_Mouth", build_mouth)
    # 찌그러진 캔: 고운 몸통 + 딴 자세의 고리 · 덮개를 붙여 같이 찌그러뜨린다
    fine = build_body("fine", BODY_RINGS)
    t_open, m_open = posed(OPEN_TAB, OPEN_MOUTH)
    CRUSHED = merge(NAME + "_Crushed", [fine, t_open, m_open])
    crush(CRUSHED)
    closed = posed(0.0, 0.0)
    for k in range(3):
        render_icon([BODYMESH] + list(closed), images[k], k)
    if PREVIEW:
        os.makedirs(PREVIEW, exist_ok=True)
        for label, pose in (("closed", (0.0, 0.0)), ("opening", (70.0, 55.0)), ("open", (OPEN_TAB, OPEN_MOUTH))):
            t, m = posed(*pose)
            # 뚜껑을 비스듬히 위에서
            shot([BODYMESH, t, m], images[0], os.path.join(PREVIEW, "lid_%s.png" % label), 512, 512, 0.075,
                 (0.0, -0.30, 0.1194 + 0.30 * math.tan(math.radians(50))), (math.radians(40), 0, 0), yaw=180.0)
        for k in range(3):
            shot([BODYMESH] + list(closed), images[k], os.path.join(PREVIEW, "full_%d.png" % k), 384, 512, 0.15,
                 (0.0, -0.5, 0.061 + 0.5 * math.tan(math.radians(12))), (math.radians(78), 0, 0), yaw=-60.0)
            shot([CRUSHED], images[k], os.path.join(PREVIEW, "crushed_%d.png" % k), 384, 512, 0.15,
                 (0.0, -0.5, 0.045 + 0.5 * math.tan(math.radians(12))), (math.radians(78), 0, 0), yaw=-60.0 + 40 * k)
    for me in (BODYMESH, TAB, MOUTH, CRUSHED):
        bpy.context.scene.collection.objects.link(bpy.data.objects.new(me.name, me))
        print("TRIS", me.name, sum(len(p.vertices) - 2 for p in me.polygons))
    write_fbx(os.path.join(OUT, NAME + ".fbx"))
    print("DONE")
