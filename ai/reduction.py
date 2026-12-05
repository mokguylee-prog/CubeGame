"""Constructive 4x4/5x5 reduction, independent of scramble/move history.

Pure three-cycle commutators solve center orbits and pair wing edges. Their
conjugates are generated from the cube geometry (4048 three-cycles per orbit),
not downloaded lookup tables. The reduced 3x3 is finished by AlphaCube.
"""
from __future__ import annotations

from collections import deque
from functools import lru_cache
import numpy as np

from nxn_cube import Cube, FACES, COLORS, NORMALS, geometry, inverse, rotate

OLL_PARITY = "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2"
PLL_PARITY = "2R2 U2 2R2 Uw2 2R2 Uw2"
WING_CYCLE = "2R U 2R' D 2R U' 2R' D'"
DIAGONAL_CENTER_CYCLE = "L' 2D' L 2U L' 2D L 2U'"
CROSS_CENTER_CYCLE = "L' 2D' L E' L' 2D L E"


def parity(p):
    return sum(p[i] > p[j] for i in range(len(p)) for j in range(i + 1, len(p))) % 2


def canonical(cycle):
    a = cycle.index(min(cycle))
    return cycle[a:] + cycle[:a]


class CycleLibrary:
    def __init__(self, size, group, base):
        self.g = geometry(size)
        self.positions = self.g.groups[group]
        self.index = {p: i for i, p in enumerate(self.positions)}
        self.base = self.g.parse(base)
        permutation = self.g.permutation(self.base)
        moved = np.flatnonzero(permutation != np.arange(len(permutation)))
        affected = {self.g.slots[int(i)][0] for i in moved}
        if len(affected) != 3 or not affected <= self.index.keys():
            raise RuntimeError("Reduction commutator does not have the expected support.")
        piece_perm = []
        for p in self.positions:
            sticker = self.g.pieces[p][0]
            piece_perm.append(self.index[self.g.slots[int(permutation[sticker])][0]])
        start = min(i for i, j in enumerate(piece_perm) if i != j)
        triple = canonical((start, piece_perm[start], piece_perm[piece_perm[start]]))
        if piece_perm[triple[2]] != triple[0]:
            raise RuntimeError("Reduction commutator is not a three-cycle.")
        # Conjugating a pure cycle by any legal move remains a pure cycle.
        action = []
        for axis, layer, cw in self.g.moves:
            action.append(tuple(self.index[rotate(p, axis, cw) if p[axis] == layer else p]
                                for p in self.positions))
        self.paths = {triple: ()}
        queue = deque([triple])
        while queue:
            triple = queue.popleft()
            path = self.paths[triple]
            for move_index, mapping in enumerate(action):
                nxt = canonical(tuple(mapping[i] for i in triple))
                if nxt not in self.paths:
                    self.paths[nxt] = path + (move_index,)
                    queue.append(nxt)
        m = len(self.positions)
        if len(self.paths) != m * (m - 1) * (m - 2) // 3:
            raise RuntimeError("Reduction cycles do not cover the entire piece orbit.")

    def word(self, cycle):
        setup = [self.g.moves[i] for i in self.paths[canonical(tuple(cycle))]]
        return inverse(setup) + self.base + setup


@lru_cache(maxsize=5)
def library(size, group):
    base = WING_CYCLE if group[0] == 2 else CROSS_CENTER_CYCLE if 0 in group[1] else DIAGONAL_CENTER_CYCLE
    return CycleLibrary(size, group, base)


def solve_even_permutation(cube, group, p):
    if parity(p):
        raise RuntimeError("An odd permutation reached the three-cycle reducer.")
    output = []
    if p == list(range(len(p))):
        return output
    cycles = library(cube.size, group)
    while any(i != j for i, j in enumerate(p)):
        start = next(i for i, j in enumerate(p) if i != j)
        cycle = [start]
        while p[cycle[-1]] != start:
            cycle.append(p[cycle[-1]])
        if len(cycle) >= 3:
            a, b, c = cycle[:3]
        else:
            a, b = cycle
            c = next(i for i, j in enumerate(p) if i != j and i not in (a, b))
        word = cycles.word((a, b, c))
        cube.apply(word)
        output.extend(word)
        p[a], p[b], p[c] = p[c], p[a], p[b]
    return output


def simplify(word):
    """Commute parallel slices and cancel/merge adjacent turns, preserving state."""
    blocks = []
    for axis, layer, cw in word:
        if not blocks or blocks[-1][0] != axis:
            blocks.append((axis, {}))
        counts = blocks[-1][1]
        counts[layer] = (counts.get(layer, 0) + (1 if cw else -1)) % 4
        if counts[layer] == 0:
            del counts[layer]
        if not counts:
            blocks.pop()
    result = []
    for axis, counts in blocks:
        for layer, count in sorted(counts.items()):
            result.extend([(axis, layer, count != 3)] * (2 if count == 2 else 1))
    return result


def center_scheme(cube):
    n = cube.size
    if n % 2 == 0:
        return dict(zip(FACES, COLORS))
    return {f: cube.state[indices[n * n // 2]] for f, indices in cube.g.face_indices.items()}


def centers_solved(cube, scheme):
    return all(cube.state[i] == scheme[FACES[i // (cube.size * cube.size)]]
               for pos, indices in cube.g.pieces.items() if len(indices) == 1 for i in indices)


def center_permutation(cube, group, scheme):
    positions = cube.g.groups[group]
    colors = [cube.state[cube.g.pieces[p][0]] for p in positions]
    targets = [scheme[FACES[cube.g.pieces[p][0] // (cube.size * cube.size)]] for p in positions]
    desired = [None] * len(positions)
    available = set(range(len(positions)))
    for i, (actual, target) in enumerate(zip(colors, targets)):
        if actual == target:
            desired[i] = i
            available.remove(i)
    for i, target in enumerate(targets):
        if desired[i] is None:
            match = next((j for j in available if colors[j] == target), None)
            if match is None:
                raise ValueError("Center colors cannot be reduced to the chosen color scheme.")
            desired[i] = match
            available.remove(match)
    if parity(desired):
        # Equal-colored centers are indistinguishable; choose an even assignment.
        a, b = [i for i, color in enumerate(targets) if color == targets[0]][:2]
        desired[a], desired[b] = desired[b], desired[a]
    target_index = {piece: i for i, piece in enumerate(desired)}
    return [target_index[i] for i in range(len(positions))]


def wing_key(pos, colors_and_normals):
    ordered = sorted(colors_and_normals)
    if len(ordered) != 2 or ordered[0][0] == ordered[1][0]:
        raise ValueError("Invalid wing edge colors.")
    a, b = ordered[0][1], ordered[1][1]
    cross = (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
    chirality = sum(x * y for x, y in zip(pos, cross))
    if chirality == 0:
        raise ValueError("A wing must have nonzero chirality.")
    return ordered[0][0], ordered[1][0], 1 if chirality > 0 else -1


def wing_permutation(cube, group, scheme):
    g = cube.g
    actual, target = [], []
    for pos in g.groups[group]:
        slots = g.pieces[pos]
        actual.append(wing_key(pos, [(cube.state[i], g.slots[i][1]) for i in slots]))
        if cube.size % 2:
            middle = tuple(v if abs(v) == g.radius else 0 for v in pos)
            colors = {g.slots[i][1]: cube.state[i] for i in g.pieces[middle]}
        else:
            colors = {normal: scheme[face] for face, normal in NORMALS.items()}
        target.append(wing_key(pos, [(colors[g.slots[i][1]], g.slots[i][1]) for i in slots]))
    if len(set(actual)) != len(actual) or set(actual) != set(target):
        raise ValueError("Wing edge identities are invalid.")
    target_index = {key: i for i, key in enumerate(target)}
    return [target_index[key] for key in actual]


def virtual_faces(cube):
    n = cube.size
    selected = (0, n // 2, n - 1)
    return {f: "".join(cube.state[indices[r * n + c]] for r in selected for c in selected)
            for f, indices in cube.g.face_indices.items()}


def edges_paired(cube):
    n = cube.size
    for indices in cube.g.face_indices.values():
        groups = ([indices[c] for c in range(1, n - 1)],
                  [indices[(n - 1) * n + c] for c in range(1, n - 1)],
                  [indices[r * n] for r in range(1, n - 1)],
                  [indices[r * n + n - 1] for r in range(1, n - 1)])
        if any(len(set(cube.state[group])) != 1 for group in groups):
            return False
    return True


def corner_parity(cube, scheme):
    positions = [p for p, ii in cube.g.pieces.items() if len(ii) == 3]
    colors = {normal: scheme[face] for face, normal in NORMALS.items()}
    targets = [tuple(sorted(colors[cube.g.slots[i][1]] for i in cube.g.pieces[p])) for p in positions]
    target_index = {key: i for i, key in enumerate(targets)}
    return parity([target_index[tuple(sorted(cube.state[i] for i in cube.g.pieces[p]))] for p in positions])


def reduce(cube, progress=lambda **_: None):
    if cube.size not in (4, 5):
        raise ValueError("Reduction is for 4x4 and 5x5.")
    scheme = center_scheme(cube)
    if len(set(scheme.values())) != 6:
        raise ValueError("The fixed centers do not define six distinct colors.")
    moves, stages = [], []

    def append(label, word):
        word = simplify(word)
        moves.extend(word)
        if word:
            stages.append({"name": label, "end_turn": len(moves)})

    groups = [group for group in cube.g.groups if group[0] == 1 and len(cube.g.groups[group]) == 24]
    for i, group in enumerate(groups):
        label = f"센터 정렬 {i + 1}/{len(groups)}"
        progress(stage="centers", message=f"{cube.size}×{cube.size} {label}")
        append(label, solve_even_permutation(cube, group, center_permutation(cube, group, scheme)))
    if not centers_solved(cube, scheme):
        raise RuntimeError("Center reduction verification failed.")

    group = next(group for group in cube.g.groups if group[0] == 2 and group[1] != (0,))
    p = wing_permutation(cube, group, scheme)
    if parity(p):
        progress(stage="parity", message="모서리 패리티를 보정하는 중")
        word = cube.g.parse(OLL_PARITY)
        cube.apply(word)
        append("모서리 패리티 보정", word)
        if not centers_solved(cube, scheme):
            raise RuntimeError("Wing parity correction changed solved centers.")
        p = wing_permutation(cube, group, scheme)
    progress(stage="edges", message=f"{cube.size}×{cube.size} 모서리 {'짝' if cube.size == 4 else '세 조각'} 맞추는 중")
    append("모서리 짝 맞추기", solve_even_permutation(cube, group, p))
    if cube.size == 4 and corner_parity(cube, scheme):
        progress(stage="parity", message="4×4 PLL 패리티를 보정하는 중")
        word = cube.g.parse(PLL_PARITY)
        cube.apply(word)
        append("4×4 PLL 패리티 보정", word)
    if not centers_solved(cube, scheme) or not edges_paired(cube):
        raise RuntimeError("Reduced cube has unsolved centers or unpaired edges.")
    progress(stage="reduced", message=f"3×3 축소 검증 완료 · 축소 수순 {len(moves)}회")
    return moves, stages
