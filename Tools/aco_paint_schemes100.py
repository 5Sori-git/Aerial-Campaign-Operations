# 도장 시안 표(6-367). 게임용 목록 Assets/ACO_Addon/Scripts/Core/ACO_PaintCatalog.cs도 여기서 만든다(끝에 더하기만).
# 무늬 20종 × 색 조합 5개. 셰이더(Assets/_PaintPreview/ACO_PaintPreview.shader)의 _Mode · _ColA~C · _PatScale 값만 바뀐다.
# 실행하면 같은 폴더에 aco_paint_schemes100.txt(한 줄 = id mode scale A B C, 색은 sRGB 0~1)를 쓴다 — Unity 미리보기가 읽는다.
# 줄 순서 = 미리보기 격자 순서(한 줄 10칸 = 무늬 2종 × 색 5개).
import os

C = {
    # 위장 3색
    "desert": [(0.80, 0.69, 0.50), (0.63, 0.49, 0.32), (0.40, 0.29, 0.19)],
    "jungle": [(0.40, 0.43, 0.28), (0.25, 0.30, 0.18), (0.50, 0.42, 0.28)],
    "snow": [(0.92, 0.93, 0.94), (0.68, 0.72, 0.76), (0.40, 0.47, 0.55)],
    "naval": [(0.55, 0.60, 0.66), (0.38, 0.44, 0.52), (0.26, 0.31, 0.38)],
    "night": [(0.16, 0.17, 0.20), (0.24, 0.26, 0.31), (0.08, 0.08, 0.10)],
}
CAMO = ["desert", "jungle", "snow", "naval", "night"]

WHITE = (0.88, 0.89, 0.90); BLACK = (0.07, 0.075, 0.08); GRAY = (0.56, 0.59, 0.62); DGRAY = (0.30, 0.32, 0.35)
RED = (0.72, 0.06, 0.06); CRIMSON = (0.55, 0.04, 0.06)
# 파랑(2026-11-26 사용자 "단색 파란색이 너무 쨍해 — 참고 사진 비행기 날개 정도의 군청색으로 전체적으로"): 예전 BLUE (0.04, 0.12, 0.42) · SKY (0.10, 0.30, 0.75)를
# 채도 낮은 군청 하나로. 어두운 몸(숯색) 위에서도 보이게 너무 어둡지 않게. 불꽃(파랑)의 그라데이션 색은 따로라 그대로
# → 같은 날 "너무 연해, 중간 정도" → 예전 BLUE와 첫 군청(0.25, 0.32, 0.52)의 중간
ULTRA = (0.15, 0.22, 0.47)
BLUE = ULTRA; SKY = ULTRA
NAVY = (0.06, 0.10, 0.28); YELLOW = (0.95, 0.78, 0.10); ORANGE = (0.92, 0.48, 0.10); GREEN = (0.10, 0.45, 0.18)
GOLD = (0.85, 0.66, 0.22); PURPLE = (0.40, 0.12, 0.55); CYAN = (0.10, 0.75, 0.85); SILVER = (0.80, 0.80, 0.82)
OLIVE = (0.33, 0.36, 0.22); SAND = (0.80, 0.69, 0.50); TEAL = (0.05, 0.35, 0.38); PINK = (0.85, 0.20, 0.60)
LGREEN = (0.45, 0.85, 0.45); BGRAY = (0.30, 0.40, 0.52)

rows = []


def add(pid, mode, a, b, c, scale=1.0):
    rows.append((pid, mode, scale, a, b, c))


def camo(prefix, mode):
    for k in CAMO:
        a, b, c = C[k]
        add(prefix + "_" + k, mode, a, b, c)


# 1 · 2 · 3줄: 위장(얼룩 · 스플린터 · 디지털 · 다즐 · 넓은 다즐 · 호랑이)
camo("blotch", 1)
camo("splinter", 2)
camo("digital", 4)
for k, (a, b, c) in [("classic", (WHITE, BLACK, BGRAY)), ("navyred", ((0.90, 0.90, 0.88), (0.05, 0.10, 0.30), (0.60, 0.08, 0.08))),
                     ("desert", ((0.85, 0.76, 0.58), (0.30, 0.22, 0.14), (0.50, 0.46, 0.30))), ("ice", ((0.80, 0.88, 0.95), (0.10, 0.20, 0.40), (0.95, 0.97, 1.0))),
                     ("hornet", (YELLOW, BLACK, (0.45, 0.45, 0.45)))]:
    add("dazzle_" + k, 10, a, b, c)
for k, (a, b, c) in [("classic", (WHITE, BLACK, BGRAY)), ("navyred", ((0.90, 0.90, 0.88), (0.05, 0.10, 0.30), (0.60, 0.08, 0.08))),
                     ("desert", ((0.85, 0.76, 0.58), (0.30, 0.22, 0.14), (0.50, 0.46, 0.30))), ("ice", ((0.80, 0.88, 0.95), (0.10, 0.20, 0.40), (0.95, 0.97, 1.0))),
                     ("hornet", (YELLOW, BLACK, (0.45, 0.45, 0.45)))]:
    add("dazzlewide_" + k, 15, a, b, c)
for k, b, c in [("orange", ORANGE, BLACK), ("yellow", YELLOW, BLACK), ("white", (0.92, 0.93, 0.94), BLACK), ("red", RED, BLACK), ("blue", SKY, (0.04, 0.08, 0.25))]:
    add("tiger_" + k, 7, GRAY, b, c)
# 4 · 5줄: 체크(꼬리 · 기수 / 전체 / 큰 체크), 투톤
for k, b, c in [("yellow", BLACK, YELLOW), ("white", BLACK, WHITE), ("red", RED, WHITE), ("blue", BLUE, WHITE), ("green", GREEN, WHITE)]:
    add("checktail_" + k, 8, GRAY, b, c)
for k, b in [("red", RED), ("black", BLACK), ("blue", BLUE), ("green", GREEN), ("orange", ORANGE)]:
    add("checkfull_" + k, 9, WHITE, b, b)
for k, a, b in [("navy", WHITE, NAVY), ("red", WHITE, RED), ("black", WHITE, BLACK), ("purple", WHITE, PURPLE), ("yellow", BLACK, YELLOW)]:
    add("checkbig_" + k, 11, a, b, b, 1.8)
for k, a, b in [("gray", DGRAY, (0.70, 0.73, 0.76)), ("navy", NAVY, (0.62, 0.72, 0.85)), ("olive", OLIVE, SAND), ("blackred", BLACK, RED), ("bluewhite", BGRAY, WHITE)]:
    add("twotone_" + k, 6, a, b, b)
# 6 · 7줄: 날개(왼쪽 · 오른쪽 · 양쪽 사선), 에이스
for side, mode in [("wingL", 12), ("wingR", 13)]:
    for k, b in [("red", RED), ("blue", BLUE), ("yellow", YELLOW), ("orange", ORANGE), ("green", GREEN)]:
        add(side + "_" + k, mode, GRAY, b, b)
for k, b in [("blue", BLUE), ("red", RED), ("yellow", YELLOW), ("orange", ORANGE), ("green", GREEN)]:
    add("wingdiag_" + k, 14, GRAY, b, b)
for k, a, b, c in [("crimson", CRIMSON, BLACK, GOLD), ("navy", NAVY, BLACK, GOLD), ("white", WHITE, RED, BLACK), ("gray", GRAY, BLACK, YELLOW), ("purple", PURPLE, BLACK, SILVER)]:
    add("ace_" + k, 5, a, b, c)
# 8줄: 야간 띠, 꼬리 · 날개 끝
for k, a, b in [("red", BLACK, RED), ("gold", BLACK, GOLD), ("cyan", BLACK, CYAN), ("orange", DGRAY, ORANGE), ("white", NAVY, WHITE)]:
    add("nightband_" + k, 3, a, b, b)
for k, a, b, c in [("red", GRAY, RED, WHITE), ("blue", GRAY, BLUE, WHITE), ("redgold", WHITE, RED, GOLD), ("yellow", GRAY, YELLOW, BLACK), ("green", BLACK, (0.20, 0.85, 0.30), WHITE)]:
    add("tips_" + k, 20, a, b, c)
# 9 · 10줄: 새 무늬(인베이전 스트라이프 · 번개 · 그라데이션 · 벌집)
# 인베이전 스트라이프(16): A 바탕, B 어두운 줄, C 밝은 줄 — 레이싱 줄을 대체(2026-11-25 사용자)
for k, a, b, c in [("gray", GRAY, BLACK, WHITE), ("olive", OLIVE, BLACK, WHITE), ("sand", SAND, BLACK, WHITE), ("navy", BGRAY, BLACK, WHITE), ("black", BLACK, RED, WHITE)]:
    add("invasion_" + k, 16, a, b, c)
for k, a, b in [("yellow", GRAY, YELLOW), ("cyan", BLACK, CYAN), ("gold", NAVY, GOLD), ("red", WHITE, RED), ("pink", DGRAY, PINK)]:
    add("bolt_" + k, 17, a, b, b)
for k, a, b, c in [("sunset", ORANGE, PURPLE, BLACK), ("ocean", CYAN, NAVY, WHITE), ("mono", WHITE, BLACK, GRAY), ("flame", YELLOW, RED, BLACK), ("aurora", LGREEN, TEAL, BLACK)]:
    add("grad_" + k, 18, a, b, c)
for k, a, b, c in [("gray", GRAY, BLACK, YELLOW), ("navy", NAVY, CYAN, WHITE), ("black", BLACK, GOLD, RED), ("white", WHITE, DGRAY, SKY), ("olive", OLIVE, BLACK, SAND)]:
    add("hex_" + k, 19, a, b, c)
# 11줄(추가 2026-11-25 사용자 사진에서 인베이전 뺀 것): 체크 끝(21) — A 바탕, B 얼룩, C 체크색(나머지 칸은 검정)
for k, a, b, c in [("heritage", (0.58, 0.54, 0.40), (0.24, 0.29, 0.18), ORANGE), ("gray", GRAY, DGRAY, RED),
                   ("desert", SAND, (0.50, 0.38, 0.24), YELLOW), ("navy", BGRAY, NAVY, WHITE), ("snow", WHITE, GRAY, SKY)]:
    add("checktip_" + k, 21, a, b, c)
# 11줄 오른쪽: 몸 단색 + 날개 끝 체크만(22) — A 몸, C 체크색
for k, a, c in [("gray", GRAY, RED), ("white", WHITE, BLUE), ("navy", NAVY, YELLOW), ("black", BLACK, ORANGE), ("dgray", DGRAY, WHITE)]:
    add("wingcheck_" + k, 22, a, a, c)

# 12 · 13줄(2026-11-25 사용자): 한쪽 날개 · 양쪽 사선 날개의 어두운 동체판 — A 짙은 숯색, 파랑은 어두운 바탕에서 보이게 밝은 파랑
CHAR = (0.12, 0.125, 0.14)
for side, mode in [("wingL", 12), ("wingR", 13), ("wingdiag", 14)]:
    for k, b in [("red", RED), ("blue", SKY), ("yellow", YELLOW), ("orange", ORANGE), ("green", (0.15, 0.60, 0.25))]:
        add(side + "_dark_" + k, mode, CHAR, b, b)

# 14줄(2026-11-25 사용자 참고 사진 "꼬리날개 투컬러 — 엠블럼 · 헐넘버 · 라운델 제외"): 꼬리 투톤(23) — A 몸, B 꼬리 앞 · 위, C 꼬리 뒤 · 아래(안쪽 면은 반대)
TAILWHITE = (0.90, 0.90, 0.88)
# 125번은 원래 "navy"(꼬리 아래 남색) — 2026-11-26 사용자 "125는 검정으로 바꿔줘" → 검정, "ID도 바꿔줘"로 tailtwo_black(가챠 공개 전이라 장착해 둔 사람 없음 — 잠금 파일도 같이 고침, 번호 125 그대로)
for k, a, b, c in [("black", GRAY, TAILWHITE, BLACK), ("red", GRAY, TAILWHITE, RED), ("yellow", GRAY, YELLOW, BLACK),
                   ("gold", DGRAY, GOLD, BLACK), ("olive", SAND, TAILWHITE, OLIVE)]:
    add("tailtwo_" + k, 23, a, b, c)

# 15줄(2026-11-25 사용자 참고 사진 "날개끝색이랑 위장무늬 섞은 것"): 위장 + 끝 색(24) — A 밝은 위장, B 어두운 위장(중간 = 둘 사이), C 주날개 · 수평꼬리 끝 · 수직 꼬리 꼭대기
CAMOGRAY = ((0.70, 0.72, 0.74), (0.48, 0.52, 0.57))
for k, (a, b), c in [("sand", CAMOGRAY, (0.74, 0.64, 0.36)), ("red", CAMOGRAY, RED), ("yellow", CAMOGRAY, YELLOW),
                     ("desert", (SAND, (0.55, 0.42, 0.27)), BLACK), ("orange", ((0.62, 0.68, 0.75), (0.34, 0.42, 0.53)), ORANGE)]:
    add("camotip_" + k, 24, a, b, c)

# 16줄(2026-11-25 사용자 참고 도면 · 사진 · 슈퍼호넷 그림): 다크 핀스트라이프(25) — A 거의 검정 몸, B 기수 끝, C 수직 꼬리 꼭대기 · 캐노피 아래 옆구리 사선 평행선 두 줄
DARKBODY = ((0.085, 0.085, 0.09), (0.05, 0.05, 0.055))
for k, (a, b), c in [("red", DARKBODY, RED), ("orange", DARKBODY, ORANGE), ("yellow", DARKBODY, YELLOW), ("blue", DARKBODY, SKY),
                     ("white", ((0.08, 0.10, 0.18), (0.05, 0.055, 0.07)), WHITE)]:
    add("darkline_" + k, 25, a, b, c)

# 17 · 18줄(2026-11-25 사용자 참고 그림 "평행선 사이 검은 띠와 별무늬, 검은 수직 꼬리날개에 끝단색" → "별이 아니라 쉐브론이네" → "두 버전 다 만들자"):
# 쉐브론 띠(26) · 별 띠(27) — A 밝은 회색 몸, B 검은 띠 속 · 수직 꼬리, C 띠 테두리 · 쉐브론 · 꼬리 꼭대기(별은 흰색 고정)
BANDBODY = ((0.70, 0.72, 0.74), (0.06, 0.06, 0.065))
for grp, mode in [("chevband", 26), ("starband", 27)]:
    for k, c in [("yellow", YELLOW), ("orange", ORANGE), ("red", RED), ("blue", SKY), ("gold", GOLD)]:
        add(grp + "_" + k, mode, BANDBODY[0], BANDBODY[1], c)

# 19 · 20줄(2026-11-25 사용자 참고 사진 "사선날개 도장에 꼬리날개도 이렇게" → "색칠 방향이 이쪽 · 수평꼬리날개도 · 수평꼬리 사선은 앞쪽 뿌리 → 뒤쪽 중간" → "이걸로 가자, 어두운 버전도"):
# 사선 날개 + 꼬리(28) — 날개는 사선 날개(14)와 같고, 수직 꼬리 앞전 뿌리 → 뒷전 45% 사선 위 · 수평 꼬리 사선 바깥을 B. 색은 사선 날개 · 사선 날개(다크)와 같다
for k, b in [("blue", BLUE), ("red", RED), ("yellow", YELLOW), ("orange", ORANGE), ("green", GREEN)]:
    add("wingdiagfin_" + k, 28, GRAY, b, b)
for k, b in [("red", RED), ("blue", SKY), ("yellow", YELLOW), ("orange", ORANGE), ("green", (0.15, 0.60, 0.25))]:
    add("wingdiagfin_dark_" + k, 29, CHAR, b, b)   # 다크는 무늬 29(사용자 "수평미익 도색을 빼고, 수직미익 전체를 도색")

# 21줄(2026-11-25 사용자 "40개 더 만들어서 200개 채우자" → 후보 중 "성조 꼬리 괜찮네" → "ㄱㄱ"): 성조 꼬리(30) — 수직 꼬리 별 칸(B) + 가로 줄(C · 흰), 수평 꼬리 · 주날개 끝 줄, 몸 A
for k, a, b, c in [("classic", GRAY, NAVY, RED), ("white", WHITE, NAVY, RED), ("blackgold", CHAR, BLACK, GOLD),
                   ("desert", (0.72, 0.62, 0.45), (0.32, 0.22, 0.13), (0.50, 0.36, 0.20)), ("navy", NAVY, BLACK, RED)]:
    add("starstripe_" + k, 30, a, b, c)

# 22줄(2026-11-25 새 그룹 1번 → 참고 사진 · 사용자 그림으로 여러 번 다듬음 → "ㄱㄱ"): 샤크마우스(31) — 레이돔 뒤 쐐기 입(턱 밑에서 반대편과 이어짐), 입술 B(빨강) · 입 안 C(검정) · 흰 이빨 · 노려보는 눈
SHARK_RED = (0.85, 0.05, 0.05); SHARK_IN = (0.03, 0.03, 0.035)
for k, a in [("gray", GRAY), ("desert", (0.72, 0.62, 0.45)), ("olive", OLIVE), ("navy", NAVY), ("black", CHAR)]:
    add("shark_" + k, 31, a, SHARK_RED, SHARK_IN)

# 23줄(2026-11-25 새 그룹 2번 → "너무 규칙적" → 참고 이미지(핫로드 불꽃) → "혀가 두 갈래로" → "빨간 테두리 뿌리 굵게 끝 가늘게" → "노즈에 테두리 안 보이게" → "이걸로 하자"):
# 불꽃(32) — 몸 A, 불꽃 끝 · 테두리 B, 뿌리 C
for k, a, b, c in [("red", CHAR, (0.90, 0.12, 0.03), (1.00, 0.80, 0.15)), ("blue", WHITE, (0.06, 0.20, 0.75), (0.30, 0.75, 1.00)),
                   ("purple", GRAY, (0.45, 0.10, 0.60), (0.95, 0.40, 0.75)), ("green", CHAR, (0.10, 0.55, 0.15), (0.60, 0.95, 0.20)),
                   ("navy", NAVY, (0.90, 0.12, 0.03), (1.00, 0.80, 0.15))]:
    add("flame_" + k, 32, a, b, c)

# 24줄(2026-11-25 새 그룹 3번 → "가로줄이 조금 앞으로" → "ㄱㄱ"): 카운터셰이딩 + 가짜 캐노피(33) — 위 A · 아래 B · 배의 가짜 캐노피 C
for k, a, b, c in [("gray", (0.36, 0.39, 0.43), (0.70, 0.72, 0.75), (0.10, 0.11, 0.13)),
                   ("desert", (0.60, 0.50, 0.35), (0.82, 0.76, 0.62), (0.10, 0.10, 0.11)),
                   ("navy", (0.10, 0.18, 0.35), (0.70, 0.75, 0.82), (0.07, 0.08, 0.10)),
                   ("snow", (0.74, 0.77, 0.81), (0.95, 0.95, 0.97), (0.22, 0.27, 0.34)),
                   ("night", (0.10, 0.10, 0.11), (0.33, 0.34, 0.36), (0.04, 0.04, 0.05))]:
    add("counter_" + k, 33, a, b, c)

# 25줄(2026-11-25 새 그룹 5번 → "ㄱㄱ"): 좌우 분할 · 할리퀸(34) — 오른쪽(+X) A · 왼쪽(−X) B · 등 · 배 가운데 띠 C
for k, a, b, c in [("red", WHITE, RED, BLACK), ("mono", WHITE, BLACK, RED), ("navy", YELLOW, NAVY, WHITE),
                   ("orange", GRAY, ORANGE, BLACK), ("green", CHAR, GREEN, WHITE)]:
    add("harlequin_" + k, 34, a, b, c)

# 26줄(2026-11-25 새 그룹 6번 → 가로 줄무늬 · 호랑이 같다 → "물결이랑은 거리가 멀다" → 약 6m 파장으로 출렁이게 → "ㄱㄱ"): 물결 위장(35) — 넓은 띠 3색 A · B · C
for k, a, b, c in [("bluewhite", (0.62, 0.75, 0.88), (0.32, 0.48, 0.72), (0.88, 0.90, 0.93)),
                   ("desert", (0.80, 0.69, 0.50), (0.55, 0.42, 0.28), (0.40, 0.36, 0.24)),
                   ("jungle", (0.33, 0.36, 0.22), (0.18, 0.25, 0.14), (0.50, 0.45, 0.32)),
                   ("gray", (0.56, 0.59, 0.62), (0.36, 0.39, 0.43), (0.72, 0.74, 0.77)),
                   ("ocean", (0.20, 0.45, 0.50), (0.08, 0.25, 0.32), (0.55, 0.72, 0.74))]:
    add("wave_" + k, 35, a, b, c)

# 27줄(2026-11-25 새 그룹 7번 다이아몬드 → "별로 안 예쁘다, 동체 안쪽 따라 선 그어 놓은 거" 참고 그림 → 직선 꺾임 · 패널선 조정 → "ㄱㄱ"): 윤곽선(36) — 몸 A, 선 · 끝 띠 B(C도 같은 색)
for k, a, b in [("orange", BLACK, (0.95, 0.45, 0.05)), ("yellow", CHAR, (0.95, 0.78, 0.10)), ("gold", NAVY, GOLD),
                ("red", (0.40, 0.43, 0.46), RED), ("cyan", BLACK, CYAN)]:
    add("trim_" + k, 36, a, b, b)

# 28줄(2026-11-25 새 그룹 8번 → 별 키움 → "별 안 잘리게" → "ㄱㄱ"): 스타더스트(37) — 몸 A, 별 B, 기수 C(= B)
for k, a, b in [("gold", NAVY, GOLD), ("white", BLACK, WHITE), ("purple", PURPLE, SILVER), ("red", RED, WHITE), ("cyan", TEAL, WHITE)]:
    add("stardust_" + k, 37, a, b, b)

assert len(rows) == 200, len(rows)
ids = [r[0] for r in rows]
assert len(set(ids)) == len(ids), "duplicate id"
# 보유 저장은 목록 번호 비트(ACO_PlayerProgress aco_paint_bits) — 이미 나간 번호가 바뀌면 남의 도장이 바뀐다.
# 잠금 파일(이미 있는 ID 순서)의 앞부분이 그대로인지 검사하고, 통과하면 새 ID를 잠금에 더한다. 빼고 싶으면 HIDDEN.
_lock = os.path.join(os.path.dirname(os.path.abspath(__file__)), "aco_paint_ids.lock")
if os.path.exists(_lock):
    with open(_lock, encoding="utf-8") as f:
        locked = [l.strip() for l in f if l.strip()]
    assert ids[:len(locked)] == locked, "paint order changed: existing ids must keep their order (append only, hide with HIDDEN)"
with open(_lock, "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(ids) + "\n")
here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, "aco_paint_schemes100.txt")
with open(out, "w", encoding="utf-8", newline="\n") as f:
    for pid, mode, scale, a, b, c in rows:
        f.write(" ".join([pid, str(mode), str(scale)] + ["%.3f" % v for col in (a, b, c) for v in col]) + "\n")
print("wrote", out, len(rows))

# 게임용 도장 목록(ACO_PaintCatalog.cs)도 같이 쓴다 — 번호(동기화 값) = 이 표의 순서.
# 규칙: 끝에 더하기만 한다. 순서를 바꾸거나 지우지 않는다(번호 · 저장 ID가 영구). 빼고 싶으면 HIDDEN에 넣는다.
HIDDEN = set()
# 가챠 등급(도장 ID → 1~3, 없으면 0 = 일반). 사용자가 나중에 고른다("특정 패턴의 특정 색상은 등급 좀 높게 — 이건 나중에 내가 골라 줄게").
# 2026-11-26 사용자가 고른 등급(번호 = 표 순서 — 생성 뒤 rows 번호로 ID를 찾는다). 0 일반 · 1 레어 · 2 레전드. 확률 · 교환 비용은 게임 쪽(상자 · 진행도).
# 2026-11-26 사용자 "오른쪽 날개 빨간색을 레전드로 해야 하는데 왼쪽으로 했네" → 50(wingL_red) 대신 55(wingR_red)
TIER_LEGEND = [55, 80, 125, 126, 130, 132, 135, 144, 149, 150, 158, 160, 169, 191, 192]
TIER_RARE = [15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 45, 46, 47, 48, 49, 81, 82, 83, 84, 90, 91, 92, 93, 94, 100, 101, 102, 103, 104, 136, 137, 138, 139, 140, 141, 142, 143, 145, 146, 147, 148, 165, 166, 167, 168, 175, 176, 177, 178, 179]
TIER = {}
for _i in TIER_RARE:
    TIER[rows[_i][0]] = 1
for _i in TIER_LEGEND:
    TIER[rows[_i][0]] = 2
# 화면 색 이름 바꾸기(ID → 색 키). ID는 저장 값이라 못 바꾸니 색을 바꾼 도장은 여기서 이름만 고친다.
COLOR_NAME = {}
cs = os.path.join(here, "..", "Assets", "ACO_Addon", "Scripts", "Core", "ACO_PaintCatalog.cs")
cs = os.path.normpath(cs)
header_path = os.path.join(here, "aco_paint_catalog_header.txt")
header = open(header_path, encoding="utf-8").read().rstrip("\n").split("\n")


def f3(v):
    return "%.3ff" % v


def col(c):
    return "new Color(%s, %s, %s, 1f)" % (f3(c[0]), f3(c[1]), f3(c[2]))


lines = []
lines += header
lines.append("")
lines.append("        private void Init()")
lines.append("        {")
lines.append("            if (_ready) { return; }")
lines.append("            _ready = true;")
lines.append("            _ids = new string[] { " + ", ".join('"%s"' % r[0] for r in rows) + " };")
lines.append("            _modes = new int[] { " + ", ".join(str(r[1]) for r in rows) + " };")
lines.append("            _scales = new float[] { " + ", ".join(f3(r[2]) for r in rows) + " };")
lines.append("            _hidden = new bool[] { " + ", ".join("true" if r[0] in HIDDEN else "false" for r in rows) + " };")
lines.append("            _tiers = new int[] { " + ", ".join(str(TIER.get(r[0], 0)) for r in rows) + " };")
# 무늬 그룹(화면 한 줄 = 그룹 하나 — ID 마지막 "_" 앞) · 색 키(마지막 "_" 뒤). 그룹 순서 = 표에 처음 나온 순서(나중에 더한 색도 그 그룹 줄에 들어간다)
group_keys = []
for r in rows:
    g = r[0].rsplit("_", 1)[0]
    if g not in group_keys:
        group_keys.append(g)
lines.append("            _groupKeys = new string[] { " + ", ".join('"%s"' % g for g in group_keys) + " };")
lines.append("            _groups = new int[] { " + ", ".join(str(group_keys.index(r[0].rsplit("_", 1)[0])) for r in rows) + " };")
lines.append("            _colorKeys = new string[] { " + ", ".join('"%s"' % COLOR_NAME.get(r[0], r[0].rsplit("_", 1)[1]) for r in rows) + " };")
for name, k in (("_colA", 3), ("_colB", 4), ("_colC", 5)):
    lines.append("            %s = new Color[]" % name)
    lines.append("            {")
    for r in rows:
        lines.append("                " + col(r[k]) + ",")
    lines.append("            };")
lines.append("        }")
lines.append("    }")
lines.append("}")
with open(cs, "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(lines) + "\n")
print("wrote", cs)
