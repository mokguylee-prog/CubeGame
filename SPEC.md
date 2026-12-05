# CubeGame — Technical Specification

## 1. Overview

CubeGame is a C#/.NET 9 desktop application that simulates and solves 3×3, 4×4, and 5×5 Rubik's cubes. Startup always selects 3×3; left-side buttons select the other sizes. The primary implementation uses Avalonia for cross-platform support; a legacy Windows Forms prototype is also included but not wired into the solution.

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
  ├── GameState        (Game)      — Idle auto-rotation setting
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
| `CubeGame.Avalonia.Game` | `GameState` (idle auto-rotation), `Input` (boolean key states), `CubeStateStore` (JSON persistence) |
| `CubeGame.Avalonia.AI` | `SolveController` (exclusive methods, committed history, inverse preview, prepared queue), `LocalCubeSolver`, `LblCubeSolver`, `LayerByLayerSolver`, `ReductionSolver`, verification, state codec, native `CubeSolvePanel` |
| `CubeGame.Avalonia.Math` | `Vector3` (custom 3D vector struct) |

## 3. Cube Model

### 3.1 Cubie

Each cubie stores:
- **Grid position** `(GX, GY, GZ)` in `{-1,0,1}` for 3×3, `{-3,-1,1,3}` for 4×4, or `{-2,-1,0,1,2}` for 5×5. Even sizes use odd coordinates to avoid floating-point layer identities.
- **Sticker colors** `Color[6]` indexed by `FaceDir` enum: `Right, Left, Up, Down, Front, Back`

Internal coordinate-reference colors (used by the model/codec and Python agreement tests; GUI initialization/reset uses `CubeColorScheme.ResetForPlay` to legally reorient this reference to white U, orange F, green R):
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
The reference-view basis applies X −0.60, Y +0.47, then Z −0.19 radians. The front remains dominant; its top edge slopes down to the right and its left edge leans right toward the bottom. GUI model reset uses the physical holding reference: white U, yellow D, orange F, green R, blue L, red B, via a whole-cube negative Y quarter turn from the canonical model. The camera then reapplies the selected Reference/GreenFront/GreenRed view and notation, with 100% zoom and idle rotation off. A missing `ReferenceVersion` identifies legacy saves; if their centers match yellow U/red F/green R, loading applies a whole-cube X half turn and rotates confirmed inputs, preserving zoom. New saves record `ReferenceVersion = 1`, preventing repeated migration. Mixed or other center frames remain unchanged. LBL's orientation turns are included at the start of its displayed solution.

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

`Camera` is positioned at `(0, 0, -6)` looking at `(0, 0, 0)` with a dot-product perspective projection:
```
depth = Dot(world - Position, Forward)
scale = Min(width, height) * 0.1232 * Zoom
perspective = Distance(Position, Target) / depth
screenX = CenterX + Dot(world - Position, Right) * scale * perspective
screenY = CenterY - Dot(world - Position, Up) * scale * perspective
```

Camera up is `Cross(Forward, Right)`, so world +Y projects upward and face notation has the physical clockwise sense. `ViewState.ProjectionVersion = 1` identifies this convention. Older saved view bases reset to the new default while retaining zoom and all cube stickers. Screen-relative keyboard layer selection follows the corrected up direction; layer-button and solution notation are mapped through the selected holding frame to model U/D/F/B/R/L moves. Held keys are cleared on window deactivation or cube focus loss.

### 4.4 Animation

`LayerTurnAnimation` interpolates progress from 0→1 using an ease-in-out smoothstep curve. Normal turns advance by `0.042` per tick, scrambling by `0.13`, and 4×4/5×5 solution playback by `0.22` to keep long reduction sequences practical:
```
EaseInOut(t) = t * t * (3 - 2 * t)
```
The `Angle` property returns `EaseInOut(progress) * π/2`.

### 4.5 Mouse view rotation

Right-button press in the central cube viewport captures the pointer. Pointer motion rotates the existing view basis by 0.008 radians per logical pixel: pitch is `-deltaY` and yaw is `-deltaX`. Vertical drag direction is inverted at the user's request. Facelets, prepared solutions, and move history are unchanged. Dragging stops idle auto-rotation. Release or capture loss ends the drag and saves the changed view. Right clicks on the drawn HUD do not invoke left-click actions.

Mouse-wheel input in that viewport scales the projection by `1.12^deltaY`, clamped to 40–250%, without changing camera orientation or cube state. Native text panels retain their own scrolling. A footer shows the current percentage. Zoom is saved in `ViewState` per cube size, with writes delayed until 250 ms after the last wheel event. Older saves default to 100%; 큐브 초기화 resets zoom to 100%.

### 4.6 Hidden-face inspection

`FacePeekPanel` is a transparent full-window canvas. Three buttons expose only the faces hidden by the current view. For each opposing pair, `HiddenFaceTargets` chooses the outward normal farther from the camera. The hidden normal with the largest absolute screen Y uses the upper/lower slot; the other two sort by screen X into left/right slots. Thus model F/R/U visible maps left→L, right→B, below→D; model F/L/U visible maps left→B, right→R, below→D. Targets always retain actual model face IDs, including rear/bottom views; labels follow the selected notation frame. The unused vertical button and all visible-face buttons are hidden.

Opening records both the actual `PeekFace` and its screen `ExpandedSide`. Select a visible or edge-on adjacent face whose shared-edge midpoint projects farthest toward the requested screen side. With normals n (hidden) and a (adjacent), the hinge runs along cross(n,a) through extent×(n+a), where extent=1.5−0.15/N matches the cubie's outer surface. The 240 ms smoothstep rotates the hidden face outward 135° from closed, leaving it 45° beyond the adjoining plane. In the reset view, B hinges on the actual right/back edge. Body, flap outline, stickers and hinge endpoints use one camera projection and one uniform screen fit; never independently reposition/scale an auxiliary face. Buttons reserve space outside the combined bounds. Clicking a stale visible-face target is ignored. View rotation folds the face. Saved view basis, zoom and all cubies remain unchanged.

`CubeFaceLayout` defines row/column to actual cubie mapping for both `CubeStateCodec` and the unfolded view. Each sticker starts on its original physical surface and rotates about the hinge; D starts at its F-adjacent row. Body/flap stickers share depth-sorted painter order and reverse-order rounded-polygon picking. Hits retain the original `Cubie` and fixed `FaceDir`, so the existing color picker/constraint engine edit the correct sticker. Centers remain locked. Tests check every expanded sticker on sizes 3–5, zoom/window extremes, nonoverlapping controls, invariant shared-edge endpoints throughout animation in all view presets, the reset B/right-back hinge, rear/bottom views, native button toggling and independent LBL replay after editing.

`CubeNotationFrame.ToDisplay(FaceDir)` maps face labels independently of physical targets. `FacePeekPanel` content/accessibility labels, the unfolded-face caption, front-face text and HUD reference colors follow the selected notation frame. Toggling green-front notation renames model B→reference R and model L→reference B in the default GUI frame, retaining the actual button tags, hinge geometry and edited stickers.

For an almost exactly head-on view (hidden normal Z>0.98, adjacent normal |Z|<0.05), the opposite door's hinge would be occluded by the front face. Apply a temporary eased 0.4-radian inspection tilt around the projected hinge axis to body/flap projection together. The saved view basis and notation frame remain unchanged; closing restores the original projection. Tests require every unfolded sticker to remain visible and editable in all three view presets, sizes and zoom extremes.

The same face button or Escape folds the face. Actual turns, reset, size changes, scrambling and solving fold it too. Controls are disabled during cube actions or an open picker. Opening stops idle rotation. Expansion is temporary UI state and is not persisted.

On selection of 4×4/5×5, `CubeColorScheme.AlignForPlay` searches the 24 proper whole-cube orientations of uniform center groups and applies the orientation with white U/orange F/green R. This also handles existing canonical-reference saves whose ReferenceVersion is already 1. Mixed centers and all sticker colors remain untouched; the viewing angle resets while the saved zoom is retained. 3×3 keeps its existing saved orientation.

### 4.7 Piece color editing

Left-clicking a visible sticker while idle uses the renderer's same projected, inset, rounded polygons in reverse painter order to identify the clicked cubie and face. Gaps and hidden faces are excluded. A yellow outline marks the target and `StickerColorPicker` displays six native color buttons beside the click, pausing idle rotation. The picker is a topmost child of the main layout and stays within the cube viewport. View keys and action panels are blocked while it is open. Escape, its close button, or a click outside closes the picker.

For 3×3, `CubeColorInput` retains only explicitly chosen non-center facelets as constraints. Choosing the displayed color confirms it without changing the cube. Choosing a new color for an already confirmed facelet replaces that constraint. All other confirmed facelets remain hard constraints. The picker distinguishes confirmed and automatically completed facelets and exposes per-facelet/all-input release actions, which preserve the current cube.

Each edit builds all eight corner and twelve edge identities from the six current center colors. A consistently handed cyclic ordering admits three proper corner orientations and two edge orientations at each destination, excluding reflected corners. Candidate assignments must satisfy every confirmed facelet. Two dynamic programs track `(used-piece bitmask, orientation sum, permutation parity)` separately for corners and edges. Each identity is used exactly once, corner twists sum to zero modulo three, edge flips sum to zero modulo two, and final corner/edge permutation parity must agree. The cost `64 × changed pieces + changed facelets` first minimizes changed pieces, then changed facelets (at most 48). Deterministic enumeration breaks equal-cost ties. Both orbits are fully planned before atomic application. Impossible edits leave both the cube and all existing input unchanged.

Unspecified facelets are one legal completion, not an assertion about an incompletely described physical cube. No physical reference profile, face-specific companion color, or saved-state replacement is used in this calculation. Tests reconstruct the user's five supplied faces by successive edits in three input orders and obtain the unique sixth face; additional scrambled targets use different center frames and middle-slice turns. Independent LBL replay verifies the resulting states. Invalid single edge flips, corner twists, reflected corners, duplicate colors and odd edge-only swaps are rejected.

Confirmed facelets follow each committed outer/middle turn, including quick scrambling and solver playback. Their coordinates, face directions and colors are persisted with the cube and checked against it on load. Cube reset clears them; view reset preserves them. Genuine color changes clear prepared solutions/history and refresh the state code. A same-color confirmation or constraint release preserves history and saves only the updated annotations.

4×4/5×5 retain generic `CubieColorEditor` same-kind legal three-cycle editing. The previous user-specific lower-layer and companion rules have been removed. Cycle libraries track 24 rigid poses and conjugate verified pure three-cycles with legal layer moves. They cover 3,024 oriented corner cycles, 3,520 central-edge cycles, or 4,048 wing cycles. The 5×5 central-edge base removes accompanying wing cycles. All centers stay fixed. These sizes do not use cumulative facelet constraints.

`CubeStateCodec.DecodeFaces` is a literal full-grid decoder for validation and tools: it checks six faces, dimensions, palette, color counts and distinct odd-size centers without repairing any input. Physical solvability is checked independently. The interactive color picker uses the constraint engine above rather than loading a predetermined decoded state.

## 5. Main Loop & Input

### 5.1 Tick (16 ms interval)

```
1. Process keyboard input → camera rotation / layer turns
2. Apply idle auto-rotation if enabled and no arrow keys pressed
3. Advance active layer turn animation
4. If animation completes → commit RotateLayer to model
5. Dequeue next AI solver move if pending
6. InvalidateVisual() → triggers Render
```

### 5.2 View Presets

The U/L/F clockwise reference overlay above the cube remains removed. Layer controls remain available.

The layer-control title renders only the active color name (녹색/주황) in bold with its exact palette color; surrounding text stays white.

`ViewPresetPanel` groups three native buttons inside a bordered panel titled **보기 변경**: Reference, GreenFront, and GreenRed. Left controls run from the cube-size selector to `ScramblePanel`, view presets, idle rotation/cube reset, and layer controls. Reference restores the existing default angle. GreenFront looks directly at the green center face with the white center above. GreenRed applies the default pitch/yaw/roll in that color frame, displaying green on the left, red on the right, and white above. `CubeRenderer.TrySetViewPreset` constructs the basis from current green/red/white center normals, checks a proper orthogonal frame, and changes only the renderer basis. Odd cubes use the fixed center; 4×4 requires uniform center groups. Unresolved center frames return false without partial view changes.

All presets close auxiliary faces/color picking, stop idle rotation, save the view and return focus to the cube. They preserve zoom, all cubies, confirmed input, prepared solutions and history, and are available during layer animation. The previous drawn view/dummy rectangles and their pointer hit tests are removed. Cube reset and idle rotation remain drawn HUD buttons. The old scoring/display-mode functionality and global Space/R/1/2 shortcuts remain removed.

### 5.3 Front Face Detection

`CubeRenderer.GetFrontFaceName()` transforms all six model-face normals and selects the face with the smallest view-space Z (most directly facing the camera). It maps that face through the selected `NotationFrame`, so the green-front preset displays Front even when green occupies model R.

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

Playback retains an immutable move array and committed cursor for model, LBL, manual, and history sequences. **Previous / Next** queue single-quarter-turn commands; they stop automatic playback after the current animation commits, then animate the requested inverse/forward turn. Completion retains the array for backward navigation. Every commit updates the cursor and state fingerprint. Ordinary backward navigation consumes the preceding forward history entry, while backward navigation through an inverse-history sequence restores that original entry. The full notation never changes during navigation. `TokenSpans` maps quarter-turn indices onto original character ranges, so both halves of `R2` highlight the same token. The read-only solution TextBox uses persistent bright yellow selection with black foreground, including while unfocused or paused, and moves its caret to keep the current token visible.

**View-linked notation reference:** `CubeNotationFrame` is an immutable signed orthogonal transform with reference X=red-center normal, Y=white-center normal, Z=negative green-center normal. A transformed axis sign changes both layer coordinate and turn direction. This conjugates all 3×3/4×4/5×5 outer/inner moves, including M/E/S and inverse half-turns, without changing verified internal playback. `CubeNotationReference.TryApplyViewPreset` applies camera and notation together: Reference selects identity (white U/orange F/green R), GreenFront and GreenRed select the current white U/green F/red R frame. There is no checkbox. HUD reference colors, layer title/actions, displayed/copied solutions, inverse conversion of direct input, state codes and face labels all follow that selection. In the default GUI frame, model F/R/B/L become reference L/F/R/B. Failed center-frame detection changes neither camera nor notation.

`SolveController.SolutionReferenceFrame` records the source holding frame before model/LBL/history/manual playback. An explicit view-preset selection may choose a fresh current-center frame even during playback; the verified model moves, cursor and history remain unchanged. Between selections, the chosen frame stays fixed through center-moving turns. Valid direct input is translated through the previous model frame to retain its physical meaning. The panel caches translated notation by raw source text, size and immutable frame; token spans rebuild only when these change, preserving quarter-turn highlights and inverse-half-turn direction. Frame validation rejects reflections and invalid axes. Tests compare physical results in all 24 proper holding frames, execute translated full LBL solutions for all three sizes, switch view references through center-moving playback and verify native view buttons and copied/highlighted notation without a checkbox.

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
- Version 3 adds explicitly confirmed 3×3 facelets. Legacy files load with no input constraints; stale/invalid annotations are discarded without discarding the cube.
- Optional `GreenNotationFrame` stores the enabled notation reference as nine signed integer basis entries, including its frozen axes after center-moving turns. Missing/invalid entries select the existing fixed reference without discarding cube data.
- Optional `ViewPreset` records Reference/GreenFront/GreenRed separately from the saved dragged camera. Startup restores that camera without automatic rotation. Cube reset and size switching reapply the selected preset through the same notation frame; mixed even centers retain the saved known frame. Legacy green-frame saves without a preset retain their saved camera and use GreenRed when restoring a preset.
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
| Left click on an edge/corner sticker | Edit that piece through a legal three-piece cycle; centers stay fixed |
| Right-button drag in cube viewport | Rotate camera with pointer capture; release to stop |
| Mouse wheel in cube viewport | Zoom in/out; current percentage shown below the cube |
| 3×3 / 4×4 / 5×5 buttons | Select size when idle; startup defaults to 3×3 |
| Layer buttons | Turns in the selected view reference; left click normally, right click or Shift+left click for the inverse; a right+left chord fires only once on right press |
| U / I / O | Top / Middle / Bottom layer (Y-axis, resolved to screen-aligned axis) |
| J / K / L | Left / Center / Right layer (X-axis, resolved to screen-aligned axis) |
| Shift + layer key | Reverse rotation direction |
| T | Toggle auto-rotation |
| 시점 초기화 | Restore the reference angle and orange F/green R notation; retain cube, zoom, playback cursor and history |
| 녹색 정면 | Green directly ahead/white above; select green F/red R notation automatically |
| 녹색 왼쪽 · 빨강 오른쪽 | Green left/red right/white above; select green F/red R notation automatically |
| H | Open LBL / CFOP / reduction help |
| Escape | Exit |
| Mouse click | Native view presets and active HUD controls respond |
