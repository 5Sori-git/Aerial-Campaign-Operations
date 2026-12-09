"""F-35B 무장창 스윙 레일 모델(6-374, 2026-11-27 사용자 — 나이트호크식 트래피즈, 큰 발사기만). 부품을 따로 내보내고 유니티(ACO_AnimatorMirror)가 매 프레임 맞춘다.
 - 축: 블렌더 -Y = 유니티 +Z(기체 앞), +Z = 유니티 +Y(위). 단위 m. 한쪽 약 1.5천 삼각형, 텍스처 256 한 장(색 칸 — 글자 없음).
 - 부품(원점):
   Arm      — 평행 팔(포크: 양쪽 판 두 장 + 사이 관 두 개 + 양 끝 핀). 원점 = 천장 경첩 핀, 길이 L0(0.75) 방향 -Y. 무장마다 길이 방향으로만 늘린다.
   Bracket  — 천장 경첩 받침(받침판 + 볼트 4 + 혀). 원점 = 경첩 핀(천장보다 PIN_DROP 아래). 팔 판 두 장이 혀를 감싼다.
   Beam     — 캐리어 빔(무장 윗면에 얹힘). 원점 = 빔 밑면 가운데, 길이 1(±0.5, -Y 앞). 무장마다 길이 방향으로만 늘린다.
   Lug      — 빔 옆 핀 받침(핀 자리 — 빔이 늘어나도 둥글게). 원점 = 핀.
   Sway     — 무장을 누르는 스웨이 브레이스(+X 쪽 — 왼쪽은 X 뒤집음). 원점 = 발 밑면, 위로 SWAY_H, 빔 옆까지 -X로 SWAY_REACH.
   Cylinder — 유압 작동기 몸통. 원점 = 뒤 눈(천장 위 고정점), -Y가 팔 쪽.
   Rod      — 작동기 피스톤 로드. 원점 = 로드 눈(앞 팔 가운데 관), -Y가 몸통 쪽.
실행: blender --background --factory-startup --python Tools/aco_f35b_rail_model.py   (ACO_F35BRAIL_PREVIEW=경로접두 → 미리보기 렌더 — 조립 예시 0° · 35° · 70°)"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Quaternion

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_F35BRAIL_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "F35BRail"))
NAME = "ACO_F35BRail"
TEX = 256
SEG = 16

# ── 치수(유니티 설치기 · ACO_AnimatorMirror와 같은 값) ──
L0 = 0.75            # 팔 기준 길이(경첩 핀 ↔ 캐리어 핀)
PLATE_IN = 0.049     # 팔 판 안쪽 면(x)
PLATE_T = 0.012      # 팔 판 두께
PLATE_H = 0.060      # 팔 판 높이(양 끝 반원 반지름 = 절반)
PIN_DROP = 0.025     # 천장 → 경첩 핀
PIN_UP = 0.025       # 무장 윗면 → 캐리어 핀(빔 높이 절반)
BEAM_W, BEAM_H = 0.090, 0.050
SWAY_H, SWAY_REACH = 0.050, 0.055
ROD_AT = 0.5         # 앞 팔에서 로드 눈 자리(팔 길이 비율)
ACT_UP, ACT_BACK = 0.16, 0.107   # 작동기 고정점 = 앞 경첩 + 위 ACT_UP·L + 뒤 ACT_BACK·L(천장 안 — 숨는다)
CYL_LEN, ROD_LEN = 0.28, 0.30    # L0 기준(늘인 팔과 같은 비율로 늘린다)

# ── 아틀라스 칸 (u0, v0, u1, v1) ──
DARK = (0.0, 0.0, 0.5, 0.5)
MID = (0.5, 0.0, 1.0, 0.5)
STEEL = (0.0, 0.5, 0.5, 1.0)
YELLOW = (0.5, 0.5, 0.75, 1.0)
BLACK = (0.75, 0.5, 1.0, 1.0)
C_DARK = np.array((0.30, 0.31, 0.33))
C_MID = np.array((0.44, 0.45, 0.47))
C_STEEL = np.array((0.80, 0.81, 0.83))
C_YELLOW = np.array((0.86, 0.66, 0.12))
C_BLACK = np.array((0.10, 0.10, 0.11))


def flip_inside_out(bm):
    """위치로 합친 정점 기준 연결 덩어리마다: 모든 변을 두 면이 쓰는 닫힌 덩어리이고 부호 있는 부피가 음수면 그 덩어리 면을 모두 뒤집는다."""
    key = {}
    vid = {}
    for v in bm.verts:
        k = tuple(round(c * 10000) for c in v.co)
        vid[v] = key.setdefault(k, len(key))
    parent = list(range(len(key)))

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x
    for f in bm.faces:
        vs = [vid[v] for v in f.verts]
        for a in vs[1:]:
            ra, rb = find(vs[0]), find(a)
            if ra != rb:
                parent[ra] = rb
    groups = {}
    for f in bm.faces:
        groups.setdefault(find(vid[f.verts[0]]), []).append(f)
    flip = []
    for faces in groups.values():
        edges = {}
        vol = 0.0
        for f in faces:
            vs = [vid[v] for v in f.verts]
            co = [v.co for v in f.verts]
            for e in range(len(vs)):
                k = tuple(sorted((vs[e], vs[(e + 1) % len(vs)])))
                edges[k] = edges.get(k, 0) + 1
            for t in range(1, len(co) - 1):
                vol += co[0].dot(co[t].cross(co[t + 1])) / 6.0
        if vol < 0 and all(c == 2 for c in edges.values()):
            flip.extend(faces)
    if flip:
        bmesh.ops.reverse_faces(bm, faces=flip)


class Builder:
    def __init__(self):
        self.v = []
        self.f = []
        self.uv = []
        self.smooth = []

    def add(self, pts):
        base = len(self.v)
        self.v.extend(Vector(p) for p in pts)
        return base

    def face(self, idx, uvs, smooth=False):
        self.f.append(tuple(idx))
        self.uv.append(uvs)
        self.smooth.append(smooth)

    def face_proj(self, idx, tile, smooth=False, margin=0.1):
        P = [self.v[i] for i in idx]
        n = Vector((0, 0, 0))
        for i in range(len(P)):
            n += P[i].cross(P[(i + 1) % len(P)])
        ax = max(range(3), key=lambda k: abs(n[k]))
        a, b = [(1, 2), (0, 2), (0, 1)][ax]
        us = [p[a] for p in P]
        vs = [p[b] for p in P]
        u0, u1, v0, v1 = min(us), max(us), min(vs), max(vs)
        du, dv = max(u1 - u0, 1e-6), max(v1 - v0, 1e-6)
        t0, s0, t1, s1 = tile
        mu, mv = (t1 - t0) * margin, (s1 - s0) * margin
        self.face(idx, [(t0 + mu + (p[a] - u0) / du * (t1 - t0 - 2 * mu), s0 + mv + (p[b] - v0) / dv * (s1 - s0 - 2 * mv)) for p in P], smooth)

    def frame(self, axis):
        ax = Vector(axis).normalized()
        ref = Vector((0, 0, 1)) if abs(ax.z) < 0.9 else Vector((0, -1, 0))
        r = ref.cross(ax).normalized()
        u = ax.cross(r).normalized()
        return ax, r, u

    def cylinder(self, a, c, r0, tile, r1=None, seg=SEG, cap_a=True, cap_c=True, cap_tile=None):
        a, c = Vector(a), Vector(c)
        r1 = r0 if r1 is None else r1
        ax, rr, uu = self.frame(c - a)
        def ring(p, r):
            return [p + (rr * math.cos(k * 2 * math.pi / seg) + uu * math.sin(k * 2 * math.pi / seg)) * r for k in range(seg)]
        ba = self.add(ring(a, r0))
        bc = self.add(ring(c, r1))
        for k in range(seg):
            k2 = (k + 1) % seg
            self.face_proj([ba + k, ba + k2, bc + k2, bc + k], tile, True)
        ct = cap_tile or tile
        if cap_a:
            b = self.add(ring(a, r0))
            self.face_proj([b + k for k in reversed(range(seg))], ct)
        if cap_c:
            b = self.add(ring(c, r1))
            self.face_proj([b + k for k in range(seg)], ct)

    def extrude_x(self, outline, x0, x1, tile, smooth_rim=None):
        """(y, z) 볼록 윤곽(시계 반대 — +X에서 볼 때)을 x0 → x1로 민 판. smooth_rim[k]이면 그 테두리 면은 부드럽게."""
        n = len(outline)
        b0 = self.add([(x0, y, z) for y, z in outline])
        b1 = self.add([(x1, y, z) for y, z in outline])
        for k in range(n):
            k2 = (k + 1) % n
            self.face_proj([b0 + k, b0 + k2, b1 + k2, b1 + k], tile, bool(smooth_rim and smooth_rim[k]))
        c0 = self.add([(x0, y, z) for y, z in outline])
        self.face_proj([c0 + k for k in reversed(range(n))], tile)
        c1 = self.add([(x1, y, z) for y, z in outline])
        self.face_proj([c1 + k for k in range(n)], tile)

    def prism(self, a, c, sec, tile, cap_a=True, cap_c=True, sec_c=None):
        a, c = Vector(a), Vector(c)
        ax, rr, uu = self.frame(c - a)
        sec_c = sec_c or sec
        n = len(sec)
        ba = self.add([a + rr * x + uu * y for x, y in sec])
        bc = self.add([c + rr * x + uu * y for x, y in sec_c])
        for k in range(n):
            k2 = (k + 1) % n
            self.face_proj([ba + k, ba + k2, bc + k2, bc + k], tile)
        if cap_a:
            b = self.add([a + rr * x + uu * y for x, y in sec])
            self.face_proj([b + k for k in reversed(range(n))], tile)
        if cap_c:
            b = self.add([c + rr * x + uu * y for x, y in sec_c])
            self.face_proj([b + k for k in range(n)], tile)

    def box(self, lo, hi, tile):
        (x0, y0, z0), (x1, y1, z1) = lo, hi
        self.extrude_x([(y0, z0), (y1, z0), (y1, z1), (y0, z1)], x0, x1, tile)

    def build(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(p) for p in self.v], [], self.f)
        me.update()
        uvl = me.uv_layers.new(name="UVMap")
        for p, uvs, sm in zip(me.polygons, self.uv, self.smooth):
            p.use_smooth = sm
            for li, uv in zip(p.loop_indices, uvs):
                uvl.data[li].uv = uv
        # 면 방향을 바깥으로(유니티는 뒷면을 그리지 않는다). 2026-11-29: recalc_face_normals는 뚜껑 · 마구리처럼 정점을 따로 가진 조각을
        # 혼자 떨어진 덩어리로 보고 아무 쪽으로나 뒤집었다(팔 90 · 브래킷 42 · 러그 32곳 어긋남 — 레일 노말이 이상해 보임).
        # 만들 때 감기 방향은 이미 바깥쪽이므로 그대로 두고, 위치로 합친 덩어리 중 닫힌 것의 부피가 음수면 그 덩어리만 뒤집는다
        bm = bmesh.new()
        bm.from_mesh(me)
        flip_inside_out(bm)
        bm.to_mesh(me)
        bm.free()
        o = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(o)
        return o


def stadium(y0, y1, r, seg=8):
    """y0(앞 끝, 더 큰 y) → y1(뒤 끝) 사이 둥근 양 끝 막대 윤곽(y, z) — 반지름 r, +X에서 볼 때 시계 반대."""
    pts = []
    for k in range(seg + 1):   # y1 쪽 반원(아래 → 위, -Y 바깥)
        a = -math.pi / 2 - k * math.pi / seg
        pts.append((y1 + r * math.cos(a), r * math.sin(a)))
    for k in range(seg + 1):   # y0 쪽 반원(위 → 아래, +Y 바깥)
        a = math.pi / 2 - k * math.pi / seg
        pts.append((y0 + r * math.cos(a), r * math.sin(a)))
    return pts[::-1]


def chamfer_rect(w, h, ch, z0=0.0):
    x, y = w * 0.5, h
    return [(-x + ch, z0), (x - ch, z0), (x, z0 + ch), (x, z0 + y - ch), (x - ch, z0 + y), (-x + ch, z0 + y), (-x, z0 + y - ch), (-x, z0 + ch)]


def pin(b, y, z, half):
    """X축 핀(강철) + 양쪽 머리."""
    b.cylinder((-half, y, z), (half, y, z), 0.011, STEEL, seg=12)
    for s in (-1, 1):
        b.cylinder((s * (half - 0.006), y, z), (s * half, y, z), 0.017, STEEL, seg=12)


def make_arm():
    b = Builder()
    r = PLATE_H * 0.5
    outline = stadium(0.0, -L0, r)
    rim = [True] * len(outline)
    for s in (-1, 1):
        x0, x1 = (PLATE_IN, PLATE_IN + PLATE_T) if s > 0 else (-PLATE_IN - PLATE_T, -PLATE_IN)
        b.extrude_x(outline, x0, x1, DARK, rim)
        # 핀 자리 덧판(바깥 고리)
        for y in (0.0, -L0):
            xa = s * (PLATE_IN + PLATE_T)
            b.cylinder((xa, y, 0), (xa + s * 0.004, y, 0), 0.024, MID, seg=SEG, cap_a=False)
    # 판 사이 관: 작동기 로드 눈 자리(ROD_AT) · 뒤쪽 보강(0.82)
    for t in (ROD_AT, 0.82):
        b.cylinder((-PLATE_IN, -L0 * t, 0), (PLATE_IN, -L0 * t, 0), 0.012, MID, seg=12, cap_a=False, cap_c=False)
    # 양 끝 핀
    for y in (0.0, -L0):
        pin(b, y, 0.0, PLATE_IN + PLATE_T + 0.010)
    return b.build(NAME + "_Arm")


def make_bracket():
    b = Builder()
    r = 0.028
    # 혀: 핀 둘레 반원 → 천장까지(팔 판 사이에 들어간다)
    top = PIN_DROP + 0.004
    tongue = [(r, top)] + [(r * math.cos(-k * math.pi / 8), r * math.sin(-k * math.pi / 8)) for k in range(9)] + [(-r, top)]
    b.extrude_x(tongue, -0.045, 0.045, DARK, [False] + [True] * 8 + [False, False])
    # 받침판(천장에 붙음) + 볼트 머리 넷(아래에서 보인다)
    z0 = PIN_DROP - 0.003
    b.prism((0, 0.075, z0), (0, -0.075, z0), [(-0.07, 0.0), (0.07, 0.0), (0.07, 0.010), (-0.07, 0.010)], MID)
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.cylinder((sx * 0.052, sy * 0.055, z0), (sx * 0.052, sy * 0.055, z0 - 0.005), 0.008, BLACK, seg=6)
    return b.build(NAME + "_Bracket")


def make_beam():
    b = Builder()
    sec = chamfer_rect(BEAM_W, BEAM_H, 0.010)
    nose = chamfer_rect(BEAM_W * 0.7, BEAM_H * 0.7, 0.008, BEAM_H * 0.15)
    # 앞(-Y) · 뒤 끝은 조금 가늘어진다
    b.prism((0, 0.46, 0), (0, -0.46, 0), [(x, z) for x, z in sec], DARK, cap_a=False, cap_c=False)
    b.prism((0, -0.46, 0), (0, -0.50, 0), [(x, z) for x, z in sec], DARK, cap_a=False, sec_c=[(x, z) for x, z in nose])
    b.prism((0, 0.46, 0), (0, 0.50, 0), [(x, z) for x, z in sec], DARK, cap_a=False, sec_c=[(x, z) for x, z in nose])
    # 윗면 가운데 줄(보강 · 배선 덮개)
    b.prism((0, 0.40, BEAM_H), (0, -0.40, BEAM_H), [(-0.015, 0.0), (0.015, 0.0), (0.012, 0.008), (-0.012, 0.008)], MID)
    return b.build(NAME + "_Beam")


def make_lug():
    b = Builder()
    for s in (-1, 1):
        x0, x1 = (BEAM_W * 0.5 - 0.002, PLATE_IN - 0.001) if s > 0 else (-PLATE_IN + 0.001, -BEAM_W * 0.5 + 0.002)
        b.cylinder((x0, 0, 0), (x1, 0, 0), 0.022, MID, seg=SEG)
    return b.build(NAME + "_Lug")


def make_sway():
    b = Builder()
    # 발(고무 패드) → 나사 기둥 → 위 팔(빔 옆까지 -X)
    b.cylinder((0, 0, 0), (0, 0, 0.006), 0.016, BLACK, seg=12)
    b.cylinder((0, 0, 0.006), (0, 0, SWAY_H - 0.004), 0.0065, STEEL, seg=10, cap_a=False)
    b.cylinder((0, 0, SWAY_H - 0.016), (0, 0, SWAY_H - 0.010), 0.011, STEEL, seg=6)   # 잠금 너트
    b.box((-SWAY_REACH, -0.012, SWAY_H - 0.010), (0.012, 0.012, SWAY_H + 0.002), DARK)
    return b.build(NAME + "_Sway")


def make_cylinder():
    b = Builder()
    b.cylinder((-0.028, 0, 0), (0.028, 0, 0), 0.022, MID, seg=SEG)            # 뒤 눈(트러니언)
    b.cylinder((0, -0.018, 0), (0, -0.040, 0), 0.020, DARK, r1=0.030, cap_a=False, seg=SEG)
    b.cylinder((0, -0.040, 0), (0, -0.200, 0), 0.030, DARK, cap_a=False, cap_c=False, seg=SEG)
    b.cylinder((0, -0.200, 0), (0, -0.222, 0), 0.0305, YELLOW, cap_a=False, cap_c=False, seg=SEG)
    b.cylinder((0, -0.222, 0), (0, -0.262, 0), 0.030, DARK, cap_a=False, seg=SEG)
    b.cylinder((0, -0.262, 0), (0, -CYL_LEN, 0), 0.024, MID, cap_a=False, seg=SEG)   # 그랜드(로드 나오는 곳)
    b.cylinder((0.030, -0.06, 0), (0.030, -0.18, 0), 0.006, STEEL, seg=8)          # 유압 배관
    return b.build(NAME + "_Cylinder")


def make_rod():
    b = Builder()
    b.cylinder((-0.030, 0, 0), (0.030, 0, 0), 0.019, MID, seg=SEG)            # 로드 눈(팔 사이 관에 끼움)
    b.cylinder((0, -0.016, 0), (0, -ROD_LEN, 0), 0.013, STEEL, seg=SEG)
    return b.build(NAME + "_Rod")


# ───────────── 텍스처 ─────────────

def noise(h, w, seed, scale):
    g = np.random.default_rng(seed)
    small = g.random((max(h // scale, 2), max(w // scale, 2)))
    ys = np.linspace(0, small.shape[0] - 1, h)
    xs = np.linspace(0, small.shape[1] - 1, w)
    y0 = np.floor(ys).astype(int); x0 = np.floor(xs).astype(int)
    y1 = np.minimum(y0 + 1, small.shape[0] - 1); x1 = np.minimum(x0 + 1, small.shape[1] - 1)
    fy = (ys - y0)[:, None]; fx = (xs - x0)[None, :]
    a = small[y0][:, x0]; b = small[y0][:, x1]; c = small[y1][:, x0]; d = small[y1][:, x1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def fill(img, t, c, seed, var=0.05):
    x0, y0, x1, y1 = (int(round(v * TEX)) for v in t)
    h, w = y1 - y0, x1 - x0
    n = noise(h, w, seed, 4)
    img[y0:y1, x0:x1] = np.tile(c, (h, w, 1)).astype(np.float32) * (1 - var + 2 * var * n)[..., None]


def paint():
    img = np.zeros((TEX, TEX, 3), np.float32)
    fill(img, DARK, C_DARK, 1, 0.06)
    fill(img, MID, C_MID, 2, 0.05)
    fill(img, STEEL, C_STEEL, 3, 0.03)
    fill(img, YELLOW, C_YELLOW, 4, 0.04)
    fill(img, BLACK, C_BLACK, 5, 0.08)
    im = bpy.data.images.new(NAME + "_Albedo", TEX, TEX, alpha=False)
    rgba = np.ones((TEX, TEX, 4), np.float32)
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
    bsdf.inputs["Metallic"].default_value = 0.6
    bsdf.inputs["Roughness"].default_value = 0.45
    for o in objs:
        o.data.materials.append(mat)
    return mat


def write_fbx(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, NAME + ".fbx"), use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_scale_options='FBX_SCALE_UNITS',
                             mesh_smooth_type='OFF', path_mode='RELATIVE', add_leaf_bones=False, bake_anim=False)
    # 부품 원점 · 축을 코드가 맞추므로 메시에 축 · 단위를 굽는다(오브젝트 회전 0 · 크기 1 — 유니티 설치기가 메시만 가져다 쓴다)


# ───────────── 미리보기: 조립 예시 ─────────────

def place(src, name, loc, along=None, scale=(1, 1, 1), up=Vector((0, 0, 1))):
    """src 메시를 복제해 loc에 둔다. along이면 부품의 -Y를 그 방향으로."""
    o = bpy.data.objects.new(name, src.data)
    bpy.context.scene.collection.objects.link(o)
    o.location = loc
    if along is not None:
        o.rotation_mode = 'QUATERNION'
        o.rotation_quaternion = (-Vector(along)).to_track_quat('Y', 'Z')
    o.scale = scale
    return o


def demo(parts, x_off, theta_deg, size=(0.74, 2.76, 0.69), R=0.76):
    """한쪽 레일(무장 RGP 크기) — 접힌 기준 무장 윗면 z = 0, 천장 z = PIN_UP + PIN_DROP."""
    w, L, h = size
    a = min(L * 0.25, 0.6)
    th = math.radians(theta_deg)
    d = Vector((0, math.cos(th), -math.sin(th)))   # 경첩 → 캐리어(접힘 = +Y 뒤)
    delta = R * (d - Vector((0, 1, 0)))
    zp = PIN_UP
    ceil = zp + PIN_DROP
    demo_objs = []
    # 천장(무장창 천장 판)과 무장(상자)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x_off, -0.3, ceil + 0.02))
    c = bpy.context.active_object; c.scale = (0.9, 3.6, 0.04); demo_objs.append(c)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(x_off, delta.y, -h * 0.5 + delta.z))
    wpn = bpy.context.active_object; wpn.scale = (w, L, h); demo_objs.append(wpn)
    off = Vector((x_off, 0, 0))
    # 캐리어(무장과 같이 움직임)
    place(parts["Beam"], "beam", off + delta, scale=(1, 2 * a + 0.16, 1))
    for s in (-1, 1):
        place(parts["Lug"], "lug", off + delta + Vector((0, s * a, zp)))
        for sz in (-1, 1):
            o = place(parts["Sway"], "sway", off + delta + Vector((s * 0.10, sz * (a - 0.12), 0.0)), scale=(s, 1, 1))
    # 팔 · 경첩 받침
    hinges = []
    for s in (-1, 1):   # -1 = 앞(-Y)
        cp = Vector((0, s * a, zp))
        hg = cp - Vector((0, R, 0))
        hinges.append(hg)
        place(parts["Bracket"], "br", off + hg)
        place(parts["Arm"], "arm", off + hg, along=d, scale=(1, R / L0, 1))
    # 작동기(앞 팔)
    hf = hinges[0]
    A = hf + Vector((0, ACT_BACK * R, ACT_UP * R))
    P = hf + d * (ROD_AT * R)
    k = R / L0
    place(parts["Cylinder"], "cyl", off + A, along=P - A, scale=(1, k, 1))
    place(parts["Rod"], "rod", off + P, along=A - P, scale=(1, k, 1))
    for o in demo_objs:
        o.data.materials.append(DEMO_MAT)
    return (A - P).length


def preview(parts, path):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_shadows = True
    sc.display.shading.shadow_intensity = 0.3
    sc.display.shading.show_cavity = True
    sc.display.shading.show_backface_culling = True   # 유니티처럼 뒷면을 안 그려 면 방향 확인
    sc.render.resolution_x, sc.render.resolution_y = 1400, 900
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.45, 0.5, 0.56)
    for i, th in enumerate((0, 35, 70)):
        ln = demo(parts, i * 1.3, th)
        print("DEMO", th, "actuator length", round(ln, 3))
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.lens = 35
    tgt = Vector((1.3, -0.4, -0.2))
    shots = {
        "below34": ((4.6, -3.6, -1.6), tgt),
        "side": ((6.5, -0.4, -0.25), tgt),
        "close": ((3.6, -1.9, -0.55), Vector((2.6, -0.85, -0.15))),
    }
    for nm, (e, a) in shots.items():
        cam.location = Vector(e)
        cam.rotation_euler = (Vector(a) - Vector(e)).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = path + "_" + nm + ".png"
        bpy.ops.render.render(write_still=True)
    # 부품 하나씩(조립 예시 숨기고)
    for o in list(sc.objects):
        if o.type == 'MESH' and o.name not in [p.name for p in parts.values()]:
            o.hide_render = True
    for i, p in enumerate(parts.values()):
        p.location = (i * 0.35 - 1.0, 0, 0)
    cam.location = Vector((0.2, -2.6, 0.9))
    cam.rotation_euler = (Vector((0.05, 0, 0)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = path + "_parts.png"
    bpy.ops.render.render(write_still=True)


DEMO_MAT = None

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    parts = {
        "Arm": make_arm(), "Bracket": make_bracket(), "Beam": make_beam(), "Lug": make_lug(),
        "Sway": make_sway(), "Cylinder": make_cylinder(), "Rod": make_rod(),
    }
    im = paint()
    material(parts.values(), im)
    tris = 0
    for k, o in parts.items():
        t = sum(len(p.vertices) - 2 for p in o.data.polygons)
        tris += t
        print("PART", k, "tris", t)
    print("TRIS(one each)", tris)
    write_fbx(list(parts.values()))
    if os.environ.get("ACO_F35BRAIL_PREVIEW"):
        DEMO_MAT = bpy.data.materials.new("demo")
        DEMO_MAT.diffuse_color = (0.55, 0.57, 0.6, 1.0)
        preview(parts, os.environ["ACO_F35BRAIL_PREVIEW"])
    print("DONE")
