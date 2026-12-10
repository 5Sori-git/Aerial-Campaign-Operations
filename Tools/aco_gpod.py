# -*- coding: utf-8 -*-
"""GPOD(건 포드) 파일런 모델 — 특수무장 바깥 파일런 좌우에 같은 포드 하나씩. 기총을 쏘면 같이 쏜다(같은 탄 · 평행).
RGP · TLP와 같은 계열(파일런 좌표 · 걸이 자리 · FBX 내보내기 · 텍스처 페이지 그리기는 aco_rgp_pod.py를 쓴다).
형상(사용자가 올린 SUU-23 계열 사진처럼 — 2026-12-09 "옆에 붙인 것 떼고 배기 구멍 하나만"):
 - 길쭉한 원통 몸통(지름 0.4 m, 길이 약 3.6 m). 꼬리는 둥근 돔.
 - 앞쪽은 축 그대로 고르게 좁아지고, 앞 끝은 둥근 테. 위쪽만 노즈 면을 그대로 앞으로 뽑은 가드가 포구 위를 덮고(2026-12-09 사용자 "가드는 몸체에서 익스트루드"),
   가드 양 끝은 아래 · 뒤로 부드럽게 휘어 테로 이어진다(사용자 그림 — 사선으로 자르지 않는다). 테 밖으로 포신 묶음 앞 끝(죔쇠 원판 + 포구 여섯)이 나온다.
   바깥 면 · 테 · 안쪽 벽이 몸통과 꼭짓점을 같이 쓰는 한 덩어리(닫힌 입체).
 - 윗면 가운데 걸이 받침(스트롱백) 위에 걸이 둘(RGP와 같은 자리 · 모양). 흔들림 받침 패드는 뗐다(사용자 "검은 것 지워").
 - 왼쪽 위 어깨에 배기구 하나(몸통에 뚫린 직사각 구멍 — 어두운 벽과 바닥). 다른 덧붙인 부품은 없다.
 - 포신 묶음(ACO_GPOD_Barrels — 따로 된 오브젝트, 원점 = 회전축 위 노즈 바닥 자리): 6연장 포신 · 가운데 축 · 앞 죔쇠. Unity에서 포드 앞뒤 축으로 돌린다.
표기는 모두 텍스처에 직접 그리고 모두 가공이다(실제 제품 이름 없음). 오른쪽 옆면은 그대로, 왼쪽 옆면은 180° 돌려 그린다(둘레 UV가 아래에서 오른쪽 → 위 → 왼쪽으로 돈다).
플레이어 기체에 다는 외형이라 저폴리로 줄이지 않는다.
실행: blender --background --factory-startup --python Tools/aco_gpod.py -- [미리보기 폴더]   (ACO_GPOD_OUT으로 다른 폴더에 만들 수 있다)
좌표: 바깥 파일런 로컬. +y 기수, +z 위, +x 오른쪽, 단위 m. Unity에서 파일런 아래에 Transform 0으로 넣으면 제자리다(RGP와 같다).
포구 가운데(탄이 나오는 점 — 포신 묶음 앞 끝)는 끝에 MUZZLE 줄로 찍는다."""
import math
import os
import sys

import bmesh
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import aco_rgp_pod as rgp  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_GPOD_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "GPOD"))
rgp.OUT = OUT
NAME = "ACO_GPOD"

TOP = rgp.TOP            # 걸이 받침 윗면 높이(-0.40) — 파일런 아래 끝이 z -0.354
SB_H = 0.03              # 걸이 받침(스트롱백) 높이
SB_Y = (0.10, 0.98)      # 걸이 받침 앞뒤
SB_W = 0.11
R = 0.20                 # 몸통 반지름
AXIS_Z = TOP - SB_H - R  # 몸통 축 높이
SEG = 48                 # 둘레 분할
LUGS = rgp.LUGS          # 걸이 두 자리(y) — 파일런에 맞는 자리라 그대로
# 몸통(노즈 · 포신 포함)은 아래 치수로 만든 뒤 BODY_DY만큼 앞으로 옮긴다 — 걸이 받침 · 걸이(MOUNT 묶음)는 제자리.
# 사진처럼 걸이가 몸통 뒤쪽에 오게(2026-12-09 사용자 "고리는 좀 뒤쪽에").
BODY_DY = 0.75
MOUNT = 2                # 걸이 받침 · 걸이 면 묶음 번호(옮기지 않는다)

# 텍스처: 2048 × 1024 한 장, 4.0 × 2.0 m(1 m = 512픽셀). 아래쪽 띠 = 몸통 둘레 펼침, 위쪽 = 작은 부품 색 자리
ATLAS_W, ATLAS_H = 4.0, 2.0
TEX_W, TEX_H = 2048, 1024
U0 = 0.05                # 몸통 띠 시작 u(y = Y_TAIL)
V0 = 0.05                # 몸통 띠 시작 v(맨 아래 이음)
Y_TAIL = -1.75
PLAIN = (0.40, 1.75)     # 작은 부품 도장면
DARK = (0.80, 1.75)      # 구멍 · 노즈 속
METAL = (1.20, 1.75)     # 포신(건메탈)
RUBBER = (1.60, 1.75)    # 받침 패드
KIND_BODY, KIND_PLAIN, KIND_DARK, KIND_METAL, KIND_RUBBER = 0, 1, 2, 3, 4
PATCH = {KIND_PLAIN: PLAIN, KIND_DARK: DARK, KIND_METAL: METAL, KIND_RUBBER: RUBBER}

# 몸통 옆모습(y, 반지름, 가운데 높이(축에서), 꺾임). 꺾임 = 그 점에서 면이 각진다
TAIL_Y, TAIL_LEN = -1.40, 0.32
NOSE = [   # 축 그대로 고르게 좁아진다
    (1.10, 0.200, 0.0),
    (1.30, 0.192, 0.0),
    (1.46, 0.172, 0.0),
    (1.60, 0.143, 0.0),
]
# 노즈 앞 끝 = 둥근 테(LIP_Y). 위쪽만 가드로 앞으로 뽑아 나오고(GUARD_Y), 가드 양 끝은 아래 · 뒤로 부드럽게 휘어 테로 이어진다
#   (사용자 그림 2026-12-09 — 사선으로 자르지 않는다). 바깥 반지름은 NOSE 끝(1.60)에서 TIP_R 표를 따라 이어진다.
#   끝 y = LIP_Y + (GUARD_Y - LIP_Y) · w, w = 맨 위에서 ±GUARD_CORE까지 1, ±(GUARD_CORE + GUARD_BLEND)에서 0, 그 사이 smoothstep
TIP_R = ((1.60, 0.143), (1.68, 0.130), (1.76, 0.120), (1.84, 0.114), (1.92, 0.111))
LIP_Y, GUARD_Y = 1.72, 1.90
GUARD_CORE, GUARD_BLEND = math.radians(62), math.radians(45)
TIP_STEPS = 10                 # 노즈 끝 구간 앞뒤 분할
RIM_T = 0.022                 # 노즈 끝 테 두께(안쪽 벽 = 바깥 - RIM_T)
VENT_Y = (0.78, 1.02)    # 배기구 앞뒤(몸통 원통 구간)
VENT_K = (28, 33)        # 배기구 둘레 칸(48칸 중 — 왼쪽 위 어깨)
VENT_DEPTH = 0.05


def profile():
    pts = []
    for i in range(9):   # 꼬리 돔(타원 1/4) — 끝은 뾰족하지 않게 작은 원판으로 닫는다
        a = math.radians(90 - i * 90 / 8)
        pts.append((TAIL_Y - TAIL_LEN * math.sin(a), max(R * math.cos(a), 0.0), 0.0, i == 0))
    pts[0] = (pts[0][0], 0.0, 0.0, True)
    pts.append((VENT_Y[0], R, 0.0, False))
    pts.append((VENT_Y[1], R, 0.0, False))
    for k, (y, r, c) in enumerate(NOSE):
        pts.append((y, r, c, k == len(NOSE) - 1))
    return pts

FLOOR_Y = 1.56           # 노즈 속 바닥(포신이 여기서 나온다)
NOSE_Y, NOSE_R, NOSE_C = NOSE[-1]
MUZZLE_Z = AXIS_Z + NOSE_C

# 포신 묶음(노즈 속 — 끝만 조금 나온다)
BARRELS = 6
CLUSTER_R = 0.046
BARREL_R = 0.0145
BORE_R = 0.0080
BARREL_Y = (FLOOR_Y, 1.83)
CLAMP = (1.775, 1.805)
CLAMP_R = 0.070
SPINDLE_R = 0.022


def _tip_table():
    """노즈 끝 반지름 표 + 점마다 기울기(이웃 두 점 차이 — 앞 점은 NOSE 마지막 구간 기울기라 몸통과 꺾임 없이 이어진다)."""
    pts = [(NOSE[-2][0], NOSE[-2][1])] + list(TIP_R)
    out = []
    for i in range(1, len(pts)):
        y, r = pts[i]
        a = pts[i - 1]
        b = pts[i + 1] if i + 1 < len(pts) else pts[i]
        out.append((y, r, (b[1] - a[1]) / (b[0] - a[0])))
    return out


def tip_r(y, deriv=False):
    """노즈 끝 바깥 반지름(Hermite — 반지름과 기울기가 모두 이어진다: 둘레 띠 무늬가 생기지 않는다). deriv = 기울기 dr/dy."""
    tab = _tip_table()
    for (ya, ra, ma), (yb, rb, mb) in zip(tab, tab[1:]):
        if y <= yb + 1e-9:
            h = yb - ya
            s = min(max((y - ya) / h, 0.0), 1.0)
            if deriv:
                return ((6 * s * s - 6 * s) * ra + (3 * s * s - 4 * s + 1) * h * ma + (-6 * s * s + 6 * s) * rb + (3 * s * s - 2 * s) * h * mb) / h
            return ((2 * s ** 3 - 3 * s * s + 1) * ra + (s ** 3 - 2 * s * s + s) * h * ma + (-2 * s ** 3 + 3 * s * s) * rb + (s ** 3 - s * s) * h * mb)
    return tab[-1][2] if deriv else tab[-1][1]


def tip_normal(p):
    """노즈 끝 바깥 면(회전면 r = tip_r(y)) 위의 점이면 그 곡면의 법선(파일런 좌표), 아니면 None — 휘는 가드 구간까지 매끈하게."""
    x, y, z = p
    if y < NOSE[-1][0] - 1e-6:
        return None
    r = math.hypot(x, z - AXIS_Z)
    if r < 1e-6 or abs(r - tip_r(y)) > 2e-4:
        return None
    n = (x / r, -tip_r(y, True), (z - AXIS_Z) / r)
    k = math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2)
    return (n[0] / k, n[1] / k, n[2] / k)


def body_uv(y, t):
    # v는 둘레를 거꾸로 센다(t가 커질수록 작아진다) — 파일런 좌표 +x가 기체 왼쪽이라 t 그대로면 Unity에서 글자가 거울상이 된다(2026-12-10 렌더 확인)
    return (U0 + (y - Y_TAIL), V0 + R * (math.tau - t))


def oriented(pts, toward, uvs):
    """pts가 toward 점 쪽을 보게(필요하면 uv와 같이) 뒤집는다."""
    n = normal(pts)
    fc = [sum(q[i] for q in pts) / len(pts) for i in range(3)]
    if n[0] * (toward[0] - fc[0]) + n[1] * (toward[1] - fc[1]) + n[2] * (toward[2] - fc[2]) < 0:
        return list(reversed(pts)), list(reversed(uvs))
    return pts, uvs


def normal(poly):
    a, b, c = poly[0], poly[1], poly[2]
    return ((b[1] - a[1]) * (c[2] - a[2]) - (b[2] - a[2]) * (c[1] - a[1]),
            (b[2] - a[2]) * (c[0] - a[0]) - (b[0] - a[0]) * (c[2] - a[2]),
            (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]))


class Mesh:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UV")
        self.grp = self.bm.faces.layers.int.new("grp")   # 스무스 묶음 — 다른 묶음끼리 만나는 모서리는 늘 각지게
        self.group = 0

    def face(self, pts, uvs, smooth=False):
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs)
        f.smooth = smooth
        f[self.grp] = self.group
        for loop, uv in zip(f.loops, uvs):
            loop[self.uv].uv = uv
        return f

    def kind_face(self, pts, kind, smooth=False):
        c = PATCH[kind]
        return self.face(pts, [c] * len(pts), smooth)

    def facing(self, pts, toward, kind, smooth=False):
        """면이 toward 점 쪽을 보게 순서를 맞춘다."""
        n = normal(pts)
        fc = [sum(q[i] for q in pts) / len(pts) for i in range(3)]
        if n[0] * (toward[0] - fc[0]) + n[1] * (toward[1] - fc[1]) + n[2] * (toward[2] - fc[2]) < 0:
            pts = list(reversed(pts))
        return self.kind_face(pts, kind, smooth)

    def solid(self, polys, kind=KIND_PLAIN):
        """닫힌 작은 덩어리: 면마다 덩어리 가운데에서 바깥을 보게 순서를 맞춘다."""
        allp = [q for poly in polys for q in poly]
        c = [sum(q[i] for q in allp) / len(allp) for i in range(3)]
        for poly in polys:
            fc = [sum(q[i] for q in poly) / len(poly) for i in range(3)]
            self.facing(poly, [2 * fc[i] - c[i] for i in range(3)], kind)

    def box(self, c, s, kind=KIND_PLAIN):
        x, y, z = c
        hx, hy, hz = s[0] / 2, s[1] / 2, s[2] / 2
        p = [(x + sx * hx, y + sy * hy, z + sz * hz) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        self.solid([[p[i] for i in q] for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))], kind)

    def tube(self, c, r_out, r_in, y0, y1, n, kind, cap_back=True):
        """y축 방향 원통(가운데 c = (x, z)). r_in > 0이면 앞 끝을 고리 + 움푹한 어두운 원판(총구)으로."""
        cx, cz = c
        ring = lambda r, y: [(cx + r * math.cos(k * math.tau / n), y, cz + r * math.sin(k * math.tau / n)) for k in range(n)]
        a, b = ring(r_out, y0), ring(r_out, y1)
        for k in range(n):
            k2 = (k + 1) % n
            mid = ((a[k][0] + a[k2][0]) / 2, y0, (a[k][2] + a[k2][2]) / 2)
            self.facing([a[k], b[k], b[k2], a[k2]], (cx + 3 * (mid[0] - cx), y0, cz + 3 * (mid[2] - cz)), kind, True)
        if cap_back:
            self.facing(a, (cx, y0 - 1, cz), kind)
        if r_in > 0:   # 총구: 앞 고리 → 구멍 벽(어두움, 깊이 2 cm) → 구멍 바닥
            inner, deep = ring(r_in, y1), ring(r_in, y1 - 0.02)
            for k in range(n):
                k2 = (k + 1) % n
                self.facing([b[k], inner[k], inner[k2], b[k2]], (cx, y1 + 1, cz), kind)
                self.facing([inner[k], deep[k], deep[k2], inner[k2]], (cx, y1 - 0.01, cz), KIND_DARK, True)
            self.facing(deep, (cx, y1 + 1, cz), KIND_DARK)
        else:
            self.facing(b, (cx, y1 + 1, cz), kind)

    def finish(self, pivot=(0.0, 0.0, 0.0), normal_fn=None):
        """파일런 좌표 → 블렌더 좌표(rgp.to_blender — 뒤집기라 면 방향을 다시 바꾼다), 원점 = pivot."""
        # 같은 자리 꼭짓점을 합치고(매끈한 면이 이어지게 — UV는 면 모서리마다 그대로), 35°보다 꺾인 모서리는 각지게
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts[:], dist=1e-6)
        grp = self.bm.faces.layers.int.get("grp")
        for e in self.bm.edges:
            if e.is_manifold and (e.calc_face_angle(0.0) > math.radians(35) or e.link_faces[0][grp] != e.link_faces[1][grp]):
                e.smooth = False
        for v in self.bm.verts:
            dy = 0.0 if v.link_faces and all(f[grp] == MOUNT for f in v.link_faces) else BODY_DY
            p = (v.co.x - pivot[0], v.co.y + dy - pivot[1], v.co.z - pivot[2])
            v.co = rgp.to_blender(p)
        bmesh.ops.reverse_faces(self.bm, faces=self.bm.faces[:])
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        if normal_fn:   # 곡면 식으로 법선을 직접 준다(매끈한 면 모서리만 — 각진 모서리는 그대로)
            normals = [tuple(c.vector) for c in me.corner_normals]
            for poly in me.polygons:   # 면의 꼭짓점이 모두 곡면 위일 때만(테처럼 곡면과 모서리를 나누는 면은 제 법선 그대로 — 모서리가 산다)
                if not poly.use_smooth:
                    continue
                ns = []
                for li in poly.loop_indices:
                    b = me.vertices[me.loops[li].vertex_index].co
                    ns.append((li, normal_fn((-b[0] + pivot[0], b[2] + pivot[1] - BODY_DY, -b[1] + pivot[2]))))
                if all(n for _, n in ns):
                    for li, n in ns:
                        normals[li] = rgp.to_blender(n)
            me.normals_split_custom_set(normals)
        obj = rgp.link(me)
        obj.location = rgp.to_blender(pivot)
        return obj


def ring_pts(r, y, c=0.0, n=SEG):
    """둘레 n + 1점(t = 0 맨 아래 → 오른쪽 → 위 → 왼쪽 → 다시 아래). c = 축에서 가운데 높이."""
    pts = []
    for k in range(n + 1):
        t = k * math.tau / n
        a = t - math.pi / 2
        pts.append(((r * math.cos(a), y, AXIS_Z + c + r * math.sin(a)), t))
    return pts


def build_body():
    m = Mesh(NAME)
    prof = profile()
    for i in range(len(prof) - 1):
        y0, r0, c0, _ = prof[i]
        y1, r1, c1, _ = prof[i + 1]
        a, b = ring_pts(r0, y0, c0), ring_pts(r1, y1, c1)
        vent = abs(y0 - VENT_Y[0]) < 1e-6 and abs(y1 - VENT_Y[1]) < 1e-6
        for k in range(SEG):
            if vent and VENT_K[0] <= k < VENT_K[1]:
                continue
            (p0, t0), (p1, t1) = a[k], a[k + 1]
            (q0, _), (q1, _) = b[k], b[k + 1]
            uvs = [body_uv(y0, t0), body_uv(y1, t0), body_uv(y1, t1), body_uv(y0, t1)]
            if r0 == 0:          # 꼬리 끝 = 한 점에서 모이는 삼각형(같은 감김 순서)
                m.face([p0, q0, q1], uvs[:3], True)
            else:
                m.face([p0, q0, q1, p1], uvs, True)

    # 배기구: 구멍 둘레 벽(어두움) + 바닥
    def vp(y, k, depth):
        t = k * math.tau / SEG
        a = t - math.pi / 2
        r = R - depth
        return (r * math.cos(a), y, AXIS_Z + r * math.sin(a))
    k0, k1 = VENT_K
    y0, y1 = VENT_Y
    kc = (k0 + k1) / 2
    centre = vp((y0 + y1) / 2, kc, VENT_DEPTH / 2)
    for k in range(k0, k1):      # 앞뒤 벽
        for y in (y0, y1):
            m.facing([vp(y, k, 0), vp(y, k + 1, 0), vp(y, k + 1, VENT_DEPTH), vp(y, k, VENT_DEPTH)], centre, KIND_DARK)
    for k in (k0, k1):           # 위아래 벽
        m.facing([vp(y0, k, 0), vp(y1, k, 0), vp(y1, k, VENT_DEPTH), vp(y0, k, VENT_DEPTH)], centre, KIND_DARK)
    far = vp((y0 + y1) / 2, kc, -1.0)
    for k in range(k0, k1):      # 바닥(바깥을 본다)
        m.facing([vp(y0, k, VENT_DEPTH), vp(y1, k, VENT_DEPTH), vp(y1, k + 1, VENT_DEPTH), vp(y0, k + 1, VENT_DEPTH)], far, KIND_DARK)
    # 배기구 안 가름판 셋(어두운 바닥 위 — 결이 보이게)
    for j in range(1, 4):
        y = y0 + (y1 - y0) * j / 4
        m.solid([[vp(y - 0.006, k0, 0.004), vp(y - 0.006, k1, 0.004), vp(y - 0.006, k1, VENT_DEPTH), vp(y - 0.006, k0, VENT_DEPTH)],
                 [vp(y + 0.006, k0, 0.004), vp(y + 0.006, k1, 0.004), vp(y + 0.006, k1, VENT_DEPTH), vp(y + 0.006, k0, VENT_DEPTH)],
                 [vp(y - 0.006, k0, 0.004), vp(y + 0.006, k0, 0.004), vp(y + 0.006, k1, 0.004), vp(y - 0.006, k1, 0.004)],
                 [vp(y - 0.006, k0, VENT_DEPTH), vp(y + 0.006, k0, VENT_DEPTH), vp(y + 0.006, k1, VENT_DEPTH), vp(y - 0.006, k1, VENT_DEPTH)],
                 [vp(y - 0.006, k0, 0.004), vp(y + 0.006, k0, 0.004), vp(y + 0.006, k0, VENT_DEPTH), vp(y - 0.006, k0, VENT_DEPTH)],
                 [vp(y - 0.006, k1, 0.004), vp(y + 0.006, k1, 0.004), vp(y + 0.006, k1, VENT_DEPTH), vp(y - 0.006, k1, VENT_DEPTH)]], KIND_DARK)

    # 노즈 끝: 비스듬히 잘린 앞부분(바깥 면 · 테 · 안쪽 벽) → 노즈 속 바닥. 칸마다 같은 s(0~1) 격자라 둘레로 이어진 한 덩어리
    def cut_y(k):
        off = abs(k * math.tau / SEG - math.pi)          # 맨 위(t = π)에서 떨어진 각도
        w = min(max((GUARD_CORE + GUARD_BLEND - off) / GUARD_BLEND, 0.0), 1.0)
        w = w * w * (3 - 2 * w)
        return LIP_Y + (GUARD_Y - LIP_Y) * w

    def P(r, y, k):
        a = k * math.tau / SEG - math.pi / 2
        return (r * math.cos(a), y, AXIS_Z + r * math.sin(a))

    y0 = NOSE_Y
    ys = lambda k: [y0 + (cut_y(k) - y0) * j / TIP_STEPS for j in range(TIP_STEPS + 1)]
    axis = lambda y: (0.0, y, MUZZLE_Z)
    for k in range(SEG):
        tk, tk1 = k * math.tau / SEG, (k + 1) * math.tau / SEG
        ya_, yb_ = ys(k), ys(k + 1)
        for j in range(TIP_STEPS):
            o = [P(tip_r(ya_[j]), ya_[j], k), P(tip_r(ya_[j + 1]), ya_[j + 1], k), P(tip_r(yb_[j + 1]), yb_[j + 1], k + 1), P(tip_r(yb_[j]), yb_[j], k + 1)]
            mid = [sum(q[i] for q in o) / 4 for i in range(3)]
            uvs = [body_uv(ya_[j], tk), body_uv(ya_[j + 1], tk), body_uv(yb_[j + 1], tk1), body_uv(yb_[j], tk1)]
            m.face(*oriented(o, (mid[0] * 4, mid[1], AXIS_Z + (mid[2] - AXIS_Z) * 4), uvs), smooth=True)
            i_ = [P(tip_r(ya_[j]) - RIM_T, ya_[j], k), P(tip_r(ya_[j + 1]) - RIM_T, ya_[j + 1], k),
                  P(tip_r(yb_[j + 1]) - RIM_T, yb_[j + 1], k + 1), P(tip_r(yb_[j]) - RIM_T, yb_[j], k + 1)]
            m.facing(i_, axis(mid[1]), KIND_DARK, True)
        ea, eb = ya_[-1], yb_[-1]
        rim = [P(tip_r(ea), ea, k), P(tip_r(ea) - RIM_T, ea, k), P(tip_r(eb) - RIM_T, eb, k + 1), P(tip_r(eb), eb, k + 1)]
        fc = [sum(q[i] for q in rim) / 4 for i in range(3)]
        m.group = 1   # 테 = 따로 묶음(테 안에서는 스무스, 바깥 · 안쪽과의 모서리는 각지게 — 사용자 "모서리는 살려줘")
        m.facing(rim, (fc[0], fc[1] + 1.0, fc[2]), KIND_PLAIN, True)
        m.group = 0
        # 노즈 속 벽: 바닥 → 잘린 구간 시작(y0)
        m.facing([P(tip_r(y0) - RIM_T, FLOOR_Y, k), P(tip_r(y0) - RIM_T, y0, k), P(tip_r(y0) - RIM_T, y0, k + 1), P(tip_r(y0) - RIM_T, FLOOR_Y, k + 1)],
                 axis((y0 + FLOOR_Y) / 2), KIND_DARK, True)
        # 노즈 끝 고리(y0)에서 바깥 몸통과 안쪽 벽 사이를 막는 면은 없다 — 바깥(NOSE 마지막 고리)과 위 격자가 꼭짓점을 같이 쓴다
    m.facing([P(tip_r(y0) - RIM_T, FLOOR_Y, k) for k in range(SEG)], (0.0, FLOOR_Y + 1.0, MUZZLE_Z), KIND_DARK)

    # 걸이 받침(스트롱백) · 걸이 둘(제자리 — MOUNT 묶음)
    m.group = MOUNT
    m.box((0, (SB_Y[0] + SB_Y[1]) / 2, TOP - SB_H / 2 - 0.004), (SB_W, SB_Y[1] - SB_Y[0], SB_H + 0.008))
    for y in LUGS:
        m.box((0, y, TOP + 0.006), (0.075, 0.14, 0.02))
        # 걸이 고리: 한 덩어리로 휜 띠(바깥 · 안 · 양옆 · 두 끝) — RGP와 같은 크기(반지름 0.029~0.049, -20°~200°)
        cz = TOP + 0.026
        steps = 9
        L = lambda r, k, x: (x, y + r * math.cos(math.radians(-20 + k * 220 / steps)), cz + r * math.sin(math.radians(-20 + k * 220 / steps)))
        mid = lambda k: L(0.039, k, 0.0)
        for k in range(steps):
            c = mid(k + 0.5)
            away = (0.0, y + (c[1] - y) * 3, cz + (c[2] - cz) * 3)
            m.facing([L(0.049, k, -0.016), L(0.049, k + 1, -0.016), L(0.049, k + 1, 0.016), L(0.049, k, 0.016)], away, KIND_PLAIN, True)
            m.facing([L(0.029, k, -0.016), L(0.029, k + 1, -0.016), L(0.029, k + 1, 0.016), L(0.029, k, 0.016)], (0.0, y, cz), KIND_PLAIN, True)
            for x in (-0.016, 0.016):
                m.facing([L(0.029, k, x), L(0.049, k, x), L(0.049, k + 1, x), L(0.029, k + 1, x)], (x * 4, c[1], c[2]), KIND_PLAIN)
        for k, kn in ((0, 1), (steps, steps - 1)):
            here, nb = mid(k), mid(kn)
            m.facing([L(0.029, k, -0.016), L(0.049, k, -0.016), L(0.049, k, 0.016), L(0.029, k, 0.016)],
                     tuple(2 * here[i] - nb[i] for i in range(3)), KIND_PLAIN)
    m.group = 0
    return m


def build_barrels():
    m = Mesh(NAME + "_Barrels")
    for i in range(BARRELS):
        a = i * math.tau / BARRELS + math.pi / 2
        c = (CLUSTER_R * math.cos(a), MUZZLE_Z + CLUSTER_R * math.sin(a))
        m.tube(c, BARREL_R, BORE_R, BARREL_Y[0], BARREL_Y[1], 14, KIND_METAL)
    m.tube((0.0, MUZZLE_Z), SPINDLE_R, 0.0, BARREL_Y[0], CLAMP[1], 20, KIND_METAL)
    m.tube((0.0, MUZZLE_Z), CLAMP_R, 0.0, CLAMP[0], CLAMP[1], 32, KIND_METAL)
    m.tube((0.0, MUZZLE_Z), CLAMP_R, 0.0, FLOOR_Y + 0.05, FLOOR_Y + 0.08, 32, KIND_METAL)
    return m.finish(pivot=(0.0, FLOOR_Y + BODY_DY, MUZZLE_Z))


# ───────────── 텍스처 ─────────────

INK = rgp.INK
LINE = rgp.LINE
RED = rgp.RED
PAINT = rgp.PAINT
WHITE = (0.86, 0.87, 0.86)
T_RIGHT = math.pi / 2
T_TOP = math.pi
T_LEFT = 3 * math.pi / 2


def draw(pen):
    vlen = R * math.tau
    # 둘레 이음선 · 리벳
    for y in (TAIL_Y, -0.70, 0.05, 1.10):
        u, _ = body_uv(y, 0)
        pen.rect(0.004, vlen, u, V0 + vlen / 2, LINE)
        for i in range(int(vlen / rgp.RIVET_STEP)):
            pen.rect(0.007, 0.007, u + (0.018 if y < 1.0 else -0.018), V0 + 0.02 + i * rgp.RIVET_STEP, LINE)
    u = lambda y: body_uv(y, 0)[0]
    # 작은 점검판(사진처럼 몇 군데)
    for y, t in ((-0.30, T_RIGHT + 0.55), (0.55, T_LEFT - 0.55), (-1.10, T_TOP - 0.5)):
        pen.outline(0.07, 0.05, u(y), body_uv(0, t)[1], LINE, 0.003)
    # 배기구 둘레 테두리 · 글자
    kv0, kv1 = body_uv(0, VENT_K[0] * math.tau / SEG)[1], body_uv(0, VENT_K[1] * math.tau / SEG)[1]
    pen.outline(VENT_Y[1] - VENT_Y[0] + 0.03, kv1 - kv0 + 0.03, u((VENT_Y[0] + VENT_Y[1]) / 2), (kv0 + kv1) / 2, INK, 0.004)
    pen.text("GUN GAS VENT", u((VENT_Y[0] + VENT_Y[1]) / 2), kv1 - 0.04, 0.018, INK, 1.05)

    def side(t, rot):
        """옆면 표기. rot = 0(-x — 기체 오른쪽) / π(+x — 기체 왼쪽, 180° 돌려 읽힌다)."""
        s = 1 if rot == 0 else -1
        _, vc = body_uv(0, t)
        pen.text("GPOD", u(-0.30), vc + s * 0.045, 0.13, INK, 1.1, rot)
        pen.text("25 MM ROTARY GUN POD", u(-0.30), vc - s * 0.045, 0.034, INK, 1.08, rot)
        # 노즈 경고(빨강)
        pen.rect(0.20, 0.075, u(1.22), vc - s * 0.03, RED)
        pen.text("DANGER", u(1.22), vc - s * 0.017, 0.026, WHITE, 1.1, rot)
        pen.text("ROTATING BARRELS", u(1.22), vc - s * 0.045, 0.014, WHITE, 1.05, rot)
        # 꼬리 쪽 데이터 판
        cu = u(-1.05)
        pen.rect(0.20, 0.075, cu, vc, INK)
        pen.rect(0.194, 0.069, cu, vc, PAINT)
        for k, line in enumerate(("POD  GPOD-25", "SER  0417-A", "WT  410 KG")):
            pen.text(line, cu - 0.012, vc + 0.022 * s - k * 0.022 * s, 0.013, INK, 1.0, rot)

    side(T_RIGHT, math.pi)   # +x(파일런 좌표) = 기체 왼쪽
    side(T_LEFT, 0.0)

    # 윗면: 앞 화살표 · NO STEP(걸이 받침 뒤 — 몸통 y는 BODY_DY 옮기기 전 값이라 받침 뒤 끝 = SB_Y[0] - BODY_DY)
    _, vt = body_uv(0, T_TOP)
    pen.poly([(-0.05, -0.02), (0.02, -0.02), (0.02, -0.045), (0.07, 0.0), (0.02, 0.045), (0.02, 0.02), (-0.05, 0.02)], u(SB_Y[0] - BODY_DY - 0.20), vt, INK)
    pen.text("FWD", u(SB_Y[0] - BODY_DY - 0.35), vt, 0.03, INK)
    pen.text("NO STEP", u(SB_Y[0] - BODY_DY - 0.62), vt, 0.022, RED, 1.05)


def make_texture():
    import numpy as np
    rgp.TEX_W, rgp.TEX_H = TEX_W, TEX_H
    rgp.ATLAS_W, rgp.ATLAS_H = ATLAS_W, ATLAS_H
    rgp.STRIPS = {}
    base = np.array(PAINT, dtype=np.float32)
    img = np.tile(base[None, None, :], (TEX_H, TEX_W, 1))
    img *= 1 + ((rgp.noise(TEX_W, 36, 21) - 0.5) * 0.1)[:TEX_H, :, None] + ((rgp.noise(TEX_W, 160, 23) - 0.5) * 0.04)[:TEX_H, :, None]

    def patch(uv, col, r=0.1):
        x0, x1 = int((uv[0] - r) / ATLAS_W * TEX_W), int((uv[0] + r) / ATLAS_W * TEX_W)
        y0, y1 = int((uv[1] - r) / ATLAS_H * TEX_H), int((uv[1] + r) / ATLAS_H * TEX_H)
        img[y0:y1, x0:x1] = col
    patch(DARK, (0.03, 0.032, 0.036))
    patch(METAL, (0.20, 0.205, 0.215))
    patch(RUBBER, (0.08, 0.08, 0.085))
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


def to_uv01(objs):
    """미터 UV → 0~1."""
    for o in objs:
        for loop_uv in o.data.uv_layers[0].data:
            loop_uv.uv = (loop_uv.uv[0] / ATLAS_W, loop_uv.uv[1] / ATLAS_H)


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
    M = mathutils.Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
    root = bpy.data.objects.new("root", None)
    scene.collection.objects.link(root)
    root.matrix_world = M
    for o in objs:
        o.parent = root
        o.data.materials.clear()
        o.data.materials.append(mat)
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'TEXTURE'
    scene.display.shading.show_cavity = True
    scene.display.shading.show_shadows = False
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
        "front_left_high": ((-2.6, 3.6, 1.2), (0.0, 0.3, -0.63)),
        "side_right": ((4.2, 0.05, -0.63), (0.0, 0.05, -0.63)),
        "side_left": ((-4.2, 0.05, -0.63), (0.0, 0.05, -0.63)),
        "rear_low": ((2.0, -3.4, -1.8), (0.0, -0.2, -0.63)),
        "muzzle_close": ((-0.55, 2.9, -0.45), (0.0, 1.75, -0.63)),
        "muzzle_low": ((0.5, 2.8, -1.1), (0.0, 1.75, -0.63)),
        "vent_close": ((-1.0, 1.9, 0.2), (-0.12, 0.9, -0.5)),
    }
    for name, (pos, at) in shots.items():
        if name != "side_right" and name != "side_left":
            pos, at = (pos[0], pos[1] + BODY_DY, pos[2]), (at[0], at[1] + BODY_DY, at[2])
        cam.location = pos
        d = mathutils.Vector(at) - mathutils.Vector(pos)
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(folder, "gpod_" + name + ".png")
        bpy.ops.render.render(write_still=True)
        print("PREVIEW", scene.render.filepath)


def check_normals(obj):
    """면 방향 검사: 덩어리(이어진 면들)마다 — 감김이 엇갈린 모서리 수, 열린 모서리 수, 면 가운데에서 법선 쪽으로 쏜 광선이
    같은 덩어리를 홀수 번 지나는 면(= 안쪽을 보는 면) 수를 찍는다."""
    from mathutils.bvhtree import BVHTree
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.normal_update()
    seen = set()
    report = []
    for f0 in bm.faces:
        if f0.index in seen:
            continue
        isl, stack = [], [f0]
        seen.add(f0.index)
        while stack:
            f = stack.pop()
            isl.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in seen:
                        seen.add(g.index)
                        stack.append(g)
        tree = BVHTree.FromPolygons([tuple(v.co) for v in bm.verts], [[v.index for v in f.verts] for f in isl])
        edges = {e for f in isl for e in f.edges}
        wind = sum(1 for e in edges if len(e.link_faces) == 2 and not e.is_contiguous)
        opened = sum(1 for e in edges if e.is_boundary)
        inward = []
        for fi, f in enumerate(isl):   # 자기 면(살짝 비틀린 사각형의 다른 삼각형)에 다시 맞는 것은 세지 않는다
            n = f.normal
            pt = f.calc_center_median() + n * 1e-5
            hits = 0
            while hits < 64:
                loc, _, idx, _ = tree.ray_cast(pt, n)
                if loc is None:
                    break
                if idx != fi:
                    hits += 1
                pt = loc + n * 1e-5
            if hits % 2:
                inward.append(tuple(round(c, 3) for c in f.calc_center_median()))
        report.append((len(isl), wind, opened, len(inward), inward[:3]))
    bm.free()
    bad = [r for r in report if r[1] or r[2] or r[3]]
    print("NORMALS", obj.name, "islands", len(report), "bad", bad if bad else "none")


def tris(objs):
    return sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex = make_texture()
    objs = [build_body().finish(normal_fn=tip_normal), build_barrels()]
    to_uv01(objs)
    print("GPOD TRIS", tris(objs), [(o.name, tris([o])) for o in objs])
    for o in objs:
        check_normals(o)
    rgp.write_fbx(os.path.join(OUT, NAME + ".fbx"), objs)
    print("MUZZLE pos (%.4f, %.4f, %.4f)  dir (0, 1, 0)" % (0.0, BARREL_Y[1] + BODY_DY, MUZZLE_Z))
    print("BARREL PIVOT (%.4f, %.4f, %.4f)" % (0.0, FLOOR_Y + BODY_DY, MUZZLE_Z))
    if argv:
        preview(argv[0], objs, tex)
    print("DONE")
