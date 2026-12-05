"""One JSON request in, progress events and one verified AlphaCube result out.

Normal solving uses the cached checkpoint only and makes no HTTP/API requests.
Face input is row-major as seen looking directly at each of U, D, L, R, B, F.
"""

from __future__ import annotations

from collections import Counter
import contextlib
import hashlib
import json
from pathlib import Path
import sys
import time

ROOT = Path(__file__).resolve().parents[1]
FACE_ORDER = "UDLRBF"
COLORS = "WYORBG"
# AlphaCube uses columns from bottom to top, rather than row-major facelets.
TO_ALPHA_ORDER = (6, 3, 0, 7, 4, 1, 8, 5, 2)


def emit(event: str, **values) -> None:
    print(json.dumps({"event": event, **values}, ensure_ascii=False), file=sys.__stdout__, flush=True)


def to_stickers(faces: dict[str, str]) -> list[int]:
    if set(faces) != set(FACE_ORDER):
        raise ValueError("Six faces U, D, L, R, B, F are required.")
    for face, stickers in faces.items():
        if not isinstance(stickers, str) or len(stickers) != 9 or not set(stickers) <= set(COLORS):
            raise ValueError(f"Invalid stickers on face {face}.")
    if Counter("".join(faces.values())) != Counter({color: 9 for color in COLORS}):
        raise ValueError("Each of the six colors must have exactly nine stickers.")
    if len({faces[face][4] for face in FACE_ORDER}) != 6:
        raise ValueError("The six centers must have different colors.")
    return [COLORS.index(faces[face][index]) for face in FACE_ORDER for index in TO_ALPHA_ORDER]


def solve_three(request: dict) -> dict:
    started = time.monotonic()
    stickers = to_stickers(request["faces"])
    beam_width = request.get("beam_width", 1024)
    if type(beam_width) is not int or not 128 <= beam_width <= 8192:
        raise ValueError("Beam width must be an integer between 128 and 8192.")

    emit("progress", stage="loading", message="AlphaCube small 모델을 읽는 중")
    # All library output goes to stderr; stdout is reserved for the JSON protocol.
    with contextlib.redirect_stdout(sys.stderr):
        import numpy as np
        import torch
        import alphacube
        from alphacube.env import Cube3
        import alphacube.search as search

        torch.set_num_threads(min(4, torch.get_num_threads()))
        env = Cube3(allow_wide=False)
        env.state[:] = np.asarray(stickers, dtype=np.int64)
        env.reset_axes()
        env.validate()
        device = str(alphacube.device)
        if env.is_solved():
            return {"moves": "", "model": "AlphaCube small", "device": device,
                    "nodes": 0, "seconds": time.monotonic() - started, "already_solved": True}

        manifest = json.loads((ROOT / "ai" / "model-manifest.json").read_text())
        checkpoint = ROOT / ".ai-models" / manifest["filename"]
        if not checkpoint.is_file():
            raise RuntimeError("모델이 없습니다. 오른쪽 패널에서 모델을 다운로드하세요.")
        with checkpoint.open("rb") as source:
            if hashlib.file_digest(source, "sha256").hexdigest() != manifest["sha256"]:
                raise RuntimeError("모델 파일 검사 실패. 오른쪽 패널에서 모델을 다시 다운로드하세요.")
        alphacube.load("small", quantize_on_cpu=False, cache_dir=str(checkpoint.parent))

        # Search has a deadline as well as a depth/beam budget. Cancellation from
        # the desktop process terminates this worker and its accelerator resources.
        original_predict = search.predict
        deadline = time.monotonic() + 90

        def predict_with_deadline(*args, **kwargs):
            if time.monotonic() > deadline:
                raise TimeoutError("탐색 제한 시간(90초)을 넘었습니다. 다시 시도하세요.")
            return original_predict(*args, **kwargs)

        search.predict = predict_with_deadline
        try:
            result = None
            for width in dict.fromkeys((beam_width, min(8192, beam_width * 4))):
                emit("progress", stage="searching", message=f"{device.upper()}에서 풀이 탐색 중 · beam {width}")
                result = search.beam_search(env, alphacube.solver.model, beam_width=width, max_depth=40)
                if result and result.get("solutions"):
                    break
            if not result or not result.get("solutions"):
                raise RuntimeError("탐색 범위 안에서 풀이를 찾지 못했습니다. 큐브 상태는 변경하지 않았습니다.")
            moves = result["solutions"][0]
            check = Cube3(allow_wide=False)
            check.state[:] = env.state
            check.apply_scramble(moves)
            if not check.is_solved():
                raise RuntimeError("모델 수순의 자체 검증에 실패했습니다.")
            return {"moves": moves, "model": "AlphaCube small", "device": device,
                    "nodes": int(result["num_nodes"]), "seconds": time.monotonic() - started,
                    "already_solved": False}
        finally:
            search.predict = original_predict


def solve(request: dict) -> dict:
    size = request.get("size", {9: 3, 16: 4, 25: 5}.get(len(request.get("faces", {}).get("U", ""))))
    if size == 3:
        result = solve_three(request)
        from nxn_cube import geometry
        result["stages"] = [{"name": "AlphaCube 3×3", "end_turn": len(geometry(3).parse(result["moves"]))}]
        return result
    if size not in (4, 5):
        raise ValueError("지원하는 크기는 3×3, 4×4, 5×5입니다.")
    from nxn_cube import Cube
    from reduction import reduce, virtual_faces, simplify
    started = time.monotonic()
    cube = Cube(size, request["faces"])
    reduction_moves, stages = reduce(cube, lambda **values: emit("progress", **values))
    emit("progress", stage="reduced", message=f"{size}×{size}를 3×3 상태로 축소했습니다. AlphaCube로 마무리합니다.")
    result = solve_three({**request, "faces": virtual_faces(cube)})
    tail = simplify(cube.g.parse(result["moves"]))
    cube.apply(tail)
    all_moves = reduction_moves + tail
    if tail:
        stages.append({"name": "AlphaCube 3×3 마무리", "end_turn": len(all_moves)})
    if not cube.solved():
        raise RuntimeError("축소법 + AlphaCube 수순이 원래 크기의 큐브를 완성하지 못했습니다.")
    check = Cube(size, request["faces"])
    check.apply(all_moves)
    if not check.solved():
        raise RuntimeError("전체 N×N 수순의 독립 재생 검증에 실패했습니다.")
    return {**result, "moves": cube.g.notation(all_moves), "model": f"축소법 {size}×{size} + AlphaCube small",
            "seconds": time.monotonic() - started, "stages": stages,
            "already_solved": not all_moves, "reduction_turns": len(reduction_moves)}


def main() -> int:
    try:
        request = json.load(sys.stdin)
        result = solve(request)
        emit("result", **result)
        return 0
    except Exception as error:
        emit("error", message=str(error))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
