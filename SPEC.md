# CubeGame — Technical Specification

## 1. Overview

CubeGame is a C#/.NET 9 desktop application that simulates 3×3, 4×4, and 5×5 Rubik's cubes and presents a "match the face" game. Startup always selects 3×3; left-side buttons select the other sizes. The primary implementation uses Avalonia for cross-platform support; a legacy Windows Forms prototype is also included but not wired into the solution.

## 2. Architecture

### 2.1 Solution Layout

```
CubeGame.sln
├── CubeGame.Avalonia/          # Active, cross-platform (Avalonia UI)
└── CubeGame.WinForms/          # Legacy, Windows-only, not in solution
```

### 2.2 Dependency Graph

```
MainWindow
  ├── CubeNxN          (Scene)     — N³-cubie grid model, sizes 3–5
  ├── CubeRenderer     (Render)    — 3D projection, view rotation, face sorting
  ├── GameState        (Game)      — Score, combo, accuracy, target
  ├── Input            (Game)      — Key state tracking
  ├── Overlay          (UI)        — HUD drawing & hit testing
  ├── SolveController  (AI)        — Move recording, undo queue, solve lifecycle
  ├── LblCubeSolver    (AI)        — Model-free C# reduction and seven-phase LBL
  ├── CubeSolvePanel   (AI)        — Solve modes, state code, inverse preview, solution and copy controls
  ├── ScramblePanel    (UI)        — Fixed count / inclusive random range, animated or Quick (instant) scramble, progress and cumulative records
  ├── CubeSizePanel / LayerControlPanel (UI) — Size selection and individual outer/inner slice controls
  ├── SolvingGuideWindow (UI)      — Bundled LBL / CFOP / reduction help with step navigation
  └── LayerTurnAnimation (Render)  — Single-layer turn animation
```

The direct-solution field and its Paste / Run / Clear buttons use native controls over the drawn panel. Solution copy writes to the OS clipboard and fills the field; state-code copy writes only to the clipboard. Paste uses Avalonia's asynchronous clipboard text API and does not queue a turn automatically.

### 2.3 Namespaces

| Namespace | Responsibility |
|---|---|
| `CubeGame.Avalonia` | Window lifecycle, keyboard dispatch, game loop (16 ms tick) |
| `CubeGame.Avalonia.Scene` | `CubeNxN` (N³ cubie array), compatible `Cube3x3` wrapper, `Cubie` (position + 6 sticker colors) |
| `CubeGame.Avalonia.Render` | `Camera` (dot-product perspective), `CubeRenderer` (view basis, projection, painter's sort), `LayerTurnAnimation` (smoothstep rotation), `ViewState` (serialization DTO) |
| `CubeGame.Avalonia.UI` | `Overlay`, size/layer/scramble panels, embedded document catalog, LBL / CFOP / reduction help window |
| `CubeGame.Avalonia.Game` | `GameState` (scoring, combo, accuracy), `Input` (boolean key states), `CubeMode` (enum), `CubeStateStore` (JSON persistence) |
| `CubeGame.Avalonia.AI` | `SolveController` (exclusive methods, committed history, inverse preview, prepared queue), `LocalCubeSolver`, `LblCubeSolver`, `LayerByLayerSolver`, `ReductionSolver`, verification, state codec, native `CubeSolvePanel` |
| `CubeGame.Avalonia.Math` | `Vector3` (custom 3D vector struct) |

## 3. Cube Model

### 3.1 Cubie

Each cubie stores:
- **Grid position** `(GX, GY, GZ)` in `{-1,0,1}` for 3×3, `{-3,-1,1,3}` for 4×4, or `{-2,-1,0,1,2}` for 5×5. Even sizes use odd coordinates to avoid floating-point layer identities.
- **Sticker colors** `Color[6]` indexed by `FaceDir` enum: `Right, Left, Up, Down, Front, Back`

Initial colors:
| Face  | Color |
|-------|-------|
| Right | Red   |
| Left  | Orange|
| Up    | White |
| Down  | Yellow|
| Front | Green |
| Back  | Blue  |

Interior (non-surface) faces are transparent.

### 3.2 Layer Rotation

`CubeNxN.RotateLayer(LayerAxis axis, int layer, bool clockwise)`:
1. Validates the layer coordinate and selects its N² cubies along the given axis.
2. Removes them from the grid.
3. Rotates each cubie's position by a 90° rotation matrix around the axis.
4. Rotates each cubie's stickers via `Cubie.RotateStickers()`.
5. Places cubies back into the grid at the new positions.

## 4. Rendering Pipeline

### 4.1 View Basis

`CubeRenderer` maintains three orthonormal basis vectors `(_viewX, _viewY, _viewZ)`.
Initial orientation: `RotateX(-0.35)` then `RotateY(0.55)`, producing an isometric-like view.

### 4.2 Projection

Per frame for all N³ cubies:
1. Compute 8 corner vertices of each cubie. Scale grid positions by `3/(N × LayerStep)` and cubie half-size by `0.45 × 3/N`, keeping the overall cube size stable.
2. Transform by view basis: `vertex · _viewX/Y/Z`.
3. If a `LayerTurnAnimation` is active, cubies on the turning layer have vertices additionally rotated by the animation's current angle.
4. Project through `Camera` via dot-product perspective.
5. For each of the 6 faces (2 triangles), test normal against camera direction — cull back faces.
6. Collect all remaining faces, sort by average depth (painter's algorithm back-to-front).
7. Draw each face as a rounded polygon.

### 4.3 Camera

`Camera` is positioned at `(0, 0, -6)` looking at `(0, 0, 0)` with a simple dot-product projection:
```
projected = screenCenter + (vertex.X / vertex.Z * focalLength, vertex.Y / vertex.Z * focalLength)
```
where `focalLength = screenHeight / tan(FOV/2)`.

### 4.4 Animation

`LayerTurnAnimation` interpolates progress from 0→1 using an ease-in-out smoothstep curve. Normal turns advance by `0.042` per tick, scrambling by `0.13`, and 4×4/5×5 solution playback by `0.22` to keep long reduction sequences practical:
```
EaseInOut(t) = t * t * (3 - 2 * t)
```
The `Angle` property returns `EaseInOut(progress) * π/2`.

### 4.5 Mouse view rotation

Right-button press in the central cube viewport captures the pointer. Pointer motion rotates the existing view basis by 0.008 radians per logical pixel (vertical pitch and horizontal yaw), without changing facelets, prepared solutions, or move history. Dragging stops idle auto-rotation. Release or capture loss ends the drag and saves the changed view. Right clicks on the drawn HUD do not invoke left-click actions.

## 5. Game Loop

### 5.1 Tick (16 ms interval)

```
1. Process keyboard input → camera rotation / layer turns
2. Apply idle auto-rotation if enabled and no arrow keys pressed
3. Advance active layer turn animation
4. If animation completes → commit RotateLayer to model
5. Dequeue next AI solver move if pending
6. InvalidateVisual() → triggers Render
```

### 5.2 Scoring

- **Match**: +100 base points
- **Combo bonus**: combo ≥ 3 → +20, combo ≥ 5 → +50
- **Miss**: combo resets to 0
- **Accuracy**: `correct / total × 100%`
- Target face is randomly chosen from `{Front, Right, Back, Left, Top, Bottom}` after each match.

### 5.3 Front Face Detection

`CubeRenderer.GetFrontFaceName()` determines the front-most cubie by scanning all N³ cubies and picking the one with the highest projected Z value (closest to camera). The face of that cubie whose normal is most aligned with the view direction is returned as the current front face.

## 6. AI Solver

### 6.1 Architecture

`SolveController` defaults to local AlphaCube small inference:

1. **Snapshot**: Capture an immutable N³-cubie copy and encode all six row-major faces (6N² stickers) with `CubeStateCodec`.
2. **Reduction and inference**: `LocalCubeSolver` starts `.ai-venv/bin/python ai/solve_cube.py`. JSON stdin carries size and facelets, and JSON stdout carries progress, phase boundaries, and the result. Sizes 4 and 5 first use `ai/reduction.py` to align centers and pair wings, with parity corrections. AlphaCube small then finishes the virtual 3×3. Size 3 goes directly to AlphaCube. The cached checkpoint is checksum-verified and runs on MPS or CPU.
3. **Verification**: Strictly parse the returned notation and simulate it on a separate C# copy. Reject invalid, unsolved, canceled, or stale results.
4. **Execution**: Queue verified quarter-turns and animate them through the existing game loop. Block manual layer turns while solving.
5. **Completion**: `NotifyComplete(cube)` checks actual six-face completion before showing success.

An optional history mode previews all recorded turns in inverse order without executing them. Playback starts separately and consumes each record only when its inverse animation commits. Repeated scrambles retain prior records (20 + 20 yields a 40-turn inverse sequence); stopping preserves the displayed full sequence and the remaining undo stack. Recording occurs after actual commits, including local/model and manual playback. Records cover the current session and are cleared by cube reset or size change. Restoration reports actual completion rather than assuming that restoring an earlier state solves the cube.

Local mode exposes three controls: **풀기** computes and independently verifies a solution, ending in `PipelineStep.Ready` without queuing automatic animation; **처리** checks the cube fingerprint and remaining solution, then begins execution; **중지** cancels computation or pauses playback. The prepared local context tracks committed turns, so processing after a stop resumes the remaining moves after the in-flight turn commits. A manual turn, new scramble, reset, or history preview discards the prepared local context. Full solution notation remains separate from remaining moves and status messages.

`SolveMethod.LocalModel / Lbl / History` are mutually exclusive. Changing methods cancels old computation and discards prepared moves while retaining committed history. LBL uses the same preparation, processing, stop/resume, fingerprint checks, and completion verification as AlphaCube. Its solve button does not depend on model setup state; the install/download box is shown only in local-model mode. The playback banner includes the current phase and sits below the help button between the left and right panels.

### Scramble controls and help

`ScrambleSettings` selects a fixed count or an inclusive random count from 1–1000, avoiding the previous random count when the range permits. The default fixed count is 20 and the default random range is 10–40. All valid layers and axes participate. A scramble cannot replace an in-flight manual turn. The shared Stop control can stop a scramble after the current turn commits. **Quick 섞기** (`ScrambleSettings.Quick`) applies the generated sequence immediately through `ScrambleSettings.ApplyInstantly`, recording each turn in the move history exactly like an animated scramble.

`SolvingGuideWindow` uses the embedded `docs/SOLVING_GUIDE.md` and 13 pre-rendered PNG diagrams. LBL and CFOP have separate tabs and step lists, with shared notation, comparison, and controls pages. A third tab explains 4×4/5×5 reduction and inner-layer notation. The help window does not depend on working-directory paths, Python, a Markdown package, or network access.

### 6.2 Model and runtime

AlphaCube 0.1.6 / small, PyTorch 2.15.0, NumPy 2.5.5. Install with `setup-local-ai.sh`. The model is downloaded once into `.ai-models/`; solving itself is offline. Beam widths are 1024 and, if needed, 4096, with depth and time limits. Model calculation can be canceled by terminating its worker. The original OpenRouter service is legacy code, unused by the local-model flow.

### 6.3 Reduction and notation

`ai/nxn_cube.py` implements facelet geometry independently from the C# cubie model. Pure three-cycle commutators and their conjugates solve 24-piece center and wing orbits. Conjugations are generated from legal slice moves at runtime; no external NxN table is downloaded. Equal-colored centers permit an even assignment. Wing identities use color pairs and geometric chirality. Five-by-five wing targets follow the central edge pieces and fixed centers. Odd wing permutations are corrected before three-cycle solving, and four-by-four virtual corner parity is corrected before neural inference.

Each phase carries its cumulative quarter-turn boundary. Playback reports the current phase after committed turns. Full replay must solve the original-sized Python cube, then independent C# verification must also pass. Solutions are constructive and can require hundreds of turns; they are not optimized for length.

`RubikNotation` accepts a size parameter. `2R` means the second slice from the right alone, `R2` means an outer half-turn, and `2R2` means an inner half-turn. `M/E/S` are available on odd sizes only. Wide turns and lowercase notation are rejected in direct input; internal parity macros are expanded to supported individual slices before being returned.

### 6.4 Model-free LBL

`LblCubeSolver` runs entirely in a background C# task with cancellation. It does not start Python, read model files, or use movement history. For sizes 4 and 5, `ReductionSolver` implements the same center/wing three-cycle approach as the Python reducer in C#. A sampled virtual 3×3 is then passed to `LayerByLayerSolver`. Virtual outer turns map to the original outer layers; virtual middle turns used for whole-cube orientation expand to every original inner layer. Cumulative phase boundaries count the resulting original-size quarter turns.

`LayerByLayerSolver` first puts white down and green in front. Its cross table tracks only four edge poses (190,080 reachable patterns, generated in memory). White corners use repeated `R U R' U'` triggers and middle edges use the guide's right/left insertion formulas. Last-layer pattern searches select `F R U R' U' F'`, Sune/Antisune, A-perm, and Ua/Ub from the guide. They track only the orientation or permutation pattern relevant to that phase. Every phase checks the already solved layers and its new goal. The returned seven phase boundaries identify white cross, white corners, middle edges, yellow cross, yellow face, corner positions, and edge positions.

Tests replay and check all seven boundaries for 360 random 3×3 states and 20 states each of 4×4 and 5×5. Additional cases cover parity, cancellation, a superseded LBL calculation, stop/resume, model-path isolation, and rejection of a single flipped edge. The 3×3 sample required 97–217 quarter turns, averaging about 167; shortest solutions are not promised.

## 7. Persistence

`CubeStateStore` saves/loads cube state via `System.Text.Json` under `Environment.SpecialFolder.LocalApplicationData` (`~/Library/Application Support/CubeGame/cube-state.json` on this Mac; typically `~/.local/share/CubeGame/cube-state.json` on Linux):
- All N³ cubie positions and sticker colors, with a validated size field
- View basis angles (9 floats in `ViewState`)
- Saved on every completed layer turn and on app close. Startup loads the legacy `cube-state.json` for default size 3. Sizes 4 and 5 use `cube-state-4.json` and `cube-state-5.json` and load on selection. Version 1 files without a size remain compatible with 3×3.

## 8. Build & Run Requirements

- .NET SDK 9.0
- Avalonia 12.0.3, Fluent theme, Inter fonts (restored via NuGet)

```bash
dotnet build CubeGame.sln
```

### macOS
```bash
./run-avalonia.sh
```

### Windows / Linux
```bash
dotnet run --project CubeGame.Avalonia
```

## 9. Controls Reference

| Input | Action |
|---|---|
| ← → ↑ ↓ | Rotate camera |
| Right-button drag in cube viewport | Rotate camera with pointer capture; release to stop |
| 3×3 / 4×4 / 5×5 buttons | Select size when idle; startup defaults to 3×3 |
| Layer buttons / 역방향 | Fixed-face individual outer/inner layer turns / inverse |
| U / I / O | Top / Middle / Bottom layer (Y-axis, resolved to screen-aligned axis) |
| J / K / L | Left / Center / Right layer (X-axis, resolved to screen-aligned axis) |
| Shift + layer key | Reverse rotation direction |
| T | Toggle auto-rotation |
| Space | Check front face match |
| 1 / NumPad1 | Standard cube display mode |
| 2 / NumPad2 | Current cube display mode (shows cubie coordinate) |
| R | Reset score / combo |
| H | Open LBL / CFOP / reduction help |
| Escape | Exit |
| Mouse click | All HUD buttons clickable |
