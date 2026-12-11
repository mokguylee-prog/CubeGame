# CubeGame

A .NET 9 desktop Rubik's cube game built with Avalonia, with a local pretrained AlphaCube neural solver and a legacy Windows Forms prototype.

현재 앱을 새로 구현하기 위한 상세 명세는 [SPEC.md](SPEC.md)에 있습니다. 화면 좌표와 문구, 큐브·수순 좌표계, 색상 입력 계산, LBL·CFOP·축소 솔버, 저장 형식, 모델 설치, 도움말 본문, 원본 자산 복원과 검수 기준을 한 문서에 정리했습니다.

![CubeGame screenshot](screenshots/screenshot.png)

## Gameplay

The app starts with a 3×3 cube. Select **3×3 / 4×4 / 5×5** with the buttons on the left. Rotate the view with arrow keys and turn individual layers with the left-side buttons. Choose **고정 회전** or **랜덤 회전**, then click **회전으로 섞기** (animated) or **Quick 섞기** (instant). Select **로컬 모델로 풀기**, click **풀기** to calculate a solution, and **순방향 ▶▶** in the movable **스텝** panel to execute it. Move history is optional.

## Features

- 3D isometric cube rendered manually with `DrawingContext` (no OpenGL)
- Real-time layer turn animation with ease-in-out
- AlphaCube small pretrained neural model with CPU / Apple Silicon MPS inference
- Model-free C# LBL solver, with seven verified teaching phases and phase names during playback
- Model-free C# CFOP solver: Cross, paired F2L, two-look OLL and PLL; also finishes reduced 4×4/5×5 cubes
- 4×4 and 5×5 reduction: centers, edge pairing, parity correction, then an AlphaCube, LBL or CFOP 3×3 finish
- Model moves checked independently in C# before animation
- Cancellation and stale-result protection; optional move-history restoration
- Auto-rotation idle animation
- State persistence across sessions
- Mouse-clickable HUD buttons
- Fixed-count or bounded random-count scrambling, animated or instant (**Quick 섞기**), with cumulative move records
- Playback banner at the top: current turn / total turns, remaining turns, and the LBL or reduction phase
- Built-in illustrated LBL and CFOP help, plus a separate 4×4 / 5×5 reduction tab; open **해법 도움말 (H)** at the upper left, below **기본 방향**

## Quick Start

Install .NET SDK 9 to run the app. **LBL 방식으로 풀기**, **CFOP 방식으로 풀기** and history mode work without Python, model files, or internet access on all three sizes. For the optional AlphaCube mode, install Python 3.11–3.13. Its model is not stored in this repository (`.ai-venv/` and `.ai-models/` are git-ignored). Prepare it once, either from the app or from a terminal:

- **In the app:** if the model is missing, the right panel shows a box under **로컬 모델로 풀기** with a download button (see [Local AI solving](#local-ai-solving)).
- **In a terminal:**

```bash
./setup-local-ai.sh
```

The script creates `.ai-venv/`, installs pinned Python dependencies, and downloads the 26.7 MB **AlphaCube small** checkpoint into `.ai-models/`. The published SHA-256 is checked. Normal solving then uses local inference and does not require API keys or an internet connection. The model is a neural network guiding beam search; it does not guarantee the shortest solution.

```bash
dotnet build CubeGame.sln
./run-avalonia.sh        # macOS
```

`run-avalonia.sh` also detects .NET 9 installed at `~/.local/share/dotnet9/`.

On Windows/Linux: `dotnet run --project CubeGame.Avalonia`

The current local-model launcher uses `.ai-venv/bin/python` on macOS/Linux.

## Local AI solving

0. If the model is not ready, an orange box appears under the mode options and **풀기** is disabled:
   - **모델 다운로드 (26.7 MB)** — the Python environment exists but the checkpoint is missing or fails its SHA-256 check. Runs `ai/prepare_model.py --json` and shows a progress bar.
   - **AI 환경 설치 + 모델 다운로드** — `.ai-venv/` is missing. Runs `setup-local-ai.sh` (installs pinned packages such as PyTorch, then downloads the model). This can take several minutes and needs Python 3.11–3.13.
   - While working the button becomes **취소**; after a failure it becomes **다시 시도**. The box disappears once the checkpoint passes its checksum.
1. Select **로컬 모델로 풀기** at the top of the right panel (the default). **LBL 방식으로 풀기**, **CFOP 방식으로 풀기** and **기록 역순으로 풀기** are mutually exclusive alternatives below it.
2. Scramble or reopen a saved cube, then click **풀기**. Model loading, search, and C# verification produce a displayed solution without turning the cube.
3. Click **순방향 ▶▶** in the **스텝** panel to execute the prepared solution. **■ 중지** stops calculation, playback or a scramble; the full notation stays visible. After the in-flight turn commits, **순방향** resumes only the remaining turns, and **◀◀ 역방향** plays the already executed turns backward to position 0.

The right panel keeps only **풀기**. Playback controls (**처리 → 순방향**, **역방향**, **중지**, step/seek and speed) live in the **스텝** panel. **순방향** is enabled only when a valid solution has remaining turns; **역방향** only when the position is above 0. Turning or scrambling the cube after preparation invalidates it and requires **풀기** again. History mode keeps **역수순 재생 시작** on the right; its preview can also be started with **순방향**.

### 스텝 패널 (재생 제어)

해법이 준비되었거나 계산·재생·섞기 중일 때 큐브 화면 안에 **스텝** 패널이 나타납니다. 처음에는 큐브 보드 오른쪽 위에 나타나며, 맨 위 **⠿ 스텝 · 끌어서 이동** 손잡이를 끌어 큐브 화면(왼쪽 조작부와 오른쪽 풀이 패널 사이) 안 어디로든 옮길 수 있습니다. 옮긴 위치는 `ui-settings.json`에 저장되어 프로그램을 다시 실행하면 그 자리에 나타납니다. 창이 작아지면 화면 안으로 맞췄다가, 다시 커지면 저장한 자리로 돌아갑니다.

| 줄 | 버튼 |
| --- | --- |
| 위치 | 수순 위치 슬라이더 |
| 이동 | **처음으로 / ◀ 이전 / 다음 ▶ / 마지막으로** |
| 자동 재생 | **◀◀ 역방향 / ■ 중지 / 순방향 ▶▶** |
| 속도 | **재생 속도** 슬라이더 0.25× · 0.5× · 0.75× · 1× · 1.5× · 2× · 3× · 4× |

스텝 패널이 큐브(와 둘레의 펼치기 버튼)와 겹치면 큐브가 패널의 위·아래·왼쪽·오른쪽 중 가장 넓은 빈 공간으로 부드럽게 옮겨 가고, 공간이 모자랄 때만 조금 작게 그립니다. 겹치지 않으면 원래 가운데 위치 그대로이며 배경 터널도 큐브를 따라갑니다.

재생 속도는 순방향·역방향·이전·다음 회전 애니메이션에만 적용되며 재생 중에도 바꿀 수 있습니다. 수동 층 회전과 섞기 속도는 그대로입니다. 속도도 `ui-settings.json`에 저장됩니다. 창 크기·위치와 최대화/전체 화면 상태도 종료할 때 같은 파일에 저장되어, 다음에 실행하면 마지막 크기로 열립니다(최대화로 닫았다면 최대화로 열림). 역방향 재생은 진행한 회전을 하나씩 반대로 되돌리며 0회 위치에 도달하면 멈춥니다. 회전 기록·색상 입력 조건은 회전마다 함께 갱신됩니다.

The worker receives all 54, 96, or 150 stickers for the selected size. For 3×3, AlphaCube normalizes the centers and searches directly. For 4×4 and 5×5, reduction first aligns centers and pairs edges, correcting parity when needed; AlphaCube then solves the resulting virtual 3×3. The combined notation is checked against an immutable copy of the original-size C# cube. A failed or stale result does not enter the animation queue. Manual layer turns are blocked during model solving; resetting cancels the old request.

Selecting **기록 역순으로 풀기** immediately previews the inverse sequence without moving the cube. Click **역수순 재생 시작** separately to execute it. Each committed turn is recorded; repeated scrambles keep the existing records. Two fixed 20-turn scrambles therefore expose 40 inverse quarter turns, including inner layers on 4×4 and 5×5. Inverse playback consumes one record per completed turn, so stopping and previewing again retains the correct remaining sequence. Records are kept for the current app session; **큐브 초기화** or changing cube size clears them. Each size has a separate saved cube state. Restoration returns to the state where recording began, which need not be solved. The original `AiSolverService.cs` remains as legacy code and is not called by the default local-model flow.

**큐브 현재 상태 코드** shows all six faces and updates after every completed layer turn, scramble, reset, and saved-state load. Its **복사** button copies the six lines, using `U/D/L/R/B/F` for faces, `W/Y/O/R/B/G` for colors, and `|` between rows. It follows the selected notation reference; camera movement does not change that reference.

### 큐브 상태 JSON 저장 / 불러오기

상태 코드 상자 안쪽 아래의 **JSON 저장**은 파일 선택 창 없이 현재 큐브를 고정 파일 `cube-saved.json`(자동 저장 파일과 같은 폴더, macOS는 `~/Library/Application Support/CubeGame/`)에 바로 저장합니다. 이전 저장 내용은 덮어씁니다. **JSON 불러오기**도 창 없이 그 파일을 바로 적용하며, 아직 저장한 적이 없으면 안내만 표시합니다. 파일에는 다음이 들어 있습니다.

- `Size` (3·4·5), `SavedAt`
- `StateCode`: 사람이 읽는 여섯 면 코드 — 고정 실제 면 기준 `{"U": "WWW|WWW|WWW", ...}`
- `Cubies`: 정확한 복원을 위한 조각 배치, `View`(카메라·배율), `ViewPreset`·`GreenNotationFrame`(보기·표기 기준), `ConfirmedStickers`(직접 지정 색)

불러올 때 `Cubies`가 있으면 그대로 복원하고, `StateCode`만 있는 파일(`{"Size": 3, "StateCode": {...}}`)도 받아 여섯 면 색으로 큐브를 만듭니다. 두 항목이 서로 다른 배치이거나, 크기·칸 수·색 개수가 맞지 않거나, JSON 형식이 잘못되면 현재 큐브를 바꾸지 않고 이유를 표시합니다. 파일의 크기가 현재와 다르면 그 크기로 전환합니다(현재 크기의 상태는 크기별 자동 저장에 남습니다). 준비된 해법과 회전 기록은 새 상태와 맞지 않으므로 지우며, 불러온 상태는 해당 크기의 자동 저장 상태가 됩니다. 회전·섞기·풀이 중에는 불러오기가 비활성화됩니다.

**해법 수순** has its own selectable, scrollable text field and copy button. Stopping or completing playback keeps the full sequence for the state at the start of that solve; progress and stop messages appear below it. Starting a new local solve or resetting the cube clears the old sequence.

The currently processed notation token is marked with bright yellow background and black text, with the display following that token. The highlight stays visible when the solution field is unfocused or playback is paused. The upper **◀ 이전 / 다음 ▶** buttons move one 90° turn backward or forward. Backward executes the inverse of the preceding turn. During automatic playback, a button finishes the in-flight turn before stepping and pausing. Half-turn tokens such as `R2` remain marked across their two quarter turns. You can step backward after completion and use **순방향** / **역방향** to continue from the current position. Navigation preserves the original full notation and maintains move history in both directions.

상단 **수순 위치 슬라이더**를 드래그하면 원하는 회전 위치로 바로 이동합니다. **처음으로**는 수순 적용 전 **0회**, **마지막으로**는 전체 수순 적용 후의 배치로 이동합니다. 재생 중에는 진행 중인 한 회전을 끝낸 뒤 마지막으로 지정한 위치를 적용하고 멈추며, **순방향/역방향**으로 그 위치부터 이어갑니다. 전체 해법·보기·배율은 유지하고 실제 배치·색상 입력 조건·회전 기록을 함께 갱신합니다. `R2`는 두 회전으로 나뉩니다.

**해법 수순의 회전 기호를 마우스로 클릭**하면 그 회전까지 진행한 배치로 바로 이동합니다(슬라이더와 같은 이동이며, 재생 중이면 멈춥니다). 클릭한 기호가 노란색으로 강조되고, `R2`처럼 두 회전인 기호는 두 회전 뒤로 갑니다. 끌어서 글자를 선택(복사)할 때는 이동하지 않습니다.

LBL과 CFOP 해법은 각 단계 사이에 **빈 줄**을 넣어 구분합니다. 수순 안에는 회전 기호만 표시하므로 전체를 복사해 직접 입력란에 붙여넣고 그대로 실행할 수 있습니다. 단계가 이미 완성되어 회전이 없으면 빈 블록을 추가하지 않습니다. 현재 기호의 노란색 강조와 이전·다음 이동도 유지됩니다.

Copying **해법 수순** writes the full sequence to the system clipboard and fills **솔루션 직접 입력** on the left. The input panel also has **붙여넣기 / ▶ 실행 / 지우기** buttons. **붙여넣기** replaces the input with clipboard text; normal `⌘V` / `Ctrl+V` remains available inside the field. Pasting does not execute turns until **▶ 실행** is clicked.

## LBL solving without a model

Select **LBL 방식으로 풀기**, directly below local-model mode. **풀기** calculates and verifies the full solution without moving the cube; **순방향** executes it; **중지** pauses while retaining the full notation, and **순방향** resumes the remaining turns. The banner shows the current teaching phase as well as the turn count. Changing methods discards prepared moves and retains the committed movement history.

**LBL 풀기**를 누르면 매번 계산 방식을 선택합니다. 선택 창에서 현재 완료된 단계도 확인할 수 있습니다.

| 선택 | 동작 |
|---|---|
| **기존 방식** | 기존처럼 흰색 아래·녹색 앞 기준으로 방향을 맞추고 LBL 7단계로 계산합니다. |
| **근접 단계부터** | 전체 배치에서 이미 완료된 연속 단계를 확인해 다음 단계부터 계산합니다. 큐브나 화면을 돌려 놓지 않으며, 현재 맞춘 층을 기준으로 남은 수순만 만듭니다. |
| **취소** | 계산을 시작하지 않고 현재 배치와 준비된 수순을 유지합니다. |

예를 들어 **두 층 완성 + 남은 면 단색**이면 **6단계(코너 자리)**부터, 코너 자리까지 맞으면 **7단계(모서리 자리)**부터 계산합니다. 윗면이 단색이라는 이유만으로 앞 단계가 완료되었다고 판단하지 않으며, 옆면 색이 센터와 맞는지도 확인합니다. 색상·실제 큐브 방향에 관계없이 완료 상태를 찾고, 표시 수순은 현재 선택한 회전 표기 기준을 유지합니다. 각 공식/단계가 끝나면 앞서 완성한 층이 유지되어야 합니다. 최단 수순을 보장하는 방식은 아닙니다.

4×4·5×5는 센터와 모서리가 이미 축소되어 있고 패리티가 없으면 바로 해당 LBL 단계로 이어갑니다. 센터·모서리·패리티 처리가 남았다면 축소 후 근접 단계를 판단합니다. 두 방식 모두 원래 크기의 큐브에서 전체 수순을 검증한 뒤에만 재생할 수 있습니다.

The seven phases match the bundled guide: white cross, white corners, middle edges, yellow cross, yellow face, yellow-corner positions, and yellow-edge positions. In the traditional mode, whole-cube layer turns first put white down and green in front; nearest-stage mode maps the remaining moves back without those setup turns. The cross uses a small piece-pattern search; later phases select beginner insertion, Sune/Antisune, A-perm, and Ua/Ub formulas. Each phase checks its goal and the already completed layers. The original-size cube must pass full replay verification before the solution is offered.

This path is entirely C#, including 4×4/5×5 reduction, and needs neither `.ai-venv` nor `.ai-models`. It does not invoke AlphaCube or use scramble history. The 3×3 test set of 360 random states required 97–217 quarter turns; `R2` counts as two turns. The method is intended to show the layer sequence and does not guarantee a shortest solution. Four-by-four and five-by-five add reduction turns first when required.

## CFOP solving without a model

오른쪽 **CFOP 방식으로 풀기 → 풀기**, 스텝 패널 **순방향**으로 사용합니다. C#으로 **Cross → F2L → OLL → PLL** 네 단계를 계산하며 Python·모델·회전 기록이 필요 없습니다. F2L은 코너와 모서리를 한 쌍씩 맞추는 패턴 탐색으로 이미 완성한 쌍과 십자를 보존합니다. OLL·PLL은 **2-look** 공식으로 처리합니다. 4×4·5×5도 기존 축소 후 CFOP로 마무리하고, 전체 수순은 원래 크기의 큐브에서 독립 검증합니다.

풀기는 준비만 하며, 순방향·역방향·중지·이전·다음과 녹색 기준 표기 변환·단계별 빈 줄·회전 기호만 복사하는 동작을 지원합니다. 최단 수순을 보장하지 않습니다. 단계 구성 참고: [J Perm CFOP](https://www.jperm.net/3x3/cfop), [2-look OLL/PLL](https://www.jperm.net/3x3/cfop/ll).

## Scrambling

- **고정 회전:** repeat the configured count (default 25).
- **랜덤 회전:** choose a count within the editable inclusive range (default 10–100) on each click. When the range has at least two values, the next random count differs from the previous random count.
- **회전으로 섞기:** animates each turn. **■ 중지** in the 스텝 panel can stop a long scramble after the in-flight turn completes.
- **Quick 섞기:** generates the same kind of random sequence and applies it instantly, without animation. Every turn is still recorded, so **기록 역순으로 풀기** can restore it, and the state code and saved state update as usual.
- Counts are 90-degree turns and accept 1–1000. The panel shows the current batch and cumulative record count.
- All outer and inner layers of the selected size participate in scrambling.

## Tests

After `setup-local-ai.sh`, run `dotnet test CubeGame.sln`. Tests cover every outer and inner layer for sizes 3–5, C#/Python coordinate agreement, inverse and half turns, notation rejection, separate saves, cumulative inverse playback, cancellation, stale requests, and real neural inference. The 4×4/5×5 tests pass current facelets without move history, exercise parity positions, and verify the complete solution independently on the original-sized C# cube. For tests that do not require the model: `dotnet test CubeGame.sln --filter 'Category!=LocalModel'`. `LocalModelSetupTests` check the missing/corrupt/ready states and the in-app download (progress, checksum, failure) offline, using a temporary folder and a `file://` checkpoint.

`QuickScrambleTests` check that instant scrambling equals turn-by-turn scrambling on 3×3–5×5 and keeps a reversible history. `SolverTests` also check the playback banner counts (current / total / remaining) across stop and resume.

`LayerControlTests` send real pointer events through the headless Avalonia window for every layer on sizes 3–5, checking normal/inverse restoration, Shift+click, right+left chords in both release orders, busy controls, and keyboard activation. `ViewResetTests` check the reference front/top/right view, projected edge slopes, and 100% reset zoom.

`LblSolverTests` require no model. They solve 360 random 3×3 states and 20 states each for 4×4 and 5×5, check every LBL phase boundary, exercise parity, and cover explicit processing, stop/resume, exclusive mode selection, stale calculations, and impossible-state rejection.

## Controls

| Key           | Action                     |
|---------------|----------------------------|
| Arrow keys    | Rotate camera view         |
| Left click on an edge/corner sticker | 3×3: confirm one sticker and calculate a legal completion; 4×4/5×5: legal piece cycle; all centers stay fixed |
| Right-button drag on cube view | Rotate the view with inverted vertical motion, without changing facelets or move history |
| Mouse wheel over cube view | Zoom in/out (40–250%); saves separately per cube size; 큐브 초기화 keeps the current zoom |
| 3×3 / 4×4 / 5×5 buttons | Select cube size; startup and reset restore the last selected size (3×3 on first use) |
| Layer buttons | Left click: normal turn; right click or Shift+left click: inverse turn (one turn per click) |
| `U` `I` `O`   | Top / Middle / Bottom layer|
| `J` `K` `L`   | Left / Center / Right layer|
| `Shift`+layer | Reverse direction          |
| `T`           | Toggle auto-rotation       |
| 시점 초기화 | Restore the reference angle with the **white center on top**, orange center in front and green center right (found from the current centers, even after whole-cube or slice turns moved them); select white U/orange F/green R notation; preserve cube, zoom and solution progress |
| 녹색 정면 | Green ahead/white above, tilted to look about 15° so the top and right faces show slightly; automatically select green F/red R notation |
| 위아래 바꿈 | Flip the cube upside down (animated): white and yellow swap top/bottom while the front face and tilt stay; left/right faces swap. Press again to return. Notation, preset, cube and solution are unchanged |
| `H`           | Open LBL / CFOP / reduction help |
| `Escape`      | Exit                       |

**큐브 초기화** first asks **예 / 아니오**. Only **예** resets the cube; **아니오** or Esc keeps the current state. It restores the solved physical arrangement while keeping the current zoom, stops automatic rotation, and reapplies the selected view preset and notation together. It uses the last selected cube size; GreenFront keeps green ahead with its slight tilt. The cube model retains its white U/orange F/green R coordinate reference. Older yellow U/red F/green R saves migrate by a whole-cube turn, retaining the arrangement, confirmed inputs and zoom. Hold the real cube according to **기본 방향** at the upper left before following a solution. `U/F/R` use the selected view reference. Free mouse/arrow-key viewing retains that reference. LBL's whole-cube orientation turns are included in its displayed sequence.

가운데 큐브 보드의 왼쪽 위에 작은 글씨로 *위치 변경: 마우스 오른쪽 버튼으로 끌거나 왼쪽 보기 버튼으로 5°씩 조절하세요.* 안내를 표시합니다. **보기 조절 · 5°**는 왼쪽 보기 변경 그룹 아래의 큰 2줄 버튼입니다. ▲▼◀▶는 큐브 앞면을 화살표 방향으로(오른쪽 버튼 드래그와 같은 방향), ↻·↺는 화면 기준 시계·반시계 방향으로 누를 때마다 5°씩 부드럽게 돌립니다. 각도는 저장되며 배율·선택한 보기·회전 표기·색상·해법은 바뀌지 않습니다.

왼쪽 조작부는 **도움말 → 큐브 크기 선택 → 큐브 섞기(큐브 초기화 포함) → 보기 변경(자동 회전 포함) → 큰 보기 조절 → 솔루션 직접 입력** 순서로 배치됩니다. 각 그룹의 폭은 278px, 그룹 사이는 10px, 내부 행 사이는 8px로 맞추고 제목과 버튼 끝선을 정렬했습니다. 직접 입력도 보기 조절 바로 아래에 이어집니다.

보기 버튼을 누르면 색이 바로 바뀌는 대신 큐브가 이전 각도에서 새 각도까지 약 0.45초 동안 가장 짧은 회전으로 돌아갑니다. 저장·표기·해법은 누르는 즉시 새 보기 기준이며, 애니메이션 중 드래그·반전·다른 보기 선택은 남은 회전을 끝내고 이어서 처리합니다.

현재 선택한 보기 버튼은 파란색으로 표시합니다. 선택한 보기는 크기별 큐브 상태와 함께 저장되고, 큐브 초기화·크기 전환 후에도 보기와 회전 기준을 함께 맞춥니다. 시작할 때 자동 회전은 꺼져 있어 저장된 각도가 유지됩니다. **현재 정면: F/R/U…** 안내는 큐브와 겹치지 않는 하단에 표시합니다.

**보기 변경**의 첫 줄에는 **시점 초기화 / 녹색 정면**, 다음 넓은 줄에는 **위아래 바꿈**이 있습니다. 자동 회전도 같은 테두리 안에 있습니다. **큐브 초기화**는 **큐브 섞기** 그룹 하단에 있습니다. 녹색 왼쪽·빨강 오른쪽 버튼은 제거했습니다. 녹색 정면은 녹색 면을 정면에 두고 흰색이 위를 향하며, 화면에서 약 15° 기울어 보이도록 윗면과 오른쪽 면이 살짝 보입니다. 원근 투영이 큐브 가장자리를 약 18° 가리므로 실제 회전은 아래로 25°, 옆으로 20°입니다(`CubeRenderer.GreenFrontPitchDegrees / GreenFrontYawDegrees`). **위아래 바꿈**은 큐브를 위아래로 180° 뒤집어 보여 주는 카메라 동작입니다. 정면 면과 기울기는 그대로 두고 흰색과 노랑의 위·아래 위치를 바꾸며(좌우 면도 바뀜), 다시 누르면 원래 보기로 돌아옵니다. 예: 녹색 정면에서 누르면 녹색 정면·노랑 위·주황 오른쪽으로 보입니다. 선택된 보기·회전 표기 기준·색상·해법은 바뀌지 않고, 회전이 끝나면 카메라 각도를 저장합니다. 현재 센터색을 기준으로 방향을 계산하므로 큐브 전체 방향이 바뀐 뒤에도 해당 색을 찾아 보여 줍니다. 시점·반전 버튼은 색상·직접 지정 조건·배율·해법·회전 기록을 유지하고 자동 보기 회전을 멈춥니다. 기존 dummy 자리는 이 시점 기능으로 교체했습니다. 옛 Standard/Current 전환과 Select 점수 기능, 전역 Space/R/1/2 단축키는 제거된 상태입니다.

큐브 위의 U·L·F 시계방향 안내 레이블은 제거했습니다. 층 회전은 하단의 납작한 캡슐형 **☰** 버튼으로 패널을 열어 조작합니다. 버튼은 층마다 하나이며 **좌클릭은 정방향, 우클릭 또는 Shift+좌클릭은 역방향**입니다. 패널을 열면 큐브와 펼친 면은 그 위쪽에 맞춰 표시됩니다.

큐브 보드 좌상단에 **녹색 / 주황 정면 기준**을 표시하며, 색상 이름은 해당 큐브 색상의 굵은 글씨로 강조합니다. 층 회전 패널을 닫아도 표시됩니다.

보기 버튼이 회전 기준도 자동으로 선택합니다. **시점 초기화**는 현재 센터색을 찾아 **흰색 U(위) · 주황 F · 녹색 R**, **녹색 정면**은 **흰색 U · 녹색 F · 빨강 R**을 적용합니다. 별도 체크박스는 없습니다. 좌상단 **기본 방향**, 보드의 정면 기준 표시와 층 회전 동작, 현재 상태 코드, 해법 표시·복사, 직접 입력, 숨은 면 레이블이 모두 선택한 기준을 따릅니다. 예를 들어 주황 정면 기준의 `R U R'`은 녹색 기준에서 `F U F'`로 표시됩니다. 안쪽 층, 역회전, 180도 회전도 변환합니다. 준비된 수순·진행 위치·큐브 색상을 유지하고, 입력창의 유효한 수순도 같은 회전을 뜻하도록 변환합니다. 재생 중에도 보기 버튼으로 기준을 바꿀 수 있으며, 기준은 다음 보기 선택까지 유지됩니다. 선택한 기준은 큐브 상태와 함께 저장됩니다. 센터색이 섞여 녹색 기준을 판별할 수 없으면 기존 보기·기준을 유지합니다.

**안 보이는 면 펼쳐 보기:** 좌우 버튼은 큐브 높이의 아래쪽(약 72%)에 있고, 펼친 뒤 **접기** 버튼은 펼치기를 누른 자리에 그대로 남습니다. 펼친 면에 가려질 때만 같은 열에서 펼친 면 바로 아래(또는 위)로 조금 옮깁니다. 현재 시점에서 숨은 세 면에 맞춰 버튼 이름과 대상이 바뀝니다. 주황 정면 기준에서는 오른쪽 면이 보이면 **왼쪽 버튼은 왼쪽 면 L, 오른쪽 버튼은 뒷면 B**를 엽니다. 왼쪽 면이 보이면 **왼쪽 버튼은 뒷면 B, 오른쪽 버튼은 오른쪽 면 R**을 엽니다. 위·아래 버튼도 안 보이는 반대쪽 면만 표시합니다. 녹색 보기 버튼을 누르면 면 버튼·펼친 면 제목·현재 정면 표시도 해법과 같은 녹색 정면 기준으로 바뀝니다. 예를 들어 기본 배치의 뒷면 B는 녹색 기준에서 오른쪽 R로 표시됩니다. 표시 이름이 바뀌어도 같은 실제 면을 엽니다.

면은 큐브의 공유 모서리에 붙어서 문처럼 바깥으로 열리며, 인접한 면에서 약 45도 꺾여 보입니다. **시점 초기화**에서 뒷면 B를 열면 큐브의 오른쪽 뒤 모서리가 경첩이 됩니다. 좌우·위아래의 다른 숨은 면도 해당 모서리에 연결되어 열립니다. 본체와 펼친 면을 함께 배치하므로 확대·축소 중에도 연결이 유지됩니다. 펼친 칸을 클릭하면 본체와 같은 색상 선택창이 열리고 같은 실제 조각을 수정합니다. 칸의 방향도 실제 면이 모서리를 중심으로 회전한 방향을 따르며, 가운데 칸은 고정됩니다.

같은 면 버튼을 다시 누르거나 **Esc**로 접습니다. 시점을 회전해도 열린 면을 유지하고, 접기 버튼도 계속 표시합니다. 보기 조절·시점 전환·위아래 바꿈·자동 보기 회전에도 유지됩니다. 열린 면과 버튼이 겹치지 않도록 본체와 펼친 면을 해당 방향의 공간에 맞춰 표시합니다. 정면만 보이는 시점에서 반대 면을 열 때는 뒤쪽 경첩과 모든 칸이 보이도록 편집 중에만 시점을 조금 기울이며, 접으면 원래 시점으로 돌아갑니다. 펼치기는 큐브 상태·입력 조건·해법·회전 기록을 바꾸지 않습니다. 층 회전·섞기·풀이·초기화를 시작하면 펼친 면은 닫힙니다.

**4×4·5×5 초기 보기:** 크기를 선택할 때 저장된 균일한 센터를 큐브 전체 회전으로 흰색 위·주황색 앞·녹색 오른쪽에 맞추고 기본 보는 각도를 적용합니다. 조각 배치는 유지하며, 섞인 센터는 색을 강제로 바꾸지 않습니다.


**3×3 조각 색상 입력:** 모서리 또는 꼭짓점의 한 칸을 왼쪽 클릭하고 색을 고릅니다. 직접 지정한 칸은 입력 조건으로 기억하며, 이후 다른 칸을 바꿔도 유지합니다. 같은 색을 다시 선택해도 그 칸을 직접 지정한 것으로 확정합니다. 가운데 기준색은 고정입니다.

색을 선택할 때마다 코너 8개·모서리 12개의 실제 색 조합과 방향, 조각 중복 여부, 코너 꼬임 합, 모서리 뒤집힘 합, 코너와 모서리의 교환 홀짝을 함께 계산합니다. 모든 입력을 만족하는 배치 중 현재와 달라지는 조각 수, 다음으로 달라지는 색 칸 수가 가장 적은 배치를 적용합니다. 정해 놓은 실물 배치나 특정 위치의 색을 강제로 맞추는 규칙은 없습니다.

**한 칸만 지정하면 실물 전체가 유일하게 결정되지는 않습니다.** 직접 지정하지 않은 칸은 가능한 배치 중 하나를 보여줍니다. 실물과 다른 칸이 있으면 그 칸도 지정하세요. 이전 입력과 함께 성립할 수 없는 색은 적용하지 않고 안내를 표시합니다. 잘못 입력한 칸은 다시 지정하거나, 선택창의 **이 칸 입력 해제 / 입력 조건 전체 해제**로 조건을 해제합니다. 조건 해제만으로 현재 색상은 바뀌지 않습니다.

직접 지정한 칸의 수와 선택한 칸의 입력 여부를 색상 선택창에서 확인할 수 있습니다. 지정 조건은 회전하는 조각을 따라 이동하고 앱 재실행 후에도 복원됩니다. **큐브 초기화**는 큐브와 입력 조건을 함께 초기화하며, **시점 초기화**는 색상과 입력 조건을 유지합니다. 실제 색상 변화가 있을 때만 이전 해법·회전 기록을 초기화합니다. 선택창을 닫으면 변경하지 않습니다. 회전·섞기·풀이 중에는 편집할 수 없습니다.

4×4·5×5는 기존의 합법적인 같은 종류 조각 3순환 편집을 사용합니다. 누적 입력 조건 방식은 현재 3×3에 적용됩니다. 모든 크기에서 가운데 조각은 고정하며, 면 전체의 색을 바꾸지 않습니다.

## 큐브 상태 입력 검증 기록 (Kociemba)

입력한 큐브 상태가 올바르게 해석되었는지 확인한 기록입니다.

- **색 개수:** 여섯 색이 각각 9개로 맞습니다.
- **읽는 방향:** 각 면의 3줄을 어느 방향으로 읽었는지 확실하지 않아, 6개 면의 회전 조합 4,096가지(4⁶)를 모두 Kociemba 솔버로 시험했습니다. 풀 수 있는 상태가 되는 조합은 하나뿐이었고, 그 조합은 입력한 순서 그대로였습니다.
- **입력 규칙:** 위·앞·좌·우·뒤 면은 그 면을 정면으로 볼 때 왼쪽 위부터 읽습니다. 아래 면은 앞쪽 줄부터 읽습니다(표준 전개도 방식). 따라서 입력은 맞게 해석되었다고 봐도 됩니다.
- **해법의 성격:** 솔버가 낸 해법은 사람이 외워 쓰는 단계별 공식(LBL, CFOP 등)이 아니라 컴퓨터가 계산한 짧은 경로입니다. 처음부터 끝까지 순서대로 따라 돌리면 됩니다.

이 앱의 AI 솔버([ai/solve_cube.py](ai/solve_cube.py))는 Kociemba가 아니라 AlphaCube를 씁니다. 위 검증은 별도로 Kociemba 솔버로 한 것입니다.

## 해법 가이드 (LBL · CFOP · 축소법)

사람이 외워 쓰는 단계별 해법은 [docs/SOLVING_GUIDE.md](docs/SOLVING_GUIDE.md)에 SVG 그림과 함께 정리했습니다.

프로그램 좌상단 **기본 방향** 아래의 **해법 도움말 (H)** 버튼이나 `H` 키로 열 수 있습니다. **LBL · 층별 공법 / CFOP · 2-look / 4×4·5×5 축소법** 탭이 분리되어 있고 왼쪽에서 단계를 선택합니다. 문서와 그림 13개를 실행 파일에 포함하므로 원본 문서 폴더나 인터넷 연결 없이 도움말을 볼 수 있습니다. 도움말 창은 `H`, `Esc`, **닫기**로 닫습니다.

- **LBL:** 흰 십자부터 노란 모서리까지 7단계
- **CFOP:** Cross, F2L 기본 상황, 2-look OLL(10가지), 2-look PLL(6가지)
- **축소법:** 크기 선택, 센터, 모서리 짝 맞추기, 패리티, AlphaCube 마무리, 안쪽 층 조작

그림은 [docs/make_cube_svgs.py](docs/make_cube_svgs.py)가 큐브 시뮬레이션으로 만들며, 만들 때 모든 공식을 검증합니다.

앱에 포함되는 PNG는 [docs/render_guide_assets.py](docs/render_guide_assets.py)로 SVG를 2배 크기로 렌더링합니다. 렌더링할 때만 CairoSVG 2.8.2와 한글 글꼴이 필요하며, 앱 도움말 실행에는 필요하지 않습니다.

![LBL 2단계 예시](docs/img/lbl-2-corners.svg)

## 4×4·5×5 축소법 + AlphaCube

기본은 **3×3**이며 왼쪽 **3×3 / 4×4 / 5×5** 버튼으로 전환합니다. 크기마다 큐브 상태를 따로 저장하고, 크기를 바꾸면 회전 기록과 준비된 해법은 초기화합니다. 회전·섞기·풀이 중에는 크기를 바꿀 수 없습니다.

AlphaCube 자체는 입력 324개(54개 스티커 × 6색), 출력 18개인 3×3 전용 모델입니다. 4×4와 5×5는 다음 절차로 지원합니다.

1. 현재 6면 상태를 읽어 센터를 같은 색으로 정렬합니다.
2. 모서리 날개 조각을 짝 맞춥니다. 5×5는 각 모서리의 가운데 조각을 기준으로 양쪽 날개를 맞춥니다.
3. 필요하면 날개 순열 패리티를 보정합니다. 4×4는 축소 상태의 PLL 패리티도 보정합니다.
4. 축소된 가상 3×3을 기존 AlphaCube small로 풉니다.
5. 전체 수순을 원래 크기의 Python 큐브와 별도 C# 큐브에 적용해 여섯 면 완성을 검증한 뒤 표시합니다.

`ai/reduction.py`는 순수 3순환 교환자를 이용하는 절차식 구현입니다. 회전 기록이나 대용량 외부 조회표는 사용하지 않습니다. **풀기**는 계산과 검증만 하며, **순방향** 재생에서 센터·모서리·패리티·AlphaCube 마무리 단계가 표시됩니다. **중지** 후 남은 수순을 이어서 실행할 수 있습니다. 최단 해법은 보장하지 않으며, 테스트한 무작위 상태에서는 약 300~550회의 90도 회전이 필요했습니다.

하단 층 회전 패널의 버튼은 선택한 보기의 정면 기준을 따릅니다. `2R`은 오른쪽에서 두 번째 층 **하나만** 90도 돌리는 표기이고, `R2`는 바깥 오른쪽 층을 180도, `2R2`는 두 번째 층을 180도 돌립니다. `M/E/S`는 홀수 크기의 한가운데 층입니다. `Rw` 같은 wide 표기는 직접 입력에서 지원하지 않습니다.

## Project Structure

```
CubeGame.Avalonia/     # Primary cross-platform app (Avalonia)
  ├── Game/            # Game state, input, mode, scramble settings
  ├── Scene/           # Cubie + CubeNxN (3×3 / 4×4 / 5×5)
  ├── Render/          # Camera, projection, cube renderer
  ├── UI/              # Size/layer/scramble controls, HUD, solving guide
  └── AI/              # Local inference, C# LBL/reduction, verification, and playback controller
ai/                    # Geometric NxN reducer, AlphaCube worker, dependencies and manifest
CubeGame.Tests/        # Unit and local-model integration tests
CubeGame.WinForms/     # Legacy Windows-only prototype (not in solution)
```

Model and code attribution: [AlphaCube](https://github.com/kyo-takano/alphacube), Kyo Takano, MIT license. See [third-party notices](ai/THIRD_PARTY_NOTICES.md).


하단 왼쪽에는 `YYYYMMDD_001` 형식의 버전을 표시합니다. `run-avalonia.sh`는 서울 날짜와 하루 세 자리 성공 빌드 번호를 `version.txt`에 넣고, 빌드 성공 뒤 `build-version.json`에 기록합니다. 날짜가 바뀌면 `001`부터 시작합니다. 타이틀바에는 버전을 넣지 않습니다.

선택 크기는 상태 폴더의 `last-size`에 저장합니다. 재실행 전에 해당 크기의 큐브를 만들고 그 크기의 저장 상태를 읽습니다. **큐브 초기화**는 마지막 크기를 다시 읽어 완성 큐브로 만들고, 크기 버튼·층 조작·솔버의 크기도 함께 맞춥니다. 이전 데스크톱 저장 파일만 있는 첫 업그레이드에서는 가장 최근의 정상 저장 파일로 크기를 복원합니다.

`NearestLblTests`는 1~6단계 판별, 24개 전체 방향, 3×3·4×4·5×5의 마지막 층, 축소/패리티, 취소·불가능 입력과 전략 전달을 검증합니다. `LblChoiceWindowTests`는 두 선택과 취소, 실제 풀기 버튼의 취소 시 배치·준비 수순 보존을 검사합니다.
