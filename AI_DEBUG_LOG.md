# AI 연동 디버깅 기록

## 2026-12-05 모델 없는 LBL 7단계 풀이 추가

오른쪽 **로컬 모델로 풀기** 바로 아래에 **LBL 방식으로 풀기**를 추가했습니다. 로컬 모델·LBL·기록 역순은 하나만 선택하며, 풀이 방식을 바꾸면 준비된 수순을 해제하고 실제 회전 기록은 유지합니다. LBL은 **풀기**로 계산·검증한 뒤 대기하고, **처리**로 실행하며, **중지** 후 남은 수순을 재개합니다. 계산 취소와 오래된 결과 무시, 상태 지문 확인, 최종 여섯 면 검증도 기존 공통 경로를 사용합니다.

`LblCubeSolver`, `LayerByLayerSolver`, `ReductionSolver`, `CubeAlgorithmTools`를 C#으로 구현했습니다. LBL은 Python 환경, 모델 파일, 네트워크, 이동 기록 없이 현재 상태를 풉니다. 3×3은 흰색 아래·초록색 앞의 방향 맞춤을 포함해 흰 십자 → 흰 코너 → 2층 모서리 → 노란 십자 → 노란 면 → 코너 자리 → 모서리 자리 순서입니다. 십자는 네 모서리의 작은 패턴표를 메모리에서 생성하고, 나머지는 내장 가이드의 삽입 공식·Sune/Antisune·A-perm·Ua/Ub를 상황에 맞게 선택합니다. 단계마다 목표와 기존 층 보존을 검사합니다.

4×4·5×5는 센터·날개 모서리·패리티 축소도 C#으로 수행한 뒤 가상 3×3을 LBL로 마무리합니다. 처음 전체 방향을 맞출 때 가상 가운데 층 회전은 원래 큐브의 모든 안쪽 층으로 확장합니다. 원래 크기에서 전체 수순 재생 검증이 통과해야 처리 버튼을 활성화합니다. 배너에는 현재 단계·회전 순번·남은 수를 표시하고, 도움말과 겹치지 않도록 위치를 조정했습니다. 크기 전환 안내도 선택한 LBL/AlphaCube/기록 방식에 맞췄습니다.

무작위 **3×3 360개, 4×4 20개, 5×5 20개**를 모두 풀고 각 LBL 단계 경계에서 십자·아랫층·2층·윗면·조각 위치를 재검사했습니다. 패리티, 모델 경로 미호출, 계산 후 대기, 중지·재개, 방식 전환, 오래된 계산, 불가능한 모서리 뒤집힘 거부도 검사했습니다. 전체 자동 검사 **100개**가 통과했고 최종 빌드도 성공했습니다. 3×3 무작위 세트는 90° 기준 **97~217회, 평균 약 167회**였으며 최단 해법이 아닙니다.

실제 macOS 화면에서 **LBL 157회 수순의 여섯 면 완성**을 확인했습니다. 별도의 12회 마지막 층 상태로 계산 후 대기, **LBL 7단계 · 노란 모서리 자리 / 2 / 12회 · 남은 10회** 중지 배너, 전체 표시 수순 유지, 잔여 10회 재개 및 여섯 면 완성까지 확인했습니다. 갱신된 도움말과 4×4 전환 안내를 확인하고 `./run-avalonia.sh`로 최종 버전을 실행했습니다. 현재 3×3에서 LBL을 선택한 상태이며, UI 확인 전 큐브 상태는 `.run/before-lbl-20261205T065611Z/`에 보관했습니다.

## 2026-12-05 클립보드 붙여넣기와 마우스 시점 회전

**해법 수순 → 복사**는 전체 수순을 시스템 클립보드에 저장하면서 왼쪽 **솔루션 직접 입력**란에도 넣습니다. 상태 코드 복사는 기존대로 6면 텍스트를 복사합니다. 직접 입력 패널에 네이티브 **붙여넣기 / ▶ 실행 / 지우기** 버튼을 배치했습니다. 붙여넣기는 클립보드 텍스트로 입력 내용을 바꾸고 실행은 별도 버튼으로 시작합니다. 빈 클립보드와 읽기 실패는 입력란 아래에 표시하며 입력 내용은 유지합니다. 입력란의 기본 `⌘V` / `Ctrl+V`도 유지합니다.

큐브 중앙 화면에서 오른쪽 마우스 버튼을 누르면 포인터를 캡처하고 이동량에 따라 기존 렌더러의 시점만 회전시킵니다. 버튼 해제와 캡처 손실 모두 드래그를 끝내고 변경한 시점을 저장합니다. 자동 보기 회전은 드래그 시작 시 끕니다. 색 배치·회전 기록·준비된 해법은 바꾸지 않으며, 그려진 HUD의 우클릭은 좌클릭 동작을 실행하지 않도록 분리했습니다. 도움말과 README에도 조작법을 추가했습니다.

빌드와 기존 자동 검사 **76개**가 통과했습니다. `./run-avalonia.sh`로 재실행한 실제 macOS 화면에서 로컬 모델의 26회 해법을 복사해 입력란 자동 반영, 지우기 후 붙여넣기 버튼으로 동일 수순 복원, 다시 지운 뒤 `⌘V`로 동일 수순 복원을 확인했습니다. 입력란을 채우는 동안 큐브는 회전하지 않고 준비된 해법도 유지했습니다. UI 확인 전 저장 상태는 `.run/before-clipboard-view-20261205T063940Z/`에 보관했습니다.

## 2026-12-05 3×3 기본 선택과 4×4·5×5 축소법

시작 크기는 **3×3**으로 유지하고 왼쪽에 **3×3 / 4×4 / 5×5** 선택 버튼을 추가했습니다. `CubeNxN`으로 모델·렌더링·회전·상태 인코딩을 일반화했습니다. 선택한 크기의 모든 층을 섞을 수 있고, 왼쪽 층 회전 버튼으로 바깥층과 안쪽층을 각각 돌립니다. `2R`은 오른쪽 두 번째 층만, `R2`는 바깥층 180도, `2R2`는 두 번째 층 180도입니다. 홀수 크기는 가운데 `M/E/S`도 지원합니다.

4×4·5×5는 현재 스티커만으로 센터 정렬 → 모서리 짝 맞추기 → 필요한 패리티 보정 → 가상 3×3 AlphaCube 마무리를 수행합니다. Python의 기하 모델과 3순환 교환자로 축소하며, 이동 기록이나 외부 대용량 조회표를 사용하지 않습니다. 전체 수순을 원래 크기의 Python 모델에서 재생하고, 별도 C# 모델에서도 여섯 면 완성을 검증한 뒤 표시합니다. **풀기 / 처리 / 중지**는 그대로 분리했고 재생 중 현재 단계와 완료 회전 수를 표시합니다. 수순은 최단 해법이 아니며 무작위 확인 상태에서 약 300~550회의 90도 회전이 나왔습니다.

크기별 상태는 `cube-state.json`, `cube-state-4.json`, `cube-state-5.json`에 따로 저장하며 기존 3×3 저장 파일도 읽습니다. 크기를 바꿀 때 회전 기록과 준비 수순은 초기화합니다. 풀이와 회전 중 크기 버튼은 비활성화합니다. 상태 코드는 각각 54·96·150개 스티커를 표시합니다. 내장 도움말에 **4×4 / 5×5 · 축소법** 탭과 여섯 설명 페이지를 추가했습니다.

빌드 및 자동 검사 **76개**가 모두 통과했습니다. 모든 크기의 각 층 회전·C#/Python 좌표 대조, 4×4/5×5 실제 모델 풀이와 패리티, 중지 후 잔여 수순 재개, 개별 저장, 두 번의 20회 섞기와 40회 역수순 복원을 포함합니다. 추가 Python 확인에서도 4×4·5×5 각각 무작위 40회 섞기 10개씩을 실제 모델로 완성했습니다. 실제 macOS 화면에서 두 크기의 풀이 완료, 단계별 재생, 크기 전환, 96개 상태 안내와 축소법 도움말의 가독성을 확인했습니다. 최종 화면은 3×3으로 전환했습니다. UI 실행 전 저장 상태는 `.run/before-nxn-ui-20261205T062849Z/`에 보관했습니다.

## 2026-12-05 로컬 모델 풀기·처리·중지 분리

로컬 모델 선택 시 **풀기 / 처리 / 중지** 세 버튼을 표시합니다. **풀기**는 모델 계산과 독립 검증 후 `Ready` 상태에서 해법을 보여주며 큐브를 회전시키지 않습니다. **처리**를 눌러야 실제 수순을 실행합니다. 준비된 상태에서 큐브가 바뀌면 기존 수순 처리를 막고 다시 계산하도록 합니다. 기록 역순 모드는 기존 재생 버튼과 중지를 유지합니다.

중지는 전체 표시 수순을 남긴 채 실행을 멈춥니다. 이미 시작한 한 회전이 완료된 뒤에는 **처리**로 남은 회전만 이어서 실행합니다. 준비 수순과 실행 중 수순을 분리하고, 실제 회전 완료 시 진행 위치와 현재 상태 지문을 갱신합니다. 수동 회전·새 섞기·초기화·역수순 미리보기는 로컬 준비 수순을 해제합니다.

빌드와 자동 검사 **48개**가 통과했습니다. 실제 AlphaCube 모델을 사용한 계산 후 대기·명시적 처리·여섯 면 완성 검사, 중지 당시 회전의 완료 후 잔여 수순 재개, 상태 변경 후 잘못된 처리 방지, 오래된 계산과 기록 역순의 혼용 방지를 포함합니다. `./run-avalonia.sh`로 재실행했고 실제 화면에서 세 버튼 배치와 실행 상태별 활성화를 확인했습니다. 재실행 전 큐브 상태는 `.run/cube-state-before-three-buttons-20261205T060604Z.json`에 보관했습니다.

## 2026-12-05 고정·랜덤 회전과 내장 해법 도움말

섞기를 **고정 회전 / 랜덤 회전**으로 분리했습니다. 고정 20회와 랜덤 범위 10~40회를 기본값으로 제공하고 1~1000회에서 입력할 수 있습니다. 랜덤 범위의 양 끝을 포함하며, 서로 다른 값이 가능한 범위에서는 직전 랜덤 횟수와 다른 값을 정합니다. 진행 상황과 누적 기록을 표시하고, 중지 시 진행 중인 한 회전만 마무리합니다.

새 섞기 시작 시 기존 기록을 삭제하던 동작을 수정했습니다. 기록은 애니메이션 시작이 아닌 실제 회전 완료 시 누적됩니다. **기록 역순으로 풀기**를 선택하면 실행 없이 역수순과 횟수만 미리 표시하고, **역수순 재생 시작**으로 실행합니다. 역수순은 완료된 이동만 기록에서 제거하므로 중간에 중지해도 남은 기록이 정확합니다.

`SOLVING_GUIDE.md`와 그림 13개를 어셈블리에 포함했습니다. **해법 도움말 · LBL / CFOP (H)**에서 LBL 7단계와 CFOP 4단계를 별도 탭·목차로 선택하며, 회전 기호·비교·조작 설명도 볼 수 있습니다. SVG를 2배 PNG로 변환할 때 한글 글꼴을 지정했고, 실제 LBL 코너와 CFOP F2L 화면에서 한글과 공식을 확인했습니다.

빌드와 자동 검사 **42개**가 통과했습니다. 자동 검사에서 고정 20회 + 20회가 실행 없는 40회 역수순으로 표시되고 초기 상태로 복원되는 것, 중지 후 잔여 역수순, 랜덤 양 끝·반복 횟수 변경·잘못된 범위, 문서와 모든 그림의 포함을 검증했습니다. 실제 앱에서도 2~3회 범위로 연속 실행해 2회와 3회가 선택되고 누적 기록이 5회 증가한 뒤 역수순 미리보기에 반영되는 것을 확인했습니다. 확인 후 범위를 10~40회로 되돌렸습니다. UI 확인 전 상태는 `.run/cube-state-before-scramble-guide-20261205T055536Z.json`에 보관했습니다.

## 2026-12-05 큐브 풀이 화면 정리

- 왼쪽 수순 입력창의 제목, 입력 영역, 버튼, 상태와 하단 서명을 분리했습니다.
- 오른쪽 상단에 **로컬 모델로 풀기 / 기록 역순으로 풀기** 라디오 버튼을 배치해 하나만 선택되도록 했습니다.
- 요청 당시 로그 대신 매 회전 완료 후 갱신되는 **큐브 현재 상태 코드** 6면을 표시하고, 선택 및 복사를 지원합니다.
- 해법 수순은 진행 메시지와 별도로 보관하고, 중지·완료 후에도 전체 수순을 선택·복사할 수 있습니다. 새 로컬 풀이 시작 또는 큐브 초기화 시 이전 수순을 비웁니다.

빌드 및 자동 검사 **33개**가 통과했습니다. 실제 macOS 화면에서 왼쪽 글자 겹침 해소, 두 풀이 방식의 단일 선택, 갱신된 6면 코드, 중지 안내와 남아 있는 전체 해법, 상태 코드와 해법 각각의 **복사됨** 표시를 확인했습니다. UI 확인 전 저장 상태는 `.run/cube-state-before-ui-check-20261205T053910Z.json`에 보관했습니다.

## 2026-12-05 공개 로컬 모델 연동

사용자 요청에 따라 API 기반의 생성형 AI 대신 공개 사전학습 신경망 **AlphaCube small**을 기본 풀이로 연결했습니다. AlphaCube 0.1.6, PyTorch 2.15.0, NumPy 2.5.5를 별도 `.ai-venv`에 설치하고, 26,721,826바이트 체크포인트를 `.ai-models/small.zip`에 내려받아 GitHub 릴리스의 SHA-256과 대조했습니다. 이 맥에서는 MPS 장치로 추론합니다.

`CubeStateCodec` → JSON/Python worker → AlphaCube neural beam search → C# `CubeVerifier` → 기존 회전 애니메이션 순서입니다. 이동 기록 없이 현재 54개 스티커로 계산하고, 중간층 회전으로 바뀐 중앙 색도 처리합니다. 문장이나 지원하지 않는 wide 표기는 수순으로 파싱하지 않습니다. 실패·취소·계산 중 상태 변경 시 큐브를 자동 조작하지 않습니다. 완료 표시는 실제 여섯 면이 단색인지 확인합니다.

검증에는 모든 기본 면 회전과 무작위 스크램블의 Python/C# 좌표 대조, 실제 체크포인트로 20회 스크램블 풀이, 중간층 회전, 잘못된 응답, 오래된 요청과 취소된 프로세스가 포함됩니다. 기존 OpenRouter 구현은 보존했으나 기본 로컬 풀이와 기록 복원 경로에서 호출하지 않습니다.

빌드와 자동 검사 30개가 통과했습니다. 실제 macOS 앱에서도 MPS 추론으로 16,672개 상태를 탐색해 약 0.7초에 찾은 수순이 C# 검증을 통과했고, 25회의 90도 회전 애니메이션 뒤 **AlphaCube 풀이 완료 · 여섯 면 완성!** 표시를 확인했습니다. 테스트 전 저장 상태는 `.run/cube-state-before-local-ai-20261205T052459521405Z.json`에 보관했습니다.

작성일: 2026-05-25

---

## 문제 1: `KeyNotFoundException` — API 에러 응답 파싱 실패

### 증상
AI 풀기 버튼 클릭 시:
```
The given key was not present in the dictionary
```

### 원인
OpenRouter API가 오류 시 반환하는 JSON 구조:
```json
{"error": {"message": "...", "code": 404}}
```
기존 코드가 `root.GetProperty("choices")` 를 무조건 호출 → `"choices"` 키가 없으면 `KeyNotFoundException` 발생.

### 수정 (`AiSolverService.cs` → `CallAsync`)
```csharp
// 수정 전 (예외 발생)
var choices = root.GetProperty("choices");

// 수정 후 (안전하게 처리)
if (root.TryGetProperty("error", out var errEl))
{
    var msg  = errEl.TryGetProperty("message", out var m) ? m.GetString() : null;
    int code = 0;
    if (errEl.TryGetProperty("code", out var c))
        code = c.ValueKind == JsonValueKind.Number ? c.GetInt32()
             : int.TryParse(c.GetString(), out var n) ? n : 0;
    return $"❌ API 오류 [{code}]: {msg ?? "알 수 없는 오류"}";
}
if (!root.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
    return $"⚠️ 응답 형식 오류\n{json[..Math.Min(json.Length, 80)]}";
```

---

## 문제 2: 404 — Free 모델 폐기

### 증상
```json
{"error":{"message":"No endpoints found for google/gemma-3-27b-it:free.","code":404}}
```

### 원인
기존 모델 3종이 OpenRouter에서 제거됨:
- `google/gemma-3-27b-it:free` ❌ 폐기
- `meta-llama/llama-3.2-11b-vision-instruct:free` ❌ 폐기
- `mistralai/mistral-7b-instruct:free` ❌ 폐기

### 수정
`FreeModels` 배열을 2026-05-25 기준 동작 확인된 모델로 교체:
```csharp
private static readonly string[] FreeModels =
[
    "deepseek/deepseek-v4-flash:free",
    "openai/gpt-oss-20b:free",
    "google/gemma-4-31b-it:free",
    "meta-llama/llama-3.3-70b-instruct:free",
    "meta-llama/llama-3.2-3b-instruct:free",
];
```

---

## 문제 3: 429 — Free 모델 Rate Limit

### 증상
```json
{"error":{"message":"Provider returned error","code":429,"metadata":{"raw":"... is temporarily rate-limited upstream ..."}}}
```

### 원인
Free 모델은 공유 rate limit이 매우 낮아 단일 모델 호출 시 자주 실패.

### 수정 — 모델 순차 Fallback
`CallAsync`를 `FreeModels` 전체를 순회하도록 변경:
- 404 (모델 없음) → 다음 모델로 fallback
- 429 (rate limit) → 다음 모델로 fallback
- 그 외 오류 → 즉시 사용자에게 반환
- 모든 모델 실패 시 → 마지막 에러 메시지 반환

```csharp
foreach (var model in FreeModels)
{
    // ... HTTP 호출 ...
    if (code == 404 || code == 429) { lastError = ...; continue; }
    // 성공 시 return
}
return lastError ?? "❌ 사용 가능한 AI 모델이 없습니다.";
```

---

## 문제 4: AI 모드가 텍스트 조언만 하고 큐브를 실제로 움직이지 않음

### 증상
AI 풀기 버튼 클릭 → 응답 패널에 한국어 설명만 나타남. 큐브는 정지.

### 원인
`SolveController.StartAiOnlyMode()` 가 `onComplete: _ => { IsRunning = false; }` 로
물리 이동 없이 종료. `AiSolverService.GetAiSolutionAsync()` 도 텍스트 조언만 반환.

### 수정 — SubAgent 2단계 파이프라인 구현

**아키텍처 (새 파일/클래스):**

```
AI 풀기 클릭 (UseHistoryMode=false)
    │
    ├─► [Agent 1] AiSolverService.GetCubeAnalysisAsync()
    │       영어 프롬프트로 큐브 상태 분석 (2-3문장)
    │
    ├─► [Agent 2] AiSolverService.GetSolvingMovesAsync()
    │       system 프롬프트: "표기법 토큰만 출력"
    │       user 프롬프트: 분석결과 + 큐브상태
    │       → 예: "R U R' U' R' F R2 U' R' U' R U R' F'"
    │
    ├─► [C# 검증] CubeVerifier.VerifySolution()
    │       Cube3x3 딥카피 → 이동 시뮬레이션 → IsSolved() 확인
    │       ✅ 검증 성공 → Queue<(LayerAxis,int,bool)> → 큐 실행
    │       ❌ 검증 실패 → 힌트 강화 후 Agent2 재시도 (최대 3회)
    │
    └─► 3회 모두 실패 → "기록 역재생 체크박스 ON 권장" 안내
```

**새 파일:**
- `AI/RubikNotation.cs` — 표준 표기법 파서 (U/D/R/L/F/B + '/2, M/E/S)
- `AI/CubeVerifier.cs` — Cube3x3 딥카피 + IsSolved() + VerifySolution()

**수정된 파일:**
- `AI/AiSolverService.cs` — `GetCubeAnalysisAsync()`, `GetSolvingMovesAsync()`, `CallWithSystemAsync()` 추가
- `AI/SolveController.cs` — `StartAiPipelineMode()`, `RunAiPipelineAsync()` 추가
- `MainWindow.cs` — `AiSolve()` 에서 `_cube` 참조 전달

**참고:** Free LLM은 복잡한 큐브를 완전히 풀지 못할 수 있음.
  → 검증 실패 시 "기록 역재생 모드(체크박스 ON)" 권장 메시지 표시

---

## 참고: Free 모델 업데이트 방법

OpenRouter free 모델 목록 확인:
```bash
curl -s "https://openrouter.ai/api/v1/models" \
  -H "Authorization: Bearer $OPENROUTER_API_KEY" | \
  python3 -c "
import json, sys
data = json.load(sys.stdin)
free = [m for m in data.get('data', []) if ':free' in m.get('id','')]
for m in free: print(m['id'])
"
```

특정 모델 동작 확인:
```bash
curl -s -X POST "https://openrouter.ai/api/v1/chat/completions" \
  -H "Authorization: Bearer $OPENROUTER_API_KEY" \
  -H "Content-Type: application/json" \
  -d '{"model":"deepseek/deepseek-v4-flash:free","max_tokens":20,"messages":[{"role":"user","content":"hi"}]}'
```
