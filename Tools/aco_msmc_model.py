"""MSMC(다용도 포화 미사일 캐니스터 — MMP 강화판, 발사 방식은 MMP와 같다) 8연장 모델. F-35B 무장창용(처음 구상은 MMP의 F-35B 외형 — 2026-12-01 사용자 "4개는 전방, 4개는 뒤쪽에 앞쪽과 아래쪽 사이 45도 대각선").
 - 옆에서 보면 계단형: 앞 블록(위쪽 절반 높이, 기수 면에 전방 셀 2×2)과 뒤 블록(전체 높이, 아래 앞 모서리를 45°로 깎은 면에 대각 셀 1×4).
   앞 블록이 낮아서 뒤 블록의 45° 면이 아래 앞쪽으로 드러난다 — 대각 셀은 앞 블록 아래로 쏜다.
 - 메카물 느낌: 각진 판재 · 덧댄 장갑판 · 볼트 · 뒷면 루버 벤트 · 손잡이 · 윗면 걸이 두 개(스윙 레일 캐리어 빔이 윗면에 얹힌다).
 - 셀 덮개(Cap_1 ~ Cap_8)는 따로 내보낸다 — 잔탄 표시(쏘면 숨김). 덮개 밑에는 어두운 빈 관 바닥이 있다.
 - 표기는 모두 가공이며 텍스처에 직접 그린다(특정 작품의 무장을 베끼지 않은 독자 디자인).
좌표(코드): x 오른쪽, y 위, z 앞(유니티 로컬 그대로). 원점 = 윗면 가운데(캐리어 빔이 닿는 곳). 단위 m. 블렌더로는 (-x, -z, y)로 옮긴다.
실행: blender --background --factory-startup --python Tools/aco_msmc_model.py   (ACO_CANISTER_PREVIEW=경로접두 → 미리보기 렌더)
발사 지점(셀 가운데와 방향)은 끝에 LP 줄로 찍는다."""
import math
import os
import bmesh
import bpy
import numpy as np
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_CANISTER_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "MSMC"))
NAME = "ACO_MSMC"
FONT = "C:/Windows/Fonts/arialbd.ttf"
TEX = 2048
ATLAS = 2.5            # 텍스처 한 변(m) — 1 m = 819 픽셀

# ── 치수 ──
LEN_R = 1.00           # 뒤 블록 길이
Z_TAIL = -0.95         # 꼬리 끝
Z_STEP = Z_TAIL + LEN_R   # 뒤 블록 앞면(= 앞 블록 뒷면) z 0.05
Z_NOSE = 0.95          # 앞 블록 기수 면
H = 0.42               # 전체 높이(윗면 y 0 → 아랫면 y -0.42)
H_F = 0.30             # 앞 블록 높이 — 2×2 셀 묶음(0.267) + 위아래 테두리(정면에서 몸체와 셀이 맞게, 2026-12-01 사용자)
HW_R = 0.15            # 반폭 — 2×2 셀 묶음(±0.1335) + 테두리 1.65 cm(2026-12-01 사용자)
HW_F = HW_R            # 앞 블록 반폭(옆 단차 없음 — 2026-12-01 사용자)
CHAMFER = H - H_F      # 45° 면이 내려가는 높이(= 뒤로 물러나는 길이) 0.12
BEV = 0.012            # 모서리 깎기

TUBE_R = 0.0575        # 사각 셀 안쪽 반변(한 변 11.5 cm — 마이크로미사일 지름 9.5 cm. 패트리어트 캐니스터처럼 네모 셀, 2026-12-01 사용자)
COLLAR = 0.008         # 셀 틀 두께
CLUSTER = 0.068 + TUBE_R + COLLAR   # 셀 묶음 반폭(0.1335)
FRONT_CELLS = [(x, y) for y in (-0.082, -0.218) for x in (0.068, -0.068)]   # 기수 면 2×2(x, y) — 묶음 가운데 = 기수 면 가운데(y -0.15)
DIAG_XS = (0.068, -0.068)   # 45° 면마다 2연장 — 앞(계단 모서리)과 뒤(바닥 홈)로 앞뒤 배치(2026-12-01 사용자 그림)
NOTCH_Z = -0.60             # 바닥 홈: 45° 뒷벽 아래 끝 z. 뒷벽 위 끝 = (NOTCH_Z + CHAMFER, -H + CHAMFER)
NOTCH_FRONT = NOTCH_Z + CHAMFER + 0.09   # 홈 앞벽 아래 끝 z(비스듬히 — 뒤 홈 미사일 축에서 약 6 cm 떨어진다)

# ── 아틀라스(텍스처 m 단위 영역) ──
R_PAINT = (0.0, 0.0)       # 1×1 m — 본체 도장(상자 투영)
R_PAINT2 = (1.0, 0.0)      # 1×1 m — 앞 블록 · 장갑판 짙은 회색
R_SIDE_R = (0.0, 1.0)      # 0.9×0.36 — 오른쪽 장갑판 표기
R_SIDE_L = (0.0, 1.38)     # 0.9×0.36 — 왼쪽 장갑판 표기
R_TOP = (1.0, 1.0)         # 0.95×0.15 — 윗면 표기(앞뒤 한 면 1.9 m를 절반 배율로)
TOP_S = 0.5
R_FRONT = (1.0, 1.55)      # 0.54×0.3 — 기수 면(셀 둘레 경고 테두리)
R_DIAG = (1.0, 1.87)       # 0.54×0.2 — 45° 면
R_CAPS = (0.0, 1.76)       # 0.12×0.12 칸 8개 — 덮개 번호
R_FSIDE_R = (0.0, 1.92)    # 0.7×0.26 — 앞 블록 오른쪽 덧판 표기
R_FSIDE_L = (0.0, 2.2)     # 0.7×0.26 — 앞 블록 왼쪽 덧판 표기
SW_DARK = (2.25, 0.65)
SW_METAL = (2.25, 0.8)
SW_RED = (2.25, 0.95)
SW_YELLOW = (2.25, 1.1)
R_STRIPE = (2.0, 0.0)      # 0.5×0.5 — 노랑 · 검정 띠(이음 띠 가운데 기준 1:1)
STRIPE_C = (0.0, -0.135, 0.065)   # 이음 띠 가운데

PAINT, PAINT2, DARK, METAL, RED, STRIPE, SIDE, TOP, FRONT, DIAG, CAP, FSIDE = range(12)


def B(p):
    return Vector((-p[0], -p[2], p[1]))


def norm(v):
    l = math.sqrt(sum(a * a for a in v))
    return tuple(a / l for a in v)


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


DIAG_DIR = norm((0.0, -1.0, 1.0))      # 대각 셀 발사 방향: 앞 · 아래 45°
DIAG_MID = (0.0, -H_F - CHAMFER * 0.5, Z_STEP - CHAMFER * 0.5)   # 앞 45° 면 가운데
NOTCH_MID = (0.0, -H + CHAMFER * 0.5, NOTCH_Z + CHAMFER * 0.5)   # 뒤 45° 면(바닥 홈) 가운데


def cells():
    """셀마다 (면 위 가운데, 발사 방향). 전방 1~4(오른쪽 위부터), 대각 5 · 6(앞 45° 면) · 7 · 8(바닥 홈)."""
    out = [((x, y, Z_NOSE), (0.0, 0.0, 1.0)) for x, y in FRONT_CELLS]
    out += [((x, DIAG_MID[1], DIAG_MID[2]), DIAG_DIR) for x in DIAG_XS]      # 5 · 6: 앞 45° 면
    out += [((x, NOTCH_MID[1], NOTCH_MID[2]), DIAG_DIR) for x in DIAG_XS]    # 7 · 8: 바닥 홈
    return out


class Mesh:
    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.kind = self.bm.faces.layers.int.new("kind")
        self.uv = self.bm.loops.layers.uv.verify()

    def _tag(self, faces, kind):
        for f in faces:
            f[self.kind] = kind

    def prism(self, prof, x0, x1, kind, bevel=BEV):
        """옆모습 다각형 prof[(z, y)]를 x0 ~ x1로 민 기둥(모서리 깎기)."""
        a = [self.bm.verts.new(B((x0, y, z))) for z, y in prof]
        b = [self.bm.verts.new(B((x1, y, z))) for z, y in prof]
        n = len(prof)
        faces = [self.bm.faces.new((a[k], a[(k + 1) % n], b[(k + 1) % n], b[k])) for k in range(n)]
        faces.append(self.bm.faces.new(a))
        faces.append(self.bm.faces.new(list(reversed(b))))
        return self._finish_solid(faces, kind, bevel)

    def box(self, lo, hi, kind, bevel=BEV * 0.5):
        prof = [(lo[2], lo[1]), (hi[2], lo[1]), (hi[2], hi[1]), (lo[2], hi[1])]
        return self.prism(prof, lo[0], hi[0], kind, bevel)

    def _finish_solid(self, faces, kind, bevel):
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        before = set(self.bm.faces)
        if bevel > 0:
            edges = set()
            for f in faces:
                edges.update(f.edges)
            bmesh.ops.bevel(self.bm, geom=list(edges), offset=bevel, segments=1, affect='EDGES', profile=0.5, clamp_overlap=True)
        new = [f for f in self.bm.faces if f not in before]
        self._tag([f for f in faces if f.is_valid] + new, kind)
        return [f for f in faces if f.is_valid] + new

    def tube(self, c, d, r, l0, l1, kind, n=16, cap=True, square=False):
        """c를 지나는 축 d 위 원통(l0 ~ l1). square = 한 변 2r 사각 기둥(면 가로 · 세로에 맞춘다)."""
        up = (0.0, 1.0, 0.0) if abs(d[1]) < 0.9 else (1.0, 0.0, 0.0)
        a = norm(cross(d, up))
        b = cross(a, d)
        ph, rr = (math.pi / 4, r * math.sqrt(2)) if square else (0.0, r)
        if square:
            n = 4
        rings = []
        for l in (l0, l1):
            rings.append([self.bm.verts.new(B(tuple(c[i] + d[i] * l + (a[i] * math.cos(ph + k * math.tau / n) + b[i] * math.sin(ph + k * math.tau / n)) * rr for i in range(3))))
                          for k in range(n)])
        faces = [self.bm.faces.new((rings[0][k], rings[0][(k + 1) % n], rings[1][(k + 1) % n], rings[1][k])) for k in range(n)]
        for f in faces:
            f.smooth = not square
        if cap:
            faces.append(self.bm.faces.new(rings[0]))
            faces.append(self.bm.faces.new(list(reversed(rings[1]))))
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        self._tag(faces, kind)
        return faces

    def collar(self, c, d, r_in, r_out, l0, l1, kind, n=16, square=False):
        """속이 빈 관 테두리(닫힌 고리 — 바깥 벽, 앞 테, 안 벽, 뒤 테). square = 사각 셀 틀(반변 r_in · r_out)."""
        up = (0.0, 1.0, 0.0) if abs(d[1]) < 0.9 else (1.0, 0.0, 0.0)
        a = norm(cross(d, up))
        b = cross(a, d)
        ph, k2 = (math.pi / 4, math.sqrt(2)) if square else (0.0, 1.0)
        if square:
            n = 4

        def ring(r, l):
            return [self.bm.verts.new(B(tuple(c[i] + d[i] * l + (a[i] * math.cos(ph + k * math.tau / n) + b[i] * math.sin(ph + k * math.tau / n)) * r * k2 for i in range(3))))
                    for k in range(n)]
        rs = [ring(r_out, l0), ring(r_out, l1), ring(r_in, l1), ring(r_in, l0)]
        faces = []
        for j in range(4):
            p, q = rs[j], rs[(j + 1) % 4]
            for k in range(n):
                faces.append(self.bm.faces.new((p[k], p[(k + 1) % n], q[(k + 1) % n], q[k])))
        for j, f in enumerate(faces):
            f.smooth = (not square) and (j // n) in (0, 2)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        self._tag(faces, kind)
        return faces

    def to_object(self, uv_fn):
        bmesh.ops.recalc_face_normals(self.bm, faces=list(self.bm.faces))
        for f in self.bm.faces:
            uv_fn(f, f[self.kind], self.uv)
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        obj = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def local(co):
    """블렌더 좌표 → 코드 좌표."""
    return (-co.x, co.z, -co.y)


def swatch(f, uvl, sw):
    for l in f.loops:
        l[uvl].uv = (sw[0] / ATLAS, sw[1] / ATLAS)


def box_project(f, uvl, region, scale=0.5):
    n = f.normal
    ax = max(range(3), key=lambda i: abs(n[i]))
    for l in f.loops:
        p = local(l.vert.co)
        if ax == 0:      # 블렌더 x = 코드 -x → 옆면: (z, y)
            u, v = p[2], p[1]
        elif ax == 1:    # 블렌더 y = 코드 -z → 앞뒤 면: (x, y)
            u, v = p[0], p[1]
        else:            # 위아래 면: (x, z)
            u, v = p[0], p[2]
        l[uvl].uv = ((region[0] + u * scale + 0.5) / ATLAS, (region[1] + v * scale + 0.5) / ATLAS)


def planar(f, uvl, region, fn):
    for l in f.loops:
        u, v = fn(local(l.vert.co))
        l[uvl].uv = ((region[0] + u) / ATLAS, (region[1] + v) / ATLAS)


# 장갑판(옆) 범위 — 표기 영역과 같아야 한다
SIDE_Z = (-0.86, 0.02)
SIDE_Y = (-0.275, -0.035)   # 아래 끝은 45° 면 · 바닥 홈 위(-0.30)보다 위. 앞 블록 덧판과 같은 높이(한 줄로 이어져 보이게)
SIDE_X = HW_R + 0.008
FSIDE_Z = (Z_STEP + 0.12, Z_NOSE - 0.12)   # 앞 블록 옆 덧판
FSIDE_Y = SIDE_Y


def body_uv(f, kind, uvl):
    n = f.normal
    nl = (-n.x, n.z, -n.y)
    if kind == DARK:
        swatch(f, uvl, SW_DARK)
    elif kind == METAL:
        swatch(f, uvl, SW_METAL)
    elif kind == RED:
        swatch(f, uvl, SW_RED)
    elif kind == STRIPE:
        ax = max(range(3), key=lambda i: abs(f.normal[i]))
        for l in f.loops:
            q = local(l.vert.co)
            r = (q[0] - STRIPE_C[0], q[1] - STRIPE_C[1], q[2] - STRIPE_C[2])
            u, v = ((r[2], r[1]), (r[0], r[1]), (r[0], r[2]))[ax]
            l[uvl].uv = ((R_STRIPE[0] + 0.25 + u) / ATLAS, (R_STRIPE[1] + 0.25 + v) / ATLAS)
    elif kind == SIDE and abs(nl[0]) > 0.95:
        if nl[0] > 0:   # 오른쪽: 앞(+z)이 글자 오른쪽
            planar(f, uvl, R_SIDE_R, lambda p: (p[2] - SIDE_Z[0] + 0.01, p[1] - SIDE_Y[0] + 0.02))
        else:
            planar(f, uvl, R_SIDE_L, lambda p: (SIDE_Z[1] - p[2] + 0.01, p[1] - SIDE_Y[0] + 0.02))
    elif kind == FSIDE and abs(nl[0]) > 0.95:
        if nl[0] > 0:
            planar(f, uvl, R_FSIDE_R, lambda p: (p[2] - FSIDE_Z[0] + 0.01, p[1] - FSIDE_Y[0] + 0.01))
        else:
            planar(f, uvl, R_FSIDE_L, lambda p: (FSIDE_Z[1] - p[2] + 0.01, p[1] - FSIDE_Y[0] + 0.01))
    elif kind == TOP and nl[1] > 0.95:
        planar(f, uvl, R_TOP, lambda p: ((p[2] - Z_TAIL) * TOP_S, (HW_R - p[0]) * TOP_S))
    elif kind == FRONT and nl[2] > 0.95:
        planar(f, uvl, R_FRONT, lambda p: (p[0] + HW_F, p[1] + H_F + 0.015))
    elif kind == DIAG and nl[1] < -0.6 and nl[2] > 0.6:
        # 45° 면: 가로 = x(앞에서 보아 오른쪽이 +x … 아래에서 올려다보면 뒤집히지만 읽는 사람은 앞 아래에서 본다), 세로 = 면을 따라 위로
        def f2(p):
            z0 = Z_STEP - CHAMFER if p[2] > (NOTCH_Z + Z_STEP - CHAMFER) * 0.5 else NOTCH_Z   # 앞 면 / 바닥 홈 — 같은 표기
            return (p[0] + HW_R, ((p[2] - z0) + (p[1] + H)) / math.sqrt(2))
        planar(f, uvl, R_DIAG, f2)
    elif kind in (PAINT2, SIDE, FRONT):
        box_project(f, uvl, R_PAINT2)
    elif kind == FSIDE:
        box_project(f, uvl, R_PAINT2)
    elif False:
        box_project(f, uvl, R_PAINT2)
    else:
        box_project(f, uvl, R_PAINT)


def build_body():
    m = Mesh(NAME)
    # 몸체 하나(앞뒤가 이어진 옆모습 — 이음선 없이, 2026-12-01 사용자 "일체감"): 꼬리 → 바닥 홈 → 45° 면 → 앞 블록 아래 → 기수 → 윗면
    body = [(Z_TAIL, -H + 0.03), (Z_TAIL + 0.03, -H),
            (NOTCH_Z, -H), (NOTCH_Z + CHAMFER, -H + CHAMFER), (NOTCH_FRONT, -H),   # 바닥 홈(뒷벽 45° · 앞벽 비스듬히)
            (Z_STEP - CHAMFER, -H), (Z_STEP, -H_F),                                 # 앞 45° 면
            (Z_NOSE - 0.012, -H_F), (Z_NOSE, -H_F + 0.012), (Z_NOSE, -0.012), (Z_NOSE - 0.012, 0.0),
            (Z_TAIL + 0.03, 0.0), (Z_TAIL, -0.03)]
    faces = m.prism(body, -HW_R, HW_R, PAINT)
    for f in faces:
        nl = (-f.normal.x, f.normal.z, -f.normal.y)
        if nl[1] < -0.6 and nl[2] > 0.6:
            f[m.kind] = DIAG
        elif nl[1] > 0.95:
            f[m.kind] = TOP
        elif nl[2] > 0.95:
            f[m.kind] = FRONT
    # 앞 블록 옆 덧판(셀 관 자리 — 약간 볼록) + 손잡이
    for s in (1, -1):
        m.box((min(s * HW_F, s * SIDE_X), FSIDE_Y[0], FSIDE_Z[0]), (max(s * HW_F, s * SIDE_X), FSIDE_Y[1], FSIDE_Z[1]), FSIDE, 0.004)
        for z in (Z_STEP + 0.30, Z_STEP + 0.62):
            m.box((min(s * (HW_F + 0.008), s * (HW_F + 0.026)), -0.115, z - 0.006), (max(s * (HW_F + 0.008), s * (HW_F + 0.026)), -0.105, z + 0.006), METAL, 0.002)
        m.box((min(s * (HW_F + 0.022), s * (HW_F + 0.032)), -0.117, Z_STEP + 0.30), (max(s * (HW_F + 0.022), s * (HW_F + 0.032)), -0.103, Z_STEP + 0.62), METAL, 0.003)
    # 기수 테두리(관 묶음을 두르는 각진 틀 — 앞으로 2.5 cm)
    zf0, zf1 = Z_NOSE - 0.01, Z_NOSE + 0.025
    FW, CY = HW_F - 0.001, -H_F * 0.5   # 테두리: 셀 묶음 바깥(±CLUSTER) ~ 몸체 가장자리
    zf1 = Z_NOSE + 0.02
    m.box((-FW, CY + CLUSTER, zf0), (FW, -0.001, zf1), PAINT, 0.003)
    m.box((-FW, -H_F + 0.001, zf0), (FW, CY - CLUSTER, zf1), PAINT, 0.003)
    for s in (1, -1):
        m.box((min(s * FW, s * CLUSTER), CY - CLUSTER, zf0), (max(s * FW, s * CLUSTER), CY + CLUSTER, zf1), PAINT, 0.003)
    # 앞 블록 바닥 덧판(받침대 받침판 자리는 비운다)
    for z0, z1 in ((Z_STEP + 0.06, 0.50), (0.70, Z_NOSE - 0.06)):
        m.box((-0.10, -H_F - 0.008, z0), (0.10, -H_F + 0.002, z1), PAINT2, 0.004)
    # 뒤 블록 바닥: 덧판 + 세로 보강대 두 줄
    for z0, z1 in ((-0.86, NOTCH_Z - 0.03), (NOTCH_FRONT + 0.03, Z_STEP - CHAMFER - 0.03)):
        m.box((-0.10, -H - 0.008, z0), (0.10, -H + 0.002, z1), PAINT2, 0.004)
    for z0, z1 in ((-0.90, NOTCH_Z - 0.01), (NOTCH_FRONT + 0.01, Z_STEP - CHAMFER - 0.01)):
        for x in (-0.13, 0.13):
            m.box((x - 0.012, -H - 0.016, z0), (x + 0.012, -H + 0.002, z1), METAL, 0.004)
    # 뒤 블록 옆 장갑판(표기) + 볼트
    for s in (1, -1):
        lo = (min(s * HW_R, s * SIDE_X), SIDE_Y[0], SIDE_Z[0])
        hi = (max(s * HW_R, s * SIDE_X), SIDE_Y[1], SIDE_Z[1])
        m.box(lo, hi, SIDE, 0.004)
        for z in (SIDE_Z[0] + 0.025, -0.42, SIDE_Z[1] - 0.025):
            for y in (SIDE_Y[0] + 0.02, SIDE_Y[1] - 0.02):
                m.tube((s * SIDE_X, y, z), (s, 0.0, 0.0), 0.007, 0.0, 0.005, METAL, n=6)
    # 꼬리 면: 루버 벤트 두 개(어두운 틀 + 가로 날개)
    for s in (1, -1):
        cx = s * 0.073
        m.box((cx - 0.05, -0.33, Z_TAIL - 0.006), (cx + 0.05, -0.09, Z_TAIL + 0.004), DARK, 0.0)
        for k in range(6):
            y = -0.31 + k * 0.04
            m.box((cx - 0.046, y - 0.004, Z_TAIL - 0.026), (cx + 0.046, y + 0.004, Z_TAIL - 0.004), METAL, 0.0)
        m.box((cx - 0.061, -0.345, Z_TAIL - 0.03), (cx - 0.05, -0.075, Z_TAIL + 0.002), PAINT2, 0.002)
        m.box((cx + 0.05, -0.345, Z_TAIL - 0.03), (cx + 0.061, -0.075, Z_TAIL + 0.002), PAINT2, 0.002)
    # 윗면 걸이 두 개(스윙 레일 캐리어 빔 핀 자리) + 가운데 전기 연결판
    for z in (-0.62, -0.12):
        m.box((-0.05, -0.004, z - 0.06), (0.05, 0.018, z + 0.06), METAL, 0.004)
        m.box((-0.014, 0.0, z - 0.035), (0.014, 0.045, z + 0.035), METAL, 0.004)
    m.box((-0.07, -0.004, -0.40), (0.07, 0.008, -0.30), PAINT2, 0.003)
    # 셀: 사각 틀(덮개는 build_caps — 본체에 합친다. 빈 관은 보이지 않는다 — 2026-12-01 사용자)
    for c, d in cells():
        m.collar(c, d, TUBE_R, TUBE_R + COLLAR, -0.012, 0.022, METAL, square=True)
    return m.to_object(body_uv)


def build_frame_object():
    """스키드 프레임(보관용)은 따로 — 기체에 달 때는 설치 도구가 이 오브젝트를 쓰지 않는다(2026-12-01 사용자 "무장설치할때 스키드프레임은 빼줘")."""
    m = Mesh(NAME + "_Frame")
    build_frame(m)
    return m.to_object(body_uv)


FRAME_R = 0.014               # 보관 프레임 관 반지름
FRAME_X = HW_R + 0.025        # 바닥 받침 레일 x(±)
FRAME_Y = -H - 0.06           # 레일 높이(본체 바닥 6 cm 아래)
FRAME_TOP = -0.012            # 앞 고리 위 가로대(앞 셀 윗줄 미사일과 8 mm 떨어진다)
FRAME_ZR = Z_TAIL + 0.04
FRAME_ZF = Z_NOSE + 0.07


def tube_path(m, pts, r, kind, closed=False, fillet=0.05, n=8):
    """꺾인 관(모서리는 둥글게). pts = 코드 좌표 점들."""
    P = [Vector(p) for p in pts]
    path = []
    N = len(P)
    for i in range(N):
        if (not closed and i in (0, N - 1)) or fillet <= 0:
            path.append(P[i])
            continue
        a, c = P[i - 1], P[(i + 1) % N]
        p1 = P[i] + (a - P[i]).normalized() * min(fillet, (a - P[i]).length * 0.45)
        p2 = P[i] + (c - P[i]).normalized() * min(fillet, (c - P[i]).length * 0.45)
        for t in (0.0, 0.25, 0.5, 0.75, 1.0):
            path.append(p1 * (1 - t) ** 2 + P[i] * 2 * t * (1 - t) + p2 * t * t)
    M = len(path)
    frames = []
    a = None
    for i in range(M):
        if closed:
            tng = (path[(i + 1) % M] - path[i - 1]).normalized()
        else:
            tng = (path[min(i + 1, M - 1)] - path[max(i - 1, 0)]).normalized()
        if a is None:
            up = Vector((0, 1, 0)) if abs(tng.y) < 0.9 else Vector((1, 0, 0))
            a = tng.cross(up).normalized()
        else:   # 앞 고리 방향을 이어 받는다(관이 꼬이지 않게)
            a = (a - tng * a.dot(tng)).normalized()
        frames.append((tng, a))
    if closed:
        # 한 바퀴 돌고 온 방향과 처음 방향의 차이(비틀림)를 고르게 나눠 이음매가 꼬이지 않게
        t0, a0 = frames[0]
        a_end = (frames[-1][1] - t0 * frames[-1][1].dot(t0)).normalized()
        twist = math.atan2(t0.dot(a_end.cross(a0)), a_end.dot(a0))
        fixed = []
        for i, (tng, a) in enumerate(frames):
            ang = twist * i / M
            b = tng.cross(a)
            fixed.append((tng, a * math.cos(ang) + b * math.sin(ang)))
        frames = fixed
    rings = []
    for i in range(M):
        tng, a = frames[i]
        b = a.cross(tng)
        rings.append([m.bm.verts.new(B(tuple(path[i] + (a * math.cos(k * math.tau / n) + b * math.sin(k * math.tau / n)) * r))) for k in range(n)])
    faces = []
    for i in range(M if closed else M - 1):
        ra, rb = rings[i], rings[(i + 1) % M]
        for k in range(n):
            faces.append(m.bm.faces.new((ra[k], ra[(k + 1) % n], rb[(k + 1) % n], rb[k])))
    if not closed:
        faces.append(m.bm.faces.new(rings[0]))
        faces.append(m.bm.faces.new(list(reversed(rings[-1]))))
    for f in faces:
        f.smooth = True
    bmesh.ops.recalc_face_normals(m.bm, faces=faces)
    m._tag(faces, kind)


def bolt(m, c, nrm, r=0.0055, h=0.004):
    m.tube(c, nrm, r, 0.0, h, METAL, n=6)


def build_frame(m):
    """이동식 발전기처럼 아래 · 앞을 두르는 관 프레임(보관할 때 본체 바닥이 땅에 닿지 않게). 관 굵기는 모두 같다(FRAME_R).
    미사일 길은 비운다: 앞 셀은 위 가로대 아래 · 기둥 안쪽으로, 대각 셀은 레일 사이(x ±0.116)로 나가며 가로대는 그 길(z -0.47 ~ -0.37, 0.05 ~ 0.15) 밖에 둔다."""
    X, Y0, YT, ZR, ZF, R = FRAME_X, FRAME_Y, FRAME_TOP, FRAME_ZR, FRAME_ZF, FRAME_R
    # 큰 고리(닫힌 관): 왼쪽 레일 → 앞 기둥 → 위 가로대 → 오른쪽 레일 → 뒤 가로대
    tube_path(m, [(-X, Y0, ZR), (-X, Y0, ZF), (-X, YT, ZF), (X, YT, ZF), (X, Y0, ZF), (X, Y0, ZR)], R, METAL, closed=True)
    # 앞 아래 가로대 · 가운데 가로대(레일 안쪽까지)
    for z in (ZF, -0.2):
        tube_path(m, [(-X, Y0, z), (X, Y0, z)], R, METAL)
    # 뒤 블록 받침대: 레일 → 바닥 보강대(x ±0.13) 위 받침판
    for z in (-0.74, -0.2):   # 뒤 받침대는 레일 뒤 꺾임에서 떨어뜨린다
        for sx in (1, -1):
            m.box((sx * 0.13 - 0.024, -H - 0.024, z - 0.032), (sx * 0.13 + 0.024, -H - 0.014, z + 0.032), METAL, 0.002)
            for dz in (-0.018, 0.018):
                bolt(m, (sx * 0.13, -H - 0.024, z + dz), (0.0, -1.0, 0.0), 0.005, 0.003)
            tube_path(m, [(sx * X, Y0, z), (sx * 0.13, -H - 0.024, z)], R, METAL)
    # 앞 블록 받침대: 레일 → 앞 블록 바닥 받침판
    z = 0.6
    for sx in (1, -1):
        m.box((min(sx * 0.07, sx * 0.145), -H_F - 0.01, z - 0.045), (max(sx * 0.07, sx * 0.145), -H_F + 0.002, z + 0.045), PAINT2, 0.002)
        for dz in (-0.028, 0.028):
            bolt(m, (sx * 0.085, -H_F - 0.01, z + dz), (0.0, -1.0, 0.0))
        tube_path(m, [(sx * X, Y0, z), (sx * 0.12, -H_F - 0.01, z)], R, METAL)
    # 앞 기둥 → 기수 옆 받침(옆면 받침판 + 볼트 넷)
    for sx in (1, -1):
        zc = Z_NOSE - 0.065
        m.box((min(sx * HW_F, sx * (HW_F + 0.008)), -0.2, zc - 0.045), (max(sx * HW_F, sx * (HW_F + 0.008)), -0.1, zc + 0.045), METAL, 0.002)
        for dy in (-0.033, 0.033):
            for dz in (-0.03, 0.03):
                bolt(m, (sx * (HW_F + 0.008), -0.15 + dy, zc + dz), (sx, 0.0, 0.0), 0.005, 0.003)
        tube_path(m, [(sx * X, -0.15, ZF), (sx * (HW_F + 0.008), -0.15, zc)], R, METAL)
    # 고정용 D링(레일 바깥, 앞뒤 둘씩): 레일에 붙은 받침 + 세운 고리
    for zr in (-0.58, 0.80):   # 받침대(-0.74 · -0.2 · 0.6)와 겹치지 않는 자리
        for sx in (1, -1):
            cx = sx * (X + R + 0.006)
            m.box((min(cx, cx + sx * 0.012), Y0 - 0.008, zr - 0.02), (max(cx, cx + sx * 0.012), Y0 + 0.008, zr + 0.02), METAL, 0.002)
            ring = [(cx + sx * (0.03 + 0.022 * math.cos(k * math.tau / 12)), Y0 + 0.022 * math.sin(k * math.tau / 12), zr) for k in range(12)]
            tube_path(m, ring, 0.0045, METAL, closed=True, fillet=0.0, n=6)
    # 고무 받침(레일 아래)
    for z in (ZR + 0.1, ZF - 0.12):
        for sx in (1, -1):
            m.box((sx * X - 0.025, Y0 - R - 0.012, z - 0.04), (sx * X + 0.025, Y0 - R + 0.004, z + 0.04), DARK, 0.003)


def cap_uv_fn(i):
    def fn(f, kind, uvl):
        n = f.normal
        d = cells()[i][1]
        nl = (-n.x, n.z, -n.y)
        if sum(nl[k] * d[k] for k in range(3)) > 0.95:
            c = cells()[i][0]
            up = (0.0, 1.0, 0.0) if abs(d[1]) < 0.9 else (1.0, 0.0, 0.0)
            a = norm(cross(d, up))
            b = cross(a, d)
            for l in f.loops:
                p = local(l.vert.co)
                r = tuple(p[k] - c[k] for k in range(3))
                u = sum(r[k] * a[k] for k in range(3))   # 덮개를 마주 보면 오른쪽이 a 쪽
                v = sum(r[k] * b[k] for k in range(3))
                l[uvl].uv = ((R_CAPS[0] + i * 0.12 + 0.06 + u) / ATLAS, (R_CAPS[1] + 0.06 + v) / ATLAS)
        else:
            swatch(f, uvl, SW_RED)
    return fn


def build_caps():
    objs = []
    for i, (c, d) in enumerate(cells()):
        m = Mesh("Cap_%d" % (i + 1))
        m.tube(c, d, TUBE_R - 0.0015, 0.004, 0.013, CAP, square=True)   # 평평한 사각 덮개(쏠 때 깨져 나가는 판)
        o = m.to_object(cap_uv_fn(i))
        objs.append(o)
    return objs


# ───────────── 텍스처 ─────────────

def noise(size, cells_, seed):
    rng = np.random.RandomState(seed)
    g = rng.rand(cells_ + 1, cells_ + 1)
    g[-1, :] = g[0, :]
    g[:, -1] = g[:, 0]
    t = (np.arange(size) + 0.5) / size * cells_
    i = t.astype(int)
    f = t - i
    f = f * f * (3 - 2 * f)
    a, b = g[i][:, i], g[i + 1][:, i]
    c, d = g[i][:, i + 1], g[i + 1][:, i + 1]
    fy, fx = f[:, None], f[None, :]
    return (a * (1 - fy) + b * fy) * (1 - fx) + (c * (1 - fy) + d * fy) * fx


INK = (0.1, 0.105, 0.11)
WHITE = (0.86, 0.87, 0.86)
LINE = (0.3, 0.31, 0.32)
REDC = (0.72, 0.12, 0.08)
REDL = (0.96, 0.42, 0.28)   # 짙은 판 위 경고 글자(밝게)
YEL = (0.86, 0.66, 0.1)
BASE = (0.6, 0.62, 0.63)
BASE2 = (0.4, 0.42, 0.44)


def render_page():
    page = bpy.data.scenes.new("page")
    page.render.engine = 'BLENDER_WORKBENCH'
    page.display.shading.light = 'FLAT'
    page.display.shading.color_type = 'MATERIAL'
    page.display.shading.show_shadows = False
    page.display.render_aa = '32'
    page.render.film_transparent = True
    page.render.resolution_x = page.render.resolution_y = TEX
    page.render.image_settings.file_format = 'PNG'
    page.render.image_settings.color_mode = 'RGBA'
    page.view_settings.view_transform = 'Standard'
    temp = os.path.join(OUT, "_page.png")
    page.render.filepath = temp
    cam = bpy.data.objects.new("pcam", bpy.data.cameras.new("pcam"))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = ATLAS
    cam.location = (ATLAS / 2, ATLAS / 2, 5)
    page.collection.objects.link(cam)
    page.camera = cam
    font = bpy.data.fonts.load(FONT)
    mats = {}
    depth = [0.0]

    def place(o, u, v, col, rot=0.0):
        depth[0] += 0.0002
        o.location = (u, v, depth[0])
        o.rotation_euler = (0, 0, rot)
        if col not in mats:
            mm = bpy.data.materials.new("m")
            mm.diffuse_color = tuple(c ** 2.2 for c in col) + (1,)
            mats[col] = mm
        o.data.materials.append(mats[col])
        page.collection.objects.link(o)

    def text(body, u, v, size, col, spacing=1.06, rot=0.0, align='CENTER'):
        c = bpy.data.curves.new("t", 'FONT')
        c.body = body
        c.font = font
        c.size = size
        c.align_x = align
        c.align_y = 'CENTER'
        c.space_character = spacing
        c.space_line = 1.2
        place(bpy.data.objects.new("t", c), u, v, col, rot)

    def poly(points, u, v, col):
        bm = bmesh.new()
        bm.faces.new([bm.verts.new((x, y, 0)) for x, y in points])
        me = bpy.data.meshes.new("p")
        bm.to_mesh(me)
        bm.free()
        place(bpy.data.objects.new("p", me), u, v, col)

    def rect(w, h, u, v, col):
        poly([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], u, v, col)

    def outline(w, h, u, v, col, th=0.004):
        rect(w, th, u, v + h / 2, col)
        rect(w, th, u, v - h / 2, col)
        rect(th, h, u + w / 2, v, col)
        rect(th, h, u - w / 2, v, col)

    def stripes(u0, v0, w, h, step, col):
        """사선 띠(영역 안만 — 바깥은 잘라 그린다)."""
        k = -h
        while k < w:
            pts = []
            for x, y in ((k, 0), (k + step * 0.5, 0), (k + step * 0.5 + h, h), (k + h, h)):
                pts.append((min(max(x, 0), w), y))
            if pts[1][0] > pts[0][0] or pts[2][0] > pts[3][0]:
                poly([(u0 + x, v0 + y) for x, y in pts], 0, 0, col)
            k += step

    # 노랑 · 검정 띠 영역
    rect(0.5, 0.5, R_STRIPE[0] + 0.25, R_STRIPE[1] + 0.25, YEL)
    stripes(R_STRIPE[0], R_STRIPE[1], 0.5, 0.5, 0.05, INK)

    # 옆 장갑판 표기(오른쪽 · 왼쪽 같은 내용, 영역 0.9 × 0.36 — 판은 0.88 × 0.32)
    for reg in (R_SIDE_R, R_SIDE_L):
        left = reg is R_SIDE_L   # 왼쪽 판은 앞이 글자 왼쪽
        u0, v0 = reg[0] + 0.01, reg[1] + 0.02
        w, h = SIDE_Z[1] - SIDE_Z[0], SIDE_Y[1] - SIDE_Y[0]
        outline(w - 0.03, h - 0.03, u0 + w / 2, v0 + h / 2, LINE, 0.003)
        text("MSMC-8", u0 + 0.05, v0 + h - 0.065, 0.07, WHITE, 1.1, align='LEFT')
        text("MULTI-PURPOSE SATURATION MISSILE CANISTER   8 RDS", u0 + 0.05, v0 + h - 0.115, 0.019, WHITE, align='LEFT')
        text("FWD x4  /  DIAG 45 x2 x2", u0 + 0.05, v0 + h - 0.145, 0.018, WHITE, align='LEFT')
        # 위험 표시: 노랑 띠 + 문구
        rect(0.32, 0.05, u0 + w - 0.2, v0 + 0.06, YEL)
        stripes(u0 + w - 0.36, v0 + 0.035, 0.32, 0.05, 0.035, INK)
        text("DANGER  BACKBLAST", u0 + w - 0.2, v0 + 0.024, 0.018, REDL)
        # 자료판
        rect(0.22, 0.06, u0 + 0.40, v0 + 0.05, INK)
        rect(0.212, 0.052, u0 + 0.40, v0 + 0.05, (0.5, 0.52, 0.53))
        text("LOT 12-01   SER 4471\nWT 236 KG   QA 7", u0 + 0.40, v0 + 0.05, 0.013, INK)
        # 화살표(앞)
        if left:
            poly([(0.0, 0.025), (-0.05, 0.0), (0.0, -0.025)], u0 + w - 0.33, v0 + h - 0.08, WHITE)
            text("FWD", u0 + w - 0.27, v0 + h - 0.08, 0.025, WHITE)
        else:
            poly([(0.0, 0.025), (0.05, 0.0), (0.0, -0.025)], u0 + w - 0.09, v0 + h - 0.08, WHITE)
            text("FWD", u0 + w - 0.15, v0 + h - 0.08, 0.025, WHITE)

    # 앞 블록 옆 덧판(손잡이는 u 0.18 ~ 0.50, v 0.15 ~ 0.17 — 글자를 피한다)
    for reg in (R_FSIDE_R, R_FSIDE_L):
        left = reg is R_FSIDE_L
        u0, v0 = reg[0] + 0.01, reg[1] + 0.01
        w, h = FSIDE_Z[1] - FSIDE_Z[0], FSIDE_Y[1] - FSIDE_Y[0]
        outline(w - 0.02, h - 0.02, u0 + w / 2, v0 + h / 2, LINE, 0.0025)
        hz = (Z_STEP + 0.30 - FSIDE_Z[0], Z_STEP + 0.62 - FSIDE_Z[0]) if not left else (FSIDE_Z[1] - Z_STEP - 0.62, FSIDE_Z[1] - Z_STEP - 0.30)
        text("LIFT", (hz[0] + hz[1]) / 2 + u0, v0 + 0.19, 0.016, WHITE)
        text("FWD LAUNCH MODULE  4 CELL", u0 + w / 2, v0 + 0.045, 0.02, WHITE)
        text("KEEP CLEAR OF LAUNCH CELLS", u0 + w / 2, v0 + 0.02, 0.013, REDL)
        ax = u0 + (w - 0.06 if not left else 0.06)
        poly([(0.0, 0.018), (0.036 if not left else -0.036, 0.0), (0.0, -0.018)], ax, v0 + 0.205, WHITE)

    # 윗면: 걸이 표시 · NO STEP
    u0, v0 = R_TOP
    T = TOP_S

    def tp(z, dx=0.0):   # 윗면 위치(z, 가운데에서 옆으로 dx) → 표기 좌표
        return u0 + (z - Z_TAIL) * T, v0 + (HW_R + dx) * T
    for z, lab in ((-0.62, "AFT LUG"), (-0.12, "FWD LUG")):
        u, v = tp(z)
        text(lab, u, tp(z, 0.09)[1], 0.018 * T, INK)
        outline(0.14 * T, 0.12 * T, u, v, LINE, 0.003 * T)
    for z in (-0.8, 0.55):
        u, v = tp(z)
        text("NO STEP", u, v, 0.03 * T, INK, 1.2)
        rect(0.18 * T, 0.003 * T, u, tp(z, 0.03)[1], INK)
        rect(0.18 * T, 0.003 * T, u, tp(z, -0.03)[1], INK)
    text("ELEC", tp(-0.35)[0], tp(-0.35, 0.09)[1], 0.016 * T, INK)

    # 기수 면: 셀 묶음 둘레 빨간 테두리 + 경고
    u0, v0 = R_FRONT
    outline(2 * CLUSTER + 0.008, 2 * CLUSTER + 0.008, u0 + HW_F, v0 + H_F / 2 + 0.015, YEL, 0.006)

    # 45° 면: 노랑 테두리 + 문구
    u0, v0 = R_DIAG
    L = CHAMFER * math.sqrt(2)
    outline(0.28, L - 0.03, u0 + HW_R, v0 + L / 2, YEL, 0.006)
    text("CAUTION  45 DEG EJECT", u0 + HW_R, v0 + 0.012, 0.011, YEL)

    # 덮개 번호(빨간 테두리 안 흰 숫자)
    for i in range(8):
        u, v = R_CAPS[0] + i * 0.12 + 0.06, R_CAPS[1] + 0.06
        rect(0.12, 0.12, u, v, (0.3, 0.31, 0.32))                 # 가장자리(틀에 닿는 테)
        rect(0.1, 0.1, u, v, (0.74, 0.74, 0.7))                   # 덮개 판
        for sgn in (1, -1):                                       # 깨지는 X자 홈
            poly([(-0.046, -0.046 * sgn - 0.002), (-0.046, -0.046 * sgn + 0.002), (0.046, 0.046 * sgn + 0.002), (0.046, 0.046 * sgn - 0.002)], u, v, (0.55, 0.55, 0.52))
        rect(0.1, 0.014, u, v + 0.043, (0.82, 0.32, 0.1))         # 위쪽 주황 띠
        rect(0.036, 0.03, u, v, (0.74, 0.74, 0.7))
        text(str(i + 1), u, v, 0.03, INK)

    bpy.ops.render.render(write_still=True, scene="page")
    img = bpy.data.images.load(temp)
    img.colorspace_settings.name = 'Non-Color'
    px = np.empty(TEX * TEX * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    bpy.data.scenes.remove(page)
    os.remove(temp)
    return px.reshape(TEX, TEX, 4)


def make_texture():
    img = np.tile(np.array(BASE, dtype=np.float32)[None, None, :], (TEX, TEX, 1))
    s = TEX / ATLAS

    def fill(u0, v0, w, h, col):
        img[int(v0 * s):int((v0 + h) * s), int(u0 * s):int((u0 + w) * s)] = col
    fill(R_PAINT2[0], R_PAINT2[1], 1.0, 1.0, BASE2)
    fill(R_SIDE_R[0], R_SIDE_R[1], 0.9, 0.36, BASE2)
    fill(R_SIDE_L[0], R_SIDE_L[1], 0.9, 0.36, BASE2)
    fill(R_FSIDE_R[0], R_FSIDE_R[1], 0.7, 0.26, BASE2)
    fill(R_FSIDE_L[0], R_FSIDE_L[1], 0.7, 0.26, BASE2)
    fill(SW_DARK[0] - 0.04, SW_DARK[1] - 0.04, 0.08, 0.08, (0.03, 0.032, 0.036))
    fill(SW_METAL[0] - 0.04, SW_METAL[1] - 0.04, 0.08, 0.08, (0.27, 0.28, 0.3))
    fill(SW_RED[0] - 0.04, SW_RED[1] - 0.04, 0.08, 0.08, (0.7, 0.2, 0.08))
    fill(SW_YELLOW[0] - 0.04, SW_YELLOW[1] - 0.04, 0.08, 0.08, YEL)
    # 얼룩(크게 · 작게)
    img *= 1 + ((noise(TEX, 24, 21) - 0.5) * 0.12)[:, :, None] + ((noise(TEX, 140, 23) - 0.5) * 0.05)[:, :, None]
    page = render_page()
    alpha = page[..., 3:4] * 0.95
    img = img * (1 - alpha) + page[..., :3] * alpha
    out = np.ones((TEX, TEX, 4), dtype=np.float32)
    out[..., :3] = np.clip(img, 0, 1)
    im = bpy.data.images.new(NAME + "_Albedo", TEX, TEX, alpha=False)
    im.pixels.foreach_set(out.ravel())
    path = os.path.join(OUT, NAME + "_Albedo.png")
    im.filepath_raw = path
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
    bsdf.inputs["Metallic"].default_value = 0.4
    bsdf.inputs["Roughness"].default_value = 0.5
    for o in objs:
        o.data.materials.append(mat)


def write_fbx(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, NAME + ".fbx"), use_selection=True, object_types={'MESH'},
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, apply_scale_options='FBX_SCALE_UNITS',
                             mesh_smooth_type='FACE', path_mode='RELATIVE', add_leaf_bones=False, bake_anim=False)


def preview(objs, path):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'TEXTURE'
    sc.display.shading.show_shadows = True
    sc.display.shading.shadow_intensity = 0.3
    sc.display.shading.show_cavity = True
    sc.display.shading.show_backface_culling = True
    sc.render.resolution_x, sc.render.resolution_y = 1400, 900
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.45, 0.5, 0.56)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.lens = 50

    def shot(name, eye_local, tgt_local=(0.0, -0.2, 0.0)):
        e, t = B(eye_local), B(tgt_local)
        cam.location = e
        cam.rotation_euler = (t - e).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = path + "_" + name + ".png"
        bpy.ops.render.render(write_still=True)

    # 코드 좌표(x 오른쪽, y 위, z 앞)로 눈 위치
    shot("front34", (2.4, 0.5, 3.0))
    shot("below_front34", (2.0, -2.2, 2.6))
    shot("side", (4.2, -0.2, 0.0))
    shot("rear34", (-2.2, 0.9, -3.0))
    shot("below", (0.6, -4.0, 0.3), (0.0, -0.2, 0.05))
    shot("front", (0.0, -0.15, 3.6), (0.0, -0.17, 0.0))
    shot("below_side", (3.0, -2.4, -0.3), (0.0, -0.3, 0.0))
    cam.data.lens = 35
    shot("c_front_corner", (0.75, 0.05, 1.75), (0.1, -0.25, 0.9))
    shot("c_front_low", (0.7, -0.75, 1.2), (0.12, -0.4, 0.65))
    shot("c_rear", (0.75, -0.55, -1.55), (0.05, -0.42, -0.8))
    shot("c_notch", (0.7, -0.95, 0.15), (0.0, -0.4, -0.35))
    shot("c_top", (0.6, 0.9, -0.2), (0.0, 0.0, -0.35))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    im = make_texture()
    body = build_body()
    caps = build_caps()
    bpy.ops.object.select_all(action='DESELECT')
    for o in caps:
        o.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()   # 덮개는 본체와 한 메시(쏴도 숨기지 않는다)
    frame = build_frame_object()
    objs = [body, frame]
    material(objs, im)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    print("TRIS body", sum(len(p.vertices) - 2 for p in body.data.polygons), "frame", sum(len(p.vertices) - 2 for p in frame.data.polygons), "total", tris)
    write_fbx(objs)
    for i, (c, d) in enumerate(cells()):
        print("LP %d  pos (%.4f, %.4f, %.4f)  dir (%.4f, %.4f, %.4f)" % (i + 1, c[0], c[1], c[2], d[0], d[1], d[2]))
    if os.environ.get("ACO_CANISTER_PREVIEW"):
        preview(objs, os.environ["ACO_CANISTER_PREVIEW"])
    print("DONE")
