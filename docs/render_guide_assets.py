"""Render guide SVGs into the PNGs embedded by the desktop app.

Run with Python + CairoSVG (2.8.2). On macOS with Homebrew cairo:
  DYLD_FALLBACK_LIBRARY_PATH=/opt/homebrew/lib python docs/render_guide_assets.py
The running app does not require Python or CairoSVG for Help.
"""
from pathlib import Path
import platform
import re
import cairosvg


root = Path(__file__).resolve().parent.parent
output = root / "CubeGame.Avalonia" / "Assets" / "Guide"
output.mkdir(parents=True, exist_ok=True)
korean_font = "Apple SD Gothic Neo" if platform.system() == "Darwin" else "Noto Sans CJK KR"
mono_font = "Menlo" if platform.system() == "Darwin" else "DejaVu Sans Mono"
for source in sorted((root / "docs" / "img").glob("*.svg")):
    svg = re.sub(
        r'font-family="([^"]*)"',
        lambda match: f'font-family="{mono_font if "mono" in match[1] else korean_font}"',
        source.read_text(encoding="utf-8"),
    )
    cairosvg.svg2png(
        bytestring=svg.encode("utf-8"),
        write_to=str(output / (source.stem + ".png")),
        scale=2,
    )
    print(source.name)
