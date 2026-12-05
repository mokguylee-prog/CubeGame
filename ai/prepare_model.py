"""Download and check the published AlphaCube checkpoint once, before offline use.

The checkpoint is not stored in the repository (.ai-models/ is ignored by git).
Run without arguments from setup-local-ai.sh for readable output, or with --json
from the desktop app, which reads one JSON event per stdout line.
"""

from __future__ import annotations

import hashlib
import json
from pathlib import Path
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[1]


def prepare(on_progress=None, log=print) -> Path:
    manifest = json.loads((ROOT / "ai" / "model-manifest.json").read_text())
    directory = ROOT / ".ai-models"
    directory.mkdir(exist_ok=True)
    destination = directory / manifest["filename"]
    if destination.is_file():
        with destination.open("rb") as source:
            if hashlib.file_digest(source, "sha256").hexdigest() == manifest["sha256"]:
                log(f"Model ready: {destination}")
                return destination
    temporary = destination.with_suffix(".download")
    try:
        log(f"Downloading {manifest['name']} ({manifest['bytes']:,} bytes)")
        request = urllib.request.Request(manifest["url"], headers={"User-Agent": "CubeGame-local-solver"})
        with urllib.request.urlopen(request, timeout=60) as response, temporary.open("wb") as output:
            total = int(response.headers.get("Content-Length") or manifest["bytes"])
            done = 0
            while chunk := response.read(256 * 1024):
                output.write(chunk)
                done += len(chunk)
                if on_progress:
                    on_progress(done, total)
        with temporary.open("rb") as source:
            digest = hashlib.file_digest(source, "sha256").hexdigest()
        if temporary.stat().st_size != manifest["bytes"] or digest != manifest["sha256"]:
            raise RuntimeError("AlphaCube checkpoint checksum did not match the published asset.")
        temporary.replace(destination)
        log(f"Model verified: {destination}")
        return destination
    finally:
        temporary.unlink(missing_ok=True)


def main_json() -> int:
    def emit(event: str, **values) -> None:
        print(json.dumps({"event": event, **values}, ensure_ascii=False), flush=True)

    last = [-1]

    def on_progress(done: int, total: int) -> None:
        percent = done * 100 // max(total, 1)
        if percent != last[0]:
            last[0] = percent
            emit("progress", done=done, total=total)

    try:
        path = prepare(on_progress, log=lambda message: print(message, file=sys.stderr, flush=True))
        emit("ready", path=str(path))
        return 0
    except Exception as error:  # reported to the app as one readable line
        emit("error", message=f"{type(error).__name__}: {error}")
        return 1


if __name__ == "__main__":
    if "--json" in sys.argv[1:]:
        sys.exit(main_json())
    prepare()
