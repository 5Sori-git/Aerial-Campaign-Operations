# -*- coding: utf-8 -*-
"""HYDRA 폭격기 전용 포대 모델(6-359 — 사용자 "폭격기에 달 ciws랑 런처 모델링 새로", "기총도 새 모델로").
좌표는 유니티 기준(z 앞, y 위, m). 텍스처는 폭격기와 같은 ACO_StratBomber_Albedo의 색 칸(plain · metal · dark · red · light · 경고 빗금)을 쓴다 — 재질 하나.
오브젝트(원점 = 회전 축):
 - LCW_Base / LCW_Yaw / LCW_Pitch / LCW_Lens : 레이저 CIWS — 납작한 장갑 링, 각진 쐐기 하우징 + 받침대 + 뒤 냉각 핀, 렌즈 볼(앞 개구부), 렌즈 면(유니티에서 빛나는 재질)
 - GUN_Base / GUN_Yaw / GUN_Pitch : 방어 기총 — 낮은 돔 + 탄약 상자, 쌍열 총신 · 소염기
 - DECOY_Body / DECOY_Light : 토잉 디코이(길이 약 10m — 원통 몸체 · 밝은 레이돔 원뿔 · 뒤 십자 꼬리날개 · 앞 끝 줄 고리, 붉은 · 흰 띠), 옆 표시등(유니티에서 깜빡이는 붉은 빛). 원점 = 몸체 가운데
 - VLS_Panel / VLS_Hatch : 동체 · 날개에 묻히는 VLS 판(2 × 2 칸, 테두리 경고 빗금) · 덮개(바깥 경첩 원점, 안쪽(-x)으로 뻗는다 — 왼쪽 칸은 유니티에서 y 180°)
실행: blender --background --factory-startup --python Tools/aco_hydra_turrets_model.py  (ACO_HT_PREVIEW = 미리보기 렌더 경로 접두어)"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import aco_strat_bomber_model as sb

NAME = "ACO_HydraTurrets"
OUT = sb.OUT


def ring_pts(r, y, n=8, rz=None, rot=0.0):
    rz = r if rz is None else rz
    return [(r * math.cos(rot + k * math.tau / n), y, rz * math.sin(rot + k * math.tau / n)) for k in range(n)]


def prism(m, foot, y0, y1, kind="plain", inset=0.0, caps=True):
    """바닥 다각형(x, z — 반시계)을 y0 → y1로 세우고 윗면을 inset만큼 안쪽으로(모따기)."""
    cx = sum(p[0] for p in foot) / len(foot)
    cz = sum(p[1] for p in foot) / len(foot)
    bot = [(x, y0, z) for x, z in foot]
    top = []
    for x, z in foot:
        dx, dz = x - cx, z - cz
        d = math.hypot(dx, dz) or 1.0
        k = max(d - inset, 0.05) / d
        top.append((cx + dx * k, y1, cz + dz * k))
    return m.loft([bot, top], kind, True, caps, False)


def box(m, c, s, kind="plain"):
    x, y, z = c
    a, b, d = s[0] / 2, s[1] / 2, s[2] / 2
    foot = [(x - a, z - d), (x + a, z - d), (x + a, z + d), (x - a, z + d)]
    return prism(m, foot, y - b, y + b, kind)


def sphere(m, c, r, n=12, rings=7, kind="metal"):
    rr = []
    for i in range(1, rings):
        t = math.pi * i / rings
        y = c[1] - r * math.cos(t)
        rad = r * math.sin(t)
        rr.append([(c[0] + rad * math.cos(k * math.tau / n), y, c[2] + rad * math.sin(k * math.tau / n)) for k in range(n)])
    vs = m.loft(rr, kind, True, False, True)
    bottom = m.verts([(c[0], c[1] - r, c[2])])[0]
    top = m.verts([(c[0], c[1] + r, c[2])])[0]
    first, last = vs[0], vs[-1]
    for k in range(n):
        j = (k + 1) % n
        m.face((first[j], first[k], bottom), kind, True)
        m.face((last[k], last[j], top), kind, True)


def disc(m, c, r, axis_z_sign=1.0, n=16, kind="glow"):
    pts = [(c[0] + r * math.cos(k * math.tau / n), c[1] + r * math.sin(k * math.tau / n), c[2]) for k in range(n)]
    vs = m.verts(pts)
    m.face(vs if axis_z_sign > 0 else list(reversed(vs)), kind, False)


# ───────────── 레이저 CIWS ─────────────
LCW_YAW_Y = 0.5
LCW_PITCH = (0.0, 1.6, 0.25)   # 회전부 기준


def lcw_base(kind="plain"):
    m = sb.Mesh()
    # 동체에 묻히는 링(아래 0.5m는 동체 속) → 위 모따기, 가운데 포탑 링 홈
    # 둥근 면은 스무스(사용자 "동그란 부분은 셰이드 스무스") — 35° 넘게 꺾이는 곳은 Mesh.finish가 날을 세운다
    m.loft([ring_pts(2.8, -0.5, 32), ring_pts(2.7, 0.15, 32), ring_pts(2.35, LCW_YAW_Y - 0.02, 32)], kind, True, True, True)
    m.loft([ring_pts(2.05, LCW_YAW_Y - 0.01, 32), ring_pts(2.05, LCW_YAW_Y + 0.01, 32)], "dark", True, True, True)
    return m.finish("LCW_Base")


def lcw_yaw(kind="plain"):
    m = sb.Mesh()
    foot = [(0.0, 2.5), (-1.05, 1.55), (-1.4, -0.5), (-1.2, -1.9), (1.2, -1.9), (1.4, -0.5), (1.05, 1.55)]
    prism(m, foot, 0.0, 1.05, kind, inset=0.32)
    # 받침대(렌즈 볼을 양옆에서 문다)
    for sx in (-1.0, 1.0):
        prism(m, [(sx * 0.85, -0.55), (sx * 1.2, -0.55), (sx * 1.15, 0.95), (sx * 0.85, 0.95)] if sx > 0 else
              [(sx * 1.2, -0.55), (sx * 0.85, -0.55), (sx * 0.85, 0.95), (sx * 1.15, 0.95)], 0.9, 2.15, kind, inset=0.06)
    # 뒤 냉각 핀
    for k in range(5):
        x = -0.8 + k * 0.4
        box(m, (x, 0.55, -2.15), (0.07, 0.75, 0.6), "metal")
    # 센서 상자(윗면에 얹힘)
    box(m, (0.0, 1.22, -1.0), (0.55, 0.36, 0.6), "dark")
    return m.finish("LCW_Yaw")


def lcw_pitch():
    m = sb.Mesh()
    sphere(m, (0.0, 0.0, 0.0), 0.78, 24, 12, "metal")
    # 개구부: 볼에서 뻗은 통(뒤끝은 볼 속) + 붉은 테(앞면을 막는다 — 렌즈 면이 그 앞에 붙는다)
    m.tube((0.0, 0.0, 0.0), "z", 0.5, 0.5, 0.86, 24, "dark", caps=False, smooth=True)
    m.tube((0.0, 0.0, 0.0), "z", 0.56, 0.86, 1.0, 24, "red", caps=True, smooth=True)
    for sx in (-1.0, 1.0):
        m.tube((0.0, 0.0, 0.0), "x", 0.22, sx * 0.72, sx * 0.88, 16, "dark")
    return m.finish("LCW_Pitch")


def lcw_lens():
    m = sb.Mesh()
    disc(m, (0.0, 0.0, 1.006), 0.44, 1.0, 24, "glow")
    return m.finish("LCW_Lens")


# ───────────── 방어 기총 ─────────────
GUN_YAW_Y = 0.35
GUN_PITCH = (0.0, 0.75, 0.55)


def gun_base(kind="plain"):
    m = sb.Mesh()
    m.loft([ring_pts(2.0, -0.5, 28), ring_pts(1.9, 0.1, 28), ring_pts(1.6, GUN_YAW_Y - 0.02, 28)], kind, True, True, True)
    return m.finish("GUN_Base")


def gun_yaw(kind="plain"):
    m = sb.Mesh()
    # 낮은 돔(앞뒤로 조금 긴 반타원)
    rings = []
    for i, (k, y) in enumerate(((1.0, 0.0), (0.97, 0.35), (0.85, 0.7), (0.6, 1.0), (0.25, 1.15))):
        rings.append([(1.45 * k * math.cos(a * math.tau / 24), y, 1.65 * k * math.sin(a * math.tau / 24)) for a in range(24)])
    m.loft(rings, kind, True, True, True)
    for sx in (-1.0, 1.0):
        box(m, (sx * 1.45, 0.4, -0.1), (0.45, 0.55, 1.1), kind)
        box(m, (sx * 1.69, 0.4, -0.1), (0.04, 0.3, 0.8), "red")
    return m.finish("GUN_Yaw")


def gun_pitch():
    m = sb.Mesh()
    box(m, (0.0, 0.0, 0.2), (1.1, 0.62, 0.55), "metal")
    for sx in (-1.0, 1.0):
        m.tube((sx * 0.3, 0.0, 0.0), "z", 0.1, 0.45, 3.2, 12, "dark", smooth=True)
        m.tube((sx * 0.3, 0.0, 0.0), "z", 0.15, 3.15, 3.5, 12, "dark", smooth=True)
    return m.finish("GUN_Pitch")


# ───────────── VLS 판 ─────────────
VLS_W, VLS_L = 4.3, 6.3          # 판 크기(x, z)
VLS_TOP = 0.25
CELL_X, CELL_Z = 0.98, 1.45      # 칸 가운데(±)
HATCH_W, HATCH_L = 1.72, 2.55


def stripe_quad(m, p0, p1, w, y):
    """p0 → p1(x, z) 띠 하나를 1m 토막으로 — 토막마다 경고 빗금 칸 전체를 편다."""
    (x0, z0), (x1, z1) = p0, p1
    L = math.hypot(x1 - x0, z1 - z0)
    n = max(int(round(L / 1.0)), 1)
    dx, dz = (x1 - x0) / L, (z1 - z0) / L
    nx, nz = -dz * w / 2, dx * w / 2
    h = sb.PATCH_SIZE / 2 * 0.92
    u0, v0 = sb.STRIPE
    for i in range(n):
        # 토막 사이 0.01m 틈 — 겹친 점이 합쳐지면 토막별 UV가 깨진다
        a = (x0 + dx * (L * i / n + 0.005), z0 + dz * (L * i / n + 0.005))
        b = (x0 + dx * (L * (i + 1) / n - 0.005), z0 + dz * (L * (i + 1) / n - 0.005))
        pts = [(a[0] - nx, y, a[1] - nz), (b[0] - nx, y, b[1] - nz), (b[0] + nx, y, b[1] + nz), (a[0] + nx, y, a[1] + nz)]
        vs = m.verts(pts)
        f = m.face(vs, "stripe", False)
        m.fixed_uv[f] = {vs[0]: (u0 - h, v0 - h), vs[1]: (u0 + h, v0 - h), vs[2]: (u0 + h, v0 + h), vs[3]: (u0 - h, v0 + h)}


def vls_panel(kind="plain"):
    m = sb.Mesh()
    a, b, c = VLS_W / 2, VLS_L / 2, 0.35
    foot = [(-a + c, -b), (a - c, -b), (a, -b + c), (a, b - c), (a - c, b), (-a + c, b), (-a, b - c), (-a, -b + c)]
    prism(m, foot, -0.9, VLS_TOP, kind, inset=0.18)
    # 칸 바닥(덮개가 열리면 보이는 어두운 구멍 — 판 위로 살짝)
    for sx in (-1.0, 1.0):
        for sz in (-1.0, 1.0):
            x, z = sx * CELL_X, sz * CELL_Z
            hw, hl = HATCH_W / 2 - 0.05, HATCH_L / 2 - 0.05
            vs = m.verts([(x - hw, VLS_TOP + 0.005, z - hl), (x + hw, VLS_TOP + 0.005, z - hl), (x + hw, VLS_TOP + 0.005, z + hl), (x - hw, VLS_TOP + 0.005, z + hl)])
            m.face(list(reversed(vs)), "dark", False)
    # 테두리 경고 빗금(판 윗면 가장자리 안쪽)
    e = 0.12
    ia, ib = a - 0.18 - e, b - 0.18 - e
    y = VLS_TOP + 0.006
    stripe_quad(m, (-ia, -ib), (ia, -ib), 0.2, y)
    stripe_quad(m, (ia, -ib), (ia, ib), 0.2, y)
    stripe_quad(m, (ia, ib), (-ia, ib), 0.2, y)
    stripe_quad(m, (-ia, ib), (-ia, -ib), 0.2, y)
    return m.finish("VLS_Panel")


def vls_hatch(kind="plain"):
    m = sb.Mesh()
    # 원점 = 바깥 경첩(판 윗면), 안쪽(-x)으로 HATCH_W
    t = 0.09
    box(m, (-HATCH_W / 2, VLS_TOP - 0.0 + t / 2 + 0.006 - VLS_TOP, 0.0), (HATCH_W, t, HATCH_L), kind)
    box(m, (-HATCH_W / 2, t + 0.01, 0.0), (0.12, 0.02, HATCH_L * 0.8), "red")
    return m.finish("VLS_Hatch")


# ───────────── 토잉 디코이 ─────────────
DEC_R = 0.6
DEC_Z0, DEC_Z1 = -4.0, 2.6     # 원통 뒤 · 앞
DEC_NOSE = 5.2                  # 레이돔 끝


def decoy_body():
    m = sb.Mesh()
    n = 20
    def ring(r, z):
        return [(r * math.cos(k * math.tau / n), r * math.sin(k * math.tau / n), z) for k in range(n)]
    # 몸체: 뒤 꼬리(좁아짐) → 원통(띠 구간마다 나눈다) → 레이돔
    segs = [(DEC_Z0 - 0.8, 0.38, "plain"), (DEC_Z0, DEC_R, "plain"), (-1.4, DEC_R, "red"), (-0.9, DEC_R, "white"), (-0.5, DEC_R, "red"), (0.0, DEC_R, "plain"),
            (1.2, DEC_R, "white"), (1.6, DEC_R, "red"), (2.0, DEC_R, "plain"), (DEC_Z1, DEC_R, "light")]
    for (za, ra, ka), (zb, rb, kb) in zip(segs, segs[1:]):
        m.loft([ring(ra, za), ring(rb, zb)], ka if ka != "plain" or kb == "plain" else ka, True, False, True)
    # 꼬리 막음 · 레이돔 원뿔(뾰족 — 끝 점)
    tail = m.verts(ring(0.38, DEC_Z0 - 0.8))
    m.face(tail, "dark", False)
    rd = [ring(DEC_R, DEC_Z1), ring(DEC_R * 0.82, DEC_Z1 + 1.0), ring(DEC_R * 0.5, DEC_Z1 + 1.9), ring(0.12, DEC_NOSE - 0.15)]
    vs = m.loft(rd, "light", True, False, True)
    tip = m.verts([(0.0, 0.0, DEC_NOSE)])[0]
    last = vs[-1]
    for k in range(n):
        m.face((last[k], last[(k + 1) % n], tip), "light", True)
    # 줄 고리(레이돔 끝 앞 — 끝에 박힌 짧은 막대 + 고리)
    m.tube((0.0, 0.0, 0.0), "z", 0.05, DEC_NOSE - 0.1, DEC_NOSE + 0.35, 8, "dark")
    m.tube((0.0, 0.0, DEC_NOSE + 0.5), "x", 0.16, -0.04, 0.04, 12, "dark")
    # 십자 꼬리날개(뒤로 젖힌 사다리꼴, 두께 0.07)
    for k in range(4):
        a = math.radians(45 + 90 * k)
        ca, sa = math.cos(a), math.sin(a)
        def P(rr, z, t):
            return (rr * ca - t * sa, rr * sa + t * ca, z)
        root0, root1 = DEC_Z0 - 0.5, DEC_Z0 + 1.4
        tip0, tip1 = DEC_Z0 - 0.9, DEC_Z0 + 0.1
        rin, rout, th = DEC_R * 0.6, DEC_R + 1.3, 0.035
        top = [P(rin, root0, th), P(rin, root1, th), P(rout, tip1, th), P(rout, tip0, th)]
        bot = [P(rin, root0, -th), P(rin, root1, -th), P(rout, tip1, -th), P(rout, tip0, -th)]
        m.loft([bot, top], "plain", True, True, False)
        # 날개 끝 붉은 띠
        m.loft([[P(rout - 0.18, tip0 + 0.02, th + 0.005), P(rout - 0.18, tip1 - 0.02, th + 0.005), P(rout, tip1, th + 0.005), P(rout, tip0, th + 0.005)],
                [P(rout - 0.18, tip0 + 0.02, -th - 0.005), P(rout - 0.18, tip1 - 0.02, -th - 0.005), P(rout, tip1, -th - 0.005), P(rout, tip0, -th - 0.005)]], "red", True, True, False)
    return m.finish("DECOY_Body")


def decoy_light():
    m = sb.Mesh()
    # 몸체 오른쪽 위 표시등(몸통 면에 붙은 작은 돔) — 원점 = 몸체 가운데
    sphere(m, (DEC_R * 0.62, DEC_R * 0.62, 0.6), 0.16, 10, 6, "glow")
    return m.finish("DECOY_Light")


def build(kind_body="plain"):
    parts = []
    parts.append(sb.link(lcw_base(kind_body), (0, 0, 0)))
    parts.append(sb.link(lcw_yaw(kind_body), (0, LCW_YAW_Y, 0)))
    pitch_at = (0, LCW_YAW_Y + LCW_PITCH[1], LCW_PITCH[2])
    parts.append(sb.link(lcw_pitch(), pitch_at))
    parts.append(sb.link(lcw_lens(), pitch_at))
    parts.append(sb.link(gun_base(kind_body), (12, 0, 0)))
    parts.append(sb.link(gun_yaw(kind_body), (12, GUN_YAW_Y, 0)))
    parts.append(sb.link(gun_pitch(), (12, GUN_YAW_Y + GUN_PITCH[1], GUN_PITCH[2])))
    parts.append(sb.link(decoy_body(), (36, 1, 0)))
    parts.append(sb.link(decoy_light(), (36, 1, 0)))
    parts.append(sb.link(vls_panel(kind_body), (24, 0, 0)))
    for sx in (-1.0, 1.0):
        for sz in (-1.0, 1.0):
            o = sb.link(vls_hatch(kind_body), (24 + sx * (CELL_X + HATCH_W / 2), VLS_TOP, sz * CELL_Z))
            if sx < 0:
                o.rotation_euler = (0.0, 0.0, math.pi)   # 유니티 y 180°
            parts.append(o)
    return parts


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(OUT, exist_ok=True)
    objs = build()
    tris = sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)
    print("TRIS", tris)
    # FBX: 오브젝트마다 원점 = 회전 축(위치는 유니티에서 다시 놓는다) — 미리보기 배치는 빼고 내보낸다
    export = []
    seen = set()
    for o in objs:
        if o.data.name in seen:
            continue
        seen.add(o.data.name)
        e = bpy.data.objects.new(NAME + "_" + o.data.name, o.data)
        bpy.context.scene.collection.objects.link(e)
        export.append(e)
    prev = os.environ.get("ACO_HT_PREVIEW")
    for e in export:
        e.hide_render = True
    sb.write_fbx(os.path.join(OUT, NAME + ".fbx"), export)
    if prev:
        im = bpy.data.images.load(os.path.join(OUT, sb.NAME + "_Albedo.png"))
        import mathutils
        mat = bpy.data.materials.new("Prev")
        mat.use_nodes = True
        tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
        tex.image = im
        tex.interpolation = 'Closest'
        mat.node_tree.links.new(tex.outputs["Color"], mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
        for o in objs:
            if not o.data.materials:
                o.data.materials.append(mat)
        # 열린 덕개 하나(왼쪽 앞) — 열림 모습
        sc = bpy.context.scene
        sc.render.engine = 'BLENDER_WORKBENCH'
        sc.display.shading.light = 'STUDIO'
        sc.display.shading.color_type = 'TEXTURE'
        sc.display.shading.show_cavity = True
        sc.display.shading.show_shadows = True
        sc.render.resolution_x, sc.render.resolution_y = 1600, 900
        sc.world = bpy.data.worlds.new("w")
        sc.world.color = (0.55, 0.6, 0.68)
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
        sc.collection.objects.link(cam)
        sc.camera = cam
        shots = {"all": ((18, 20, 30), (18, 1, 0), 35), "lcw": ((5, 3.5, 6), (0, 1.5, 0), 40), "gun": ((17, 3, 6), (12, 1, 0.8), 40), "vls": ((29, 7, 8), (24, 0, 0), 35),
                 "decoy": ((42, 4, 6), (36, 1, 0), 40), "decoy_rear": ((40, 3, -9), (36, 1, -1), 40)}
        if os.environ.get("ACO_HT_ONBOMBER"):
            # 폭격기 FBX를 불러와 자리에 올린 모습(유니티 좌표로 놓는다 — 배 쪽은 뒤집음)
            for o in objs:
                o.hide_render = True
            bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, sb.NAME + ".fbx"))
            for o in bpy.context.selected_objects:
                if o.type == 'MESH':
                    o.data.materials.clear()
                    o.data.materials.append(mat)
            by = {o.data.name: o.data for o in objs}

            def place(mesh, pos, flip=False, yaw=0.0):
                ob = bpy.data.objects.new("P_" + mesh, by[mesh])
                sc.collection.objects.link(ob)
                ob.location = sb.to_blender(pos)
                ob.rotation_mode = 'XYZ'
                ob.rotation_euler = (0.0, math.pi if flip else 0.0, math.radians(-yaw))
                return ob

            def turret(kind, pos, flip=False, yaw=0.0):
                sgn = -1.0 if flip else 1.0
                if kind == "LCW":
                    place("LCW_Base", pos, flip)
                    place("LCW_Yaw", (pos[0], pos[1] + sgn * LCW_YAW_Y, pos[2]), flip)
                    pp = (pos[0], pos[1] + sgn * (LCW_YAW_Y + LCW_PITCH[1]), pos[2] + LCW_PITCH[2])
                    place("LCW_Pitch", pp, flip)
                    place("LCW_Lens", pp, flip)
                elif kind == "GUN":
                    place("GUN_Base", pos, flip)
                    place("GUN_Yaw", (pos[0], pos[1] + sgn * GUN_YAW_Y, pos[2]), flip)
                    place("GUN_Pitch", (pos[0], pos[1] + sgn * (GUN_YAW_Y + GUN_PITCH[1]), pos[2] + GUN_PITCH[2]), flip)
                else:
                    place("VLS_Panel", pos, False, yaw)
                    c, sn = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
                    for sx in (-1.0, 1.0):
                        for sz in (-1.0, 1.0):
                            lx, lz = sx * (CELL_X + HATCH_W / 2), sz * CELL_Z
                            wx, wz = lx * c + lz * sn, -lx * sn + lz * c
                            place("VLS_Hatch", (pos[0] + wx, pos[1] + VLS_TOP, pos[2] + wz), False, yaw + (180.0 if sx < 0 else 0.0))

            turret("LCW", (0, 5.05, 40))
            turret("LCW", (0, -8.1, -72), True)
            turret("GUN", (0, 4.45, -40))
            turret("GUN", (0, -3.8, 55), True)
            turret("VLS", (0, 3.75, -72), yaw=180.0)
            turret("VLS", (-20, 0.3, -32))
            turret("VLS", (20, 0.3, -32))
            cam.data.clip_end = 2000
            shots = {"b_top": ((70, 60, -150), (0, 0, -30), 35), "b_front": ((40, 25, 110), (0, 3, 30), 35), "b_below": ((50, -45, 60), (0, -6, -10), 35),
                     "b_wing": ((45, 20, -10), (15, 0, -35), 35), "b_tail": ((15, 18, -110), (0, 3, -72), 35)}
        for name, (eye_u, at_u, lens) in shots.items():
            cam.data.lens = lens
            eye = mathutils.Vector(sb.to_blender(eye_u))
            at = mathutils.Vector(sb.to_blender(at_u))
            cam.location = eye
            cam.rotation_euler = (at - eye).to_track_quat('-Z', 'Y').to_euler()
            sc.render.filepath = prev + "_" + name + ".png"
            bpy.ops.render.render(write_still=True)
    print("DONE")
