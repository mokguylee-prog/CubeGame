# Repository Guidelines

## Project Overview

CubeGame is a C#/.NET 9 desktop cube game prototype. The active app is the Avalonia project in `CubeGame.Avalonia`; `CubeGame.sln` includes that app and `CubeGame.Tests`. A WinForms prototype also exists in `CubeGame.WinForms`, but it is not wired into the solution.

The Avalonia app renders cubes manually with `DrawingContext`, handles keyboard input, and overlays cube controls and help. Rotate the view with arrow keys, turn individual layers, scramble or solve the cube, reset with **큐브 초기화**, open help with `H`, and exit with Escape. The old scoring game and Standard/Current display modes have been removed. Two view presets (**시점 초기화**, **녹색 정면**) share the first row. The camera-only **180° 반전** button occupies the full second row; green-left/red-right is removed from the UI. Auto rotation and cube reset belong to the same group.

## Important Paths

- `CubeGame.sln`: solution file for the Avalonia app and tests.
- `CubeGame.Avalonia/`: primary cross-platform desktop app.
- `CubeGame.Avalonia/MainWindow.cs`: window setup, timer loop, keyboard dispatch, render surface.
- `CubeGame.Avalonia/Game/`: input, auto-rotation, scrambling, and saved state.
- `CubeGame.Avalonia/Scene/`: cubie and 3×3/4×4/5×5 cube model.
- `CubeGame.Avalonia/Render/`: camera/projection and cube renderer.
- `CubeGame.Avalonia/UI/`: overlay drawing.
- `CubeGame.WinForms/`: older Windows-only prototype/reference implementation.
- `run-avalonia.sh`: macOS helper that builds the Avalonia project and launches the generated root `CubeGame.app`; logs are under `.run/`.

## Build And Run

Use .NET SDK 9.

```bash
dotnet build CubeGame.sln /property:GenerateFullPaths=true /consoleloggerparameters:NoSummary
```

On macOS, use:

```bash
./run-avalonia.sh
```

Run `dotnet test CubeGame.sln` for the app tests. The optional model tests require `./setup-local-ai.sh`; `--filter 'Category!=LocalModel'` runs without that model. Local `.vscode/` settings are not tracked.

## Current Known State

- This folder is the git repository for https://github.com/mokguylee-prog/CubeGame (`main`).
- `README.md` is the user guide. `SPEC.md` is the self-contained reconstruction contract: algorithms, coordinates, UI layout, persistence, worker protocols, pinned asset hashes, embedded guide text and acceptance criteria. Keep both in sync with code changes.
- The **해법 도움말 (H)** button is at the upper left, `(20,46)` with size `254×32`, between the default-direction caption and cube-size controls. Keep it out of the central playback area; retain H and the LBL/CFOP/reduction tooltip.
- `dotnet build CubeGame.sln` currently succeeds.
- The normal cube view displays its front face name. `ViewPresetPanel` groups two view buttons, the wide 180° flip, auto rotation and cube reset under **보기 변경**. Left controls are ordered cube-size selection, cube scrambling, view presets, idle rotation/cube reset, then layer controls. View buttons also select notation automatically: Reference uses white U/orange F/green R found from the current centers (`CubeNotationFrame.ReferenceFront`, Identity when centers are standard or undeterminable, persisted as `ReferenceNotationFrame`), so the white center is always on top after 시점 초기화; GreenFront uses current white U/green F/red R. GreenRed remains only for compatibility with earlier save data and geometry tests. Preserve the actual cube, zoom, confirmed input, verified moves/cursor and history. Stop idle rotation, close auxiliary faces, save the view/reference and focus the cube. Do not restore inert dummy buttons. Global Space/R/1/2 scoring and display-mode shortcuts remain removed.
- The cube uses the common color pairing: white/yellow, red/orange, and green/blue. GUI initialization/reset uses the user's physical holding reference: white U, orange F (visible left-hand face), green R, yellow D, blue L, red B. The lower-level `CubeNxN.Reset` retains its original solver/codec reference. ResetForPlay uses a legal whole-cube Y turn. Previous saves without ReferenceVersion and matching yellow U/red F/green R are reoriented with a whole-cube X half turn, including confirmed inputs, once on load; zoom is retained. Camera up is corrected to world +Y; do not reintroduce the old upside-down projection.
- The app models 3×3, 4×4, and 5×5 cubes (`Scene/CubeNxN`, `Cube3x3` is the 3×3 compatibility type). Every outer and inner layer turn updates cubie positions and sticker orientation.
- Solving: local AlphaCube (3×3, plus `ai/reduction.py` for 4×4/5×5), model-free C# LBL and CFOP, and move-history reversal. `TeachingCubeSolver` shares reduction/lifting/verification; `CfopSolver` must solve F2L as four corner-edge pairs, then two-look OLL/PLL. Do not relabel LBL's corner-then-edge solve as CFOP. The model and Python environment are not in git; the app can download them.
- Layer turns animate visually first, then commit the cube state at the end of the 90-degree turn.
- View preset buttons animate the camera (`CubeRenderer.ViewTransition`, 0.45s shortest rotation) instead of snapping; saves/notation use the destination immediately. The cube (with its face-button footprint) slides away from the step panel via `CubeRenderer.Layout` (`Obstacle`/`AvoidObstacle`), shrinking only when needed; with no overlap it stays centered. Layout and face buttons use the unturned cube's `StableBounds` so the cube center does not wobble during layer-turn playback; never base placement on the turning layer. Side face buttons sit at 72% of the cube height, and an opened face's 접기 button stays where the open button was pressed, stepping just below/above the flap only if covered.
- The movable **스텝** panel (`UI/PlaybackBanner`) holds all playback controls: integer-position Slider, **처음으로 / 이전 / 다음 / 마지막으로**, **◀◀ 역방향 / ■ 중지 / 순방향 ▶▶** (순방향 is the former 처리), and a **재생 속도** slider (0.25×–4×, solver turns only). It is not centered: by default it sits at the board's top-right (W−300−360−10, 10), dragged by its top handle (the dragged/saved spot is kept separately and re-clamped on every resize), clamped between the 300px side panels, and its position/speed persist in `ui-settings.json` (`Game/UiSettingsStore`). It shows while a solution exists or while computing/scrambling (stop also stops scrambles). The right solve panel has only **풀기**; do not restore 처리/중지 there. `SolveController.ProcessSolution(cube, ±1)` drives forward/reverse auto-play; reverse stops at position 0 in Ready without solved verification.
- Clicking a move token in 해법 수순 seeks to just after that move (`CubeSolvePanel.SeekToCaret` → `SeekPlayback`), highlighting it; drag-selection for copying never seeks.
- Playback slider absolute seeks pause playback and apply the latest target after any in-flight turn commits. Plan the cube, confirmed stickers and history together before committing; save once at the destination. Position0 means the prepared sequence's source state, not a solved reset. Preserve full notation, frame, camera, zoom and stage offsets. Never enqueue hundreds of animated turns for slider movement or let UI Refresh feed back into seek requests.
- Display LBL/CFOP phases as move-only blocks separated by a blank line, including LBL stages 4–7. `SolutionNotationLayout.SeparateStages` uses cumulative quarter-turn `SolveStage.EndTurn` boundaries after notation-frame translation. Do not put phase headings, numbers or separators in the copied text. Preserve executable copy/paste, half-turn tokens, yellow highlights and playback navigation; skip empty phase blocks. Keep the solver's original notation and stage offsets unchanged.
- Left-clicking a non-center sticker opens the six-color picker. 3×3 uses `AI/CubeColorInput`: remember explicitly chosen facelets (including same-color confirmations), complete all other facelets by exact piece-assignment DP with corner twist/edge flip sums and matching corner/edge parity, minimizing changed pieces then stickers. Reject impossible edits atomically. Do not infer a physical cube uniquely from incomplete input or reintroduce user-specific lower-layer/companion color overrides. User-provided full faces are regression data only, not production presets.
- Input conditions follow committed turns (including quick scrambling/playback), persist with cube state, and can be released per sticker or all at once without changing current colors. Cube reset clears conditions; view reset preserves them. Actual color changes invalidate solutions/history; same-color confirmation does not. 4×4/5×5 retain generic legal same-kind three-cycles in `CubieColorEditor`, without accumulated constraints. All centers remain locked; do not restore whole-palette recoloring. `Scene/CubeColorScheme.TryGetGreenFrame` shares center-based frame detection between notation and view presets.
- Right-button view dragging uses negative vertical pitch (`-deltaY`) and negative horizontal yaw (`-deltaX`); retain the user's inverted vertical preference.
- The U/L/F clockwise reference overlay above the cube has been removed at the user's request. Keep the existing layer controls.
- Face inspection follows the current view: when R is visible, left→L/right→B; when L is visible, left→B/right→R. `HiddenFaceTargets` selects one hidden face per axis and maps two to left/right and the vertical one above/below. Show only these three targets, never already visible faces. Keep actual `PeekFace` separate from screen `ExpandedSide`: B must unfold on either side. View rotation folds the preview and refreshes targets. Preserve cube/input/history and use `CubeFaceLayout` for correct rear/bottom picking. Do not restore fixed L/R/B/D controls or the upper button row.
- Hidden faces open like doors on a real shared cube edge: reset-view B uses right/back. Rotate physical sticker positions around that edge; body/flap/hinge share one projection and uniform fit. Do not restore detached previews, independent fitting or dashed gap connectors. Keep the hinge fixed through animation and every zoom/size, with controls outside the connected assembly. Face-button labels, preview captions, front-face text and HUD colors follow the selected notation frame while actual face IDs and edit targets remain fixed.
- Selecting 4×4/5×5 aligns uniform center groups by proper whole-cube rotations to white U/orange F/green R and resets only the view angle. Existing canonical-reference saves also need this alignment. Preserve arrangements and leave mixed centers untouched; never recolor them to force the initial reference.
- **녹색 정면** keeps green ahead but tilts (RotateX −25°, RotateY +20°) so it visibly reads as ~15° with top/right faces showing; perspective hides a literal 15°. **180° 반전** flips the cube upside down (white↔yellow) by animating π about the cube axis facing the viewer (`UpsideDownFlipAxis`/`RotateAboutModelAxis`), keeping the front face and tilt; it toggles on repeat and never changes preset/notation. Do not turn it back into a left/right yaw.
- **JSON 저장 / 불러오기** use one fixed file, `cube-saved.json` in the state directory, with no file dialog (save overwrites; load reports when missing). They export/import `CubeStateStore.Serialize`/`Import` (adds `StateCode` faces + `SavedAt`; accepts StateCode-only files; rejects mismatched/invalid files atomically). Import may switch cube size, clears solver/history, and becomes the size's auto-save.
- The green-front checkbox is removed. `CubeNotationReference.TryApplyViewPreset` atomically selects the camera and notation; all face labels, the upper-left **기본 방향**, layer title/actions, solution display/copy, input and state codes must agree. `CubeNotationFrame` conjugates signed axes/layers/directions and preserves quarter-turn counts, inner depth and inverse half-turns. Keep verified solver/playback moves in model coordinates. An explicit view selection may recapture current centers, including during playback; between selections retain that frame through center-moving turns, stop and stepping. Preserve moves/cursor and convert valid existing input. Failed center detection preserves both previous view and reference. Persist the validated frame with cube state.
- Persist the selected `ViewPreset` separately from the dragged camera. Reset and size selection use `RestoreSelectedView` so the camera and notation stay aligned, including mixed centers with a known saved frame. Mark the selected view button in blue. Startup auto-rotation is off, the current-front caption sits in the footer, and HUD buttons use Korean labels. Clear held keys on window deactivation/cube focus loss, and stop the cube timer when detached. Integration tests use the internal state-directory constructor to avoid touching the user's saved cubes.

## Coding Notes

- Keep the Avalonia project as the primary implementation unless explicitly asked to work on WinForms.
- Prefer small, focused fixes in the existing manual-rendering architecture before introducing a new rendering stack.
- Avoid committing generated output under `bin/`, `obj/`, or `.run/`.
- When changing rendering behavior, verify with `dotnet build CubeGame.sln` first, then run the app with `./run-avalonia.sh` if a visual check is needed.

- Desktop and `../CubeGame_IPAD` share the recent UI changes: grouped auto/reset, persisted last size, two view presets plus the relocated flip, and the lower-left build version. Startup/reset read `Game/CubeSizeStore`; legacy desktop saves without `last-size` recover the most recent valid size. `AppVersion` reads embedded `version.txt`. `run-avalonia.sh` uses `scripts/build-version.py` to stamp `YYYYMMDD_NNN` (Asia/Seoul, daily 001–999) and commits the counter after a successful build. Keep version information out of the title bar.

- Work on `CubeGame` now; the new LBL strategy selector is desktop-only. LBL 풀기 opens a modal choice between the unchanged traditional solver and nearest completed stage, with cancel preserving the existing sequence. `LblStageAnalyzer` checks the longest completed prefix over 24 proper frames, supports any base color, and maps only remaining moves back to model coordinates without changing camera/notation. Two layers plus a uniform last face resume at6; corners placed resume at7. Skip NxN reduction only for uniform centers, paired edges and a legally reachable virtual3; parity must still take the reduction path. Keep strategy request-local and preserve stale-result/cancellation/full replay checks. Stage numbers are original LBL numbers, not renumbered remaining stages.
