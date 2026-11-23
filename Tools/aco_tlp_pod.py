"""TLP(전술 레이저 포드, 6-358) 파일런 모델 두 개 — 오른쪽 바깥 파일런의 레이저 발사 포드(ACO_TLP_Emitter), 왼쪽 바깥 파일런의 전원 · 냉각 포드(ACO_TLP_Power).
RGP · MMP와 같은 계열(aco_rgp_pod.py의 몸통 단면 · 띠 UV · 텍스처 페이지 · FBX 내보내기를 그대로 쓴다): 옆구리 모서리가 있는 납작한 육각 단면, 고리형 걸이 둘.
 - 레이저 발사 포드: 몸통 앞이 조금 좁아져 목 링으로 이어지고, 그 앞에 구형 광학 터렛(볼 · 회전축) — 몸통 앞면 양옆을 뽑아 올린 받침(포크)이 축을 잡는다. 터렛 앞쪽은 평평하게 잘려
   렌즈 둘레 판 → 렌즈 후드(속 빈 고리) → 움푹한 렌즈 자리 → 살짝 볼록한 렌즈(_Lens — Unity에서 어두운 유리 재질)와 그 앞 발광판(_Fire — 빔이 켜진 동안만 켠다).
   윗면 뒤쪽 방열 리브, 양쪽 윗 경사면 방열 루버(어두운 판 + 비늘), 꼬리 배기 슬롯, 안쪽 옆면(+x — 오른쪽 파일런은 로컬 +x가 동체 쪽)에 전원 연결구와 광섬유 관(죔쇠 셋), 아랫면 센서 창 · 안테나.
 - 전원 · 냉각 포드: 조금 높다. 기수 램에어 흡입구(속 빈 립 + 어두운 안쪽 + 가름판), 몸통을 감는 냉각수 띠 셋, 양쪽 윗 경사면 충전 표시창(5칸 — _Bar0~4, Unity에서 늘 켜진 빛나는 재질),
   양쪽 아랫 경사면 방열판(지느러미 7장), 꼬리 배기 루버, 윗면 냉각수 주입구, 아랫면 배수구, 안쪽 옆면(-x)에 전원 연결구.
플레이어 기체에 다는 외형이라 저폴리로 줄이지 않는다(분할 넉넉히, 작은 부품도 실제 형상). 표기는 모두 텍스처에 직접 그리고 모두 가공이다.
텍스처는 두 포드가 2048² 한 장(ACO_TLP_Albedo.png)을 같이 쓴다(사용자 "두 개 합쳐서 2048²") — 흡입구는 앞면의 절반쯤(사용자 "흡입구 절반 정도로, 디테일 살려").
실행: blender --background --factory-startup --python Tools/aco_tlp_pod.py -- [미리보기 폴더]   (ACO_TLP_OUT으로 다른 폴더에 만들 수 있다)
좌표: 외곽 파일런 로컬. +y 기수, +z 위, +x 오른쪽, 단위 m. Unity에서 파일런 아래에 Transform 0으로 넣으면 제자리다(RGP와 같다).
렌즈 자리(가운데와 방향)는 끝에 LENS 줄로 찍는다 — Unity 쪽 표(ACO_TlpModel.TlpLens)와 같아야 한다."""
import math
import os
import sys

import bmesh
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import aco_rgp_pod as rgp  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.environ.get("ACO_TLP_OUT", os.path.join(ROOT, "Assets", "ACO_Addon", "Models", "TLP"))
rgp.OUT = OUT

KIND_BODY, KIND_PLAIN, KIND_DARK, KIND_COPPER, KIND_GLOW = rgp.KIND_BODY, rgp.KIND_PLAIN, rgp.KIND_DARK, rgp.KIND_COPPER, rgp.KIND_GLOW
TOP = rgp.TOP
SEG = 48   # 원형 부품 분할(터렛 · 렌즈 — 32는 볼 외곽선이 각져 보였다)

# 텍스처: 두 포드가 2048 × 2048 한 장(ACO_TLP_Albedo)을 같이 쓴다 — 왼쪽 열 = 발사 포드 띠 넷, 오른쪽 열 = 전원 · 냉각 포드 띠 넷,
# 위쪽 빈 곳에 작은 부품 도장면 · 어두운 면 · 빛나는 면(RGP 스크립트의 같은 이름 자리를 옮긴다). 1m = 약 525픽셀
ATLAS = 3.9
EMIT_U, POWER_U = 0.05, 1.98
rgp.ATLAS_W = rgp.ATLAS_H = ATLAS
rgp.TEX_W = rgp.TEX_H = 2048
rgp.PLAIN = (0.30, 2.45)
rgp.DARK = (1.00, 2.55)
rgp.COPPER = (1.40, 2.55)
rgp.GLOW = (1.80, 2.55)
ALBEDO = "ACO_TLP_Albedo"


def use(pod, u0):
    rgp.C = pod
    rgp.STRIP_U = u0

EMIT = dict(
    name="ACO_TLP_Emitter", height=0.32, half_w=0.20, bevel=0.04, chine=0.5,
    nose=1.02, tail=-0.78, seams=(0.30, -0.40),
    rows=((1.00, 0.86), (0.97, 0.93), (0.90, 0.98), (0.80, 1.0), (-0.48, 1.0), (-0.66, 0.84), (-0.78, 0.62)),   # 앞면 양옆 조각이 받침으로 뻗는다
)
BALL_R = 0.125
NECK_Y = (1.0, 1.07)
BALL_YC = NECK_Y[1] + BALL_R * 0.55
CUT_DEG = 140.0   # 볼을 뒤 극에서 이 각도까지 — 앞은 평평하게 잘린다

POWER = dict(
    name="ACO_TLP_Power", height=0.38, half_w=0.21, bevel=0.045, chine=0.5,
    nose=1.04, tail=-0.72, seams=(0.86, 0.20, -0.44),
    rows=((1.04, 1.0), (-0.42, 1.0), (-0.60, 0.86), (-0.72, 0.62)),
    bars=(0.58, 0.49, 0.40, 0.31, 0.22), bar_len=0.07,
    bands=(0.78, -0.40), sink=(-0.30, 0.56), fins=7,
)
NOSE_TIP_Z = 0.30   # 노즈 끝 높이(몸통 아랫면에서 높이의 몇 배 — 아래쪽에서 가장 앞으로 나온다)
CONE_LEN = 0.30     # 노즈 길이(몸통 앞면 → 끝)
DUCT_HW = 0.14      # 배 밑 흡입 덕트 반폭
DUCT_DEPTH = 0.10   # 배 밑 흡입 덕트 깊이(몸통 아랫면 아래로)


def sec3(s, y):
    return [(x, y, z) for x, z in rgp.section(s)]


def ring(r, y, cz, n=SEG, cx=0.0):
    return [(cx + r * math.cos(k * math.tau / n), y, cz + r * math.sin(k * math.tau / n)) for k in range(n)]


def loft_kinds(s, rings, kinds, smooth=True, caps=(False, False)):
    """고리들을 한 덩어리로 잇고(꼭짓점 공유 — 닫힌 입체면 면 방향이 늘 바깥으로 맞는다) 구간마다 종류를 준다. kinds[j] = rings[j] → rings[j+1] 구간."""
    vs, faces = s.loft(rings, KIND_PLAIN, smooth, caps)
    n = len(rings[0])
    for j in range(len(rings) - 1):
        for f in faces[j * n:(j + 1) * n]:
            f[s.kind] = kinds[j]
    return vs, faces


def hollow(s, r_in, r_out, y0, y1, cz, kind=KIND_PLAIN):
    """속 빈 고리(축 = y): 바깥벽 · 앞 테 · 안벽 · 뒤 테."""
    o0, o1 = ring(r_out, y0, cz), ring(r_out, y1, cz)
    i0, i1 = ring(r_in, y0, cz), ring(r_in, y1, cz)
    s.loft([o0, o1, i1, i0, o0], kind, smooth=True, caps=(False, False))


# ───────────── 레이저 발사 포드 ─────────────

def ball_cut():
    th = math.radians(CUT_DEG)
    return BALL_YC - BALL_R * math.cos(th), BALL_R * math.sin(th)


# 받침(포크): 몸통 앞면(첫 고리)을 셋으로 나눠 양옆 조각(x > YOKE_IN — 옆면 · 베벨 · 윗면 · 아랫면 일부)을 앞으로 뽑아 올린다.
# 몸통 꼭짓점을 그대로 같이 쓰므로 이음매(관통선)가 없다(사용자 "접합부 안 보이게 몸체에서 면을 뽑아 올려서").
# 뽑힌 조각은 앞으로 갈수록 위아래(YOKE_K)와 바깥(YOKE_M)이 줄어 옆에서 보면 사다리꼴, 끝 모서리는 모따기.
YOKE_IN = 0.131                         # 안쪽 면 x(볼 반지름 0.125 — 틈 6mm). 몸통 앞면 (W-b)/3 ~ W-b 사이여야 한다
YOKE_TIP = BALL_YC + 0.062              # 앞 끝(축 앞)
YOKE_H1 = 0.054                         # 앞 끝 반높이(허브 반지름 0.040보다 넉넉히)
YOKE_OUT1 = 0.153                       # 앞 끝 바깥 면 x
YOKE_CZ, YOKE_CX = 0.016, 0.006         # 끝 모따기(위아래 · 바깥)


def yoke_root():
    """몸통 앞면 고리의 y · 반높이 · 바깥 면 x."""
    y0, s0 = rgp.C["rows"][0]
    return y0, rgp.C["height"] * s0 * 0.5, rgp.C["half_w"] * s0


def yoke_km(y):
    """y에서의 위아래 비율 k · 바깥 비율 m(뿌리 1 → 끝)."""
    y0, h0, w0 = yoke_root()
    t = (y - y0) / (YOKE_TIP - y0)
    return 1.0 + (YOKE_H1 / h0 - 1.0) * t, 1.0 + ((YOKE_OUT1 - YOKE_IN) / (w0 - YOKE_IN) - 1.0) * t


def yoke_outer(y):
    _, _, w0 = yoke_root()
    return YOKE_IN + (w0 - YOKE_IN) * yoke_km(y)[1]


def yoke_body(s, zc):
    import mathutils
    bm = s.bm
    y0, h0, w0 = yoke_root()
    pts = rgp.section(rgp.C["rows"][0][1])

    def find(x, z):
        q = mathutils.Vector(rgp.to_blender((x, y0, z)))
        for v in bm.verts:
            if (v.co - q).length < 1e-6:
                return v
        raise RuntimeError("front ring vertex not found")

    ring = [find(x, z) for x, z in pts]
    cap = [f for f in bm.faces if len(f.verts) == 16 and set(f.verts) == set(ring)]
    assert len(cap) == 1, len(cap)
    bmesh.ops.delete(bm, geom=cap, context='FACES_ONLY')

    def split(va, vb, x):
        """va → vb 변 위 x 자리에 꼭짓점을 넣는다(옆 몸통 면도 그 꼭짓점을 갖는다)."""
        xa, xb = -va.co.x, -vb.co.x
        e = bm.edges.get((va, vb))
        _, nv = bmesh.utils.edge_split(e, va, (x - xa) / (xb - xa))
        return nv

    ct_r = split(ring[6], ring[7], YOKE_IN)
    ct_l = split(ct_r, ring[7], -YOKE_IN)
    cb_r = split(ring[15], ring[0], YOKE_IN)
    cb_l = split(ring[14], ring[13], -YOKE_IN)
    # 쪼갠 몸통 면의 띠 UV: 새 꼭짓점은 양옆 꼭짓점 사이로
    for f, table in s.maps:
        for nv in (ct_r, ct_l, cb_r, cb_l):
            if nv in f.verts and nv not in table:
                loops = list(f.loops)
                i = [l.vert for l in loops].index(nv)
                k = 1
                while loops[(i - k) % len(loops)].vert not in table:
                    k += 1
                a = loops[(i - k) % len(loops)].vert
                k = 1
                while loops[(i + k) % len(loops)].vert not in table:
                    k += 1
                b = loops[(i + k) % len(loops)].vert
                t = (nv.co - a.co).length / max((b.co - a.co).length, 1e-9)
                ua, ub = table[a], table[b]
                table[nv] = (ua[0] + (ub[0] - ua[0]) * t, ua[1] + (ub[1] - ua[1]) * t)
    # 가운데 앞면(목이 나오는 곳)
    f = bm.faces.new([ct_r, ct_l, cb_l, ring[14], ring[15], cb_r])
    f[s.kind] = KIND_PLAIN
    # 양옆 조각을 앞으로
    for side, root in ((1, [cb_r] + ring[0:7] + [ct_r]), (-1, [ct_l] + ring[7:14] + [cb_l])):
        loc = [(-v.co.x, v.co.z, -v.co.y) for v in root]   # 파일런 로컬(x, y, z)

        def at(y, dk=0.0, dm=1.0):
            k, m = yoke_km(y)
            k -= dk
            return [bm.verts.new(rgp.to_blender((side * (YOKE_IN + (abs(x) - YOKE_IN) * m * dm), y, zc + (z - zc) * k)))
                    for x, _, z in loc]

        ra = at(YOKE_TIP - YOKE_CZ)
        rb = at(YOKE_TIP, YOKE_CZ / h0, 1.0 - YOKE_CX / (YOKE_OUT1 - YOKE_IN))
        n = len(root)
        for r0, r1 in ((root, ra), (ra, rb)):
            for i in range(n):
                j = (i + 1) % n
                q = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
                q[s.kind] = KIND_PLAIN
                q.smooth = True
        q = bm.faces.new(rb)
        q[s.kind] = KIND_PLAIN


def build_emitter():
    C = rgp.C
    s = rgp.Solid()
    s.body()
    zc = rgp.chine_z()
    W = C["half_w"]
    # 목: 몸통 앞면에서 터렛까지 — 원통 + 뿌리 링
    s.axis_tube((0.0, NECK_Y[0], zc), (0.0, 1.0, 0.0), 0.085, -0.01, NECK_Y[1] - NECK_Y[0] + 0.02, n=SEG)
    s.axis_tube((0.0, NECK_Y[0], zc), (0.0, 1.0, 0.0), 0.096, -0.005, 0.022, n=SEG)
    s.axis_tube((0.0, NECK_Y[1] - 0.012, zc), (0.0, 1.0, 0.0), 0.092, 0.0, 0.014, n=SEG)
    # 구형 터렛(뒤 극 → 잘린 앞) + 렌즈 둘레 판 + 움푹한 렌즈 자리를 한 덩어리(닫힌 입체)로
    y_cut, r_cut = ball_cut()
    r_lens = r_cut * 0.74
    rings, kinds = [], []
    for k in range(15):
        th = math.radians(8.0 + (CUT_DEG - 8.0) * k / 14.0)
        rings.append(ring(BALL_R * math.sin(th), BALL_YC - BALL_R * math.cos(th), zc))
        kinds.append(KIND_PLAIN)
    rings += [ring(r_lens * 1.16, y_cut, zc), ring(r_lens, y_cut - 0.004, zc), ring(r_lens, y_cut - 0.014, zc)]
    kinds += [KIND_DARK, KIND_DARK]   # 둘레 판 → 렌즈 자리 벽(마지막 구간까지), 둘레 판 구간은 아래에서 도장면으로
    kinds[14] = KIND_PLAIN
    loft_kinds(s, rings, kinds[:len(rings) - 1], smooth=True, caps=(True, True))
    # 렌즈 후드(속 빈 고리 — 판에서 앞으로)
    hollow(s, r_lens * 1.16, r_lens * 1.30, y_cut - 0.004, y_cut + 0.034, zc)
    # 받침(포크) 둘: 몸통 앞 경사에서 뻗어 나와 볼 양옆을 잡는 사다리꼴 쐐기 판(사용자 "좀 더 각지게 사다리꼴로, 몸체에서 뻗어 나온 것처럼")
    yoke_body(s, zc)
    # 회전축: 볼 쪽 보스(볼 ~ 받침 사이) + 받침 바깥 허브 · 마개 · 볼트 넷
    for side in (1, -1):
        xo = yoke_outer(BALL_YC + 0.04)   # 바깥 면이 비스듬해 허브 앞쪽 끝 기준으로 묻는다
        s.axis_tube((0.0, BALL_YC, zc), (side, 0.0, 0.0), 0.034, BALL_R - 0.02, YOKE_IN + 0.001, n=24)
        s.axis_tube((0.0, BALL_YC, zc), (side, 0.0, 0.0), 0.040, xo - 0.004, xo + 0.008, n=24)
        s.axis_tube((0.0, BALL_YC, zc), (side, 0.0, 0.0), 0.022, xo + 0.007, xo + 0.015, n=20)
        for k in range(4):
            a = math.radians(45 + 90 * k)
            s.axis_tube((0.0, BALL_YC + 0.031 * math.cos(a), zc + 0.031 * math.sin(a)), (side, 0.0, 0.0), 0.0045, xo + 0.007, xo + 0.012, n=8)
    # 윗면 뒤쪽 방열 리브 9장
    for k in range(9):
        s.box((0.0, 0.08 - k * 0.065, TOP + 0.012), (0.20, 0.012, 0.024))
    # 양쪽 윗 경사면 방열 루버: 어두운 판 + 비늘 8장
    for side in (1, -1):
        s.facet_quad(side, 4, 5, -0.22, 0.0, 0.24, 0.027, -0.002, 0.002, KIND_DARK)
        for k in range(8):
            y = -0.43 + k * 0.06
            s.facet_quad(side, 4, 5, y, 0.0, 0.006, 0.025, 0.0, 0.011, KIND_PLAIN)
    # 안쪽(+x) 전원 연결구 + 광섬유 관(죔쇠 셋)
    s.power_link(1, 0.18)
    s.axis_tube((W + 0.013, 0.24, zc + 0.04), (0.0, 1.0, 0.0), 0.012, 0.0, 0.66, n=16)
    for y in (0.40, 0.62, 0.82):
        s.box((W + 0.008, y, zc + 0.04), (0.022, 0.018, 0.034))
    # 꼬리 배기 슬롯
    yt = C["rows"][-1][0]
    for dz in (-0.035, 0.0, 0.035):
        s.box((0.0, yt - 0.002, zc + dz), (0.16, 0.006, 0.014), KIND_DARK)
    # 아랫면: 센서 창(어두운 판 + 테) · 안테나 날
    zb = TOP - C["height"]
    s.box((0.0, 0.62, zb - 0.002), (0.13, 0.15, 0.006), KIND_PLAIN)
    s.box((0.0, 0.62, zb - 0.005), (0.10, 0.12, 0.004), KIND_DARK)
    s.box((0.0, -0.52, zb - 0.03), (0.008, 0.10, 0.06))
    s.scale_all()
    s.lugs()
    body = s.finish(C["name"])

    lens = rgp.Solid()
    y0 = y_cut - 0.014
    lens.loft([ring(r_lens, y0, zc), ring(r_lens * 0.75, y0 + 0.006, zc), ring(r_lens * 0.35, y0 + 0.0095, zc)], KIND_DARK, smooth=True, caps=(True, True))
    lens.scale_all()
    fire = rgp.Solid()
    fire.loft([ring(r_lens * 0.9, y_cut - 0.0035, zc), ring(r_lens * 0.9, y_cut - 0.0025, zc)], KIND_GLOW, smooth=False, caps=(True, True))
    fire.scale_all()
    return body, lens.finish(C["name"] + "_Lens"), fire.finish(C["name"] + "_Fire")


def emitter_lens():
    y_cut, _ = ball_cut()
    return rgp.scaled((0.0, y_cut, rgp.chine_z())), (0.0, 1.0, 0.0)


# ───────────── 전원 · 냉각 포드 ─────────────

def build_power():
    C = rgp.C
    s = rgp.Solid()
    s.body()
    zc = rgp.chine_z()
    y_n = C["nose"]
    H, W = C["height"], C["half_w"]
    zb = TOP - H
    full = rgp.section(1.0)
    # 기수: 앞면 전체를 덮는 둥근 유선형 노즈(사용자 스케치 — 위에서 길게 내려와 아래쪽(높이 NOSE_TIP_Z)에서 가장 앞, 아래로 짧게 돌아 들어간다).
    # 몸통 단면을 끝점(가운데, 아래쪽)을 향해 타원 곡선으로 줄인다
    tip = (0.0, zb + H * NOSE_TIP_Z)
    rings = []
    for t in (-0.014, 0.0, 0.2, 0.4, 0.55, 0.68, 0.78, 0.86, 0.92, 0.96, 0.985, 0.997):
        k = math.sqrt(max(1.0 - max(t, 0.0) ** 2, 0.0)) if t < 0.997 else 0.05
        y = y_n + t * CONE_LEN if t >= 0 else y_n - 0.004
        rings.append([(tip[0] + (x - tip[0]) * k, y, tip[1] + (z - tip[1]) * k) for x, z in full])
    s.loft(rings, KIND_PLAIN, smooth=True, caps=(True, True))
    # 노즈 뿌리 이음 테
    s.loft([[(x * 1.012, y_n + 0.004, tip[1] + (z - tip[1]) * 1.012) for x, z in full], [(x * 1.012, y_n + 0.016, tip[1] + (z - tip[1]) * 1.012) for x, z in full]],
           KIND_PLAIN, smooth=True, caps=(True, True))

    # 배 밑 흡입 덕트(사용자 스케치 — 아래쪽에 덕트를 만들어 인테이크): 몸통 아랫면에 앞뒤로 긴 덕트, 앞 입구는 노즈 뿌리 아래에서 앞을 향하고
    # 뒤는 경사로로 아랫면에 붙는다. 단면 = 모서리를 깎은 사각(윗변은 몸통 속 5mm)
    z_top = zb + 0.005
    dzc = z_top - DUCT_DEPTH * 0.5   # 덕트 단면 가운데 높이

    def duct_poly(depth, hw, bev):
        bev = min(bev, depth * 0.45, hw * 0.45)
        z1 = z_top - depth
        return [(-hw, z_top), (hw, z_top), (hw, z1 + bev), (hw - bev, z1), (-hw + bev, z1), (-hw, z1 + bev)]

    def dring(depth, y, sc=1.0):
        return [(x * sc, y, dzc + (z - dzc) * sc) for x, z in duct_poly(depth, DUCT_HW, 0.022)]
    y_mouth = y_n - 0.005
    # 덕트 몸통(뒤 경사로 → 앞 입구 뒤까지): 닫힌 입체
    body_rings = [dring(0.004, y_mouth - 0.75), dring(0.03, y_mouth - 0.64), dring(0.065, y_mouth - 0.52), dring(DUCT_DEPTH * 0.93, y_mouth - 0.40),
                  dring(DUCT_DEPTH, y_mouth - 0.30), dring(DUCT_DEPTH, y_mouth - 0.10)]
    s.loft(body_rings, KIND_PLAIN, smooth=True, caps=(True, True))   # 앞 마개는 덕트 안쪽 판 뒤(안 보임)
    # 입구: 립(앞으로 살짝 나와 둥글게 말림) + 어두운 덕트 벽 = 속 빈 닫힌 고리, 안쪽 판, 방호망 · 가름판
    chain = [dring(DUCT_DEPTH, y_mouth - 0.10), dring(DUCT_DEPTH, y_mouth - 0.02), dring(DUCT_DEPTH, y_mouth + 0.004, 1.012),
             dring(DUCT_DEPTH, y_mouth + 0.014, 0.985), dring(DUCT_DEPTH, y_mouth + 0.016, 0.95), dring(DUCT_DEPTH, y_mouth + 0.01, 0.905),
             dring(DUCT_DEPTH, y_mouth - 0.004, 0.88), dring(DUCT_DEPTH, y_mouth - 0.07, 0.88), dring(DUCT_DEPTH, y_mouth - 0.09, 0.88)]
    loft_kinds(s, chain + [chain[0]], [KIND_PLAIN] * 6 + [KIND_DARK] * 3, smooth=True)
    s.loft([dring(DUCT_DEPTH, y_mouth - 0.07, 0.879), dring(DUCT_DEPTH, y_mouth - 0.078, 0.879)], KIND_DARK, smooth=False, caps=(True, True))
    hw = DUCT_HW * 0.88 - 0.006
    hh = DUCT_DEPTH * 0.88 * 0.5 - 0.004
    s.box((0.0, y_mouth - 0.035, dzc), (0.006, 0.06, hh * 1.9))   # 가운데 가름판
    for k in range(5):
        s.box((-hw + (k + 1) * (2 * hw) / 6.0, y_mouth - 0.008, dzc), (0.003, 0.004, hh * 1.95))
    s.box((0.0, y_mouth - 0.009, dzc), (hw * 1.95, 0.004, 0.003))
    # 덕트 옆 볼트 줄 · 아랫면 점검 판
    for side in (1, -1):
        for y in (y_mouth - 0.10, y_mouth - 0.22, y_mouth - 0.34):
            s.axis_tube((side * (DUCT_HW + 0.0005), y, dzc), (side, 0.0, 0.0), 0.006, -0.002, 0.004, n=8)
    s.box((0.0, y_mouth - 0.22, z_top - DUCT_DEPTH - 0.002), (DUCT_HW * 1.2, 0.12, 0.004))
    # 냉각수 띠 둘(가운데 띠는 표기판 · 방열판과 겹쳐 뺐다)
    for y in C["bands"]:
        s.loft([sec3(1.035, y - 0.022), sec3(1.035, y + 0.022)], KIND_PLAIN, smooth=True)
    # 충전 표시창: 양쪽 윗 경사면(창틀 + 칸마다 어두운 유리)
    ys = C["bars"]
    span = (ys[0] + C["bar_len"] * 0.5 + 0.02, ys[-1] - C["bar_len"] * 0.5 - 0.02)
    bars = []
    for side in (1, -1):
        s.facet_quad(side, 4, 5, (span[0] + span[1]) * 0.5, 0.0, (span[0] - span[1]) * 0.5, 0.034, -0.003, 0.005, KIND_PLAIN)
        for y in ys:
            s.facet_quad(side, 4, 5, y, 0.0, C["bar_len"] * 0.5, 0.022, 0.0, 0.0065, KIND_DARK)
    for y in ys:
        b = rgp.Solid()
        for side in (1, -1):
            b.facet_quad(side, 4, 5, y, 0.0, C["bar_len"] * 0.5 - 0.006, 0.016, 0.0, 0.0085, KIND_GLOW)
        bars.append(b)
    # 방열판: 양쪽 아랫 경사면 받침 판 + 지느러미 7장 + 앞뒤 막이
    y_a, y_b = C["sink"]
    ym, hy = (y_a + y_b) * 0.5, (y_b - y_a) * 0.5
    for side in (1, -1):
        s.facet_quad(side, 1, 3, ym, -0.008, hy + 0.012, 0.062, -0.003, 0.004, KIND_PLAIN)
        n = C["fins"]
        for k in range(n):
            v = -0.008 + (k - (n - 1) * 0.5) * 0.018
            s.facet_quad(side, 1, 3, ym, v, hy, 0.0018, 0.004, 0.036, KIND_PLAIN)
        for yy in (y_a, y_b):
            s.facet_quad(side, 1, 3, yy, -0.008, 0.003, 0.058, 0.004, 0.012, KIND_PLAIN)
    # 꼬리 배기 루버 다섯
    yt = C["rows"][-1][0]
    for k in range(5):
        s.box((0.0, yt - 0.002, zc - 0.06 + k * 0.03), (0.18, 0.006, 0.012), KIND_DARK)
    # 윗면 냉각수 주입구(뚜껑 + 손잡이) · 아랫면 배수구 둘
    s.axis_tube((0.09, -0.26, TOP), (0.0, 0.0, 1.0), 0.026, -0.004, 0.008, n=20)
    s.box((0.09, -0.26, TOP + 0.012), (0.034, 0.008, 0.008))
    zb = TOP - C["height"]
    for y in (-0.12, -0.22):
        s.axis_tube((0.0, y, zb), (0.0, 0.0, -1.0), 0.012, -0.002, 0.03, n=16)
        s.axis_tube((0.0, y, zb), (0.0, 0.0, -1.0), 0.006, 0.029, 0.033, n=12, kind=KIND_DARK)
    # 안쪽(-x) 전원 연결구
    s.power_link(-1, 0.06)
    s.scale_all()
    s.lugs()
    for b in bars:
        b.scale_all()
    return s.finish(C["name"]), [b.finish(C["name"] + "_Bar%d" % i) for i, b in enumerate(bars)]


# ───────────── 텍스처 ─────────────

INK, LINE, RED, YELLOW, PAINT, BLUE = rgp.INK, rgp.LINE, rgp.RED, rgp.YELLOW, rgp.PAINT, rgp.BLUE


def laser_sign(pen, u, v, size):
    """레이저 경고 표지(가공 도안): 검은 테 노란 삼각형 안에 별 모양 빛 + 오른쪽으로 뻗는 빔."""
    k = size
    tri = [(-0.5 * k, -0.42 * k), (0.5 * k, -0.42 * k), (0.0, 0.46 * k)]
    pen.poly(tri, u, v, INK)
    inner = [(x * 0.8, y * 0.8 - 0.015 * k) for x, y in tri]
    pen.poly(inner, u, v, YELLOW)
    c = (-0.08 * k, -0.08 * k)
    pen.poly([(c[0] + 0.055 * k * math.cos(t), c[1] + 0.055 * k * math.sin(t)) for t in [i * math.tau / 12 for i in range(12)]], u, v, INK)
    for i in range(8):
        a = i * math.tau / 8
        dx, dy = math.cos(a), math.sin(a)
        w = 0.012 * k
        r0, r1 = 0.08 * k, 0.17 * k if i % 2 == 0 else 0.13 * k
        px, py = -dy * w, dx * w
        pen.poly([(c[0] + dx * r0 + px, c[1] + dy * r0 + py), (c[0] + dx * r1, c[1] + dy * r1), (c[0] + dx * r0 - px, c[1] + dy * r0 - py)], u, v, INK)
    pen.rect(0.26 * k, 0.022 * k, u + 0.08 * k, v - 0.08 * k, INK)


def draw_emitter(pen):
    up_v = rgp.side_v(3, 0.5)
    low_v = rgp.side_v(0, 0.55)
    S = rgp.STRIPS
    for name in ("right", "left"):
        vc = S[name][1]
        sgn = 1 if name == "right" else -1
        # 배치(가림 확인): 위 줄 = 이름(노란 띠 ~ 0.30 이음선 사이, 광섬유관 위) · 일련번호(0.30 이음선 ~ 루버 판 0.02 사이),
        # 가운데 = 경고 표지(광섬유관 아래) · PWR/FIBER(오른쪽) · 표기판(이음선 사이) · NO PUSH, 아래 줄 = 빨간 경고(표지 밑)
        pen.text("TLP-7  TACTICAL LASER POD", rgp.strip_u(name, 0.53), vc + up_v - 0.002, 0.024, INK)
        pen.text("HEL MOD 3   LOT 11-26   SER 30917", rgp.strip_u(name, 0.15), vc + up_v - 0.002, 0.014, INK)
        laser_sign(pen, rgp.strip_u(name, 0.62), vc - 0.025, 0.09)
        pen.text("DANGER  LASER RADIATION - AVOID EYE OR SKIN EXPOSURE", rgp.strip_u(name, 0.53), vc + low_v, 0.016, RED)
        rgp.data_plate(pen, name, vc - 0.004, -0.20, ("TLP-7   CONT L7-1126", "OUT 150 KW   WT 471 KG", "INSP 11-26   QA 2"))
        a, b = rgp.strip_u(name, 0.84), rgp.strip_u(name, 0.80)
        pen.rect(abs(a - b), rgp.strip_half(name) * 2, (a + b) * 0.5, vc, YELLOW)
        if name == "right":
            u = rgp.strip_u(name, 0.18)
            pen.outline(0.13, 0.075, u, vc, LINE)
            pen.text("PWR / FIBER", u, vc - 0.052, 0.014, INK)
            pen.bolt(u + 0.095, vc, 0.045, RED)
        pen.text("NO PUSH", rgp.strip_u(name, -0.62), vc + 0.012, 0.016, INK)
    # 윗면 가운데는 파일런이 덮는다(반폭 약 0.05) — 표기는 양옆(v ±0.10)에
    vc = S["top"][1]
    for dv in (0.10, -0.10):
        pen.text("HOT SURFACE", rgp.strip_u("top", -0.60), vc + dv, 0.022, RED)
        pen.text("NO STEP", rgp.strip_u("top", 0.88), vc + dv, 0.024, INK)
    vc = S["bottom"][1]
    # 0.30 · -0.40 이음선(리벳 ±0.02) 사이: FWD 화살표 0.25 ~ 0.01 → TLP-7 → 경고 상자 -0.16 ~ -0.34
    u = rgp.strip_u("bottom", 0.11)
    pen.poly([(-0.09, 0.0), (-0.03, 0.04), (-0.03, 0.016), (0.03, 0.016), (0.03, -0.016), (-0.03, -0.016), (-0.03, -0.04)], u - 0.05, vc, INK)
    pen.text("FWD", u + 0.07, vc, 0.04, INK)
    pen.text("TLP-7", rgp.strip_u("bottom", -0.065), vc, 0.034, INK)
    u = rgp.strip_u("bottom", -0.25)
    pen.rect(0.18, 0.08, u, vc, RED)
    pen.rect(0.17, 0.07, u, vc, PAINT)
    pen.text("KEEP CLEAR OF\nBEAM LINE", u, vc, 0.018, RED)
    pen.text("SENSOR", rgp.strip_u("bottom", 0.62) + 0.11, vc, 0.016, INK)


def draw_power(pen):
    C = rgp.C
    up_v = rgp.side_v(3, 0.5)
    low_v = rgp.side_v(0, 0.55)
    S = rgp.STRIPS
    ys = C["bars"]
    for name in ("right", "left"):
        vc = S[name][1]
        sgn = 1 if name == "right" else -1
        u0, u1 = rgp.strip_u(name, ys[0]), rgp.strip_u(name, ys[-1])
        pen.text("CHARGE", u1 + sgn * 0.095, vc + up_v, 0.014, INK, 1.1)
        for y in ys:
            pen.rect(0.003, 0.010, rgp.strip_u(name, y), vc + up_v - 0.041, INK)
        pen.text("FULL", u0 - sgn * 0.04, vc + up_v - 0.041, 0.013, INK)
        pen.text("TLP-P  POWER / COOLING POD", rgp.strip_u(name, 0.40), vc + 0.024, 0.022, INK)
        pen.hazard(0.12, 0.05, rgp.strip_u(name, 0.94), vc - 0.05)
        pen.text("RAM AIR INLET\nBELOW", rgp.strip_u(name, 0.94), vc - 0.002, 0.014, INK)
        for y in C["bands"][:1]:   # 파란 띠: 앞 냉각수 고리(±0.022) 바로 앞만 — 뒤 고리 옆은 표기판 · 이음선 리벳과 겹친다
            a, b = rgp.strip_u(name, y + 0.040), rgp.strip_u(name, y + 0.026)
            pen.rect(abs(a - b), rgp.strip_half(name) * 2, (a + b) * 0.5, vc, BLUE)
        pen.text("DANGER\nHIGH VOLTAGE", rgp.strip_u(name, 0.68), vc, 0.015, RED)
        rgp.data_plate(pen, name, vc + 0.04, -0.20, ("TLP-P   CONT P4-0571", "GEN 1.2 MW   WT 488 KG", "INSP 11-26   QA 2"))
        pen.text("HOT", rgp.strip_u(name, C["sink"][0] - 0.03), vc + low_v + 0.01, 0.016, RED)
        pen.text("HOT", rgp.strip_u(name, C["sink"][1] + 0.04), vc + low_v + 0.01, 0.016, RED)
        if name == "left":
            u = rgp.strip_u(name, 0.06)
            # 아래 절반은 방열판(위 끝 v ≈ -0.018)이 덮는다 — 틀 · 글자는 그 위로
            pen.outline(0.16, 0.06, u, vc + 0.018, LINE)
            pen.text("PWR LINK", u, vc + 0.066, 0.016, INK)
            pen.bolt(u + 0.06, vc + 0.066, 0.03, RED)   # 틀 안은 연결구 판이 덮는다 — 글자 옆으로
        pen.text("NO PUSH", rgp.strip_u(name, -0.62), vc + 0.01, 0.016, INK)
    vc = S["top"][1]
    pen.text("COOLANT FILL", rgp.strip_u("top", -0.16), vc - 0.09, 0.016, BLUE)   # 주입구(x +0.09 → v -0.09) 앞
    for dv in (0.10, -0.10):
        pen.text("NO STEP", rgp.strip_u("top", 0.30), vc + dv, 0.028, INK, 1.2)
    # 아랫면 앞쪽(y 0.29 ~ 1.04)은 배 밑 흡입 덕트가 덮는다 — 표기는 그 뒤에
    vc = S["bottom"][1]
    u = rgp.strip_u("bottom", -0.24)
    pen.poly([(-0.09, 0.0), (-0.03, 0.04), (-0.03, 0.016), (0.03, 0.016), (0.03, -0.016), (-0.03, -0.016), (-0.03, -0.04)], u - 0.05, vc + 0.08, INK)
    pen.text("FWD", u + 0.07, vc + 0.08, 0.034, INK)
    pen.text("TLP-P", rgp.strip_u("bottom", -0.04), vc, 0.034, INK)
    pen.bolt(rgp.strip_u("bottom", 0.12), vc, 0.07, RED)
    pen.text("HV", rgp.strip_u("bottom", 0.12) + 0.055, vc, 0.028, RED)
    pen.text("DRAIN", rgp.strip_u("bottom", -0.17), vc - 0.045, 0.016, INK)


def seams(pen):
    """지금 포드(rgp.C)의 띠 이음선 · 리벳(render_page가 처음 포드에 그리는 것과 같다)."""
    for name, (_, vc, _, _) in rgp.STRIPS.items():
        half = rgp.strip_half(name)
        for y in rgp.C["seams"]:
            u = rgp.strip_u(name, y)
            pen.rect(0.004, half * 2, u, vc, LINE)
            k = int(half / rgp.RIVET_STEP)
            for i in range(-k, k + 1):
                pen.rect(0.007, 0.007, u + 0.018, vc + i * rgp.RIVET_STEP, LINE)
                pen.rect(0.007, 0.007, u - 0.018, vc + i * rgp.RIVET_STEP, LINE)


def make_atlas():
    """두 포드 텍스처 한 장(2048²): 바탕 도장 + 얼룩, 부품 면 패치, 두 포드의 표기."""
    import numpy as np
    n = rgp.TEX_W
    base = np.array([0.56, 0.585, 0.59], dtype=np.float32)
    img = np.tile(base[None, None, :], (n, n, 1))
    img *= 1 + ((rgp.noise(n, 30, 21) - 0.5) * 0.1)[:, :, None] + ((rgp.noise(n, 120, 23) - 0.5) * 0.04)[:, :, None]

    def patch(uv, col, r=0.1):
        x0, x1 = int((uv[0] - r) / ATLAS * n), int((uv[0] + r) / ATLAS * n)
        y0, y1 = int((uv[1] - r) / ATLAS * n), int((uv[1] + r) / ATLAS * n)
        img[y0:y1, x0:x1] = col
    patch(rgp.DARK, (0.03, 0.032, 0.036))
    patch(rgp.COPPER, (0.62, 0.36, 0.2), 0.14)
    patch(rgp.GLOW, (0.55, 0.85, 1.0))

    def draw_all(pen):
        draw_emitter(pen)          # 발사 포드 이음선은 render_page가 먼저 그렸다
        use(POWER, POWER_U)
        seams(pen)
        draw_power(pen)
    use(EMIT, EMIT_U)
    page = rgp.render_page(draw_all)
    alpha = page[..., 3:4] * 0.92
    img = img * (1 - alpha) + page[..., :3] * alpha
    out = np.ones((n, n, 4), dtype=np.float32)
    out[..., :3] = np.clip(img, 0, 1)
    im = bpy.data.images.new(ALBEDO, n, n, alpha=False)
    im.pixels.foreach_set(out.ravel())
    path = os.path.join(OUT, ALBEDO + ".png")
    im.filepath_raw = path
    im.file_format = 'PNG'
    im.save()
    return path


# ───────────── 미리보기 ─────────────

def preview(folder, emitter_objs, power_objs):
    """텍스처를 입혀 몇 각도로 찍는다(Workbench). 파일런 좌표(x 오른쪽 · y 기수 · z 위)를 바로 세운 빈 부모 아래에 둔다."""
    import mathutils
    os.makedirs(folder, exist_ok=True)
    scene = bpy.context.scene

    def tex_mat(name, png):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        nt = m.node_tree
        bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
        img = nt.nodes.new('ShaderNodeTexImage')
        img.image = bpy.data.images.load(png)
        nt.links.new(img.outputs['Color'], bsdf.inputs['Base Color'])
        return m

    def flat_mat(name, col):
        m = bpy.data.materials.new(name)
        m.diffuse_color = col + (1.0,)
        return m

    glow = flat_mat("glow", (0.55, 0.9, 1.0))
    glass = flat_mat("glass", (0.03, 0.08, 0.1))
    body = tex_mat("body", os.path.join(OUT, ALBEDO + ".png"))
    mats = {"ACO_TLP_Emitter": body, "ACO_TLP_Power": body}
    # 파일런 좌표 → 세계 좌표(to_blender의 역): 세계 = (-bx, bz, -by)
    M = mathutils.Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
    for objs, dx in ((emitter_objs, 0.75), (power_objs, -0.75)):
        root = bpy.data.objects.new("root", None)
        scene.collection.objects.link(root)
        root.matrix_world = mathutils.Matrix.Translation((dx, 0, 0)) @ M
        for o in objs:
            o.parent = root
            o.data.materials.clear()
            if o.name.endswith("_Lens"):
                o.data.materials.append(glass)
            elif "_Fire" in o.name or "_Bar" in o.name:
                o.data.materials.append(glow)
            else:
                o.data.materials.append(mats[o.name])
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'TEXTURE'
    scene.display.shading.show_cavity = True
    scene.display.shading.show_shadows = True
    scene.display.render_aa = '16'
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new("w")
    scene.world.color = (0.42, 0.45, 0.5)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens = 45
    shots = {
        "front_right": ((2.6, 3.6, 0.2), (0.0, 0.5, -0.7)),
        "side_out": ((4.2, 0.6, -0.55), (0.0, 0.55, -0.7)),
        "rear_low": ((-2.4, -3.2, -1.6), (0.0, 0.3, -0.7)),
        "turret_close": ((1.55, 2.95, -0.5), (0.75, 1.55, -0.83)),
        "power_close": ((-2.2, 2.6, -0.3), (-0.75, 0.9, -0.75)),
        "top": ((0.2, 0.6, 3.2), (0.0, 0.5, -0.7)),
    }
    for name, (pos, at) in shots.items():
        cam.location = pos
        d = mathutils.Vector(at) - mathutils.Vector(pos)
        cam.rotation_euler = d.to_track_quat('-Z', 'Y' if abs(d.normalized().z) > 0.9 else 'Z').to_euler()
        scene.render.filepath = os.path.join(folder, "tlp_" + name + ".png")
        bpy.ops.render.render(write_still=True)
        print("PREVIEW", scene.render.filepath)


def tris(objs):
    return sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)


if __name__ == "__main__":
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)

    make_atlas()
    use(EMIT, EMIT_U)
    body, lens, fire = build_emitter()
    emitter = [rgp.link(body), rgp.link(lens), rgp.link(fire)]
    print("EMITTER TRIS", tris(emitter))
    rgp.write_fbx(os.path.join(OUT, EMIT["name"] + ".fbx"), emitter)
    p, d = emitter_lens()
    print("LENS pos (%.4f, %.4f, %.4f)  dir (%.4f, %.4f, %.4f)" % (p + d))

    use(POWER, POWER_U)
    body, bars = build_power()
    power = [rgp.link(body)] + [rgp.link(b) for b in bars]
    print("POWER TRIS", tris(power))
    rgp.write_fbx(os.path.join(OUT, POWER["name"] + ".fbx"), power)

    if argv:
        preview(argv[0], emitter, power)
    print("DONE")
