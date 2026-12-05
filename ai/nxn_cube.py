"""Small, history-independent facelet simulator shared by reduction and verification.

Coordinates and row-major face views match the C# application. A prefixed move
such as 2R turns only the second layer, whereas R2 is an outer half turn.
"""
from __future__ import annotations

from collections import defaultdict
from functools import lru_cache
import re
import numpy as np

FACES = "UDLRBF"
COLORS = "WYORBG"
NORMALS = {"U": (0, 1, 0), "D": (0, -1, 0), "L": (-1, 0, 0),
           "R": (1, 0, 0), "B": (0, 0, 1), "F": (0, 0, -1)}


def rotate(v, axis, clockwise=True):
    x, y, z = v
    if axis == 0:
        return (x, -z, y) if clockwise else (x, z, -y)
    if axis == 1:
        return (z, y, -x) if clockwise else (-z, y, x)
    return (-y, x, z) if clockwise else (y, -x, z)


def inverse(word):
    return [(axis, layer, not cw) for axis, layer, cw in reversed(word)]

@lru_cache(maxsize=3)
def geometry(size):
    return Geometry(size)


class Geometry:
    def __init__(self, size):
        if size not in (3, 4, 5):
            raise ValueError("Only 3x3, 4x4, and 5x5 cubes are supported.")
        self.size = size
        self.step = 2 if size % 2 == 0 else 1
        self.radius = size - 1 if size % 2 == 0 else size // 2
        self.coords = tuple(range(-self.radius, self.radius + 1, self.step))
        self.slots = []
        self.face_indices = {}
        r = self.radius
        for face in FACES:
            self.face_indices[face] = []
            for row in range(size):
                for col in range(size):
                    a, b = self.coords[col], self.coords[row]
                    pos = {"U": (a, r, -b), "D": (a, -r, b), "L": (-r, -b, -a),
                           "R": (r, -b, a), "B": (-a, -b, r), "F": (a, -b, -r)}[face]
                    self.face_indices[face].append(len(self.slots))
                    self.slots.append((pos, NORMALS[face]))
        self.index = {slot: i for i, slot in enumerate(self.slots)}
        pieces = defaultdict(list)
        for i, (pos, _) in enumerate(self.slots):
            pieces[pos].append(i)
        self.pieces = dict(pieces)
        self.groups = defaultdict(list)
        for pos, stickers in self.pieces.items():
            inside = tuple(sorted(abs(v) for v in pos if abs(v) != r))
            self.groups[(len(stickers), inside)].append(pos)
        self.moves = [(axis, layer, cw) for axis in range(3) for layer in self.coords for cw in (True, False)]
        self.permutations = {}
        for move in self.moves:
            axis, layer, cw = move
            perm = np.arange(len(self.slots))
            for i, (pos, normal) in enumerate(self.slots):
                if pos[axis] == layer:
                    perm[i] = self.index[(rotate(pos, axis, cw), rotate(normal, axis, cw))]
            self.permutations[move] = perm

    def permutation(self, word):
        perm = np.arange(len(self.slots))
        for move in word:
            perm = self.permutations[move][perm]
        return perm

    def parse(self, text):
        result = []
        for token in text.split():
            match = re.fullmatch(r"([1-5]?)([UDLRBFudlrbfMES])(w?)(2'?|')?", token)
            if not match:
                raise ValueError(f"Invalid move: {token}")
            depth, face, wide, suffix = match.groups()
            cw = face.upper() in "URB"
            axis = {"R": 0, "L": 0, "M": 0, "U": 1, "D": 1, "E": 1,
                    "F": 2, "B": 2, "S": 2}[face.upper()]
            if face in "MES":
                if self.size % 2 == 0:
                    raise ValueError("An even cube has no single middle slice.")
                layers = [0]
            else:
                sign = 1 if face.upper() in "URB" else -1
                count = int(depth) if depth else 2 if face.islower() or wide else 1
                if count > self.size:
                    raise ValueError("Move layer is outside the cube.")
                layers = [sign * (self.radius - i * self.step) for i in range(count)] if wide else [sign * (self.radius - (count - 1) * self.step)]
            if suffix and "'" in suffix:
                cw = not cw
            for layer in layers:
                result.extend([(axis, layer, cw)] * (2 if suffix and "2" in suffix else 1))
        return result

    def notation(self, word):
        result = []
        for axis, layer, cw in word:
            if layer == 0:
                face = "MES"[axis]
                normal_cw = False
                prefix = ""
            else:
                face = ("R" if layer > 0 else "L", "U" if layer > 0 else "D", "B" if layer > 0 else "F")[axis]
                normal_cw = face in "URB"
                depth = (self.radius - abs(layer)) // self.step + 1
                prefix = str(depth) if depth > 1 else ""
            result.append(prefix + face + ("" if cw == normal_cw else "'"))
        return " ".join(result)


class Cube:
    def __init__(self, size, faces=None):
        self.g = geometry(size)
        self.size = size
        if faces is None:
            self.state = np.asarray([color for color in COLORS for _ in range(size * size)])
        else:
            if set(faces) != set(FACES) or any(len(faces[f]) != size * size for f in FACES):
                raise ValueError("Each face must contain N x N stickers.")
            self.state = np.asarray(list("".join(faces[f] for f in FACES)))
            if any(np.count_nonzero(self.state == color) != size * size for color in COLORS):
                raise ValueError("The six color counts do not match the cube size.")

    def apply(self, word):
        if isinstance(word, str):
            word = self.g.parse(word)
        for move in word:
            new = np.empty_like(self.state)
            new[self.g.permutations[move]] = self.state
            self.state = new

    def faces(self):
        return {f: "".join(self.state[indices]) for f, indices in self.g.face_indices.items()}

    def solved(self):
        return all(len(set(self.state[indices])) == 1 for indices in self.g.face_indices.values())
