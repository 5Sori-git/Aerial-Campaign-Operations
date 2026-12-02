# 기체 도장 시안 렌더(6-367 — 가챠 아이디어용, 아직 게임에 넣지 않음).
# F/A-18E 모델(Pit-bool 유료 에셋 — 이 스크립트는 그 파일을 읽기만 한다)에 절차적 도장을 입혀 Blender로 렌더한다.
#  - 원래 텍스처의 밝기(패널 선 · 그을음)를 새 색에 곱해 세부를 살린다. 위장 무늬는 기체 표면(오브젝트 좌표) 기준이라 UV 조각 경계에서 끊기지 않는다.
#  - 결과(시안별 3방향 + 모음)는 프로젝트 루트 Screenshots/PaintSchemes(git 무시). 유료 텍스처 기반이라 올리지 않는다.
# 실행: blender --background --factory-startup --python Tools/aco_paint_schemes.py -- [시안 이름 ...]   (없으면 전부, lineup = 전부 한 장면에 줄 세워, bake [크기] = 바탕색 텍스처로 구워 Assets/_PaintPreview에)
# 시안: original desert arctic night digital ace twotone tiger checker checker_full dazzle dazzle_wide checker_black wing_red wing_red_r wing_blue
import bpy, math, os, sys
import numpy as np
from mathutils import Vector

_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FBX = os.path.join(_ROOT, "Assets/Pit-bool/FA-18/FBX/FA-18E.fbx")
TEX = os.path.join(_ROOT, "Assets/Pit-bool/FA-18/material/E") + os.sep
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Screenshots", "PaintSchemes") + os.sep   # 프로젝트 루트(git 무시)
os.makedirs(OUT, exist_ok=True)
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ONLY = set(args)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
sc = bpy.context.scene
for n in ("MainGear", "Nosegear"):
    if n in bpy.data.objects:
        bpy.data.objects[n].hide_render = True

# ── render settings
for eng in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT", "CYCLES"):
    try:
        sc.render.engine = eng
        break
    except Exception:
        pass
if sc.render.engine == "CYCLES":
    sc.cycles.samples = 48
sc.render.resolution_x = 960
sc.render.resolution_y = 540
sc.render.film_transparent = False
sc.view_settings.view_transform = "Standard"
world = bpy.data.worlds.new("W"); sc.world = world; world.use_nodes = True
bg = world.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.42, 0.55, 0.70, 1); bg.inputs[1].default_value = 0.9
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sc.collection.objects.link(sun)
sun.data.energy = 4.0; sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(-30))
fill = bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", "SUN")); sc.collection.objects.link(fill)
fill.data.energy = 1.2; fill.rotation_euler = (math.radians(-120), 0, math.radians(150))

cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50

def look(pos, target=(0, 0.3, 0.3), lens=50):
    cam.location = Vector(pos); cam.data.lens = lens
    if target is None:   # 바로 위에서 — 기체 길이(Y)가 가로, 기수 왼쪽
        cam.rotation_euler = (0.0, 0.0, math.radians(-90)); return
    d = Vector(target) - cam.location
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()

# ── shared textures
def img(name, non_color=False):
    im = bpy.data.images.load(TEX + name, check_existing=True)
    if non_color: im.colorspace_settings.name = "Non-Color"
    return im
IM_BASE = img("F-18.E_Base_color.png"); IM_MET = img("F-18.E_Metallic.png", True)
IM_AO = img("F-18.E_Mixed_AO.png", True); IM_NRM = img("F-18.E_Normal_DirectX.png", True)

body = bpy.data.materials["F-18.E"]
glass_mats = [m for m in bpy.data.materials if m.name.startswith("glass")]
for gm in glass_mats:
    gm.use_nodes = True
    p = gm.node_tree.nodes.get("Principled BSDF")
    if p:
        p.inputs["Base Color"].default_value = (0.05, 0.07, 0.09, 1)
        p.inputs["Roughness"].default_value = 0.05
        p.inputs["Metallic"].default_value = 0.6
cock = bpy.data.materials.get("cockpit.001")
if cock:
    cock.use_nodes = True
    p = cock.node_tree.nodes.get("Principled BSDF")
    if p: p.inputs["Base Color"].default_value = (0.08, 0.08, 0.09, 1)


class G:
    """small node graph helper"""
    def __init__(self, mat):
        mat.use_nodes = True
        self.nt = mat.node_tree; self.nt.nodes.clear()
        self.N = self.nt.nodes; self.L = self.nt.links
    def n(self, t, **kw):
        nd = self.N.new(t)
        for k, v in kw.items(): setattr(nd, k, v)
        return nd
    def link(self, a, b): self.L.new(a, b)
    def val(self, v):
        nd = self.n("ShaderNodeValue"); nd.outputs[0].default_value = v; return nd.outputs[0]
    def rgb(self, c):
        nd = self.n("ShaderNodeRGB"); nd.outputs[0].default_value = (*c, 1); return nd.outputs[0]
    def math(self, op, a, b=None, clamp=False):
        nd = self.n("ShaderNodeMath", operation=op, use_clamp=clamp)
        for i, x in enumerate((a, b)):
            if x is None: continue
            if isinstance(x, (int, float)): nd.inputs[i].default_value = x
            else: self.link(x, nd.inputs[i])
        return nd.outputs[0]
    def mix(self, fac, a, b, blend="MIX"):
        nd = self.n("ShaderNodeMix", data_type="RGBA", blend_type=blend)
        ins = [s for s in nd.inputs if s.enabled]
        for s, x in zip(ins, (fac, a, b)):
            if isinstance(x, (int, float)): s.default_value = x
            elif isinstance(x, tuple): s.default_value = (*x, 1)
            else: self.link(x, s)
        return [s for s in nd.outputs if s.enabled][0]
    def ramp_const(self, fac, stops):
        nd = self.n("ShaderNodeValToRGB"); cr = nd.color_ramp; cr.interpolation = "CONSTANT"
        while len(cr.elements) > 1: cr.elements.remove(cr.elements[-1])
        cr.elements[0].position = 0.0; cr.elements[0].color = (*stops[0][1], 1)
        for pos, col in stops[1:]:
            e = cr.elements.new(pos); e.color = (*col, 1)
        self.link(fac, nd.inputs[0]); return nd.outputs[0]
    def sep(self, vec):
        nd = self.n("ShaderNodeSeparateXYZ"); self.link(vec, nd.inputs[0]); return nd.outputs


def srgb(c):  # sRGB → linear
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)


def build(scheme, mat=None):
    g = G(mat if mat is not None else body)
    uv = g.n("ShaderNodeUVMap").outputs[0]
    def tex(im):
        t = g.n("ShaderNodeTexImage"); t.image = im; g.link(uv, t.inputs[0]); return t
    tb, tm, ta, tn = tex(IM_BASE), tex(IM_MET), tex(IM_AO), tex(IM_NRM)
    co = g.n("ShaderNodeTexCoord").outputs["Object"]
    X, Y, Z = g.sep(co)
    # 원래 패널 선 · 그을음(밝기 / 평균) — 새 색에 곱한다
    bw = g.n("ShaderNodeRGBToBW"); g.link(tb.outputs[0], bw.inputs[0])
    detail = g.math("MINIMUM", g.math("DIVIDE", bw.outputs[0], 0.42), 1.35)
    geo = g.n("ShaderNodeNewGeometry")
    nz = g.sep(geo.outputs["Normal"])[2]

    def masks():
        tail = g.math("MULTIPLY", g.math("MULTIPLY", g.math("GREATER_THAN", Z, 0.85), g.math("GREATER_THAN", Y, 3.0)),
                      g.math("GREATER_THAN", g.math("ABSOLUTE", X), 0.55))
        nose = g.math("LESS_THAN", Y, -7.2)
        tip = g.math("GREATER_THAN", g.math("ABSOLUTE", X), 4.9)
        return tail, nose, tip

    if scheme == "original":
        paint = tb.outputs[0]; use_detail = False
    else:
        use_detail = True
        S = {k: srgb(v) for k, v in {
            "sand": (0.80, 0.69, 0.50), "tan": (0.63, 0.49, 0.32), "brown": (0.40, 0.29, 0.19),
            "white": (0.92, 0.93, 0.94), "lgray": (0.68, 0.72, 0.76), "bgray": (0.40, 0.47, 0.55),
            "black": (0.07, 0.075, 0.08), "red": (0.72, 0.06, 0.06), "crimson": (0.55, 0.04, 0.06), "gold": (0.85, 0.66, 0.22),
            "n1": (0.26, 0.31, 0.38), "n2": (0.42, 0.47, 0.53), "n3": (0.62, 0.66, 0.70),
            "top": (0.34, 0.38, 0.42), "bot": (0.66, 0.69, 0.72),
            "orange": (0.92, 0.48, 0.10), "gray": (0.56, 0.59, 0.62),
            "yellow": (0.95, 0.78, 0.10), "blue": (0.04, 0.12, 0.42), "dwhite": (0.88, 0.89, 0.90), "dblue": (0.30, 0.40, 0.52),
        }.items()}
        tail, nose, tip = masks()
        if scheme == "desert":
            nz_ = g.n("ShaderNodeTexNoise"); g.link(co, nz_.inputs["Vector"]); nz_.inputs["Scale"].default_value = 0.28
            nz_.inputs["Detail"].default_value = 3.0; nz_.inputs["Roughness"].default_value = 0.55
            paint = g.ramp_const(nz_.outputs[0], [(0, S["sand"]), (0.47, S["tan"]), (0.58, S["brown"]), (0.66, S["sand"])])
        elif scheme == "arctic":
            sc_ = g.n("ShaderNodeMapping"); g.link(co, sc_.inputs[0]); sc_.inputs["Scale"].default_value = (1.6, 0.7, 1.2)
            vo = g.n("ShaderNodeTexVoronoi"); g.link(sc_.outputs[0], vo.inputs["Vector"]); vo.inputs["Scale"].default_value = 0.55
            vo.inputs["Randomness"].default_value = 1.0
            vbw = g.n("ShaderNodeRGBToBW"); g.link(vo.outputs["Color"], vbw.inputs[0])
            paint = g.ramp_const(vbw.outputs[0], [(0, S["white"]), (0.38, S["lgray"]), (0.68, S["bgray"])])
        elif scheme == "night":
            band = g.math("MULTIPLY", tip, g.math("LESS_THAN", g.math("ABSOLUTE", g.math("SUBTRACT", g.math("ABSOLUTE", X), 5.4)), 0.25))
            tailtop = g.math("MULTIPLY", tail, g.math("GREATER_THAN", Z, 2.0))
            red = g.math("MAXIMUM", band, tailtop)
            paint = g.mix(red, S["black"], S["red"])
        elif scheme == "digital":
            snap = g.n("ShaderNodeVectorMath", operation="SNAP"); g.link(co, snap.inputs[0]); snap.inputs[1].default_value = (0.32, 0.32, 0.32)
            nz_ = g.n("ShaderNodeTexNoise"); g.link(snap.outputs[0], nz_.inputs["Vector"]); nz_.inputs["Scale"].default_value = 0.45
            nz_.inputs["Detail"].default_value = 2.0
            paint = g.ramp_const(nz_.outputs[0], [(0, S["n3"]), (0.45, S["n2"]), (0.58, S["n1"])])
        elif scheme == "ace":
            dark = g.math("MAXIMUM", nose, g.math("MULTIPLY", tail, g.math("GREATER_THAN", Z, 1.9)))
            stripe = g.math("MULTIPLY", tail, g.math("LESS_THAN", g.math("ABSOLUTE", g.math("SUBTRACT", Z, 1.75)), 0.08))
            c = g.mix(dark, S["crimson"], S["black"])
            paint = g.mix(stripe, c, S["gold"])
        elif scheme == "twotone":
            f = g.math("SMOOTH_MIN", g.math("MAXIMUM", g.math("MULTIPLY", g.math("ADD", nz, 0.05), 6.0), 0.0), 1.0)
            paint = g.mix(f, S["bot"], S["top"])
        elif scheme == "tiger":
            n2 = g.n("ShaderNodeTexNoise"); g.link(co, n2.inputs["Vector"]); n2.inputs["Scale"].default_value = 0.6
            wav = g.math("SINE", g.math("ADD", g.math("MULTIPLY", g.math("ADD", Y, g.math("MULTIPLY", Z, 0.8)), 3.2), g.math("MULTIPLY", n2.outputs[0], 6.0)))
            stripes = g.math("GREATER_THAN", wav, 0.55)
            zone = g.math("MAXIMUM", tail, tip)
            c = g.mix(zone, S["gray"], S["orange"])
            paint = g.mix(g.math("MULTIPLY", zone, stripes), c, S["black"])
        elif scheme == "checker":
            # 부대 체크: 꼬리 · 기수만 검정/노랑 체크(꼬리는 옆면 — Y · Z, 기수는 위에서 — X · Y), 몸통은 기본 회색
            cs = 0.45
            t_par = g.math("MODULO", g.math("ADD", g.math("FLOOR", g.math("DIVIDE", Y, cs)), g.math("FLOOR", g.math("DIVIDE", Z, cs))), 2.0)
            n_par = g.math("MODULO", g.math("ADD", g.math("FLOOR", g.math("DIVIDE", X, 0.35)), g.math("FLOOR", g.math("DIVIDE", Y, 0.35))), 2.0)
            t_par = g.math("ABSOLUTE", t_par); n_par = g.math("ABSOLUTE", n_par)
            tailtop = g.math("MULTIPLY", tail, g.math("GREATER_THAN", Z, 1.35))
            nosechk = g.math("MULTIPLY", g.math("LESS_THAN", Y, -6.0), g.math("GREATER_THAN", Y, -7.6))
            c = g.mix(nose, S["gray"], S["black"])
            c = g.mix(tailtop, c, g.mix(t_par, S["black"], S["yellow"]))
            paint = g.mix(nosechk, c, g.mix(n_par, S["black"], S["yellow"]))
        elif scheme == "checker_full":
            # 기체 전체 큰 체크(빨강/흰색) — 표적기 · 레이스 느낌. 3D 체크(X · Y · Z 칸 합의 홀짝)라 어느 면에서도 이어진다
            cs = 1.1
            par = g.math("ABSOLUTE", g.math("MODULO", g.math("ADD", g.math("ADD", g.math("FLOOR", g.math("DIVIDE", X, cs)), g.math("FLOOR", g.math("DIVIDE", Y, cs))), g.math("FLOOR", g.math("DIVIDE", Z, cs))), 2.0))
            paint = g.mix(par, S["dwhite"], S["red"])
        elif scheme == "dazzle":
            # 다즐 위장: 큰 조각(보로노이)마다 방향 · 간격이 다른 굵은 줄무늬, 흑 · 백 · 청회색
            mp = g.n("ShaderNodeMapping"); g.link(co, mp.inputs[0]); mp.inputs["Scale"].default_value = (1.0, 0.7, 1.0)
            vo = g.n("ShaderNodeTexVoronoi"); g.link(mp.outputs[0], vo.inputs["Vector"]); vo.inputs["Scale"].default_value = 0.2
            vo.inputs["Randomness"].default_value = 1.0
            sc3 = g.n("ShaderNodeSeparateColor"); g.link(vo.outputs["Color"], sc3.inputs[0])
            ang = g.math("MULTIPLY", sc3.outputs[0], 3.14159)
            freq = g.math("ADD", g.math("MULTIPLY", sc3.outputs[1], 6.0), 8.0)
            proj = g.math("ADD", g.math("ADD", g.math("MULTIPLY", X, g.math("COSINE", ang)), g.math("MULTIPLY", Y, g.math("SINE", ang))), g.math("MULTIPLY", Z, 0.6))
            band = g.math("GREATER_THAN", g.math("SINE", g.math("MULTIPLY", proj, freq)), 0.0)
            alt = g.math("GREATER_THAN", sc3.outputs[2], 0.78)   # 일부 조각은 검정 대신 청회색
            dark = g.mix(alt, S["black"], S["dblue"])
            paint = g.mix(band, S["dwhite"], dark)
        elif scheme == "dazzle_wide":
            # 처음 다즐(넓은 띠 — 큰 각진 덩어리, 스플린터에 가깝다). "촘촘하게" 요청으로 dazzle을 고치며 덮어썼던 값을 따로 되살렸다(사용자 "둘다하자")
            mp = g.n("ShaderNodeMapping"); g.link(co, mp.inputs[0]); mp.inputs["Scale"].default_value = (1.0, 0.7, 1.0)
            vo = g.n("ShaderNodeTexVoronoi"); g.link(mp.outputs[0], vo.inputs["Vector"]); vo.inputs["Scale"].default_value = 0.22
            vo.inputs["Randomness"].default_value = 1.0
            sc3 = g.n("ShaderNodeSeparateColor"); g.link(vo.outputs["Color"], sc3.inputs[0])
            ang = g.math("MULTIPLY", sc3.outputs[0], 3.14159)
            freq = g.math("ADD", g.math("MULTIPLY", sc3.outputs[1], 2.2), 1.6)
            proj = g.math("ADD", g.math("ADD", g.math("MULTIPLY", X, g.math("COSINE", ang)), g.math("MULTIPLY", Y, g.math("SINE", ang))), g.math("MULTIPLY", Z, 0.6))
            band = g.math("GREATER_THAN", g.math("SINE", g.math("MULTIPLY", proj, freq)), 0.0)
            alt = g.math("GREATER_THAN", sc3.outputs[2], 0.62)   # 일부 조각은 검정 대신 청회색
            dark = g.mix(alt, S["black"], S["dblue"])
            paint = g.mix(band, S["dwhite"], dark)
        elif scheme == "checker_black":
            # 기체 전체 큰 검정/흰색 체크(checker_full과 같은 3D 칸)
            cs = 1.1
            par = g.math("ABSOLUTE", g.math("MODULO", g.math("ADD", g.math("ADD", g.math("FLOOR", g.math("DIVIDE", X, cs)), g.math("FLOOR", g.math("DIVIDE", Y, cs))), g.math("FLOOR", g.math("DIVIDE", Z, cs))), 2.0))
            paint = g.mix(par, S["dwhite"], S["black"])
        elif scheme == "wing_red":
            # 한쪽(왼쪽 — 조종사 기준, +X) 주날개만 빨강. 몸통 · 꼬리 · 수평 꼬리날개는 기본 회색
            wing = g.math("MULTIPLY", g.math("MULTIPLY", g.math("GREATER_THAN", X, 1.9), g.math("LESS_THAN", Z, 0.6)), g.math("LESS_THAN", Y, 5.2))
            paint = g.mix(wing, S["gray"], S["red"])
        elif scheme == "wing_blue":
            # 양쪽 주날개 바깥쪽을 사선으로 잘라 파랗게(사용자 스케치): 뒷전 가운데(|X| 4.2, Y 4.85) → 날개 뿌리 앞전(|X| 2.2, Y −0.77)을 잇는 선의
            # 바깥(날개 끝 · 앞) 쪽. 좌우 대칭
            ax = g.math("ABSOLUTE", X)
            wing = g.math("MULTIPLY", g.math("MULTIPLY", g.math("GREATER_THAN", ax, 1.9), g.math("LESS_THAN", Z, 0.6)), g.math("LESS_THAN", Y, 5.2))
            line_y = g.math("ADD", g.math("MULTIPLY", g.math("SUBTRACT", ax, 2.22), 2.8), -0.77)
            outer = g.math("LESS_THAN", Y, line_y)
            paint = g.mix(g.math("MULTIPLY", wing, outer), S["gray"], S["blue"])
        elif scheme == "wing_red_r":
            # wing_red의 반대쪽(오른쪽 — 조종사 기준, −X) 주날개만 빨강
            wing = g.math("MULTIPLY", g.math("MULTIPLY", g.math("LESS_THAN", X, -1.9), g.math("LESS_THAN", Z, 0.6)), g.math("LESS_THAN", Y, 5.2))
            paint = g.mix(wing, S["gray"], S["red"])
        else:
            raise ValueError(scheme)
    if use_detail:
        paint = g.mix(1.0, paint, detail, blend="MULTIPLY")
    global LAST_PAINT, LAST_G
    LAST_PAINT, LAST_G = paint, g
    ao = g.mix(0.65, paint, ta.outputs[0], blend="MULTIPLY")
    bsdf = g.n("ShaderNodeBsdfPrincipled")
    g.link(ao, bsdf.inputs["Base Color"])
    g.link(tm.outputs[0], bsdf.inputs["Metallic"])
    bsdf.inputs["Roughness"].default_value = 0.45
    # DirectX 노멀 → 초록 뒤집기
    sepc = g.n("ShaderNodeSeparateColor"); g.link(tn.outputs[0], sepc.inputs[0])
    inv = g.math("SUBTRACT", 1.0, sepc.outputs[1])
    comb = g.n("ShaderNodeCombineColor"); g.link(sepc.outputs[0], comb.inputs[0]); g.link(inv, comb.inputs[1]); g.link(sepc.outputs[2], comb.inputs[2])
    nm = g.n("ShaderNodeNormalMap"); g.link(comb.outputs[0], nm.inputs["Color"]); g.link(nm.outputs[0], bsdf.inputs["Normal"])
    out = g.n("ShaderNodeOutputMaterial"); g.link(bsdf.outputs[0], out.inputs[0])


SCHEMES = ["original", "desert", "arctic", "night", "digital", "ace", "twotone", "tiger", "checker", "checker_full", "dazzle", "dazzle_wide", "checker_black", "wing_red", "wing_red_r", "wing_blue"]
VIEWS = {"front": ((-15.0, -19.0, 8.5), (0, 0.3, 0.2), 60), "top": ((0.0, 0.0, 34.0), None, 50), "rear": ((13.0, 17.0, 6.0), (0, 0.8, 0.8), 60)}
LINEUP = "lineup" in ONLY
if LINEUP: ONLY.discard("lineup")
BAKE = "bake" in ONLY   # 도장을 바탕색 텍스처로 굽는다(Unity 미리보기용 — Assets/_PaintPreview, git 무시)
if BAKE: ONLY.discard("bake")
BAKE_SIZE = 2048
for a in list(ONLY):
    if a.isdigit(): BAKE_SIZE = int(a); ONLY.discard(a)
BAKE_DIR = os.path.join(_ROOT, "Assets", "_PaintPreview") + os.sep


def bake_all():
    os.makedirs(BAKE_DIR, exist_ok=True)
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 1
    sc.render.bake.margin = 8
    objs = [bpy.data.objects[n] for n in ("Main.E", "Canopy.E") if n in bpy.data.objects]
    for sname in SCHEMES:
        build(sname)
        g = LAST_G
        em = g.n("ShaderNodeEmission"); g.link(LAST_PAINT, em.inputs["Color"])
        out = [n for n in g.N if n.type == "OUTPUT_MATERIAL"][0]
        g.link(em.outputs[0], out.inputs["Surface"])
        im = bpy.data.images.new("paint_" + sname, BAKE_SIZE, BAKE_SIZE, alpha=False)
        tn = g.n("ShaderNodeTexImage"); tn.image = im
        g.nt.nodes.active = tn
        bpy.ops.object.select_all(action="DESELECT")
        for o in objs: o.select_set(True)
        bpy.context.view_layer.objects.active = objs[0]
        bpy.ops.object.bake(type="EMIT", use_clear=True)
        im.filepath_raw = BAKE_DIR + "paint_" + sname + ".png"; im.file_format = "PNG"; im.save()
        bpy.data.images.remove(im)
        print("BAKED", sname)

if ONLY: SCHEMES = [s for s in SCHEMES if s in ONLY or any(a.startswith("all") for a in ONLY)]


def lineup():
    """모든 시안을 한 장면에 줄 세워(5대씩 줄) 렌더 — 기체 앞 바닥에 이름."""
    parts = [bpy.data.objects[n] for n in ("Main.E", "Canopy.E", "cockpit.E", "Seat") if n in bpy.data.objects]
    for o in parts:   # 뼈대에서 떼어 낸다(모양은 그대로)
        mw = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = mw
        for m in list(o.modifiers):
            if m.type == "ARMATURE": o.modifiers.remove(m)
    for o in bpy.data.objects:
        if o.type == "ARMATURE": o.hide_render = True
    cols, dx, dy = 5, 16.0, 33.0
    base = {o.name: o.location.copy() for o in parts}
    names = list(SCHEMES)
    for i, sname in enumerate(names):
        r, c = divmod(i, cols)
        off = Vector(((c - (cols - 1) / 2) * dx, r * dy, 0.0))
        mat = body.copy(); mat.name = "paint_" + sname
        build(sname, mat)
        for o in parts:
            dup = o if i == 0 else o.copy()
            if i > 0: sc.collection.objects.link(dup)
            dup.location = base[o.name] + off
            for k, slot in enumerate(dup.material_slots):
                if slot.material and slot.material.name.startswith("F-18.E") or (slot.material and slot.material.name.startswith("paint_")):
                    slot.link = "OBJECT"; slot.material = mat
        cu = bpy.data.curves.new("lbl_" + sname, "FONT"); cu.body = sname.upper(); cu.size = 1.9; cu.align_x = "CENTER"
        tx = bpy.data.objects.new("lbl_" + sname, cu); sc.collection.objects.link(tx)
        tx.location = off + Vector((0.0, -12.0, -1.95))
        tm = bpy.data.materials.new("lbl"); tm.use_nodes = True
        tm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.02, 0.02, 0.02, 1); cu.materials.append(tm)
    # 바닥(활주로 회색)
    bpy.ops.mesh.primitive_plane_add(size=400, location=(0, 20, -2.0))
    gm = bpy.data.materials.new("ground"); gm.use_nodes = True
    gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.32, 0.34, 0.36, 1)
    gm.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.9
    bpy.context.active_object.data.materials.append(gm)
    sc.render.resolution_x = 1920; sc.render.resolution_y = 1080
    rows = (len(names) + cols - 1) // cols
    mid_y = (rows - 1) * dy / 2
    k = max(rows, 3) / 3.0   # 3줄 기준 구도 — 줄이 늘면 그만큼 멀리
    shots = {"lineup_front": ((-14.0 * k, mid_y - 6.0 - 79.0 * k, 62.0 * k), (0.0, mid_y - 6.0, -2.0), 30),
             "lineup_top": ((0.0, mid_y - 2.0, 190.0 * k), None, 40)}
    for nm, (pos, tgt, lens) in shots.items():
        if tgt is None:
            cam.location = Vector(pos); cam.data.lens = lens; cam.rotation_euler = (0.0, 0.0, 0.0)
        else:
            look(pos, tgt, lens)
        sc.render.filepath = OUT + nm + ".png"
        bpy.ops.render.render(write_still=True)
        print("RENDERED", nm)

for s in ([] if (LINEUP or BAKE) else SCHEMES):
    build(s)
    for vn, (pos, tgt, lens) in VIEWS.items():
        look(pos, tgt, lens)
        sc.render.filepath = OUT + f"{s}_{vn}.png"
        bpy.ops.render.render(write_still=True)
    print("RENDERED", s)

# ── contact sheets (one per view): 4 × 2, labels drawn by caller
def sheet(view):
    tiles = []
    for s in SCHEMES:
        p = OUT + f"{s}_{view}.png"
        if not os.path.exists(p): continue
        im = bpy.data.images.load(p); w, h = im.size
        a = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4)
        tiles.append(a); bpy.data.images.remove(im)
    if not tiles: return
    h, w = tiles[0].shape[:2]; cols = 4; rows = (len(tiles) + cols - 1) // cols
    big = np.ones((rows * h, cols * w, 4), dtype=np.float32)
    big[:] = tiles[0][0, 0]   # 빈 칸은 배경색(첫 사진 구석)
    for i, t in enumerate(tiles):
        r, c = divmod(i, cols)
        big[(rows - 1 - r) * h:(rows - r) * h, c * w:(c + 1) * w] = t
    out = bpy.data.images.new("sheet_" + view, cols * w, rows * h)
    out.pixels = big.ravel().tolist()
    out.filepath_raw = OUT + f"sheet_{view}.png"; out.file_format = "PNG"; out.save()
if BAKE:
    bake_all()
elif LINEUP:
    lineup()
elif not ONLY:   # 일부만 렌더하면 모음 사진은 그대로 둔다(덮어쓰면 다른 시안이 빠진다)
    for v in VIEWS: sheet(v)
print("DONE", sc.render.engine)
