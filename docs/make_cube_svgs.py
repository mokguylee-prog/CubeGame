"""docs/SOLVING_GUIDE.md에 쓰는 LBL·CFOP 그림(SVG)을 만들고 공식을 검증합니다.

모든 상황 그림은 '맞춰진 큐브에 공식의 역순을 적용한 상태'입니다. 따라서 그림 아래의
공식을 그대로 실행하면 그림의 상태가 풀립니다. 각 공식이 이미 맞춘 층을 깨뜨리지 않는지도
assert로 확인합니다.

색 배치: 아래 흰색, 위 노란색, 앞 초록, 뒤 파랑, 오른쪽 주황, 왼쪽 빨강.
실행: python3 docs/make_cube_svgs.py   (표준 라이브러리만 사용)
"""
from __future__ import annotations

import itertools
from html import escape
from pathlib import Path

OUT = Path(__file__).resolve().parent / "img"

YELLOW, WHITE = "#FFD500", "#FFFFFF"
COLORS = {(0, 1, 0): YELLOW, (0, -1, 0): WHITE, (0, 0, 1): "#009B48",
          (0, 0, -1): "#0046AD", (1, 0, 0): "#FF5800", (-1, 0, 0): "#B71234"}
GRAY, BODY, INK, EDGE_ARROW = "#A3A9B1", "#1F2328", "#24292F", "#0B5CAD"
FONT = "system-ui, 'Apple SD Gothic Neo', 'Malgun Gothic', 'Noto Sans KR', sans-serif"
MONO = "ui-monospace, Menlo, Consolas, monospace"

# ---------------------------------------------------------------- 큐브 모델
# x: 오른쪽, y: 위, z: 앞. q는 +축에서 바라본 반시계 90° 횟수.
_ALL = lambda c: True
MOVES = {
    "R": (0, lambda c: c == 1, 3), "L": (0, lambda c: c == -1, 1), "M": (0, lambda c: c == 0, 1),
    "r": (0, lambda c: c >= 0, 3), "l": (0, lambda c: c <= 0, 1), "x": (0, _ALL, 3),
    "U": (1, lambda c: c == 1, 3), "D": (1, lambda c: c == -1, 1), "E": (1, lambda c: c == 0, 1),
    "u": (1, lambda c: c >= 0, 3), "d": (1, lambda c: c <= 0, 1), "y": (1, _ALL, 3),
    "F": (2, lambda c: c == 1, 3), "B": (2, lambda c: c == -1, 1), "S": (2, lambda c: c == 0, 3),
    "f": (2, lambda c: c >= 0, 3), "b": (2, lambda c: c <= 0, 1), "z": (2, _ALL, 3),
}


def rot(v, axis, q):
    x, y, z = v
    for _ in range(q % 4):
        if axis == 0:
            y, z = -z, y
        elif axis == 1:
            z, x = -x, z
        else:
            x, y = -y, x
    return (x, y, z)


def tokens(alg):
    return alg.replace("(", " ").replace(")", " ").split()


def parse(tok):
    base, suffix = tok[0], tok[1:]
    turns = {"": 1, "'": 3, "2": 2, "2'": 2}[suffix]
    return base, turns


def invert(alg):
    out = []
    for tok in reversed(tokens(alg)):
        base, turns = parse(tok)
        out.append(base + {1: "'", 3: "", 2: "2"}[turns])
    return " ".join(out)


class Cube:
    def __init__(self):
        self.st = []  # [pos, nrm, home_pos, home_nrm]
        for p in itertools.product((-1, 0, 1), repeat=3):
            for axis in range(3):
                if p[axis]:
                    n = tuple(p[axis] if i == axis else 0 for i in range(3))
                    self.st.append([p, n, p, n])

    def copy(self):
        c = Cube.__new__(Cube)
        c.st = [s[:] for s in self.st]
        return c

    def move(self, tok):
        base, turns = parse(tok)
        axis, layer, q = MOVES[base]
        for s in self.st:
            if layer(s[0][axis]):
                s[0] = rot(s[0], axis, q * turns)
                s[1] = rot(s[1], axis, q * turns)
        return self

    def do(self, alg):
        for tok in tokens(alg):
            self.move(tok)
        return self

    def home(self, cubie):
        return all(s[0] == s[2] and s[1] == s[3] for s in self.st if s[2] == cubie)

    def where(self, cubie):
        return next(s[0] for s in self.st if s[2] == cubie)

    def solved(self):
        return all(s[0] == s[2] and s[1] == s[3] for s in self.st)


def case_of(alg):
    """공식 alg로 풀리는 상태."""
    return Cube().do(invert(alg))


CUBIES = sorted({tuple(s[2]) for s in Cube().st})
CORNERS = [c for c in CUBIES if all(c)]
EDGES = [c for c in CUBIES if sum(map(abs, c)) == 2]
LL = [c for c in CUBIES if c[1] == 1 and sum(map(abs, c)) > 1]
F2L = [c for c in CUBIES if c[1] <= 0 and sum(map(abs, c)) > 1]
NAMES = {}
for c in CUBIES:
    NAMES[c] = "".join(ch for v, ch in zip((c[1], c[2], c[0]), ("UD", "FB", "RL")) if v
                       for ch in [ch[0] if v == 1 else ch[1]])


def require(cond, msg):
    if not cond:
        raise AssertionError(msg)


def check_ll(alg, keep_orientation=False):
    """F2L을 유지하는 마지막 층 공식인지 확인하고 상황 상태를 돌려줍니다."""
    c = Cube().do(alg)
    require(all(c.home(p) for p in F2L), f"F2L이 깨짐: {alg}")
    require(all(c.home(p) for p in CUBIES if sum(map(abs, p)) == 1), f"센터가 움직임: {alg}")
    if keep_orientation:
        require(all(s[1] == (0, 1, 0) for s in c.st if s[3] == (0, 1, 0)), f"방향이 바뀜: {alg}")
    return case_of(alg)


def eo(cube):
    """윗면에 노란색이 위를 보는 모서리 이름 집합."""
    return {NAMES[s[0]] for s in cube.st
            if s[3] == (0, 1, 0) and s[1] == (0, 1, 0) and sum(map(abs, s[0])) == 2}


def co_up(cube):
    return sum(1 for s in cube.st if s[3] == (0, 1, 0) and s[1] == (0, 1, 0) and all(s[0]))


# ---------------------------------------------------------------- 색 규칙
def full(s):
    return COLORS[s[3]]


def is_center(cubie):
    return sum(map(abs, cubie)) == 1


def yellow_only(s):
    return YELLOW if s[3] == (0, 1, 0) else GRAY


def yellow_edges_only(s):
    return YELLOW if s[3] == (0, 1, 0) and not all(s[2]) else GRAY


def lower_layers(s):
    return COLORS[s[3]] if s[2][1] <= 0 or is_center(s[2]) else GRAY


def bottom_layer(s):
    return COLORS[s[3]] if s[2][1] == -1 or is_center(s[2]) else GRAY


def cross_only(s):
    cross = s[2][1] == -1 and sum(map(abs, s[2])) == 2
    return COLORS[s[3]] if cross or is_center(s[2]) else GRAY


# ---------------------------------------------------------------- SVG 그리기
def dot(a, b):
    return sum(i * j for i, j in zip(a, b))


def arrow_line(x1, y1, x2, y2, both=False, color=INK, width=3, shorten=9, marker="ah"):
    dx, dy = x2 - x1, y2 - y1
    length = max((dx * dx + dy * dy) ** 0.5, 1e-6)
    ux, uy = dx / length, dy / length
    x1, y1 = x1 + ux * (shorten if both else 2), y1 + uy * (shorten if both else 2)
    x2, y2 = x2 - ux * shorten, y2 - uy * shorten
    start = f' marker-start="url(#{marker})"' if both else ""
    return (f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="#fff" '
            f'stroke-width="{width + 3}" stroke-linecap="round"/>'
            f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{color}" '
            f'stroke-width="{width}" stroke-linecap="round" marker-end="url(#{marker})"{start}/>')


VIEWS = {  # 바라보는 면, 그림의 오른쪽, 그림의 아래쪽
    "U": ((0, 1, 0), (1, 0, 0), (0, 0, 1)),
    "D": ((0, -1, 0), (1, 0, 0), (0, 0, -1)),
}


def top_view(cube, color=full, view="U", arrows=False, cell=34):
    n, r, d = VIEWS[view]
    strip, gap = 11, 5
    half = 1.5 * cell + gap + strip + 4
    w = h = 2 * half
    cx, cy = w / 2, h / 2
    parts = [f'<rect x="{cx - 1.5 * cell - 3:.1f}" y="{cy - 1.5 * cell - 3:.1f}" '
             f'width="{3 * cell + 6}" height="{3 * cell + 6}" rx="6" fill="{BODY}"/>']
    for s in cube.st:
        pos, nrm = s[0], s[1]
        if dot(pos, n) != 1:
            continue
        col, row = dot(pos, r), dot(pos, d)
        fill = color(s)
        if nrm == n:
            x, y = cx + col * cell - cell / 2 + 2, cy + row * cell - cell / 2 + 2
            parts.append(f'<rect x="{x:.1f}" y="{y:.1f}" width="{cell - 4}" height="{cell - 4}" '
                         f'rx="4" fill="{fill}"/>')
            continue
        sr, sd = dot(nrm, r), dot(nrm, d)
        off = 1.5 * cell + gap + strip / 2
        if sr:
            x, y = cx + sr * off - strip / 2, cy + row * cell - cell / 2 + 3
            ww, hh = strip, cell - 6
        else:
            x, y = cx + col * cell - cell / 2 + 3, cy + sd * off - strip / 2
            ww, hh = cell - 6, strip
        parts.append(f'<rect x="{x:.1f}" y="{y:.1f}" width="{ww}" height="{hh}" rx="3" '
                     f'fill="{fill}" stroke="{BODY}" stroke-width="1.5"/>')
    if arrows:
        drawn = set()
        moves = {}
        for p in LL:
            at = cube.where(p)
            if at != p:
                moves[at] = p
        for at, to in moves.items():
            if (to, at) in drawn:
                continue
            both = moves.get(to) == at
            drawn.add((at, to))
            x1, y1 = cx + dot(at, r) * cell, cy + dot(at, d) * cell
            x2, y2 = cx + dot(to, r) * cell, cy + dot(to, d) * cell
            if all(at):
                parts.append(arrow_line(x1, y1, x2, y2, both))
            else:
                parts.append(arrow_line(x1, y1, x2, y2, both, color=EDGE_ARROW, marker="ahb"))
    return "".join(parts), w, h


def iso_view(cube, color=full, move_arrows=None, s=30):
    def proj(p):
        return ((p[0] - p[2]) * 0.866 * s, ((p[0] + p[2]) * 0.5 - p[1]) * s)

    w, h = 5.4 * s, 6.2 * s
    ox, oy = w / 2, h / 2

    def poly(points, fill, extra=""):
        pts = " ".join(f"{ox + x:.1f},{oy + y:.1f}" for x, y in map(proj, points))
        return f'<polygon points="{pts}" fill="{fill}"{extra}/>'

    parts = []
    for n in ((0, 1, 0), (0, 0, 1), (1, 0, 0)):
        axis = n.index(next(v for v in n if v))
        t1, t2 = [tuple(1 if i == a else 0 for i in range(3)) for a in range(3) if a != axis]
        c = tuple(1.5 * v for v in n)
        corners = [tuple(c[i] + a * 1.52 * t1[i] + b * 1.52 * t2[i] for i in range(3))
                   for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        parts.append(poly(corners, BODY, f' stroke="{BODY}" stroke-width="2" stroke-linejoin="round"'))
    for st in cube.st:
        pos, n = st[0], st[1]
        if n not in ((0, 1, 0), (0, 0, 1), (1, 0, 0)):
            continue
        axis = n.index(next(v for v in n if v))
        t1, t2 = [tuple(1 if i == a else 0 for i in range(3)) for a in range(3) if a != axis]
        c = tuple(pos[i] + 0.5 * n[i] for i in range(3))
        corners = [tuple(c[i] + a * 0.43 * t1[i] + b * 0.43 * t2[i] for i in range(3))
                   for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        fill = color(st)
        extra = ""
        if fill.startswith("fade:"):
            fill, extra = fill[5:], ' fill-opacity="0.28"'
        parts.append(poly(corners, fill, extra))
    for (a, b) in move_arrows or ():
        (x1, y1), (x2, y2) = proj(a), proj(b)
        parts.append(arrow_line(ox + x1, oy + y1, ox + x2, oy + y2, shorten=0, width=4))
    return "".join(parts), w, h


def notation_arrows(move):
    axis, layer, q = MOVES[move]
    omega = tuple((1 if q == 1 else -1) if i == axis else 0 for i in range(3))
    result = []
    for n in ((0, 1, 0), (0, 0, 1), (1, 0, 0)):
        face_axis = n.index(1)
        if face_axis == axis:
            continue
        coord = [v for v in (-1, 0, 1) if layer(v)][0]
        p = [0, 0, 0]
        p[axis] = coord
        p[face_axis] = 1.5
        v = (omega[1] * p[2] - omega[2] * p[1], omega[2] * p[0] - omega[0] * p[2],
             omega[0] * p[1] - omega[1] * p[0])
        size = max(map(abs, v))
        v = tuple(i / size for i in v)
        result.append((tuple(p[i] - 1.05 * v[i] for i in range(3)),
                       tuple(p[i] + 1.05 * v[i] for i in range(3))))
    return result


def caption(lines, width):
    out, y = [], 0
    for kind, text in lines:
        if kind == "title":
            y += 20
            out.append(f'<text x="{width / 2:.1f}" y="{y}" text-anchor="middle" font-family="{FONT}" '
                       f'font-size="15" font-weight="700" fill="{INK}">{escape(text)}</text>')
        elif kind == "alg":
            y += 19
            out.append(f'<text x="{width / 2:.1f}" y="{y}" text-anchor="middle" font-family="{MONO}" '
                       f'font-size="13" font-weight="600" fill="#0B5CAD">{escape(text)}</text>')
        else:
            y += 17
            out.append(f'<text x="{width / 2:.1f}" y="{y}" text-anchor="middle" font-family="{FONT}" '
                       f'font-size="12" fill="#57606A">{escape(text)}</text>')
    return "".join(out), y + 6


def sheet(name, title, panels, cols=3, panel_w=250):
    """panels: (그림 (svg, w, h), 캡션 줄 목록)."""
    rows = [panels[i:i + cols] for i in range(0, len(panels), cols)]
    body, y = [], 58
    for row in rows:
        row_h = 0
        for i, ((art, w, h), lines) in enumerate(row):
            x = 16 + i * panel_w
            cap, cap_h = caption(lines, panel_w)
            body.append(f'<g transform="translate({x + (panel_w - w) / 2:.1f},{y})">{art}</g>'
                        f'<g transform="translate({x},{y + h})">{cap}</g>')
            row_h = max(row_h, h + cap_h)
        y += row_h + 14
    width = 32 + cols * panel_w if len(rows) > 1 else 32 + len(rows[0]) * panel_w
    height = y + 4
    svg = (f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
           f'viewBox="0 0 {width} {height}">'
           '<defs><marker id="ah" viewBox="0 0 10 10" refX="7" refY="5" markerWidth="4.2" '
           'markerHeight="4.2" orient="auto-start-reverse"><path d="M0,0 L10,5 L0,10 z" '
           f'fill="{INK}" stroke="#fff" stroke-width="1"/></marker>'
           '<marker id="ahb" viewBox="0 0 10 10" refX="7" refY="5" markerWidth="4.2" '
           'markerHeight="4.2" orient="auto-start-reverse"><path d="M0,0 L10,5 L0,10 z" '
           f'fill="{EDGE_ARROW}" stroke="#fff" stroke-width="1"/></marker></defs>'
           f'<rect width="{width}" height="{height}" rx="14" fill="#FFFFFF" stroke="#D0D7DE"/>'
           f'<text x="24" y="38" font-family="{FONT}" font-size="20" font-weight="800" '
           f'fill="{INK}">{escape(title)}</text>{"".join(body)}</svg>\n')
    (OUT / f"{name}.svg").write_text(svg, encoding="utf-8")
    print(f"  {name}.svg")


# ---------------------------------------------------------------- 탐색 도우미
FACE_TURNS = [f + s for f in "RLUDFB" for s in ("", "'", "2")]


def shortest(pred, max_depth=4):
    """pred(맞춘 큐브에 seq를 적용한 상태)가 참인 가장 짧은 seq."""
    for depth in range(1, max_depth + 1):
        for seq in itertools.product(FACE_TURNS, repeat=depth):
            if any(a[0] == b[0] for a, b in zip(seq, seq[1:])):
                continue
            if pred(Cube().do(" ".join(seq))):
                return " ".join(seq)
    raise AssertionError("찾지 못함")


def sticker(cube, home_pos, home_nrm):
    return next(s for s in cube.st if s[2] == home_pos and s[3] == home_nrm)


# ---------------------------------------------------------------- 그림 만들기
def main():
    OUT.mkdir(parents=True, exist_ok=True)
    require(Cube().do("R U R' U'" * 1 + " " + invert("R U R' U'")).solved(), "역순 오류")
    require(Cube().do(" ".join(["R U R' U'"] * 6)).solved(), "R U R' U' 6회는 원상태")
    print("SVG 생성:")

    # 0. 기호
    panels = []
    desc = {"R": "오른쪽 면", "L": "왼쪽 면", "U": "윗면", "D": "아랫면", "F": "앞면", "B": "뒷면"}
    for m in "RLUDFB":
        axis, layer, _ = MOVES[m]
        color = lambda s, a=axis, l=layer: full(s) if l(s[0][a]) else "fade:" + full(s)
        panels.append((iso_view(Cube(), color, notation_arrows(m), s=26),
                       [("title", m), ("note", f"{desc[m]}을 그 면 쪽에서 볼 때 시계 방향 90°")]))
    sheet("notation", "회전 기호: 그 면을 정면으로 볼 때 시계 방향", panels, cols=3, panel_w=220)

    # LBL 1. 흰색 십자
    df = (0, -1, 1)
    white_df = sticker(Cube(), df, (0, -1, 0))[3]
    others = [(1, -1, 0), (0, -1, -1), (-1, -1, 0)]
    flipped = shortest(lambda c: sticker(c, df, white_df)[0] == (0, 1, 1)
                       and sticker(c, df, white_df)[1] == (0, 0, 1)
                       and all(c.home(p) for p in others))
    fix = invert(flipped)
    require(Cube().do(flipped).do(fix).solved(), "십자 공식 검증")
    up = Cube().do("F2")
    require(sticker(up, df, white_df)[1] == (0, 1, 0), "F2 상황")
    sheet("lbl-1-cross", "LBL 1단계 · 흰색 십자 (아랫면에서 본 모습, 위쪽이 앞면)", [
        (top_view(Cube(), cross_only, "D"), [("title", "목표"), ("note", "흰 십자 + 옆면 색이 센터와 일치")]),
        (iso_view(up, cross_only), [("title", "흰색이 위를 볼 때"), ("alg", "F2"),
                                    ("note", "U로 옆면 색을 센터 위에 맞춘 뒤")]),
        (iso_view(case_of(fix), cross_only), [("title", "흰색이 앞을 볼 때"), ("alg", fix),
                                              ("note", "모서리를 앞 위(UF)에 두고")]),
    ], cols=3)

    # LBL 2. 흰색 코너
    sexy = "R U R' U'"
    dfr = (1, -1, 1)
    found = {}
    for k in range(1, 6):
        alg = " ".join([sexy] * k)
        c = case_of(alg)
        if c.where(dfr) != (1, 1, 1):
            continue
        require(all(c.home(p) for p in CUBIES if p[1] == -1 and p != dfr), f"1층이 깨짐: k={k}")
        white = sticker(c, dfr, (0, -1, 0))[1]
        found.setdefault(white, (k, c))
    require(len(found) == 3, f"코너 방향 3가지가 아님: {found.keys()}")
    face_name = {(0, 1, 0): "위", (0, 0, 1): "앞", (1, 0, 0): "오른쪽"}
    panels = []
    for white in ((1, 0, 0), (0, 0, 1), (0, 1, 0)):
        k, c = found[white]
        panels.append((iso_view(c, bottom_layer),
                       [("title", f"흰색이 {face_name[white]}을 볼 때"), ("alg", f"(R U R' U') × {k}"),
                        ("note", "코너를 들어갈 자리 바로 위(UFR)에")]))
    sheet("lbl-2-corners", "LBL 2단계 · 흰색 코너 (첫 층 완성)", panels, cols=3)
    lbl_corner_reps = {face_name[w]: v[0] for w, v in found.items()}

    # LBL 3. 두 번째 층
    panels = []
    fr, fl = (1, 0, 1), (-1, 0, 1)
    for title, alg, slot in (("오른쪽으로 넣기", "U R U' R' U' F' U F", fr),
                             ("왼쪽으로 넣기", "U' L' U L U F U' F'", fl)):
        c = case_of(alg)
        require(all(c.home(p) for p in F2L if p != slot), f"F2L 유지 실패: {alg}")
        require(c.where(slot) == (0, 1, 1), f"모서리가 UF에 없음: {alg}")
        panels.append((iso_view(c, lower_layers), [("title", title), ("alg", alg),
                                                   ("note", "앞면 색이 맞는 모서리를 UF에 두고")]))
    sheet("lbl-3-second-layer", "LBL 3단계 · 두 번째 층 모서리", panels, cols=2)

    # LBL 4. 노란 십자
    A = "F R U R' U' F'"
    check_ll(A)
    line, l_shape = {"UL", "UR"}, {"UB", "UL"}
    every = {"UF", "UR", "UB", "UL"}

    def find_state(target, steps):
        for js in itertools.product(range(4), repeat=steps - 1):
            seq = A + "".join(f" U{'' if j == 1 else ('2' if j == 2 else chr(39))} {A}" if j else f" {A}"
                              for j in js)
            c = case_of(seq)
            if eo(c) == target:
                return c, js
        raise AssertionError(target)

    c_line = case_of(A)
    require(eo(c_line) == line, f"가로줄 아님 {eo(c_line)}")
    c_l, js_l = find_state(l_shape, 2)
    after = c_l.copy().do(A)
    require(eo(after) in (line, {"UF", "UB"}), "L 다음 상태")
    c_dot, _ = find_state(set(), 3)
    require(eo(c_dot.copy().do(A)) != set(), "점 다음 상태")
    l_next = "가로줄" if eo(after) == line else "세로줄 → U로 가로줄"
    sheet("lbl-4-yellow-cross", "LBL 4단계 · 노란 십자 (모서리 방향만 봄)", [
        (top_view(c_dot, yellow_edges_only), [("title", "점"), ("alg", A), ("note", "실행 → L 모양")]),
        (top_view(c_l, yellow_edges_only), [("title", "L 모양 (왼쪽 뒤)"), ("alg", A), ("note", f"실행 → {l_next}")]),
        (top_view(c_line, yellow_edges_only), [("title", "가로줄"), ("alg", A), ("note", "실행 → 십자")]),
    ], cols=3)

    # LBL 5. 노란 면
    sune, anti = "R U R' U R U2 R'", "R U2 R' U' R U' R'"
    panels = []
    for title, alg in (("물고기(Sune)", sune), ("반대 물고기(Antisune)", anti)):
        c = check_ll(alg)
        require(eo(c) == every and co_up(c) == 1, f"물고기 아님: {alg}")
        panels.append((top_view(c, yellow_only), [("title", title), ("alg", alg),
                                                  ("note", "노란 코너 1개가 위를 봄")]))
    sheet("lbl-5-yellow-face", "LBL 5단계 · 노란 면", panels, cols=2)

    # LBL 6. 코너 위치
    a_perm = "R' F R' B2 R F' R' B2 R2"
    c = check_ll(a_perm, keep_orientation=True)  # 5단계의 노란 면을 유지
    moved = [p for p in LL if not c.home(p)]
    require(all(all(p) for p in moved) and len(moved) == 3, "코너 3개 순환 아님")
    back = [s[3] for s in c.st if s[1] == (0, 0, -1) and s[0][1] == 1 and all(s[0])]
    require(len(back) == 2 and back[0] == back[1], "뒤쪽 헤드라이트 아님")
    sheet("lbl-6-corner-position", "LBL 6단계 · 노란 코너 자리 맞추기", [
        (top_view(c, full, arrows=True),
         [("title", "코너 3개 순환 (A perm)"), ("alg", a_perm),
          ("note", "헤드라이트(뒤 두 코너의 옆 색 같음)를 뒤쪽에")]),
    ], cols=1, panel_w=330)

    # LBL 7 / PLL. 모서리 위치
    ua, ub = "R U' R U R U R U' R' U' R2", "R2 U R U R' U' R' U' R' U R'"
    h_perm, z_perm = "M2 U M2 U2 M2 U M2", "M' U M2 U M2 U M' U2 M2 U'"
    edge_panels = {}
    for name, alg in (("Ua", ua), ("Ub", ub), ("H", h_perm), ("Z", z_perm)):
        c = check_ll(alg, keep_orientation=True)
        require(all(c.home(p) for p in CORNERS), f"코너가 움직임: {name}")
        edge_panels[name] = (top_view(c, full, arrows=True), alg)
    sheet("lbl-7-edge-position", "LBL 7단계 · 노란 모서리 자리 맞추기", [
        (edge_panels["Ua"][0], [("title", "Ua (반시계 3순환)"), ("alg", ua), ("note", "다 맞은 면을 뒤쪽에")]),
        (edge_panels["Ub"][0], [("title", "Ub (시계 3순환)"), ("alg", ub), ("note", "다 맞은 면을 뒤쪽에")]),
    ], cols=2, panel_w=300)

    # CFOP 2. F2L
    panels = []
    facing = {(0, 1, 0): "위", (0, 0, 1): "앞", (1, 0, 0): "오른쪽"}
    for alg, corner_at, white, edge_at in (
            ("R U R'", "UFR", "오른쪽", "UB"), ("F' U' F", "UFR", "앞", "UL"),
            ("U R U' R'", "UFR", "앞", "UR"), ("U' F' U F", "UFR", "오른쪽", "UF"),
            ("R U2 R' U' R U R'", "UFR", "위", "UR"), ("R U' R' U R U' R'", "DFR", "앞", "UR")):
        c = case_of(alg)
        require(all(c.home(p) for p in F2L if p not in (fr, dfr)), f"F2L 유지 실패: {alg}")
        actual = (NAMES[c.where(dfr)], facing[sticker(c, dfr, (0, -1, 0))[1]], NAMES[c.where(fr)])
        require(actual == (corner_at, white, edge_at), f"F2L 설명 불일치 {alg}: {actual}")
        where = "코너 위층" if corner_at == "UFR" else "코너 슬롯 안"
        panels.append((iso_view(c, lower_layers), [("title", f"흰색 {white} · 모서리 {edge_at}"),
                                                   ("alg", alg), ("note", f"{where}(오른쪽 앞)")]))
    sheet("cfop-2-f2l", "CFOP 2단계 · F2L 기본 상황 (오른쪽 앞 슬롯)", panels, cols=3)

    # CFOP 3. OLL
    panels = []
    for title, alg, target in (("점", "F R U R' U' F' f R U R' U' f'", set()),
                               ("L 모양", "f R U R' U' f'", None), ("가로줄", A, line)):
        c = check_ll(alg)
        if target is not None:
            require(eo(c) == target, f"OLL 모서리 패턴 {title}: {eo(c)}")
        else:
            require(len(eo(c)) == 2 and eo(c) not in (line, {"UF", "UB"}), f"L 아님 {eo(c)}")
        panels.append((top_view(c, yellow_edges_only), [("title", title), ("alg", alg)]))
    sheet("cfop-3-oll-edges", "CFOP 3단계 · OLL ① 노란 십자", panels, cols=3, panel_w=290)

    panels = []
    for title, alg, up in (("Sune", sune, 1), ("Antisune", anti, 1),
                           ("H", "R U R' U R U' R' U R U2 R'", 0),
                           ("Pi", "R U2 R2 U' R2 U' R2 U2 R", 0),
                           ("헤드라이트(U)", "R2 D R' U2 R D' R' U2 R'", 2),
                           ("T", "r U R' U' r' F R F'", 2),
                           ("나비넥타이(L)", "F' r U R' U' r' F R", 2)):
        c = check_ll(alg)
        require(eo(c) == every and co_up(c) == up, f"OLL 코너 {title}: {co_up(c)}")
        panels.append((top_view(c, yellow_only), [("title", title), ("alg", alg)]))
    sheet("cfop-3-oll-corners", "CFOP 3단계 · OLL ② 노란 면 (7가지)", panels, cols=3, panel_w=290)

    # CFOP 4. PLL
    a_perm = "R' F R' B2 R F' R' B2 R2"
    y_perm = "F R U' R' U' R U R' F' R U R' U' R' F R F'"
    c_a = check_ll(a_perm, keep_orientation=True)
    require(all(c_a.home(p) for p in EDGES) and sum(not c_a.home(p) for p in CORNERS) == 3, "A perm")
    c_y = check_ll(y_perm, keep_orientation=True)
    require(sum(not c_y.home(p) for p in CORNERS) == 2 and sum(not c_y.home(p) for p in EDGES) == 2, "Y perm")
    sheet("cfop-4-pll-corners", "CFOP 4단계 · PLL ① 코너", [
        (top_view(c_a, full, arrows=True), [("title", "A perm · 이웃 코너"), ("alg", a_perm),
                                            ("note", "헤드라이트(같은 색 코너 두 개)를 뒤쪽에")]),
        (top_view(c_y, full, arrows=True), [("title", "Y perm · 대각선 코너"), ("alg", "F R U' R' U' R U R' F'"),
                                            ("alg", "R U R' U' R' F R F'"), ("note", "헤드라이트가 없을 때")]),
    ], cols=2, panel_w=380)
    sheet("cfop-4-pll-edges", "CFOP 4단계 · PLL ② 모서리", [
        (edge_panels["Ua"][0], [("title", "Ua"), ("alg", ua)]),
        (edge_panels["Ub"][0], [("title", "Ub"), ("alg", ub)]),
        (edge_panels["H"][0], [("title", "H"), ("alg", h_perm)]),
        (edge_panels["Z"][0], [("title", "Z"), ("alg", z_perm)]),
    ], cols=2, panel_w=330)

    print("검증 결과:")
    print(f"  십자 뒤집힌 모서리: {fix}")
    print(f"  흰 코너 반복 횟수: {lbl_corner_reps}")
    print(f"  L 모양 다음: {l_next}, L 탐색 U 조정 {js_l}")



if __name__ == "__main__":
    main()
