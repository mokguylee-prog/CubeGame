# CubeGame 재구현 명세

기준일: **2026-12-11 (Asia/Seoul)**. 구현 기준: 데스크톱 저장소 commit **`9484e812d47e545e681118be18ebbddc6066c80d`** 및 2026-12-11 반영된 데스크톱 UI·현재 포함 리소스. 대상: **CubeGame의 Avalonia 데스크톱 앱**, C#·Python 솔버, 저장 형식, 실행 스크립트, 포함 도움말.

이 문서는 새 디렉터리에서 현재 앱과 같은 화면·좌표·회전·색상 입력·해법·저장 호환성을 구현하기 위한 기준이다. 기존 C#·Python 소스를 읽어야만 알 수 있는 계산 대신 상수·수식·처리 순서를 기록한다. 파일명·클래스명은 책임을 설명하는 이름이며, 원본 소스나 기존 테스트 파일을 확보해야 구현할 수 있다는 뜻이 아니다. 아이콘·도움말 그림과 학습 가중치는 아래에 원본 주소와 해시를 지정한 외부 자산이다. 글꼴 렌더링과 신경망 탐색 결과는 운영체제·가속기에 따라 달라질 수 있다.

형제 디렉터리의 **CubeGame_IPAD·CubeGame_Android**와 구형 WinForms는 이 명세의 대상이 아니다. 현재 데스크톱 동작을 기술하며, 향후 추가할 기능이나 이번 문서 작업의 실행·테스트 결과는 포함하지 않는다. UI 문구는 표시 문자열이고, 의사 코드의 `r`은 큐브 격자 반경, `N`은 한 변의 칸 수다. 별도 표기가 없으면 화면 단위는 DIP, 각도 계산은 라디안, 회전 횟수는 90° 단위다.

## 목차

1. [제품 범위와 불변 조건](#spec-1)
2. [프로젝트 생성과 구성](#spec-2)
3. [큐브 모델과 좌표](#spec-3)
4. [수순 표기와 보기 기준 변환](#spec-4)
5. [렌더링과 애니메이션](#spec-5)
6. [숨은 면 펼치기](#spec-6)
7. [화면 배치와 입력](#spec-7)
8. [조각 색상 변경 계산](#spec-8)
9. [섞기와 회전 기록](#spec-9)
10. [해법 계산·검증·재생](#spec-10)
11. [모델 없는 LBL 알고리즘](#spec-11)
12. [4×4·5×5 축소 알고리즘](#spec-12)
13. [AlphaCube와 설치 프로토콜](#spec-13)
14. [저장과 이전 상태 호환](#spec-14)
15. [도움말과 정적 자산](#spec-15)
16. [빌드·실행과 구현 경계](#spec-16)
17. [도움말 원문과 화면 문자열](#spec-17)

<a id="spec-1"></a>

## 1. 제품 범위와 불변 조건

- C#/.NET 9 + Avalonia 12.0.3 데스크톱 앱이다. `DrawingContext`에 직접 3D를 투영한다.
- 3×3·4×4·5×5를 지원한다. 시작·초기화 크기는 마지막 선택 크기다. 선택 이력이 없으면 3×3이며, `last-size`가 없고 이전 데스크톱 저장만 있으면, JSON으로 읽히고 `Size`가 파일명 크기와 같은 크기별 저장 파일 중 UTC 수정시각이 가장 늦은 크기로 복원한다(조각 배치는 검사하지 않음, 14.2). 크기별 배치와 시점을 별도로 저장한다.
- 표준 모델은 U 흰색 / D 노랑 / F 녹색 / B 파랑 / R 빨강 / L 주황. **GUI 초기 배치**는 모델을 전체 회전해 U 흰색 / F 주황 / R 녹색으로 만든다.
- **보기 변경** 첫 행은 `시점 초기화`, `녹색 정면` 두 버튼이며, 다음 넓은 행에는 `위아래 바꿈`이 있다. 자동 회전도 보기 변경 그룹에 있으며, 큐브 초기화는 큐브 섞기 그룹 하단에 있다. 첫 보기 버튼은 주황 F·녹색 R, 두 번째는 녹색 F·빨강 R 수순 기준을 선택한다. 녹색 왼쪽·빨강 오른쪽 선택 버튼은 없다.
- 보기·줌·숨은 면 펼치기는 물리 배치와 기록을 바꾸지 않는다. 시점 초기화와 큐브 초기화는 서로 다른 동작이다.
- 스티커 하나를 눌러 편집한다. 센터는 고정이다. 면 전체 재색칠이나 사용자별 특정 칸 보정은 없다.
- 3×3은 직접 지정한 칸을 누적 제약으로 기억하고 합법적인 전체 조각 배치를 계산한다. 4×4·5×5는 같은 종류 조각의 합법적인 3순환으로 편집한다.
- 솔버 모드는 `로컬 모델로 풀기`, `LBL 방식으로 풀기`, `CFOP 방식으로 풀기`, `기록 역순으로 풀기`. CFOP는 실제 계산 모드이며 F2L 쌍 맞추기와2-look OLL/PLL을 사용한다.
- 로컬 모델/LBL/CFOP의 **풀기**는 계산만 한다. 원래 크기의 C# 큐브에서 검증한 뒤 스텝 패널의 **순방향**(기존 처리)으로 재생하고 **역방향**으로 되감는다. 중지·이전·다음·완료 후에도 전체 수순을 유지한다.
- 횟수는 90° 단위다. `R2`는 두 회전이며 두 회전 동안 같은 기호를 **노란 배경·검은 글자**로 강조한다.
- Select/점수/Match/Standard Cube/Current Cube/dummy/녹색 기준 체크박스/큐브 위 U·L·F 레이블은 제거된 기능이다. 전역 Space/R/1/2 단축키도 없다.
- `CubeGame.WinForms`(솔루션 밖)와 `AI/AiSolverService.cs`는 이전 구현 보관용이다. AiSolverService.cs는 앱 폴더에 있어 SDK 기본 glob으로 컴파일되지만 어디서도 참조하지 않는다(HttpClient·OpenRouter 키 사용 코드). 재구현 시 생략해도 된다. 외부 대화형 AI/API 키는 필요 없다.

### 1.1 처음 실행할 때의 상태

다음은 사용자 저장 파일이 전혀 없는 경우다. 자동 상태 저장을 이미 한 경우의 복원 순서는 14절을 따른다.

| 항목 | 초기값 |
|---|---|
| 큐브 | 3×3 완성 상태, U 흰색·D 노랑·L 파랑·R 녹색·B 빨강·F 주황 |
| 보기·수순 기준 | Reference 선택, 기본 기울기, Zoom=1(100%) |
| 자동 보기 회전 | 꺼짐 |
| 풀이 방식 | 로컬 모델로 풀기. 모델 준비 상태는 백그라운드에서 확인 |
| 섞기 | 고정 회전 선택, 25회. 랜덤 입력은 최소 10·최대 100, 양 끝 포함 |
| 해법·기록·직접 입력·지정 조건 | 모두 비어 있음 |
| 스텝·색상창·숨은 면·경고·도움말 | 모두 닫힌 상태. 스텝은 수순 준비·계산·애니메이션 섞기 시 표시 |
| 재생 속도·스텝 위치 | 1×, 표시할 때 보드 오른쪽 위에 배치 |
| 창 | 클라이언트 1160×900, 최소 1080×880, 화면 가운데 |

실제 배치를 바꾸는 동작은 층 회전·섞기·색상 편집·수순 재생/위치 이동·크기 변경/불러오기·큐브 초기화다. 카메라 드래그·방향키·보기 버튼·위아래 바꿈·줌·면 펼침은 배치에 적용하는 회전 수순을 만들지 않는다. 별도 점수·시간 제한·스테이지 클리어 화면은 없고, 풀이 완료는 오른쪽 상태 문구와 스텝 패널로 표시한다. 효과음·배경음·진동·실행 취소 전용 버튼도 없다. 되돌리기는 준비된 수순의 이전/역방향 또는 기록 역순 모드로 제공한다.

### 1.2 서로 독립적으로 유지할 상태

| 상태 | 의미 | 수명 |
|---|---|---|
| 물리 큐브 | 정수 좌표와 실제 스티커색. 솔버·저장의 원본 | 크기별 자동 저장 |
| 카메라 | 현재 basis·Zoom. 실제 조각을 회전하지 않음 | 크기별 저장 |
| 선택 보기·표기 프레임 | Reference/GreenFront 및 표시 축. 자유 드래그 후에도 선택은 유지 | 크기별 저장 |
| 직접 지정 조건 | 3×3에서 사용자가 확인한 실제 칸·면·색 | 큐브와 함께 저장·층 회전에 따라 이동 |
| 회전 기록 | 현재 세션에서 commit한 quarter-turn stack | 메모리만. 재실행·크기 변경·실제 색 변경·초기화·JSON 불러오기로 비움 |
| 준비된 수순 | 원본 모델 좌표 moves·단계 경계·현재 커서·출발 배치 fingerprint | 메모리만. 새 계산/모드 변경/초기화로 교체 |
| 직접 입력 문자열 | 사용자가 입력하거나 복사한 표시 기준 수순 | 메모리만. 크기 전환만으로 입력란을 자동으로 비우지 않음 |
| 화면 설정 | 스텝 위치·재생 속도·창 크기/위치/상태 | 크기와 무관한 ui-settings.json |

카메라에서 가장 정면인 면, 선택한 수순 기준의 F, 실제 모델의 Front는 서로 다를 수 있다. 이를 하나의 변수로 합치지 않는다. 커서를 0으로 돌려도 해당 수순의 출발 배치로 돌아갈 뿐 큐브를 완성 배치로 초기화하지 않는다.

<a id="spec-2"></a>

## 2. 프로젝트 생성과 구성

### 2.1 버전과 빌드 계약

| 구성 | 고정값 |
|---|---|
| SDK/대상 | .NET SDK 9 / net9.0 |
| 앱 | WinExe, Nullable enable, assembly/root namespace CubeGame.Avalonia |
| Avalonia 패키지 | Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter 모두 12.0.3 |
| 진단 | AvaloniaUI.DiagnosticsSupport 2.2.1; 비 Debug는 IncludeAssets=None, PrivateAssets=All |
| 테스트 | net9.0, Nullable/ImplicitUsings enable, IsPackable=false, 앱 ProjectReference |
| 테스트 패키지 | Avalonia.Headless 12.0.3, xunit 2.9.2, runner.visualstudio 2.8.2, Microsoft.NET.Test.Sdk 17.12.0, coverlet.collector 6.0.2 |
| 선택적 Python | 3.11–3.13, alphacube==0.1.6, torch==2.15.0, numpy==2.5.5 |
| 그림 재생성 시만 | CairoSVG 2.8.2 + cairo |

`CubeGame.sln`에는 **CubeGame.Avalonia와 CubeGame.Tests 두 프로젝트**를 포함한다. Debug/Release × Any CPU/x64/x86 솔루션 구성을 각 프로젝트 Any CPU에 연결한다. 앱은 `[assembly: InternalsVisibleTo("CubeGame.Tests")]`를 선언한다.

하단 왼쪽 앱 버전은 `AppVersion.Display`로 표시한다. `version.txt`를 `CubeGame.BuildVersion` 이름으로 임베드하고 Trim해서 읽는다. 리소스가 없으면 `InvalidDataException("빌드 버전 정보가 없습니다.")`. `run-avalonia.sh`는 빌드 전 `scripts/build-version.py prepare`, 성공 후 `commit`을 실행한다. Python은 `Asia/Seoul` 날짜 `YYYYMMDD`와 `build-version.json`의 같은 날짜 마지막 성공 번호+1을 `NNN`(001–999)로 준비한다. 다른 날짜면001이다. 준비는 `version.txt`만 갱신하며, 성공한 경우에만 `{date,build}` 카운터를 기록한다. `build-version.json`이 없으면 001부터. 번호가 999를 넘으면 `하루 빌드 번호는 001~999 범위입니다.`로 종료. commit은 version.txt가 `\d{8}_\d{3}`인지 검사하고 아니면 `빌드 버전 형식이 올바르지 않습니다.`로 종료. json은 indent=2+끝 개행,version.txt도 끝 개행. 인자 오류는 `사용법: build-version.py prepare | commit`. 문서 갱신 시 `version.txt`는 `20261207_005`,카운터는 `{"date":"20261207","build":5}`다. 버전은 게임 상태가 아니라 빌드 메타데이터다.

### 2.2 경로와 책임

```text
CubeGame.sln
CubeGame.Avalonia/
  Program.cs, App.axaml, App.axaml.cs, AppVersion.cs
  MainWindow.axaml, MainWindow.cs, app.manifest, CubeGame.Avalonia.csproj
  build-app-bundle.sh, Properties/AssemblyInfo.cs, Math/Vector3.cs
  Scene/{Cubie,CubeNxN,Cube3x3,LayerAxis,CubeFaceLayout,CubeColorScheme}.cs
  Render/{Camera,ViewState,LayerTurnAnimation,CubeViewPreset}.cs
  Render/CubeRenderer{,.ViewPresets,.ViewTransition,.Layout,.FacePeek}.cs
  Game/{Input,GameState,ScrambleSettings}.cs
  AI/{RubikNotation,CubeNotationFrame,CubeNotationReference,CubeStateCodec,CubeVerifier}.cs
  AI/{CubeAlgorithmTools,CubeColorInput,CubieColorEditor}.cs
  AI/{LocalCubeSolver,LocalModelSetup,LayerByLayerSolver,LblCubeSolver,ReductionSolver}.cs
  AI/{CfopSolver,CfopCubeSolver,TeachingCubeSolver,LblStageAnalysis}.cs
  AI/{SolveController,CubeSolvePanel,SolutionPanelOverlay,SolutionNotationLayout}.cs
  AI/AiSolverService.cs   (보관용, 참조 없음)
  Game/{CubeStateStore,UiSettingsStore,CubeSizeStore}.cs
  UI/{Overlay,CubeSizePanel,ScramblePanel,ViewPresetPanel,LayerControlPanel}.cs
  UI/{FacePeekPanel,StickerColorPicker,PlaybackBanner,SolvingGuide,SolvingGuideWindow}.cs
  UI/{ViewNudgePanel,LblSolveChoiceWindow,LayerControlDrawer,CubeResetConfirmation}.cs
  Assets/{icon.png,icon.icns,Guide/*.png}
CubeGame.Tests/*.cs, CubeGame.Tests.csproj
ai/{solve_cube,nxn_cube,reduction,prepare_model}.py
ai/{requirements.txt,model-manifest.json,THIRD_PARTY_NOTICES.md}
docs/SOLVING_GUIDE.md, docs/img/*.svg
docs/{make_cube_svgs,render_guide_assets}.py
run-avalonia.sh, setup-local-ai.sh, scripts/build-version.py
version.txt, build-version.json, README.md, SPEC.md, AGENTS.md
```

네임스페이스는 `CubeGame.Avalonia.Scene/Render/Game/AI/UI`로 나눈다. 예외로 `Math/Vector3.cs`의 Vector3는 `CubeGame.Avalonia`에 둔다. `PointF`는 Render, `FaceDir`는 Scene이다. Cube3x3는 CubeNxN(3)의 호환 파생형이다. MainWindow는 조작·타이머·native 컨트롤 연결, 모델은 정수 회전, renderer는 비파괴 시점, SolveController는 비동기 검증과 재생 상태를 맡는다.

### 2.3 시작과 리소스

STAThread Main은 `BuildAvaloniaApp().StartWithClassicDesktopLifetime(args)`를 호출한다. AppBuilder 순서는 Configure<App>→UsePlatformDetect→Debug만 WithDeveloperTools→WithInterFont→LogToTrace. App은 XAML을 읽고 ClassicDesktopLifetime.MainWindow에 new MainWindow를 넣는다. App.axaml은 RequestedThemeVariant=Default, FluentTheme. MainWindow.axaml은 x:Class=CubeGame.Avalonia.MainWindow, `Title="3D Cube Game Simulator"`, `d:DesignWidth=800 d:DesignHeight=640`인 내용 없는 Window이며 내용은 C#에서 만든다. 생성자가 시작 크기를 읽은 직후 제목을 `3D Cube Game Simulator · N×N`으로 바꾼다.

```xml
<!-- 앱 csproj의 속성/리소스. 패키지는 위 표의 버전으로 추가한다. -->
<PropertyGroup>
  <OutputType>WinExe</OutputType><TargetFramework>net9.0</TargetFramework>
  <Nullable>enable</Nullable><ApplicationManifest>app.manifest</ApplicationManifest>
  <AvaloniaUseCompiledBindingsByDefault>true</AvaloniaUseCompiledBindingsByDefault>
  <AppIcon>Assets/icon.icns</AppIcon>
</PropertyGroup>
<ItemGroup>
  <AvaloniaResource Include="Assets/icon.png" />
  <EmbeddedResource Include="../version.txt" LogicalName="CubeGame.BuildVersion" />
  <EmbeddedResource Include="../docs/SOLVING_GUIDE.md" LogicalName="CubeGame.Guide.Document" />
  <EmbeddedResource Include="Assets/Guide/*.png" LogicalName="CubeGame.Guide.Image.%(Filename)%(Extension)" />
</ItemGroup>
```

Windows manifest identity=CubeGame.Avalonia.Desktop version1.0.0.0, supportedOS=`{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}`. 아이콘 URI는 `avares://CubeGame.Avalonia/Assets/icon.png`; 실패는 창 생성을 막지 않는다.

<a id="spec-3"></a>

## 3. 큐브 모델과 좌표

### 3.1 열거형·배색

| FaceDir 숫자 | 이름/문자 | 법선 | Reset | GUI ResetForPlay |
|---|---|---|---|---|
| 0 | Right/R | (+1,0,0) | R | G |
| 1 | Left/L | (−1,0,0) | O | B |
| 2 | Up/U | (0,+1,0) | W | W |
| 3 | Down/D | (0,−1,0) | Y | Y |
| 4 | Front/F | (0,0,−1) | G | O |
| 5 | Back/B | (0,0,+1) | B | R |

LayerAxis X=0,Y=1,Z=2. CubeViewPreset Reference=0,GreenFront=1,GreenRed=2. GreenRed는 기존 저장 데이터 및 좌표계 호환용이며 UI 선택 버튼은 없다.

| 선택 순서/이름 | 코드 | RGB | ARGB |
|---|---|---|---|
| 흰색 | W | 255,255,255 | #FFFFFFFF |
| 노랑 | Y | 255,230,0 | #FFFFE600 |
| 초록 | G | 50,200,50 | #FF32C832 |
| 파랑 | B | 50,100,255 | #FF3264FF |
| 빨강 | R | 200,50,50 | #FFC83232 |
| 주황 | O | 255,150,0 | #FFFF9600 |

반대색은 W↔Y,G↔B,R↔O다. 색과 면 이름은 별개다. 내부 면은 Colors.Transparent(A=0).

### 3.2 격자·조각

```text
N ∈ {3,4,5}
step = N이 짝수이면2, 아니면1
r = N이 짝수이면 N−1, 아니면 floor(N/2)
layers[i] = −r+i·step, i=0..N−1
index(q)=(q+r)/step; q가 layers에 속할 때만 유효
```

layers는 3:[−1,0,1],4:[−3,−1,1,3],5:[−2,−1,0,1,2]. CubeNxN은 내부를 포함한 N³개의 Cubie를 가진다. Cubie는 GX/GY/GZ:int와 FaceColors:Color[6], WorldPos=(GX,GY,GZ). AllCubies는 `for x, for y, for z`(각 인덱스 오름차순, z가 가장 안쪽 루프) 순서다. 경계 면 방향에만 색이 있으며 스티커 수3=꼭짓점,2=모서리,1=센터,0=내부다.

Reset은 표준 배색 새 조각 생성. ResetForPlay는 Reset 후 **모든 Y층을 false로 한 번씩** 돌린다. Restore는 N³개·유효 좌표·중복 없음 검증 후 넣는다. Clone은 색 배열까지 깊게 복사한다.

### 3.3 단일 회전 정의

Clockwise=true는 양의 축 회전이다. 해당 N²개를 먼저 수집→위치·색 법선 변환→목적지 격자에 배치한다. 중간층도 실제 회전한다.

| 축 | true | false |
|---|---|---|
| X | (x,−z,y) | (x,z,−y) |
| Y | (z,y,−x) | (−z,y,x) |
| Z | (−y,x,z) | (y,−x,z) |

스티커 법선을 같은 식으로 회전해 새 FaceDir에 옮긴다. 실제 모델은 시각 애니메이션 완료 때만 변경한다.

### 3.4 면 행·열 매핑

각 면을 바깥에서 정면으로 볼 때 위 왼쪽부터 행 우선이다. row=i,col=j,a=layers[j],b=layers[i]에 대해:

| 면 | (X,Y,Z) |
|---|---|
| U | (a,r,−b) |
| D | (a,−r,b) |
| L | (−r,−b,−a) |
| R | (r,−b,a) |
| B | (−a,−b,r) |
| F | (a,−b,−r) |

B·D를 임의로 좌우 반전하지 않는다. 펼친 면 편집도 같은 매핑이다.

코드 면 순서는 **UDLRBF**. CaptureFaces는 면마다 행 구분 없는 N² 문자열, Describe는 `U: WWW|WWW|WWW` 형태 여섯 줄. Fingerprint는 UDLRBF 문자열을 구분자 없이 연결한다. Encode는 스티커가 3.1 표의 ARGB와 정확히 같아야 하며,그 외 색이나 A=0이면 `InvalidOperationException("큐브 표면에 올바르지 않은 색 또는 빈 스티커가 있습니다.")`(Import는 ArgumentException으로 바꿔 던진다). Decode는 공백/`|` 제거·대문자화 후 여섯 키,면마다 N²,각 색 N²,홀수 크기 센터6색 서로 다름을 검사한다. 이 검사는 물리적 풀림 가능성 검사가 아니다.

IsSolved는 각 면 정확히 N²개의 불투명 스티커가 같은 RGB인지 검사한다. 특정 색이 특정 모델 면에 있어야 하는 조건은 없다. VerifySolution은 Clone에 수순을 적용해 IsSolved한다.

<a id="spec-4"></a>

## 4. 수순 표기와 보기 기준 변환

### 4.1 문법

```regex
^(?<depth>[1-5]?)(?<face>[UDRLFBMES])(?<suffix>2'?|')?$
```

공백 토큰, `’/′`→ASCII `'` 정규화. R/U/R'/R2/R2'/2R/2R2/2R2' 허용. 빈 수순·소문자·wide·x/y/z·괄호·쉼표는 사용자 입력에서 거부한다. 실패하면 부분 move를 비운다.

- R/L/M=X,U/D/E=Y,F/B/S=Z. 양의 면은 U/R/B.
- depth 기본1,최대N. layer=(양의 면?+1:−1)·(r−(depth−1)·step).
- M/E/S는 layer0,홀수만 허용,숫자 접두사 불가. 기준 방향은 false.
- Clockwise=(양의 면 여부 != 프라임 여부). suffix2는 같은 방향 90° move 두 개. `2'` 방향 보존.
- 출력은 layer 부호에서 가까운 면을 고르고 depth=(r−abs(layer))/step+1. layer0은 M/E/S. 일반 move 목록은 180°로 자동 압축하지 않는다.

### 4.2 프레임 계산

자유 카메라와 수순 기준은 분리한다. 층 버튼·수순·복사·직접입력·상태코드·숨은면 레이블·기본 방향은 선택 기준을 공유한다. 키보드 층 키만 화면 축을 사용한다(7.4).

프레임은 모델 좌표의 세 정수 단위벡터 right/up/back이다. Identity=(X,Y,Z).

```text
p_display=(dot(p,right),dot(p,up),dot(p,back))
p_model=right·p_display.x+up·p_display.y+back·p_display.z
```

move의 양의 축 벡터를 변환한 결과가 sign·새축이면 layer*=sign,sign<0이면 Clockwise 반전. 면도 법선을 변환한다. 입력은 역변환이다. 문자열은 공백을 보존하며 토큰별 변환한다. 두 quarter인 토큰은 결과 뒤 `2`/`2'`를 유지한다. TokenSpan(Start,Length,FirstTurn,TurnCount)으로 노란 강조와 quarter index를 연결한다.

녹색 프레임은 **빨강 센터 법선=right,흰 센터 법선=up,녹색 센터 법선=front,back=−front**. 홀수는 정중앙,4×4는 한 면의 센터 네 칸 모두 같은 색일 때만 검출한다. cross(right,up)=−front 및 front⊥up 검사. 복원 배열은9개,값−1/0/1,각 벡터 단위,right⊥up,cross(right,up)=back 검사.

초기 GUI(Reference·ResetForPlay)는 ReferenceFront가 Identity라 raw=display다. ResetForPlay 상태에서 **녹색 정면**을 고르면 프레임 right=(0,0,1),up=(0,1,0),back=(−1,0,0)이고 raw F/R/B/L→display L/F/R/B,U/D 유지. 예: raw R→F,F→L,B→R,M→S'. 글자만 바꾸지 말고 축 부호까지 계산한다.

### 4.3 보기 버튼과 기준의 원자적 변경

| preset | 기준 | 카메라 |
|---|---|---|
| Reference | 현재 센터의 흰 U·주황 F·녹색 R 프레임(`ReferenceFront`). 센터가 표준이면 Identity 인스턴스,판별 불가(혼합 센터)면 Identity | viewX/Y/Z=DefaultView(frame.ToDisplay(UnitX/Y/Z)). Identity면 ResetViewAngle 호출 |
| GreenFront | 현재 녹색 프레임 | viewX/Y/Z=RotateY(RotateX(frame.ToDisplay(UnitX/Y/Z),−25°),+20°)(DefaultView·RotateZ 없음). 원근(가장자리 약18°)을 보정해 화면에서 약15° 기울어 보이며 윗면·오른쪽 면이 살짝 보인다 |
| GreenRed (구형 저장 호환) | 현재 녹색 프레임 | viewX/Y/Z=DefaultView(frame.ToDisplay(UnitX/Y/Z)). 새 UI 선택 버튼 없음 |

주의: 카메라 basis에는 ToModel이 아니라 **ToDisplay**를 쓴다(반대로 쓰면 시점이 뒤집힌다).

ActiveFrame=Enabled?GreenFrame:ReferenceFrame. Reference는 실패하지 않는다. ReferenceFrame이 Identity가 아니면 `ReferenceNotationFrame:int[9]`로 저장·복원하고(없으면 Identity),상태 코드·라벨·수순 표시·입력 변환은 ActiveFrame을 그대로 따른다. RestoreSelectedView는 Reference일 때도 센터에서 다시 잡는다.

명시적 버튼을 누르면 먼저 색상창을 닫고 진행 중 위아래 바꿈을 취소(`_flipRemaining=0`)한 뒤 센터를 다시 검출한다. 실패하면 기존 시점·프레임·숨은 면을 유지하고 상태 문구 `센터색이 섞여 있어 녹색·빨강 기준 시점을 정할 수 없습니다. 시점 초기화 또는 마우스 드래그를 사용하세요.`를 표시한다. 성공하면 숨은 면/색상창 닫기,자동 회전 끄기,선택 버튼 파란색,저장,큐브 focus. 기존 입력이 유효하면 이전 표시→모델→새 표시로 변환한다. 배치·줌·제약·해법 큐·커서·기록은 유지한다. 재생 중에도 바꿀 수 있으며 실제 큐는 모델 좌표다.

보기 버튼은 카메라를 즉시 바꾸지 않는다. 적용 전 basis를 기억하고 목적지를 설정·저장한 뒤 `AnimateViewFrom(prev)`로 R=Σto_i⊗from_i의 축·각(가장 짧은 회전,≈π는 (R+I)/2로 축)을 0.45초 smoothstep으로 Rodrigues 회전한다. CaptureView는 애니메이션 중에도 목적지를 돌려주고,Rotate·반전·RestoreView·ResetViewAngle·SetViewPreset은 남은 애니메이션을 목적지에서 끝낸다.

행렬에서 `θ=acos(clamp((trace(R)−1)/2,−1,1))`로 구한다. θ<0.001이면 즉시 종료한다. sinθ>0.01이면 축은 `(R21−R12,R02−R20,R10−R01)/(2sinθ)`다. 그 외 xx=(R00+1)/2,yy=(R11+1)/2,zz=(R22+1)/2 중 최대 대각에 해당하는 대칭 열을 쓴다. X열은 `(xx,(R01+R10)/4,(R02+R20)/4)`,Y열은 `((R01+R10)/4,yy,(R12+R21)/4)`,Z열은 `((R02+R20)/4,(R12+R21)/4,zz)`이며 마지막에 정규화한다. 시작 basis 각 열을 이 축으로 `θ·smoothstep(t)`만큼 회전하고,마지막에는 계산 오차 누적 대신 목적지 basis를 그대로 넣는다.

**위아래 바꿈**(보기 패널 두 번째 버튼 행 전체 폭)은 preset이 아니다. 큐브를 위아래로 뒤집어(흰색↔노랑) 보여 준다. `UpsideDownFlipAxis`=화면 Y 성분이 가장 큰 축(위아래)을 제외하고 화면 Z(깊이) 성분이 가장 큰 큐브 축(정면). `RotateAboutModelAxis(axis,δ)`는 view basis에서 그 축을 제외한 두 열 a=(k+1)%3,b=(k+2)%3을 va'=va·cos+vb·sin,vb'=vb·cos−va·sin으로 바꿔 모델 축 둘레 회전처럼 보이게 한다. 정면 면·기울기는 유지되고 위/아래·좌/우 면이 바뀐다. 틱당 최대0.13rad 애니메이션,누를 때마다 +π 누적(진행 중에는 같은 축),끝나면 저장한다. 기준·preset·선택표시·배치·해법은 바꾸지 않으며 preset 선택·JSON 불러오기·큐브 초기화는 진행 중 반전을 취소한다. 숨은 면/색상창을 닫고 자동 회전을 끈다.

선택 뒤 센터 이동으로 프레임을 자동 갱신하지 않는다. preset을 드래그 카메라와 별도 저장한다. 초기화·크기 전환은 RestoreSelectedView로 preset과 기준을 함께 적용한다. 혼합4×4 센터면 저장한 프레임을 유지한다. 시작 시 저장 카메라는 그대로 복원하고 자동 회전은 꺼둔다.

<a id="spec-5"></a>

## 5. 렌더링과 애니메이션

### 5.1 카메라

Vector3는 float 연산,Length,Normalized,Dot,Cross,RotateX/Y/Z. 각도 radian,3.3절을 연속 각도로 확장한다.

```text
DefaultView(v)=RotateZ(RotateY(RotateX(v,−.60),+.47),−.19)
viewX/Y/Z=DefaultView(UnitX/Y/Z)
RotateView(p)=viewX·p.x+viewY·p.y+viewZ·p.z
Rotate(dx,dy): 각 basis에 RotateX(dx) 후 RotateY(dy)
Camera.Position=(0,0,−6),Target=0
Forward=normalize(Target−Position)
Right=normalize(cross((0,1,0),Forward)),Up=normalize(cross(Forward,Right))
dir=viewWorld−Position;depth=dot(dir,Forward)
depth<=0이면 screen=(0,0),depth=−1
scale=min(w,h)·.1232·Zoom;perspective=6/depth
cx=w/2+10;cy=h/2+18
sx=cx+dot(dir,Right)·scale·perspective
sy=cy−dot(dir,Up)·scale·perspective
```

Fov60/Near.1/Far100 필드는 현재 투영식에서 사용하지 않는다. Zoom=.4~2.5,기본1. 휠은 `Zoom*=1.12^clamp(delta,−20,20)` 후 clamp. 비정상 delta 무시. 마지막 입력250ms 후 저장. 시점 초기화·큐브 초기화 모두 줌 유지(초기화는 ResetViewAngle만 호출). 크기 전환은 ResetView()로 Zoom=1로 만든 뒤 그 크기의 저장 View가 있으면 그 Zoom을 복원한다.

### 5.2 도형

조각 중심=grid·3/(N·step),반변 s=.45·3/N. 정점 번호 bit0/1/2가 각각 +X/+Y/+Z,꺼지면−s. 면 정점 R[1,3,7,5],L[4,6,2,0],U[2,3,7,6],D[4,5,1,0],F[0,1,3,2],B[5,4,6,7]. 층 변환 후 view를 적용한다. 법선Z≥−.02 또는 A0 면은 제외한다.

투영 quad를 중심 기준 .88배 inset. 꼭짓점마다 양옆 변 길이 중 작은 것의10% 지점까지 잘라 원 꼭짓점을 제어점으로 QuadraticBezier 연결. 평균 depth 내림차순 painter. Fill=A245+원색,outline RGB220 두께1.2,선택 Yellow3. 별도 검정 본체는 없다. 같은 둥근 경로를 역순 FillContains해 실제 Cubie/FaceDir를 반환한다.

빛 방향·재질·그림자에 따라 스티커 RGB를 바꾸지 않는다. 도형에는 원색과 고정 alpha만 적용하고,조각 사이 틈으로 배경이 보인다. 현재 정면은 여섯 면 법선을 카메라 basis로 옮겼을 때 Z가 가장 작은 면이다. 동률이면 FaceDir 열거 순서에서 먼저 나온 면을 고른다. 그 실제 면을 선택 표기 프레임으로 변환한 뒤 F/B/L/R/U/D로 표시한다. 하단 현재 정면 문구의 좌표는 고정 보드 중심을 따르고,스텝 회피로 큐브가 이동해도 문구는 함께 이동하지 않는다.

### 5.3 시간과 commit

16ms DispatcherPriority.Render 타이머. progress+=수동/3솔버 .042,섞기 .13,4·5솔버 .22. clamp1. ease=t²(3−2t),angle=ease·π/2·(cw?+1:−1). 완료 때 모델 회전→제약 회전→기록 push/pop→재생 커서 갱신→저장. 그 뒤 다음 큐. 섞기가 솔버보다 우선. 중지는 이미 진행 중인 한 회전의 commit을 취소하지 않는다.

현재 구현은 타이머의 실제 경과시간으로 층 회전을 보정하지 않는다. 위 증가량은 **tick당 값**이며,면 열기·카메라 전환·레이아웃 이동에는 각 tick에 고정 0.016초를 전달한다. 재생 배속은 솔버에서 나온 회전이고 섞는 중이 아닐 때만 곱한다: increment=min(1,base·배속). 각 층 turn은 `Axis,Layer,Clockwise,Progress`를 갖고 `Progress=0`에서 시작한다. 모델 좌표가 선택 층인 조각에만 위치와 정점 상대벡터 및 법선을 같은 각도로 회전해 그린다. commit 전 상태 코드는 이전 배치이고,완료 시 한 번 갱신한다. 큐브 초기화는 진행 중 회전 자체를 폐기하므로 중지 버튼과 다르다.

한 tick의 순서는 줌 지연저장 확인→면 열기/카메라 전환/레이아웃 이동→위아래 바꿈→방향키/자동 보기 회전→층 turn 진행·commit→대기 seek 적용→저장→다음 turn 시작→native 패널 상태 갱신이다. 색상창이 열려 있으면 면 열기와 방향키/자동 보기 회전은 진행하지 않지만 렌더 타이머 자체는 계속 돈다.

<a id="spec-6"></a>

## 6. 숨은 면 펼치기

### 6.1 동적 버튼

R/L,U/D,F/B 쌍마다 view normal Z가 더 큰 면을 고른다(동률이면 두 번째). 셋 중 abs(Y)가 가장 큰 면을 수직 슬롯에 놓고(동률이면 R/L,U/D,F/B 쌍 순서로 앞의 면,stable 정렬) Y≥0이면 위,아니면 아래. 나머지 둘을 view normal X 오름차순으로 좌/우 배정한다. 숨은 면 세 개만 표시한다.

기본 주황 기준에서 오른쪽이 보이면 왼쪽=L·오른쪽=B,왼쪽이 보이면 왼쪽=B·오른쪽=R. 실제 PeekFace와 화면 ExpandedSide는 분리한다. B도 양쪽에서 열린다. 오래된 버튼이 더는 숨은 면이 아니면 무시한다. 이름만 수순 프레임으로 변환한다.

CubeView가 w<900 또는 h<700이면 버튼을 하나도 만들지 않는다. 접힌 상태 버튼(96×32) 위치: Left=(assembly.Left−96−18,sideY),Right=(assembly.Right+18,sideY),Above=(Center.X−48,Top−32−18),Below=(Center.X−48,Bottom+18),모두 viewport 안으로 clamp. sideY=assembly.Top+0.72·Height−16(가운데보다 아래). 접힌 상태의 버튼 Rect를 기억해 두고,펼친 면의 접기 버튼은 그 자리에 둔다. 펼친 면·몸체(+8)·다른 버튼(각각 Inflate(4))과 겹치면 같은 x에서 max(flap,body).Bottom+8 또는 min(...).Top−32−8 중 원래 y에 더 가까운 빈 자리,둘 다 막히면 예전 위/아래 배치(y는 assembly 기준 Bottom+18 또는 Top−50).

버튼(`UI/FacePeekPanel`,Canvas): 라벨은 표시 프레임 면 기준 `왼쪽 L/오른쪽 R/뒷면 B/아래 D/위 U/앞면 F`,펼친 면은 뒤에 ` 접기`. FontSize12,Padding(8,5),글자 White,BG RGB31,47,68(펼친 면 RGB26,106,145). tooltip `이 방향으로 면을 약 45도 펼칩니다. 다시 누르면 접힙니다. 펼친 칸을 눌러 색상을 변경하세요.`,접근성 이름 `{앞면 F|뒷면 B|왼쪽 면 L|오른쪽 면 R|윗면 U|아랫면 D} 펼치기/접기`. 색상창 열림·섞는 중·층 회전 중·솔버 실행 중에는 비활성.

### 6.2 힌지 수학

숨은 면 법선 n과 직교하는 인접 면 중 view Z≤.02인 후보(없으면 전체)를 고른다. view(n+a)를 슬롯 바깥으로 가장 크게 하는 인접 면 a: Left=−X,Right=+X,Above=+Y,Below=−Y. 동률은 FaceDir 순서.

```text
extent=1.5−.15/N;pivot=(n+a)·extent;axis=cross(n,a)
ease=t²(3−2t);angle=3π/4·ease
unfold(p)=pivot+Rodrigues(p−pivot,axis,angle)
Rodrigues(v,k,θ)=v cosθ+(k×v)sinθ+k(k·v)(1−cosθ)
hinge endpoints=pivot±axis·extent
```

progress는 elapsed/.24로 증가한다. 공유 모서리에 붙인 채 인접 평면보다45° 더 열린다. 기본 B는 우측뒤 모서리에 붙는다. 원본 배치 불변.

접선(u,v): F(X,Y),B(−X,Y),R(Z,Y),L(−Z,Y),U(X,Z),D(X,−Z). 스티커 중심=grid·3/(N·step)+n·s,점=중심±u·s±v·s. 외곽=n·extent±u·extent±v·extent. 점 순서(−,+),(+,+),(+,−),(−,−). unfold→view→project 후 스티커만 .88 inset. body와 flap을 함께 depth 정렬·역순 hit-test한다.

정반대 면(view(n).Z>.98,abs(view(a).Z)<.05)은 normalize(view(cross(n,a)))축으로 body/flap 모두 .4·ease rad 임시 기울인다. 저장 basis와 프레임은 유지한다.

### 6.3 공동 fit

viewport=(306,92,max(120,w−612),max(220,h−166)). 평소 영역=viewport.Left+118,Top+76,폭 max(80,Width−236),높이 max(120,Height−152). 펼칠 때 좌 padding=왼쪽 열림8/그 외114,우 padding=오른쪽 열림8/그 외114,위아래58: 영역=(L+left,T+58,max(80,W−left−right),max(120,H−116)).

body+flap+외곽 bounds가 영역 밖이면 scale=min(1,areaW/boundsW,areaH/boundsH),bounds.Center→area.Center 이동. **body/flap/외곽/힌지에 동일 변환**. 96×32 버튼을 합집합 바깥18px 간격,viewport 안으로 clamp한다. 좌우로 열린 면 닫기 버튼은 flap 중앙X와 남는 위/아래 슬롯 쪽(숨은 수직 면이 위이면 아래)에 둔다.

패널(직선 polygon,둥글림 없음) BG ARGB210,12,22,36,border67,104,130 1.2,힌지 LightCyan 실선2. 패널·힌지를 **먼저** 그리고 그 위에 body+flap 스티커를 depth 순으로 그린다. flap 스티커는 법선 Z 컬링을 하지 않는다. 캡션 `{면 이름} · 45°`: 면 이름 `앞면 F/뒷면 B/왼쪽 면 L/오른쪽 면 R/윗면 U/아랫면 D`,Segoe UI 11 LightCyan,버튼 가로 중앙,버튼 Top이 scene.Bounds.Top보다 위면 y=button.Bottom+3,아니면 button.Top−18. 같은 버튼/Esc/새 층 회전·섞기·풀기·확인된 초기화·크기 전환으로 접는다. 카메라 회전·보기 조절·시점 선택·위아래 바꿈·자동 보기 회전에는 펼친 면을 유지한다. 시점 변경으로 펼친 면이 보이는 쪽에 와도 접기 버튼을 유지한다. 색상창 중 열림 애니메이션을 멈춘다. 펼친 스티커는 원래 Cubie/FaceDir로 편집한다.

<a id="spec-7"></a>

## 7. 화면 배치와 입력

### 7.1 메인 레이아웃

현재 데스크톱은 루트 Grid 너비를 그대로 사용한다. 좌우 패널은 각 가장자리에 고정되고 중앙 큐브 영역이 창 너비에 따라 늘어난다. `MainWindow`는 `ViewNudgePanel(largeLayout:true)`와 `LayerControlPanel(expandedLayout:true)`를 사용하며, 마우스용 층 버튼은 나누지 않는다.

하단 `LayerControlDrawer`는 좌우 margin306·bottom10,행 Auto/Auto이며 위에는 펼칠 패널,아래에는 캡슐형 ☰ 버튼을 놓는다. 손잡이는 128×36,radius18,padding8,위 여백8,가로 중앙 정렬. 아이콘은 폭24·높이3인 흰 막대 세 개와 간격4이며 폰트 글리프를 쓰지 않는다. 닫힘 BG ARGB210,20,34,54,열림 BG RGB30,90,130,테두리80,110,150 1. 손잡이 클릭은 패널 IsVisible만 전환한다. 층 패널은 padding12·BG RGB13,20,33,본문 3행×N 단일 버튼(64 높이,최소폭64)을 쓰며 기존 좌/우/Shift 입력을 유지한다. 열림 중 renderer.BottomOverlayHeight=drawer.Bounds.Height+18,닫힘 중0. InspectionViewport와 LayoutArea 높이에서 이 값을 빼고 최소220으로 제한해 큐브·숨은 면·선택 좌표를 패널 위에 함께 맞춘다.

초기화 확인은 별도 창이 아닌 전체 루트 위 `CubeResetConfirmation` 오버레이(ZIndex1000,BG ARGB175,0,0,0)다. 카드 480×240,중앙,padding24,BG RGB13,22,38,border90,145,200 1,radius12. 내부 행은44,12,48,20,64. 제목 `큐브를 초기화할까요?`22 SemiBold,본문 `현재 배치와 회전 기록을 지우고\nN×N 큐브를 완성 상태로 되돌립니다.`16. 버튼은 `아니오`/`예`,열 *,12,*,높이64·글자20,각 BG42,53,72/30,100,180. 처음에는 아니오에 초점을 두며,Esc는 취소한다. 질문 중에는 큐브 단축키를 받지 않고 중복 질문은 만들지 않는다. 예 한 번만 실제 ResetCube를 실행한다. 취소·창 닫기는 초기화하지 않으며,성공한 JSON 가져오기는 대기 질문을 취소한 뒤 새 상태를 적용한다.

기본1160×900,최소1080×880,CenterScreen. `ui-settings.json`에 보통 창 크기·위치·상태가 있으면 시작 시 크기를 [최소값,16000]으로 clamp해 적용하고,위치(+40,+20 지점)가 어떤 화면 WorkingArea 안일 때만 Manual 위치로 연다. 저장 상태가 Maximized/FullScreen이면 Opened 후 그 상태로 바꾼다(Minimized는 Normal). 보통 상태 크기·위치만 Background 우선순위로 한 박자 늦게 기억하고,Closing에서 상태와 함께 저장한다. 제목은 항상 `3D Cube Game Simulator · N×N`(생성자에서 시작 크기로 즉시 설정하고 크기 전환·큐브 초기화·JSON 불러오기 때 갱신). 단위는 논리px. root Grid에서 CubeView 위에 native controls를 overlay한다. z순서: CubeView→정면 기준→입력/줌/입력버튼→풀이→스텝 패널→섞기→크기→층→도움말→보기→보기 조절→숨은면→큐브 경고→색상창. 색상 입력 예외(ArgumentException/InvalidOperationException) 메시지는 상태줄이 아니라 큐브 경고(Border: `⚠ `+메시지,MaxWidth470,BG ARGB235,92,38,12,테두리RGB255,170,60 두께1.5,radius10,padding14,9,Hand 커서,tooltip `클릭하면 닫힙니다.`,PointerPressed에서 닫고 Handled; 글자 14 SemiBold RGB255,236,200,Wrap·Center)로 보인다. 매 tick 위치: top=큐브 LayoutBounds.Top과,큐브와 가로로 겹치고 큐브 위쪽에 있는 숨은 면 버튼 Top 중 최소. x=clamp(cube.Center.X−폭/2,300,max(300,W−300−폭)),y=max(10,top−높이−10)(측정 전 폭470·높이60). 스텝 패널 Bounds.Inflate(6)과 겹치면 y=max(y,step.Bottom+8). 마지막에 y=min(y,max(10,H−높이−10)).

| 요소 | 위치·크기 | 내용 |
|---|---|---|
| 기본 방향 | (19,8),12px LightGray | 기본 방향: U 흰색 · F 주황 · R 녹색 / F 녹색 · R 빨강 |
| 정면 기준(`UI/FrontReferenceCaption`) | 큐브 보드 좌상단 (312,10),16px | `녹색 정면 기준` / `주황 정면 기준`. 색상 이름만 Bold+큐브 색상,나머지 White. 보기·표기 기준에 따라 갱신하며 층 패널을 닫아도 표시 |
| 위치 변경 안내 | 큐브 보드 왼쪽 위 (312,34+13i) 두 줄,10px RGB150,172,198 | `위치 변경: 마우스 오른쪽 버튼으로 끌거나` / `왼쪽 보기 버튼으로 5°씩 조절하세요.` |
| 보기 조절(`UI/ViewNudgePanel`) | Margin(10,516),Width278,BG ARGB200,13,20,33,테두리60,90,135,radius8,제목 `보기 조절 · 5°`13px,왼쪽 정렬,높이64 버튼 2행×3열(↺ ▲ ↻ / ◀ ▼ ▶),열간8,Focusable=false | ▲/▼=Rotate(±5°,0),◀/▶=Rotate(0,±5°)로 앞면이 화살표 방향(오른쪽 드래그와 같은 부호),↻/↺=`RotateScreen(±5°)`=세계 Z축 기준 ∓5°(화면 y가 아래로 증가). 이전 basis에서 `AnimateViewFrom`으로 0.45s 이동,목적지 각도 즉시 저장,자동 회전 off,색상창 닫음,펼친 면·줌·preset·표기 유지 |
| **해법 도움말** | **(10,36),278×32** | 해법 도움말 (H),13px,BG35,48,73 |
| 크기 | (10,78),278×32 | 3×3 / 4×4 / 5×5,열 *,8,*,8,* |
| 섞기 | (10,120),278×220 | 고정/랜덤,회전으로 섞기/Quick 섞기,상태,하단 큐브 초기화. 내부 grid 행 18,8,32,8,32,8,32,8,16,8,32 |
| 보기 변경 | (10,350),278×156 | 제목,첫 줄 시점 초기화/녹색 정면,다음 줄 전체 폭 위아래 바꿈,그 아래 자동 회전. 열 *,8,*; 행 18,8,32,8,32,8,32 |
| 자동 회전 | (19,465),260×32 | 자동 회전: 꺼짐/켜짐 |
| 큐브 초기화 | 섞기 그룹 하단 (19,299),260×32 | 예/아니오 확인창을 열고 예를 선택해야 배치·기록·조건 초기화 |
| 층 회전 | 하단,좌우margin306,bottom10,가로stretch | ☰ 캡슐형 손잡이로 여닫는 제목+역방향 안내+3행×N버튼. 층마다 버튼 하나,좌클릭 정방향·우클릭/Shift+좌클릭 역방향 |
| 직접입력 | (10,706),278×148 | 입력+붙여넣기/실행/지우기+상태 |
| 스텝 패널 | 기본은 큐브 보드 오른쪽 위 (W−300−360−10,10),Width360,Left/Top+Margin. 손잡이로 이동,큐브 화면 안 clamp,위치 저장·재실행 시 복원 | 손잡이·단계·순번·남음·슬라이더·처음/이전/다음/마지막·역방향/중지/순방향·재생 속도 |
| 풀이 | 우측Width288,Margin(0,12,12,12),세로stretch | 모드·동작·상태코드·수순 |
| 현재 정면 | (cx−45,h−134),12px | 현재 정면: F/R/B/L/U/D,펼침 또는 층 회전 패널 열림 중 숨김 |
| 줌 | 중앙,bottom104,좌우여백300,12px,층 회전 패널 열림 중 숨김 | 휠 확대/축소 · 100% / 숨은 면 편집 중 · 접으면 원래 크기로 복귀 |
| 서명·버전 | (20,h−20),12 Bold | 이다안 큐브 by 월평동 이상목 · YYYYMMDD_NNN. 타이틀바에는 버전을 넣지 않는다 |

왼쪽은 도움말→크기→섞기·초기화→보기·자동 회전→큰 보기 조절→직접 입력 순서다. 공통 `LeftPanelLayout`에서 폭278·그룹 간격10·내부 padding8·행간8을 관리한다. 입력 패널도 보기 조절 아래에 10px 간격으로 배치하며 창 하단에 고정하지 않는다. 층 회전은 하단 패널로 옮긴다. 도움말은 **좌상단**이다.

Dark ThemeVariantScope 안: 크기·섞기·층·풀이 패널,색상창,입력 버튼 줄,스텝 패널 내용. scope 없음(App의 Default 테마를 따름): 보기 변경(ViewPresetPanel Border),보기 조절(ViewNudgePanel Border),숨은 면 버튼(FacePeekPanel Canvas),도움말 Button,직접 입력 TextBox. 보기/층 BG ARGB235,13,20,33,border60,90,135 1,radius8. 보기 grid cols*,8,*; rows18,8,32,8,32,8,32; padding8. 보기 버튼 12px,radius6,비선택 BG42,45,58/border105,110,126 1. 위아래 바꿈 BG70,52,105,border140,115,190,접근성 이름 `위아래 바꿈 보기`,Tag 없음. 선택 보기/크기 BG30,100,180+White border2. 크기 버튼 13 SemiBold,비선택 BG40,45,60/border100,110,130 1. 자동 회전·큐브 초기화는 native Button 260×32,radius6,BG42,45,58(켜짐55,115,190),border105,110,126 1(켜짐 White 2),13 Bold. 이 화면에 직접 그리는(HUD) 버튼은 없다.

층 제목=`층 회전`이며 정면 기준은 별도 `FrontReferenceCaption`으로 보드 좌상단에 표시한다. 우측 `우클릭: 역방향`12. 행Y/X/Z,Y는 층 내림차순,X/Z 오름차순. cw=layer>0으로 ToNotation. 3×3행 U/E/D,L/M/R,F/S/B. 높이64,최소폭64,좌우margin4,행간8. 정·역방향 분할 버튼은 만들지 않는다. 표시 move를 프레임 역변환해 돌린다.

| 크기 | 위 행(Y) | 가운데 행(X) | 아래 행(Z) |
|---|---|---|---|
| 3×3 | U · E · D | L · M · R | F · S · B |
| 4×4 | U · 2U · 2D · D | L · 2L · 2R · R | F · 2F · 2B · B |
| 5×5 | U · 2U · E · 2D · D | L · 2L · M · 2R · R | F · 2F · S · 2B · B |

각 행은 같은 폭의 N열이며 크기를 바꾸면 버튼을 다시 만든다. 글자 배열은 자유 카메라를 따라 재배열하지 않는다. 표시 move를 현재 표기 프레임의 모델 move로 변환해 실행한다. 층 버튼은 키보드 U/I/O/J/K/L의 화면축 선택과 별개다.

### 7.2 풀이 패널

Border BG ARGB245,10,15,29,border65,103,163 1,radius10,padding12. grid Auto/Auto/*.

1. 풀이 방식15 SemiBold,라디오4개13px/min28,그룹 CubeSolveMode: `로컬 모델로 풀기`/`LBL 방식으로 풀기`/`CFOP 방식으로 풀기`/`기록 역순으로 풀기` 순서,기본 LocalModel. CFOP는 모델 준비 여부와 관계없이 사용 가능하다.
2. 필요시 모델 설치 상자(13절). Checking/Ready/다른 모드에서는 숨김.
3. **풀기** 한 버튼 34px,전체 폭,밝은 녹색 BG22,190,80·흰 글자 14 Bold. History에서는 라벨 `역수순 재생 시작`. 처리·중지는 스텝 패널로 옮겼다.
4. 모델·단계11px RGB150,215,220,minheight30.
5. Divider,큐브 현재 상태 코드+복사62×26,코드높이132,font14(5×5는12),lineheight18,NoWrap,면·색 범례10. 코드 상자는 높이132+32,아래 padding5+32이며,그 **상자 안쪽 아래**(margin7,0,7,6)에 열*,6,*의 **JSON 저장**(BG30,80,95) / **JSON 불러오기**(BG70,60,110) 26px·11px를 겹쳐 둔다. 코드 글자는 위쪽 영역만 써서 버튼과 겹치지 않는다. 불러오기는 idle일 때만 활성(14.3).
6. 해법 수순 · n회(History:역수순 · n회,수순 없음:`해법 수순`),복사(BG30,60,105 11px),설명 줄(`풀이 시작 시점의 전체 수순` 또는 History `기록을 줄이지 않고 순서·방향을 반대로`,단계 구분이 있으면 +` · 단계별 빈 줄 구분`,+`\n흰색 U · 주황 F · 녹색 R (보기 기준)` 또는 `…녹색 F · 빨강 R…`),늘어나는 코드창min70,상태12px/lineheight17/height34~68,기본 `풀이 방식을 선택한 뒤 시작하세요.`,CharacterEllipsis,marginTop8. History 모델 줄은 `누적 회전 기록: n회\n선택하면 역수순을 미리 보여줍니다.`. 풀기 tooltip은 방식별 5종(17.4).

CodeBox는 read-only selectable TextBox,Menlo/Courier New,BG6,11,21,border65,90,130,padding7,5,세로Auto scroll. 해법 Wrap. 현재 토큰 SelectionBrush=Yellow/SelectionForeground=Black,비활성 focus에서도 강조. text는 변한 때만 넣고 turn index가 변할 때 TokenSpan 선택을 갱신한다.

LBL은 **4·5·6·7단계를 포함한 각 단계 수순을 빈 줄로 분리**하고,CFOP도 네 단계를 같은 방식으로 나눈다. `SolutionNotationLayout.SeparateStages(notation,stages,size)`는 모델 수순을 표시 프레임으로 변환한 뒤 적용한다. stages[i].Name이 `LBL ` 또는 `CFOP `로 시작하는 i>0마다 stages[i−1].EndTurn을 새 블록 시작 quarter로 모은다. TokenSpans를 순회하면서 첫 토큰 외에는 FirstTurn이 그 경계이면 `\n\n`,아니면 공백 하나를 앞에 넣고 원래 토큰을 그대로 이어 붙인다. 이미 완성된 단계의 중복/0 경계는 빈 블록을 만들지 않는다. half-turn 토큰 중간에는 줄을 나누지 않는다. 해당 경계가 없는 모델/기록/직접 입력은 기존 문자열 그대로다. 4×4·5×5 축소가 앞에 있어도 누적 EndTurn 기준으로 마무리 구간을 정확히 나눈다.

수순 본문에는 단계명·숫자·구분선 문자를 넣지 않는다. 위 설명에 `단계별 빈 줄 구분`을 표시하고 복사는 빈 줄을 포함한 회전 기호만 보낸다. 입력 parser가 공백/줄바꿈을 지원하므로 그대로 실행할 수 있다. 노란 강조의 TokenSpan은 **줄바꿈한 최종 표시 문자열**에서 다시 계산한다. 표시 캐시는 원본 notation/크기/프레임뿐 아니라 SolutionStages 배열 변경도 감지한다. 솔버 원본 notation·stage offset·실행 move·커서는 바꾸지 않는다.

해법 코드창 클릭: PointerReleased(Tunnel|Bubble,handled 포함)에서 왼쪽 버튼·선택 범위 없음이면 `SeekToCaret(CaretIndex)`: CaretIndex∈[Start,Start+Length]인 TokenSpan을 찾아 `seek(FirstTurn+TurnCount)`(MainWindow.SeekPlayback,절대 이동)을 호출하고 강조 캐시를 비워 클릭한 기호를 다시 노랗게 표시한다. 수순이 없으면 무시한다.

상태 복사는 코드만,해법 복사는 현재 표시 기준 **전체 수순**을 클립보드와 직접 입력란에 넣는다. 자동 실행하지 않는다. 성공 `복사됨`1.5초. 실패는 성공 표시하지 않는다.

### 7.3 입력·색상창·스텝 패널

직접입력 패널 BG ARGB215,6,12,22,border ARGB180,60,190,80 1.5,radius8. 패널 안 그리기(p=패널 사각형): 제목 `솔루션 직접 입력` 13 SemiBold White @(p.X+9,p.Y+9),오른쪽 `싱마스터 표기` 9.5 ARGB160,140,200,255 @(p.Right−89,p.Y+10),입력칸 배경 (p.X+9,p.Y+35,p.W−18,36) ARGB60,20,40,80/border ARGB80,70,130,220 1/radius4,상태 줄 x=p.X+9 Segoe UI. TextBox padding4,3,SelectionBrush ARGB120,0,150,255,테두리 투명·0. TextBox left19/top741,260×36,Courier New12,Wrap/AcceptsReturn/MaxLines2,BG ARGB160,8,14,28,글자170,225,255,cyan caret. 버튼 left19/top785,260×26,열*,8,*,8,*: 붙여넣기 BG25,65,115 /▶ 실행20,110,55 /지우기65,35,35. 지우기는 입력과 입력 상태만 비운다.

색상창Width238,높이3×3=306/그 외230,BG14,23,40,border110,150,195 1.5,radius8,padding10. 조각 색상 변경 제목,×(28×26,접근성 이름 `색상 선택 닫기`),3행2열36px색버튼/간격6,현재색Yellow border2. W/Y/G/B/R/O 순,라벨 `{이름} {코드}`(흰색/노랑/초록/파랑/빨강/주황). 안내 11px RGB180,200,220,하단 10 Gray. 3×3은 직접 지정 개수·이 칸 지정 여부·이 칸 입력 해제·입력 조건 전체 해제(해제 버튼 11px BG35,48,73 padding7,3). 위치 x=clamp(ax+12,300,max(300,W−300−238−8)),y=clamp(ay+12,8,max(8,H−높이−8)). 바깥/Esc로 닫기. 센터는 고정 안내만 표시.

스텝 패널(`UI/PlaybackBanner`) BG ARGB235,10,18,36,border70,170,255 1.5,radius10,padding12,0,12,10,Width360,내용은 Dark ThemeVariantScope. 맨 위 손잡이 Border 높이22,margin−12,0,−12,4,BG28,52,88,위쪽 radius9,SizeAll 커서,`⠿  스텝 · 끌어서 이동`11px RGB170,210,250,접근성 이름 `스텝 패널 이동 손잡이`. 손잡이 PointerPressed(좌)에서 capture,이동량만큼 Margin.Left/Top을 옮긴다. MoveTo는 x를[300,W−300−폭]으로(공간 부족 시[0,W−폭]),y를[0,H−max(실제높이,250)]으로 clamp한다. 사용자 위치(드래그·저장값)는 desired로 따로 보관하고 부모·자기 SizeChanged마다 desired에서 다시 clamp하므로,시작 중 창이 잠시 작아도 저장 위치를 잃지 않는다. 저장값이 없으면 보드 오른쪽 위(W−300−폭−10,10)에 붙는다. 드래그 종료 때 clamp된 실제 Margin(Left,Top)을 `ui-settings.json`에 저장하고 시작 시 복원한다.

큐브 회피: CubeView tick마다 `renderer.Obstacle`=보이는 스텝 패널 Bounds. FitInspectionScene 뒤 `AvoidObstacle(scene.Bounds,LayoutArea=(306,8,max(120,w−612),max(220,h−82)),obstacle)`: footprint=bounds 좌우114·상하50(숨은 면 버튼 자리) 확장이 장애물+18과 겹칠 때만,장애물 위/아래/왼쪽/오른쪽 영역에서 scale=min(1,(영역−버튼자리)/bounds)이 가장 큰 곳(차이0.02 이내면 이동거리 최소)으로 이동량·배율을 정한다((영역폭−228) 또는 (영역높이−100)<40인 후보는 건너뛰고,중심은 그 영역 안으로 clamp해 이동량을 구한다). 현재값은 1−e^(−14·dt)로 목표에 다가가며 몸체·펼친 면·외곽선·힌지·버튼·선택에 같은 변환을 쓴다. 배경 터널 중심도 같은 이동량을 따른다. 층 회전 중에는 돌아가는 층이 튀어나와 범위가 프레임마다 바뀌므로,위치 맞춤(FitInspectionScene·AvoidObstacle)과 숨은 면 버튼은 회전하지 않은 큐브로 구한 `StableBounds`(`LayoutBounds`)를 쓴다. 그래서 순방향/역방향 재생 중 큐브 중심·버튼이 움직이지 않는다.

단계 줄 12px RGB170,215,255,Center·Wrap(순번 위). 문구 우선순위: `섞는 중 · 중지로 멈출 수 있습니다` → `해법 계산 중 · 중지로 취소할 수 있습니다` → `수순 위치 이동 · {t}회` → `재생 완료 · 역방향/처음/슬라이더로 이동 가능` → `중지됨 · 순방향/역방향으로 이어서 재생` → `{ExecutionLabel} 역방향 재생 중` → `{ExecutionLabel} 재생 중` → `수순 준비 · 순방향 ▶▶ 또는 다음으로 이동`. 섞기·계산 중이 아니면 PlaybackStageName+`\n`을 앞에 붙인다. 순번22 Bold. `p / total회 · 남은 n회`(수순 없으면 `수순 없음`); in-flight 포함. 준비·완료 후·해법 계산 중·섞기 중에 표시하고 그 외에는 숨긴다. pause테두리200,150,60,역방향 재생 테두리230,150,50.

진행 막대 대신 minheight28의 Slider를 쓴다. Minimum0,Maximum=max(1,total),SmallChange1,LargeChange10,TickFrequency1,IsSnapToTickEnabled=true. 접근성 이름은 `수순 위치`,foreground70,170,255/background30,45,70. Value는 pending SeekTarget이 있으면 그 값,없으면 PlaybackPosition. 프로그램 Refresh에서 Maximum/Value를 넣을 때 동기화 플래그로 ValueChanged의 seek 호출을 막는다. 사용자 변경은 정수로 반올림해 absolute seek한다. 왼쪽 PointerPressed의 Tunnel handler도 현재 값을 seek해 손잡이를 잡는 즉시 자동 재생을 멈추며,기본 Thumb 드래그 이벤트는 그대로 전달한다.

아래 navigation grid는 패널 폭,열 `*,6,*,6,*,6,*`,marginTop2. `처음으로 / ◀ 이전 / 다음 ▶ / 마지막으로` 네 버튼,font12,minheight30,padding4,3,기본BG35,65,105. 처음/마지막은 seek(0)/seek(total),이전/다음은 기존90° step이다. 외부 busy(색상창·섞기·수동 회전)에는 모두 잠근다. 처음·이전은 RequestedPosition>0,다음·마지막은 RequestedPosition<total일 때 활성화한다. 슬라이더는 유효한 준비/재생/기록 수순이 있을 때 활성화한다.

그 아래 열 `*,6,*,6,*`,marginTop6: **◀◀ 역방향**(BG120,75,20) / **■ 중지**(135,35,35) / **순방향 ▶▶**(25,105,65). 순방향=`ProcessSolution(cube,+1)`(CanPlayForward),역방향=`ProcessSolution(cube,−1)`(CanPlayBackward),외부 busy면 잠근다. 중지는 `solver.IsRunning||섞기 중`이면 활성,섞기 중이면 섞기 queue를 비우고 그 외 StopSolving.

마지막 줄(열 Auto,*,54) `재생 속도` + Slider(접근성 이름 `재생 속도`,index0~7,snap,fg RGB90,200,130,minheight26) + 값 라벨 `{0.##}×` 13 SemiBold. 단계 0.25,0.5,0.75,1,1.5,2,3,4×. 솔버 회전(fromSolver,섞기 아님)의 progress 증가량에 곱하고 1로 clamp한다. 수동 회전·섞기 속도는 바꾸지 않는다. 재생 중에도 바꿀 수 있고(busy 잠금 없음) 값은 `ui-settings.json`에 저장한다.

저장된 양수 배속이 위 여덟 값 중 하나가 아니면 절댓값 차이가 가장 작은 값을 선택하고,동률이면 작은 값을 선택한다. 위치 슬라이더는 양수 중간값을 0.5에서 올림(`AwayFromZero`)해 정수 quarter로 이동한다. 손잡이 안의 문구만으로 드래그를 가로막지 않도록 텍스트는 hit-test하지 않는다.

### 7.4 입력 규칙

큐브 입력은 x∈[300,w−300). 우드래그 pointer capture/SizeAll,delta마다 pitch=−dy·.008,yaw=−dx·.008. 자동 회전 끄기,release/capture loss 저장. 방향키 매tick 좌 Rotate(0,+.04),우(0,−.04),위(−.04,0),아래(+.04,0). T toggle. 자동회전은 방향키 없을 때 Rotate(.003,.005).

| 입력 | 동작 |
|---|---|
| U/I/O | 화면 세로축 +r/가운데/−r |
| J/K/L | 화면 가로축 −r/가운데/+r |
| Shift+층 키 | 방향 반전 |
| 층 좌클릭 | 표시 move |
| 층 우클릭/Shift+좌클릭 | inverse move |
| H | 도움말 열기/기존 창 activate(TextBox·풀이·섞기·스텝 패널 focus면 무시) |
| Esc | 색상창→펼친면→메인창 순으로 닫기. 색상창·펼친면 닫기는 focus와 무관,메인창 닫기(`Close()`,앱 종료)는 TextBox·풀이·섞기·스텝 패널 focus면 무시 |
| 휠 | 중앙에서 줌 |

화면축: J/K/L은 viewX/Y/Z 중 |view.X| 성분이,U/I/O는 |view.Y| 성분이 가장 큰 모델축(동률이면 X→Y→Z 중 앞). sign=그 성분≥0?+1:−1. 키의 visual ±1→좌표±r,가운데→홀수0/짝수layers[N/2](4×4는+1). layer=좌표·sign. Clockwise=!Shift이며 sign이 음수여도 **반전하지 않는다**. 솔버 실행·섞기 중에는 키를 무시한다. 이 키들은 고정 면 표기 버튼과 다르다.

층 PointerPressed는 Tunnel handled로 한 번 처리하고 keyboard/accessibility Button.Click은 정방향 한 번. 우+좌 chord는 우press에서 이미 돌렸으므로 좌press를 추가 실행하지 않는다. CubeView 우press는 x∈[300,w−300)에서 시점 드래그만 시작하고 색상창을 열지 않는다. 좌/우 외 버튼은 무시한다.

회전·섞기·계산·색상창 중 크기/층/섞기/모드 잠금. 수동회전 중 풀기·자동재생·직접수순·step 거부. 솔버 회전 중 step 예약 가능. 보기 버튼은 배치 보존. TextBox/풀이/섞기/배너 focus에서는 전역 키 미처리. 색상창에서는 Esc만. 창 Deactivated/큐브 LostFocus 때 held keys 비우기,CubeView detach 때 timer stop.

### 7.5 조작 허용 조건과 보조창

다음 조건의 `turn`은 애니메이션 중인 한 층 회전,`running`은 해법 계산 또는 수순 실행,`picker`는 색상창이다. 버튼이 회색으로 비활성화되는 조건과 콜백이 입력을 거부하는 조건을 구분한다.

| 조작 | 활성/허용 조건 | 실행 결과 |
|---|---|---|
| 크기·층·섞기 | !turn && !scrambling && !running && !picker | 같은 크기 선택은 아무 동작 없음 |
| 풀이 모드 변경·풀기 | 위 idle 조건. LocalModel의 풀기는 모델 Ready 추가 필요 | LBL은 선택창,History는 즉시 재생,그 외 계산만 |
| 이전·다음·처음·마지막·위치 슬라이더 | 수순 존재,섞기/수동 turn/picker 아님,목적지 범위 유효 | 솔버 turn 중에는 완료 후 이동 예약 |
| 순방향·역방향 | 위 외부 busy 아님,!running,진행 중 turn 없음,해당 방향으로 남은 수순 있음 | 자동재생 중 방향을 바로 바꾸는 버튼은 비활성. 중지 후 선택 |
| 중지 | running 또는 애니메이션 섞기 | 진행 중 한 turn은 commit,그 뒤 멈춤 |
| 스티커 클릭·면 펼치기 | !turn && !scrambling && !running(면 펼치기는 +!picker) | 둘 다 자동 회전을 끈다. 센터 클릭은 안내만. 다른 칸은 색상창 |
| 보기 선택·5° 조절·위아래 바꿈·우드래그·줌 | 계산/재생 중에도 사용 가능 | 물리 배치·해법 커서 유지. 카메라 조작은 표기 기준을 임의로 재추정하지 않음 |
| 자동 회전·큐브 초기화·도움말 | 기본적으로 항상 사용 가능 | 초기화는 진행 작업을 폐기하고 새 완성 배치 저장 |
| 상태·수순 복사 | 해당 문자열이 비어 있지 않음 | 현재 표시 문자열 복사. 계산/재생 중에도 가능 |
| JSON 저장 | busy와 무관하게 버튼 유지 | 애니메이션 중이면 아직 commit되지 않은 회전 이전의 실제 배치를 저장 |
| JSON 불러오기 | idle 조건 | 성공 때만 배치 교체·해법/기록 초기화 |
| 직접 입력 붙여넣기·지우기 | 버튼 자체는 항상 유지 | 입력 문자열과 입력 상태만 변경 |
| 직접 입력 실행 | 수동/솔버 turn 또는 섞기면 거부,계산/재생 중이면 controller가 거부 | 유효한 입력이면 기존 준비 수순을 대체하고 즉시 재생 |
| 스텝 이동·배속 변경 | 패널 표시 중 사용 가능 | 위치·배속만 저장 |

보기 선택과 5° 조절은 색상창을 닫고 큐브 focus를 돌려준다. 우드래그는 자동 보기 회전을 끄고 중앙 보드에서만 pointer capture한다. 자유 카메라 조작 후 선택 보기 버튼의 파란 표시를 없애지 않는다. 큐브 초기화는 선택 보기의 각도로 돌아가며,시점 초기화 버튼은 Reference 보기 선택이다.

색상 선택창은 비모달 overlay이고 한 번 색을 선택하면 성공·실패와 관계없이 닫힌다. 선택된 스티커는 창이 열려 있는 동안 노란 선으로 표시한다. 3×3 안내는 `직접 고른 칸은 유지하고\n나머지는 가능한 배치로 계산합니다.`,하단은 `직접 지정 n칸 · 이 칸 직접 지정됨/자동 계산됨`이다. 이 칸 입력 해제는 그 칸이 확정된 경우만,전체 해제는 지정 수가 1 이상일 때만 활성화한다. 4×4·5×5 안내는 `조각 구성·교환 조건을 맞춥니다.`,하단은 `가운데 고정 · 해법·회전 기록 초기화`이고 해제 버튼은 숨긴다. 센터 클릭 문구는 `가운데 조각은 기준색이므로 고정되어 있습니다.`이다.

오류 경고는 클릭·8초 경과·유효 색상 선택·입력 조건 해제·크기 변경·큐브 초기화로 닫힌다. 예외 메시지 앞에 `⚠ `를 붙인다. 경고는 확인 모달을 만들지 않고,실패한 색과 지정 조건은 적용하지 않는다. 색상창 밖 클릭은 먼저 창을 닫은 다음 해당 컨트롤의 원래 클릭 동작을 처리한다.

도움말은 owner를 가진 비모달 별도 창이다. LBL 시작 전략은 owner를 막는 모달 창이다. 두 창은 각각 한 개만 유지하고 재요청은 기존 창을 Activate한다. 메인창 Closing은 두 창을 닫고 설치·솔버를 취소한 뒤 실제 배치와 창 설정을 저장한다. 저장 시 실행 중 turn의 시각적 중간각도를 물리 배치로 환산하지 않는다.

### 7.6 글꼴·아이콘·상태 문구

native 컨트롤의 테마 범위는 7.1 끝 문단과 같고,기본 글꼴은 앱의 Inter 등록 및 운영체제 한글 fallback을 따른다. 그리기 HUD는 Segoe UI,코드는 Menlo/Courier New,직접 입력란은 Courier New다. 색상 버튼의 작은 견본은18×18,radius3,Gray border1이며 이름과 코드가 함께 표시된다. 현재색은 Yellow border2,나머지는RGB60,80,110 border2다.

보기 조절의 ↻/↺ 자리는 글꼴 문자를 쓰지 않고16×16 벡터 아이콘을 쓴다. 시계방향은 `M 3.24,5.25 A 5.5,5.5 0 1 1 3.24,10.75`를 White 두께1.8/Round cap으로 그리고,`M 1.7,8.1 L 5.4,9.5 L 1.2,12.2 Z`를 White로 채운다. 반시계방향은 x→16−x 대칭과 arc sweep=0을 쓴다. 큰 패드는 padding8,열*,8,*,8,*,행18,8,64,8,64다. 테두리1,제목13 SemiBold White·왼쪽 정렬. 버튼 BG35,48,73,border80,110,160 1,radius6,글자26 White,벡터 아이콘26×26. 단독 작은 패드의 이전 34px 버튼 배치는 테스트 호환용으로 남긴다. 버튼별 접근성 이름·tooltip(`…한 번에 5°씩 움직입니다.`)은 17.4절 원문. ▲=Rotate(+5°,0),▼=(−5°,0),◀=(0,+5°),▶=(0,−5°)다. 방향키의 기존 pitch 부호는 7.4절 값 그대로 유지한다.

오른쪽 상태는 보통 White,PipelineStep.Failed일 때 OrangeRed이며 전체 문장을 tooltip에도 넣는다. 모델 진행 줄은 단계별로 `1. 현재 상태 분석 중` / `센터 정렬 중` / `모서리 짝 맞추기 중` / `패리티 보정 중` / `2. 해법 탐색 중` / `3. 해법 검증 중` / `해법 준비 완료 · 스텝 패널 순방향으로 실행` / `4. 해법 재생 중` / `풀이 완료` / `풀이 오류`다. 단계 None은 `현재 {6N²}개 스티커로 해법을 계산합니다.`다.

직접 입력 상태는 패널 위에서113px 아래부터 최대2줄,줄간13px,10.5px로 그린다. 각 줄 trim 후40자를 넘으면 앞39자+`…`로 자른다. `✅` 시작은ARGB220,100,240,120,`❌`/`⚠️` 시작은220,255,130,80,나머지는200,190,210,250이다. 입력란 placeholder는 `예: R U R' U' F' B L2 D ...`다. 일반 상태를 이 입력 상태와 합치지 않는다.

### 7.7 배경

BG RGB9,10,20. 중심=(cx,cy−10),maxR=sqrt(w²+h²). 방사선30개 angle=i·2π/30+sin(i·1.73)·.16,끝점=(cx+cos(angle)maxR,cy−10+sin(angle)maxR·.72). i%3==0 ARGB82,0,214,255,그 외48,148,92,255; i%5==0 두께1.5,그 외.8.

i=1..13: rx=i·maxR/14,ry=.48rx,alpha=max(16,94−5i). cyan ARGB(alpha,0,232,255)1.1 및 purple ARGB(floor(.7alpha),130,80,255).9,후자의 반지름(.78rx,1.16ry). 별90개 x=73i mod max(1,w),y=151i mod max(1,h),A=80+((17i) mod 120),RGB205,242,255,반지름 i%7==0이면1.4 아니면.8. 중앙 ARGB50,0,180,255 타원반지름72,42. 서명은 그림자 ARGB150,0,0,0(+1,+1)과 본문 ARGB220,245,245,250을 겹친다. 줌 라벨은 RGB185,205,225이고 hit-test하지 않는다.

<a id="spec-8"></a>

## 8. 조각 색상 변경 계산

### 8.1 공통 유효성·후처리

입력은 `(live cube,live Cubie 참조,실제 FaceDir,팔레트 Color)`다. 좌표·면 enum·live grid의 동일 참조·해당 스티커 불투명·팔레트6색을 검증한다. 스티커1개인 센터는 거부한다. 편집 중 회전·섞기·계산이 진행되면 시작하지 않는다.

결과 `Changed`(실제로 바뀐 조각>0)일 때만 기존 해법·기록·섞기 횟수를 초기화한다. 3×3은 같은 색 확인도 DP를 거치므로,현재 배치가 도달 불가능하면(예: Cubies만 있는 JSON) 다른 조각이 바뀌어 초기화될 수 있다. 성공하면 Changed와 무관하게 항상 저장한다. 같은 색 확인으로 아무 조각도 바뀌지 않으면 해법과 기록을 유지한다. 제약 해제는 현재 색을 바꾸지 않는다. 실패한 입력은 기존 배치와 제약을 함께 유지하며 오류를 표시한다. 몇 칸만으로 사용자의 실물 배치를 유일하게 추정할 수 없으므로 미지정 칸은 가능한 배치 중 하나다.

### 8.2 3×3 정확한 조각 배치 DP

`CubeColorInput`은 Dictionary<(Position,FaceDir),Color> confirmed를 갖는다. 같은 색을 다시 고르는 경우도 confirmed에 넣는다. 새 입력으로 같은 키를 덮어쓴 임시 next를 만들고, 성공한 뒤에만 live/confirmed를 갱신한다. 센터6개는 유효하고 서로 다른 색이어야 한다.

꼭짓점8개와 모서리12개를 독립 Assignment로 만든다. 각각 AllCubies 순서에서 스티커 수3/2인 조각을 고른다. **source는 현재 이동한 조각 번호가 아니라, 각 격자 home 위치에서 센터색으로 정의한 조각 정체성**이다.

FaceOrder(position):

1. dot(position,faceNormal)==1인 면을 FaceDir 순서로 수집한다.
2. 첫 면은 Y≠0이면 U/D, Y=0이면 Z>0일 때 B 아니면 F.
3. 나머지를 enum 순서로 둔다. 꼭짓점은 cross(first,rest[0])!=normal(rest[1])이면 rest를 뒤집는다.
4. `[first]+rest`가 방향 순서다. 꼭짓점에는 이 순서의 순환만 허용하고 반사는 허용하지 않는다.

각 dest,source,orientation=0..k−1(k=3/2) 후보를 생성한다.

```text
colors[6]=Transparent
for j=0..k−1:
  colors[destOrder[(j+orientation)%k]]=centerColor[sourceOrder[j]]
dest의 next 제약 하나라도 불일치하면 후보 제외
diff=colors와 현재 dest FaceColors의 서로 다른 칸 수(6방향)
cost=diff==0 ? 0 : 64+diff
```

64는 모든 facelet 차이 합(최대48)보다 크므로 **바뀌는 조각 수 우선,그 다음 스티커 수** 최소화다. 위치 순서·source 오름차순·orientation 오름차순을 유지한다.

```text
state(mask,orientationSum,parity)=(mask*k+orientationSum)*2+parity
cost[0]=0,나머지∞
mask 오름차순, dest=popcount(mask)
orientationSum=0..k−1,parity=0..1,후보 생성순으로 반복:
  source가 mask에 이미 있으면 skip
  inversions=popcount(mask>>(source+1)) & 1
  next=(mask|(1<<source),(orientationSum+candidate.orientation)%k,parity XOR inversions)
  strict lower cost일 때만 갱신하고 previous와 choice 저장
종료 상태=fullmask,orientationSum0,parity0/1
```

꼭짓점/모서리의 같은 parity 비용 합이 최소인 p를 선택한다(동률p0). 어느 쪽이든∞면 입력 전체 거부. 양쪽을 역추적한 후 **함께** live 색 배열을 교체한다. unique piece,corner twist합 mod3=0,edge flip합 mod2=0,corner/edge parity 같음이 보장된다. 센터는 바꾸지 않는다.

`IsReachable(cube)`: 3×3이고 스티커3 조각8개·스티커2 조각12개,센터6색이 불투명·서로 다름일 때,모든 불투명 facelet을 known으로 고정한 Assignment에서 어떤 parity p에 대해 corner.Cost(p)==0이고 edge.Cost(p)==0이면 true. 색은 바꾸지 않는다(11.5·축소 솔버가 사용).

commit된 모든 층 회전은 confirmed의 위치와 FaceDir 법선을 같은 정수 회전으로 옮긴다. Quick/재생/역재생도 같다. Clear/Release는 제약만 제거한다. Restore는 3×3만 사용하며 좌표·면·중심 아님·팔레트·실제색 일치·중복 없음 검증 후 교체한다. 다른 크기는 제약을 비운다.

### 8.3 4×4·5×5 합법적인 순수 3순환

`CubieColorEditor.Result=(Changed,ChangedPieces,Moves)`이며 누적 confirmed는 사용하지 않는다. 종류는 corner(스티커3),edge(스티커2이며 좌표 중0 있음),wing(그 외 스티커2). 같은 색 선택은 변경 없음.

base 공식:

| 종류 | 공식 |
|---|---|
| corner | R' F R' B2 R F' R' B2 R2 |
| wing | 2R U 2R' D 2R U' 2R' D' |
| edge | Ua + U + inverse(Ua) + U' |
| Ua | R U' R U R U R U' R' U' R2 |

5×5 edge base는 wing도 이동하므로, wing library에서 base가 만드는 wing 3순환을 찾고 그 Word의 inverse를 덧붙여 지운다. 최대4번 guard 후 남으면 실패. base가 **센터를 건드리지 않고 정확히 세 조각만** 움직이는지 시뮬레이션으로 검사한다.

Pose=(Position,RightFace,UpFace). 초기 pose=(r,r,r/0/1;corner/edge/wing),Right,Up. 큐의 i번째 pose마다 X→Y→Z 순으로 `Rotate(axis,cw:true)`를 적용하는 BFS로 24 pose를 만들며,발견 순서가 pose index다(canonical·동률 처리에 쓰인다). 각 pose의 x=normal(RightFace),y=normal(UpFace),z=cross(x,y)가 원래6법선을 변환하는 face map을 정의한다. 층 move는 pose 위치가 해당 layer면 위치/Right/Up을 같이 회전한다.

기본 3순환을 (a,b,c)로 표현한다(a→b→c→a). 가장 작은 index를 첫째로 cyclic rotation만 해 canonical한다. 모든 축X/Y/Z,각 layer오름차순,cw true/false 순으로 이 triple을 conjugation BFS한다. 첫 setup path를 저장한다. corner3024/edge3520/wing4048개의 순환이 있어야 한다. Word(triple)=inverse(setup)+base+setup. library는(size,kind)별 Lazy cache.

순환은 Paths(Dictionary) 삽입 순서,즉 conjugation BFS 발견 순서로 평가한다. 선택 위치를 A,B,C 순으로 비교해 A면 (from,to)=(C,A),B면 (A,B),C면 (B,C). 각 순환에서 선택 위치로 들어오는 source의 목표면 색이 요청색인 것만 평가한다. ColorAfter(from,to,face)는 from의 face map과 to의 inverse face map을 합성해 원본 색을 읽는다. 선택 조각에 닿지 않는 위/아래 면이 현재 단색이면 보호 면으로 선호한다. 점수는 사전식으로:

1. 보호 면에서 바뀌는 스티커 수
2. 선택 조각의 다른 스티커 변경 수(Difference(from,to)−1)
3. 색이 바뀌는 조각 수
4. 전체 스티커 변경 수
5. setup 길이

strict lower만 채택해 순회 동률을 유지한다. 선택한 Word를 **실제 합법적 층 회전**으로 적용하고 전후 색 배열을 비교해 변경 조각 수를 센다. 보호는 선호이며 요청색 때문에 반대층을 써야 할 수 있다. 단순 두 조각 교환이나 스티커 한 개의 독립 재색칠은 하지 않는다.

<a id="spec-9"></a>

## 9. 섞기와 회전 기록

ScrambleSettings=(Mode Fixed/Random,FixedCount25,Minimum10,Maximum100,Quick=false),CountLimit1000. NumericUpDown은1~1000,정수,spinner없음. 누락/최소>최대는 오류.

Fixed는 정확한 횟수. Random은 [min,max] 양끝 포함이며 두 값 이상이면 이전 랜덤 횟수와 다르게 뽑는다. 이전값이 범위 안이면 random.Next(min,max)로 뽑은 값이 이전 이상일 때+1해 이전값만 제외한다.

각 move는 axis=random3,layer=layers[randomN],cw=random2==0. 직전과 같은 axis+layer면 다시 뽑는다. 이 외 최적화는 하지 않는다. 애니메이션/Quick은 같은 생성 규칙이다. Quick은 모든 move를 즉시 순서대로 적용하며 매번 제약 이동과 기록을 남긴 뒤 한 번 저장한다. 애니메이션은 queue에서 하나씩 꺼낸다. 중지는 queue를 비우고 진행 중인 한 회전까지만 완료한다. 애니메이션 섞기는 첫 층 회전 시작 시 자동 보기 회전을 끈다. Quick 경로는 층 애니메이션을 시작하지 않으므로 기존 자동 보기 회전 설정을 그대로 둔다.

섞기 시작은 Solver.Reset(clearHistory:false). 기록은 기존 세션에 **누적**된다. 기본 고정25회 두 번은 기록50회. 기록은 Stack<(Axis,Layer,Cw)>이며 가장 최근 것부터 반대 방향으로 재생한다. 단축하지 않는다. 기록을 시작하기 전 상태가 미완성이어도 그 상태로 돌아간다.

기록은 저장하지 않는다. 재실행·크기 전환·큐브 초기화·실제 색 변경·JSON 불러오기(같은 크기면 Reset(),다른 크기면 SetCubeSize) 때 새로 시작한다. 제약 확인/해제·카메라 변경은 기록을 유지한다. 화면 섞기 상태는 이번 completed/total 및 누적 HistoryCount를 보여준다. 섞기 그룹 BG ARGB240,14,18,29,border180,135,45,radius8,padding8,고정/랜덤 글자12,숫자13,실행32px BG155,100,0/Quick120,60,150.

범위 오류는 섞기 패널 안에 OrangeRed로 표시하고 `섞는 중` 줄보다 우선한다. 오류는 모드 라디오 변경이나 성공한 제출 때만 지우며 숫자 수정으로는 지우지 않는다. 비활성 칸이 비어 있으면 25/10/100으로 대체한다. ChooseCount 예외는 오른쪽 상태줄로 보낸다. 오른쪽 상태: 시작 `{고정|랜덤} {n}회 섞기를 시작합니다.`,Quick 완료 `Quick 섞기 완료 · {n}회 즉시 적용\n누적 회전 기록: {h}회`,애니메이션 종료 `섞기 {완료|중지} · 실제 {c}회\n누적 회전 기록: {h}회`. 빈 활성 입력은 `회전 수를 입력하세요.`,랜덤 최소>최대는 `최소 회전 수가 최대보다 큽니다.`다. 정상 상태 줄은 섞는 중=`섞는 중 {completed}/{total}회 · 누적 {history}회`,이번 섞기 기록이 있으면=`이번 {completed}/{total}회 · 누적 회전 기록 {history}회`,없으면=`범위는 양 끝 포함 · 누적 회전 기록 {history}회`다. 섞기 횟수/모드와 직전 랜덤 횟수는 저장하지 않으며,이전 랜덤 횟수는 같은 창 안에서는 고정 모드 사용·크기 변경·큐브 초기화 후에도 다음 랜덤 선택에 참고한다.

<a id="spec-10"></a>

## 10. 해법 계산·검증·재생

### 10.1 인터페이스와 상태

```csharp
record LocalSolveProgress(string Stage,string Message);
record SolveStage(string Name,int EndTurn); // JSON name,end_turn; EndTurn은 누적 quarter 수
record LocalSolveResult(string Moves,string Model,string Device,long Nodes,double Seconds,SolveStage[]? Stages);
interface ILocalCubeSolver {
  Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
    Func<LocalSolveProgress,Task> progress,CancellationToken cancellationToken);
}
enum SolveMethod { LocalModel, Lbl, History, Cfop } // 0,1,2,3. UI에서는 CFOP가 History 앞.
enum PipelineStep { None, Analysis, Centers, Edges, Parity, MovesGen,
                    Verifying, Ready, Executing, Done, Failed }
```

SolveController는 선택 method,model description,status,원본 모델 좌표 SolutionNotation,SolutionStages,quarter count,source reference frame,history stack,requestVersion,CTS를 갖는다. UI 변경은 Dispatcher.UIThread에 전달한다. 생성자 선택 인자는 localSolver/dispatch/lblSolver/cfopSolver/nearestLblSolver 순서이고 기본 솔버는 LocalCubeSolver/LblCubeSolver/CfopCubeSolver/LblCubeSolver(NearestStage)다. UseLblMode/UseCfopMode/UseHistoryMode는 같은 Method를 선택하므로 배타적이다. 요청 시작 때 Method와 LBL 시작 전략을 고정해 해당 solver와 진행/완료/오류 label을 선택한다. progress의 lbl/cfop는 MovesGen으로 표시한다. 요청당 MaxAttempts=1이며 실패 시 다른 솔버로 바꿔 재생하지 않는다.

### 10.2 준비 파이프라인

1. IsRunning이면 새 요청 무시. cube 크기가 controller와 다르면 거부하지 않고 `SetCubeSize(cube.Size)`(=Reset,기록 포함)로 전환한 뒤 진행. History면 `StartHistoryMode`: 기존 History playback이 in-flight 없이 Position<total이면 `ProcessSolution(+1)`; 기록이 0이면 `PreviewHistory`; 그 외 역수순 PlaybackState(label `기록 복원`,RequiresSolved=false)를 만들어 AutoPlay=true,Started=true,IsRunning=true,Executing으로 **바로 재생**(버튼 라벨 `역수순 재생 시작`). cube가 null이면 Failed,`현재 큐브 상태를 읽을 수 없습니다.`.
2. 이미 완성이면 빈 해법·Done,`✅ 이미 여섯 면이 완성되어 있습니다.`. 아니라면 Clone과 raw Describe를 고정한다(Clone 실패 `큐브 상태 오류: {m}`). source fingerprint는 UI 적용 시점에 snapshot에서 계산하므로 솔버는 snapshot을 변경하면 안 된다(TeachingCubeSolver는 Clone 사용).
3. 이전 CTS 취소,requestVersion++,새 CTS. 원본 수순/단계 비우기,source frame 저장,IsRunning=true,Analysis.
4. 선택 ILocalCubeSolver 실행. progress stage centers→Centers,edges→Edges,parity→Parity,searching/lbl/cfop→MovesGen,그 외→Analysis.
5. Verifying 진입 시 ModelDescription=`{Model} · {DEVICE 대문자}`,상태 `해법 수순을 C# 큐브에서 검증하는 중`. 반환 notation을 원래 크기로 파싱하고 독립 Clone에서 VerifySolution. 실패하면 Failed이며 큐에 넣지 않는다. 예외는 `{name} 풀이 실패: {m}`(name=AlphaCube/LBL/CFOP/LBL 근접 단계,label=name+` 풀이`).
6. UI 적용 때 취소 아님·version 일치·live fingerprint==source fingerprint 확인(불일치 `계산 중 큐브가 변경되었습니다. 현재 상태로 다시 풀어 주세요.`). SolutionNotation=result.Moves.Trim().
7. 검증 move 배열을 재생 상태로 저장하되 AutoPlay=false,Position0. Ready,IsRunning=false. 성공 문구 3줄: `✅ 해법 준비 완료 · {n}회 회전` / `{DEVICE} · {s:F1}초 · {nodes:N0}개 탐색` / 안내줄. Local/LBL/CFOP는 풀기만으로 모델을 돌리지 않는다(History만 1번의 즉시 재생).

모드 변경은 기존 계산/재생을 Reset(clearHistory:false)하고 History면 역수순 preview한다. 크기 변경은 기록도 Reset한다. 오래된 비동기 progress/result는 version+CTS 조건에서 버린다. 준비 뒤 수동 변경은 재생 상태를 무효화하고 새 풀기를 안내한다. 원래 전체 문자열은 이후 계산/초기화 전까지 남을 수 있으나 실행 가능한 상태와 구분한다.

### 10.3 재생 상태와 이전·다음

PlaybackState에는 Moves[],Position(완료 quarter 수),InFlightDirection(−1/0/+1),Navigation queue<int>,SeekTarget(nullable int),AutoPlay,AutoDirection(기본1),Started,StopRequested,HighlightedTurn(기본−1),Fingerprint,Label,RequiresSolved,History가 있다. AutoPlayHasNext는 ProjectedPosition 기준이다.

```text
ProjectedPosition=Position+InFlightDirection
RequestedPosition=SeekTarget ?? (ProjectedPosition+sum(Navigation))
표시 PlaybackPosition=clamp(ProjectedPosition,0,total)
RemainingLocalTurns=total−Position // commit 대기 중인 회전 포함
PlaybackRemaining=total−PlaybackPosition // 화면에는 진행 중 회전을 포함해 표시
```

순방향/역방향 `ProcessSolution(cube,direction=±1,referenceFrame)`: IsRunning=false/in-flight없음일 때만. 순방향은 Position<total,역방향은 Position>0이어야 한다. playback이 없고 History 미리보기에 기록이 있으면 step과 같은 방법으로 History playback을 먼저 만든다. 현재 fingerprint 일치 검사,순방향이고 RequiresSolved이면 남은 수순을 현재 Clone에 적용해 다시 검증. 성공하면 AutoPlay=true,AutoDirection=direction,Started=true,IsRunning=true,StopRequested=false,예약 비우고 Executing. 실패하면 큐 폐기·Failed. 경계·실패 문구: 끝 `이미 수순의 마지막 위치입니다. 역방향이나 처음으로를 사용하세요.`,처음 `이미 수순의 처음 위치입니다. 순방향으로 재생하세요.`,playback 없음 `먼저 풀기 버튼으로 현재 큐브의 해법을 계산하세요.`,검증 실패 `큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.`. MainWindow 가드: `회전이나 섞기가 끝난 후 재생을 시작하세요.`.

CanPlayForward=CanProcess||(!IsRunning&&playback없음&&History 미리보기&&기록>0). CanPlayBackward=!IsRunning&&in-flight없음&&Position>0. IsReversePlayback=IsRunning&&AutoPlay&&AutoDirection<0.

Step(direction): −1/+1만 허용. IsRunning 검사가 없어 자동 재생 중에도 동작한다. RequestedPosition+direction이[0,total]이 아니면 조용히 false. 성공 시 AutoPlay=false,Started=true,IsRunning=true,StopRequested=false,Executing. NavigationPlayback 실패: 크기 다름 `큐브 크기가 달라 수순을 이동할 수 없습니다.`(playback 유지),playback 없음 `먼저 풀기로 수순을 준비하세요.`,fingerprint 불일치는 playback=null,IsRunning=false,Failed,`큐브가 변경되었습니다. 현재 상태로 수순을 다시 준비하세요.`. MainWindow 가드 `수동 회전이나 섞기가 끝난 후 수순을 이동하세요.`. pending SeekTarget이 있으면 목적지를±1 조정하고,없으면 Navigation.Enqueue(direction). 이미 in-flight면 그것이 끝난 뒤 실행한다. 자동 재생 중 이전을 눌러도 진행 중 quarter를 먼저 마무리한 다음 되돌리고 멈춘다.

Dequeue는 IsRunning && Step==Executing && in-flight 없음 && SeekTarget==null일 때만 하며(seek는 dequeue하지 않고 TryApplyPlaybackSeek만 처리),예약 우선,그 외 AutoPlay면 AutoDirection>0이고 Position<total이면+1,AutoDirection<0이고 Position>0이면−1. HasPending도 같은 방향 조건을 쓴다. +1은 Moves[Position],−1은 inverse(Moves[Position−1]). HighlightedTurn=index,InFlightDirection=direction으로 설정한다. commit 때 Position+=direction,in-flight0,Fingerprint 갱신. 역방향 AutoPlay가 예약 없이 Position0에 닿으면 AutoPlay=false,AutoDirection=1,IsRunning=false,Ready와 `역방향 재생 완료` 상태(완성 검증 없음). 예약/AutoPlay가 없으면 Ready,끝이면 `NotifyComplete`: AutoPlay=false,AutoDirection=1,Navigation·SeekTarget 비움,IsRunning=false,Step=(IsSolved||!RequiresSolved)?Done:**Failed**,문구 `✅ {label} 완료 · 여섯 면 완성!` 또는 `{label} 재생 완료 · 큐브는 아직 미완성입니다.`. 수동 step commit 문구 `{중지했습니다|이전 회전으로 되돌림|한 회전 진행 완료} · {p}/{N}회`. 중지·NotifyComplete는 AutoDirection을 1로 되돌린다. 전체 문자열과 TokenSpan을 재작성하지 않는다.

중지는 requestVersion++/CTS cancel,AutoPlay=false,AutoDirection=1,예약 및 SeekTarget 비우기,StopRequested=true,in-flight가 있어도 즉시 IsRunning=false,Step=playback 있으면 Ready 아니면 None. in-flight는 완료 후 갱신한다. MainWindow StopWork는 섞는 중이면 섞기만 멈춘다. 이후 순방향은 남은 위치부터,역방향은 현재 위치부터 0까지,완료 후에도 이전/역방향으로 돌아갈 수 있다. History로 생성한 step도 같은 탐색 상태를 사용한다.

| 실제 commit | 기록 처리 |
|---|---|
| 일반/입력/솔버 앞으로 | 실제 move push |
| 일반 해법 이전 | stack top이 해당 move의 역방향인지 확인 후 pop |
| History 앞으로 | 같은 확인 후 pop |
| History 이전 | 실제 역회전 move push |

History preview는 stack열거(최신부터)의 cw반전 문자열을 표시만 한다. History 재생은 RequiresSolved=false이며 원래 기록 시작 배치를 복원한다. 큐 완료는 IsSolved를 표시하되 기록/입력 수순은 미완성 상태 도달도 정상 종료다. Local/LBL/CFOP(RequiresSolved=true) 완료는 원래 큐브 여섯 면 완성일 때만 성공이다. History 모드에서 수동 회전·섞기 commit마다 `PreviewHistory(reportStatus:false)`로 미리보기를 갱신한다. 일반 해법이 무효화되면 `큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.`,Step=None.

직접 입력은 현재 표시 프레임→모델로 변환 후 QueueFromNotation. 유효 수순이면 label `입력 수순`,RequiresSolved=false,AutoPlay=true,IsRunning=true,Executing,단계 비움으로 즉시 재생한다. 문구는 StatusMessage가 아닌 SolutionStatus에 쓴다: 진행 중 거부 `현재 풀이가 진행 중입니다. 중지한 후 다시 시도하세요.`,파싱 실패 `❌ {error}`(빈 입력 `큐브 수순이 비어 있습니다.`),결과 `✅ 완성 수순 검증 · {n}회 회전` 또는 `{n}회 회전 재생 · 완성 수순은 아닙니다.`. MainWindow는 회전·섞기 중 `회전이나 섞기가 끝난 후 수순을 실행하세요.`로 거부한다. 붙여넣기/복사만으로 실행하지 않는다.

### 10.4 슬라이더·처음·마지막의 절대 위치 이동

`RequestPlaybackSeek(target,cube,referenceFrame)`는 0≤target≤total을 검사한다. 현재 크기와 controller 크기가 같고 source fingerprint가 일치해야 한다. History preview는 step과 같은 방식으로 역수순 PlaybackState를 처음 만든다. 범위 밖이면 조용히 false(IsRunning 검사 없음). 성공하면 AutoPlay=false,Started=true,StopRequested=false,IsRunning=true,Navigation.Clear,SeekTarget=target,Executing,상태 `수순 위치 이동 · {t}/{N}회`. 연속 드래그는 이 목적지 하나를 덮어쓰며 회전 queue를 쌓지 않는다. HasPending에는 SeekTarget도 포함한다.

`TryApplyPlaybackSeek(cube,colorInput)`는 in-flight가 없을 때만 적용한다. in-flight commit은 SeekTarget이 남아 있으면 자동 정지/Done 처리하지 않고,MainWindow가 그 직후 이 함수를 호출한다. 목적지 이동은 다음 순서의 동기식 트랜잭션이다.

1. 현재 fingerprint를 다시 검사하고 cube/confirmed/history를 독립 복사한다.
2. target≥Position이면 Moves[Position..target),뒤로면 Moves[target..Position)의 역순+cw반전 목록을 만든다.
3. 복사 큐브와 confirmed의 위치·법선을 각 move로 회전한다. 일반 해법의 앞으로는 history push/뒤로는 검증 pop,History 해법은 앞으로 검증 pop/뒤로 push한다. pop은 top의 축·층이 같고 cw가 반대여야 한다.
4. 끝으로 가는 검증 해법은 `IsSolved(plannedCube)`도 확인한다. 목적지 confirmed를 계획한 큐브에서 Restore 검증하고 fingerprint를 계산한다. 실패(시작 시 confirmed Restore 실패 포함)하면 live 배치·제약·기록은 그대로 두고 playback=null,IsRunning=false,Failed,오류 문구(예 `수순 마지막 상태 검증에 실패했습니다. 현재 배치를 유지합니다.`).
5. 계획 큐브 조각과 confirmed/history를 함께 live에 복원하고 Position=target,HighlightedTurn=target−1(0이면−1),Fingerprint=목적지,SeekTarget=null,queue.Clear,AutoPlay=false,IsRunning=false.
6. 끝이면 기존 NotifyComplete,그 외 Ready와 이동 완료 상태. 원본 수순·단계·기준 프레임은 유지하며 처리로 현재 위치부터 이어간다.

MainWindow는 수동 회전·섞기·색상창 중 seek를 거부한다. 이 가드를 통과한 모든 요청은 controller 유효성 검사 **전에** 펼친 면을 닫고 자동 보기 회전을 끈 뒤 RequestPlaybackSeek를 호출한다(거부된 요청에도 적용). turn이 없으면 즉시 적용/저장하고,in-flight면 commit 후 적용해서 한 번 저장한다. timer의 idle 경로에서도 pending seek를 처리한다. 카메라 basis·Zoom·보기 preset을 초기화하지 않는다. 0회는 **그 수순의 시작 배치**이며 큐브 ResetForPlay와 다르다. 같은 규칙을 local/LBL/CFOP/History/직접 입력에 적용한다.

<a id="spec-11"></a>

## 11. 모델 없는 LBL 알고리즘

### 11.1 공통 정의

작업 Clone만 변경한다. sides=[F,R,B,L]. Position/Normal은3절. Centers는 각 법선·r 위치 색. Home(piece,scheme)은 해당 위치의 모든 경계 스티커가 센터색과 같은 조건이다. ColorSet은 불투명 색 ARGB uint를 정렬해 조각 정체성을 비교한다. Inverse(word)는 역순+cw반전. 모든 loop와 Apply에서 cancellation 확인.

Yaw(formula,k)는 FRBL ring의 문자를 k칸 옮기고 U/D와 suffix는 유지한다. Slot(k,y)=normal(sides[k])+normal(sides[(k+1)%4])+(0,y,0).

3×3에서 아래7단계를 순서대로 수행하고 각 검증 성공 뒤 `SolveStage("LBL n단계 · 제목",현재 quarter 수)`를 추가한다. 목표가 이미 된 단계도 같은 EndTurn으로 남는다. 각 phase 시작 시 progress stage=lbl. Nodes는 cross 생성 노드가 아니라 MacroSearch에서 꺼낸 노드 수 누적이다.

### 11.2 흰색 아래·초록 앞 정렬

center 배열(FaceDir 순)의 visited를 쓰는 전체 방향 BFS. 초기 Clone/빈 path부터,X/Y/Z 및 cw true/false 순으로 모든 layer를 한 번씩 돌리는 word를 action으로 한다. Down=White,Front=Green이면 그 path를 실제 작업 큐브에 적용한다. 탐색은 최대24 proper orientation이며 불가능하면 오류. 이 전체층 회전도 최종 해법에 포함한다. 이후 scheme=현재 Centers.

### 11.3 일곱 단계

| 단계/제목 | 계산 | 완료 검증 |
|---|---|---|
| 1 흰색 십자 | 11.2 정렬(OrientWhiteDown)+CrossTable | Y=−1 스티커2 조각 Home |
| 2 흰색 코너 | 아래 corner 삽입 | Y=−1 전체 Home |
| 3 2층 모서리 | middle 삽입 | Y≤0 전체 Home |
| 4 노란 십자 | MacroSearch(U,U',F R U R' U' F') | F2L 유지+위 모서리4개 U색 |
| 5 노란 면 | MacroSearch(U,U',Sune,Antisune) | F2L 유지+위면 전체 U색 |
| 6 노란 코너 자리 | MacroSearch(U,U',Aperm) | F2L/노란면/위코너 Home |
| 7 노란 모서리 자리 | 각 yaw Ua/Ub로 MacroSearch | IsSolved |

```text
Sune     = R U R' U R U2 R'
Antisune = R U2 R' U' R U' R'
Aperm    = R' F R' B2 R F' R' B2 R2
Ua       = R U' R U R U R U' R' U' R2
Ub       = R2 U R U R' U' R' U' R' U R'
```

**CrossTable:** 전체3큐브의 모서리를 AllCubies/FaceDir 순으로 돌며 `(position,흰 스티커가 향할 normal)`24상태를 index화한다. action순서는 `F F' R R' B B' L L' U U' D D'`. 24×12 transition을 계산한다. sides순으로 아래 네 목표 모서리를 식별하고 각 pose index를 base24의 네 자리로 인코딩한다(첫 side 최하위). 24⁴ sbyte table의 Goal부터 역방향 BFS,미방문−1/goal−2. 이웃을 action a로 처음 방문하면 TowardGoal[next]=a XOR1. 현재 흰 모서리4개 identity를 찾아 state를 만들고 goal까지 저장 action을 적용한다. 유효 state에서 음수 action이면 오류.

**Corners:** yaw0..3의 Down색+두 side색 조각을 찾는다. 이미 Home이면 skip. 아래 잘못 있으면 현재 Slot(at,−1)을 찾아 Yaw(`R U R' U'`,at)로 꺼낸다. U를 최대4번 돌려 Slot(yaw,+1)에 둔다. Yaw(trigger,yaw)를 Home까지 최대6회 반복. 실패하면 오류.

**Middle:** 각 side인접 색쌍 조각을 찾는다. Y0에 잘못 있으면 해당 slot의 오른쪽 삽입으로 꺼낸다. 최대4회 [검사→U]를 반복한다: 앞위 위치에서 앞색이 front센터와 맞으면 right 삽입 `Yaw(right,yaw)`,다음 side위에서 side색이 맞으면 left 삽입 `Yaw(left,(yaw+1)%4)`. 4회 안에 삽입하지 못하면 오류. right=`U R U' R' U' F' U F`,left=`U' L' U L U F U' F'`. 삽입 후 Home 검증.

**MacroSearch:** 현재 Clone+빈 path로 BFS. action은 위 표의 공식 전체다. key가 처음 나오는 상태만 큐에 넣고 goal이면 path를 작업 큐브에 적용한다. visited>600 또는 도달 불가면 오류. 4단계 key는 sides순 위 모서리 U색 여부4bit. 5단계는 Slot0..3 위코너에서 U색의 FaceColors 배열 index 네 문자. 6/7단계는 위 corner/edge의 ColorSet4개를 세미콜론으로 연결한다. 단계마다 보존 조건을 다시 검사한다.

LblCubeSolver와 CfopCubeSolver는 공통 TeachingCubeSolver의 Task.Run 경로를 쓴다. N>3이면12절 축소 후 virtual3에 선택한 마무리를 적용한다. virtual outer layer±1은 실제±r로,virtual0은 **모든 안쪽 층**으로 확장한다. stage EndTurn을 확장된 원래 크기 quarter 수로 다시 센다. 최종 작업 큐브 완성과 원본 Clone+전체 수순 완성을 모두 검사한다. LBL 결과 model은 `LBL 7단계 · 모델 없이 계산` / `축소법 N×N + LBL 7단계`,device=`규칙`이다.

### 11.4 실제 CFOP 솔버

`CfopCubeSolver`는 외부 모델·Python·기록을 쓰지 않는다. `CfopSolver`의 네 단계 결과를 위 공통 경로로 반환한다. description=`CFOP 4단계 · 2-look`,progress stage=cfop. 3×3 결과는 뒤에 `· 모델 없이 계산`,그 이상은 앞에 `축소법 N×N +`를 붙인다. 각 단계를 검증한 뒤 (방금 끝낸 그 단계 이름,누적 quarter 수)를 기록한다. 단계 시작 때 progress(name),검증 실패는 `{name} 검증에 실패했습니다.`.

| 단계 | 이름 | 검증 |
|---|---|---|
| 1 | CFOP 1단계 · Cross · 흰색 십자 | 흰색 아래·녹색 앞,아래 모서리4개 Home |
| 2 | CFOP 2단계 · F2L · 코너·모서리 네 쌍 | 아래/가운데층 전체 Home |
| 3 | CFOP 3단계 · OLL · 윗면 방향 (2-look) | F2L 보존,윗면 단색 |
| 4 | CFOP 4단계 · PLL · 윗층 자리 (2-look) | 3×3(N×N이면 virtual 3×3) IsSolved. 원래 N 검증은 TeachingCubeSolver 공통 경로 |

Cross는 LayerByLayerSolver.SolveWhiteCross의 방향정렬+CrossTable만 공유한다. LBL의 SolveCorners/SolveMiddle는 호출하지 않는다. 이후 scheme은 현재 센터다.

**F2L 쌍 탐색**:

- slot0..3은 FR/RB/BL/LF. corner위치는 Slot(i,−1),edge위치는 Slot(i,0),Slot 정의는11.1과 같다. 둘 다 Home이면 완료한 쌍이다.
- 매 slot에서 아직 Home이 아닌 모든 쌍의 bitmask를 만들고,완료한 모든 쌍을 보호한다.
- 목표 corner의 색은 Down+Sides[i]+Sides[i+1],edge는 두 side색. 실제 위치와 corner의 Down색 방향/edge의 첫 side색 방향을 추출한다.
- PiecePose=(정수 Position,Marker FaceDir),PairPose=(CornerPose,EdgePose). 이 정보는 고정 조각의 proper orientation을 유일하게 나타낸다.
- (mask,slot)마다 Lazy cache PairTable. Goal은 `(Slot(i,−1),Down;Slot(i,0),Sides[i])`.
- action은 U/U'/U2 및 열려 있는 각 slot에 yaw한 `R U R'`, `R U' R'`, `F' U F`, `F' U' F`. 모든 action이 십자·완료한 쌍을 보존하는지 solved3에서 검증한다.
- Goal부터 **inverse(action)**으로 pose를 이동하는 BFS를 한다. 처음 방문한 before에 (next,원래action)을 저장한다. 각 move는 위치가 해당 layer인 marker의 좌표와 법선을 같이 회전한다.
- k=popcount(mask)이면 상태 수는 `6·(4+k)²`여야 한다. k1/2/3/4에서150/216/294/384다.
- 실제 PairPose에서 저장된 action을 적용하며 Goal까지 간다. pose가 table에 없으면 잘못된 상태 오류. 실제 두 조각의 Home을 다시 검사한 뒤 다음 쌍으로 진행한다.

**2-look OLL/PLL**은11.3의 MacroSearch와 같은 BFS(최대600 key)를 쓰되 다음 공식 집합으로 선택한다. U action U/U'/U2는 OLL 모서리·OLL 코너·PLL 코너 탐색에만 있고 PLL 모서리 탐색에는 U가 없다(LBL은 4~6단계 U/U'만,7단계 U 없음). 각 탐색 중 cancellation을 검사한다. Nodes는 F2L에서 조회해 실행한 패턴 수와 last-layer BFS dequeue 수다.

```text
OLL 모서리:
Line = F R U R' U' F'
L    = F S R U R' U' S' F'        # f ... f'의 개별층 확장
Dot  = Line + L

OLL 코너 7공식:
Sune     = R U R' U R U2 R'
Antisune = R U2 R' U' R U' R'
H        = R U R' U R U' R' U R U2 R'
Pi       = R U2 R2 U' R2 U' R2 U2 R
U        = R2 D R' U2 R D' R' U2 R'
T        = R M' U R' U' R' M F R F'
L        = F' R M' U R' U' R' M F R

PLL 코너:
A = R' F R' B2 R F' R' B2 R2
Y = F R U' R' U' R U R' F' R U R' U' R' F R F'

PLL 모서리:
Ua = R U' R U R U R U' R' U' R2
Ub = R2 U R U R' U' R' U' R' U R'
H  = M2 U M2 U2 M2 U M2
Z  = M' U M2 U M2 U M' U2 M2 U'
```

OLL은 U+모서리3공식으로 EOkey1111까지,이어서 U+코너7공식으로 위면 완성까지다. key는11.3의 EdgeOrientationKey/CornerOrientationKey. 위 표의 T/L은 r=R M',r'=R' M으로 확장했으므로 사용자 parser가 지원하는 기호만 나온다.

PLL은 U+A/Y로 corner ColorSet key를 탐색해 모든 위 corner Home,이어서4 yaw의 Ua/Ub와 H/Z로 edge ColorSet key를 탐색해 IsSolved까지다. H/Z의 M축은 임의로 문자 yaw하지 않는다. 각 공식은 이미 완성한 F2L을 보존한다. 빈 단계도 stage metadata에 남기되 수순 빈 블록은 생략한다. 전체 공식의 최단 경로나 full OLL57/PLL21 one-look은 보장하지 않는다. 방법 구성 참고: https://www.jperm.net/3x3/cfop 및 /3x3/cfop/ll.

### 11.5 LBL 시작 전략과 완료 단계 판별

데스크톱의 LBL **풀기**는 `LblSolveChoiceWindow`(540px, 높이 내용 맞춤, CenterOwner, Dark)에서 **기존 방식 / 근접 단계부터 / 취소**를 고른다. `LblStartMode.FromBeginning/NearestStage`는 라디오 모드와 별개의 요청별 선택이며 저장하지 않는다. 완성 큐브는 기존 Done 메시지를 사용한다. 선택 중 배치 fingerprint나 모드가 바뀌면 계산하지 않는다. 취소·닫기·Esc는 기존 큐브/카메라/입력/수순/기록을 유지하며, 중복 창은 만들지 않는다.

`SolveController.RequestSolve`의 네 번째 선택 인자가 전략을 받는다(기본 FromBeginning). 요청 시작 시 전략을 고정하고 `_lblSolver` 또는 `_nearestLblSolver`를 선택한다. 기존 버전 번호·취소 토큰·fingerprint 검증과 독립 C# 수순 검증을 그대로 적용한다. 기본 방식은 기존 전체 7단계/흰색 D·녹색 F 정렬을 유지한다.

`LblStageAnalyzer`는 24개 proper 회전 프레임의 복사본을 검사해 가장 긴 완료 prefix를 선택한다. worker(LblCubeSolver NearestStage)는 Analyze를 다시 실행하고 그 Description을 첫 progress로 보고한다. 도달 불가 상태는 `조각 방향이나 교환 조건이 맞지 않는 큐브입니다. 입력한 색상을 확인하세요.`. 같은 단계면 기존 흰색 D/녹색 F 기준, 다음으로 Identity를 우선한다. 색을 바꾸거나 실제 큐브를 돌리지 않는다. 3×3의 모든 facelet을 고정한 `CubeColorInput.Assignment`의 코너 twist/edge flip 합과 동일 parity에서 비용0이 있는지 먼저 검사해 불가능 입력을 거부한다.

완료 조건은 순서대로 (1)아랫면 십자와 옆면 센터 일치, (2)아랫층 전체 Home, (3)아래 두 층 전체 Home, (4)윗면 edge 방향, (5)윗면 단색, (6)윗층 corner Home, (7)6면 완성이다. 앞 조건이 실패하면 이후 조건이 맞아 보여도 건너뛰지 않는다. 두 층+윗면 완성은5 완료/6 시작이며, corner 자리도 맞으면6 완료/7 시작이다.

근접 방식의 `LayerByLayerSolver.Solve`는 startStage=completed+1(허용 1..8),keepOrientation=true를 받는다. 생략할 단계의 실제 조건도 재검사하며(불일치 `이미 완료된 LBL {n}단계의 조건이 맞지 않습니다.`,단계 검증 실패 `{name} 검증에 실패했습니다.`) 그 단계의 progress·moves·stage metadata는 추가하지 않는다. 아랫면/윗면의 실제 센터색을 사용해 기존 공식을 적용하고, 결과를 선택 프레임 `ToModel`로 역변환해 원래 working cube에 적용한다. 초기 whole-cube 정렬 수순과 카메라 변화는 없다. 남은 단계 번호와 EndTurn은 유지하며, stage 끝마다 앞 단계 조건 및 마지막 전체 수순을 검증한다.

4×4·5×5는 센터 그룹 단색/6색 구분과 모서리 짝 맞춤을 검사한 뒤 virtual 3×3의 위 도달성 검증을 통과할 때만 기존 축소를 건너뛴다. OLL/PLL parity 등으로 virtual 3×3이 불가능하면 원래 축소·패리티 처리를 먼저 진행한 뒤 근접 LBL로 이어간다. CFOP 및 기존 LBL의 축소 경로는 그대로다. 최단 해법을 보장하지 않는다.

**선택창의 화면과 문자열:** 제목은 `LBL 계산 방식 선택`,Width540,Height=내용 맞춤,CanResize=false,CenterOwner,Dark,배경RGB10,15,29다. 세로 StackPanel margin22,spacing14. 첫 줄 `LBL을 어디서부터 계산할까요?`는20 SemiBold/White,분석 결과는14/Wrap/RGB155,215,255다. 선택 버튼은 전체 폭,padding14,12,내부 spacing5,제목16 SemiBold/설명12/Wrap이다. `기존 방식` 배경30,55,85,설명은 `흰색 아래·녹색 앞 기준으로 기존 7단계 방식으로 계산합니다.`다. `근접 단계부터` 배경25,105,65,설명은 `현재 맞춘 층과 윗면을 판단하고, 완료된 단계는 건너뜁니다.`다. 오른쪽 정렬 `취소` 버튼 padding20,8과 창 닫기/Esc는 모두 null 선택으로 끝낸다. 자동으로 어느 전략도 실행하지 않는다.

| 분석 결과 | 선택창에 표시할 문장 |
|---|---|
| 축소 필요 | 센터·모서리·패리티 축소를 먼저 진행한 뒤 완료된 LBL 단계를 판단합니다. |
| 완료 prefix=0 | 완료된 LBL 단계가 없어 1단계부터 계산합니다. |
| 완료 prefix=k (1~6) | LBL {k}단계까지 완료 · {k+1}단계부터 계산할 수 있습니다. |
| k≥5 추가 줄 | 아래 두 층과 윗면 색상이 이미 맞춰져 있습니다. |
| 완료 prefix=7 | 이미 여섯 면이 완성되어 있습니다. |

메인창에서 이미 완성인 큐브는 선택창을 띄우지 않고 `✅ 이미 여섯 면이 완성되어 있습니다.`를 표시한다. 분석이 실패하면 `LBL 단계 확인 실패: {이유}`를 오른쪽 상태에 표시하며 기존 큐브와 수순은 유지한다. 선택 중 fingerprint/풀이 방식/진행 상태가 달라지면 `선택 중 큐브나 풀이 방식이 바뀌었습니다. 풀기를 다시 눌러 주세요.`로 끝낸다.

24 프레임의 생성 순서는 right를 FaceDir 순서 R/L/U/D/F/B의 법선에서 하나 고른 다음,동일 순서의 up 중 내적0인 것을 고르고 back=cross(right,up)으로 만든다. 후보의 재정렬은 흰색 Down·녹색 Front 여부 내림차순→Identity 여부 내림차순의 안정 정렬이다. 완료 prefix가 현재 best보다 클 때만 교체하므로 나머지 동률은 생성 순서를 따른다. 프레임은 복사 큐브의 분석 좌표계로만 쓰고 화면에 전체 회전으로 재생하지 않는다.

근접 전략의 stage 이름은 원래 단계 번호를 유지하되 색 대신 위치를 사용한다. 1=`아랫면 십자`,2=`아랫면 코너`,3=`2층 모서리`,4=`윗면 십자`,5=`윗면`,6=`윗층 코너 자리`,7=`윗층 모서리 자리`이며 전체 이름은 `LBL n단계 · 제목`이다. 예를 들어 6단계부터 시작해도 표시를 1단계로 다시 세지 않는다. 기존 방식의 흰색/노란색 단계명은 11.3절 그대로다. 결과 model은3×3=`LBL 근접 단계 · 모델 없이 계산`,NxN=`축소법 N×N + LBL 근접 단계`,device=`규칙`이다.

<a id="spec-12"></a>

## 12. 4×4·5×5 축소 알고리즘

### 12.1 공통 기하·공식

C# ReductionSolver와 Python reduction은 같은 constructive 방식이다. 섞은 기록이나 외부 NxN 솔버가 필요 없다. 정확히 세 조각만 바꾸는 commutator의 conjugate를 기하에서 생성한다.

```text
WingCycle     = 2R U 2R' D 2R U' 2R' D'
DiagonalCycle = L' 2D' L 2U L' 2D L 2U'
CrossCycle    = L' 2D' L E' L' 2D L E
WingParity    = 2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2
PllParity     = 2R2 U2 2R2 U2 2U2 2R2 U2 2U2
```

Python의 PLL 원문 `2R2 U2 2R2 Uw2 2R2 Uw2`는 위 C# 단일층 확장과 동등하다. Python 내부 parser는 uppercase/lowercase와 w를 허용하지만 GUI parser는 허용하지 않는다. prefix count+w면 바깥부터 count층,plain prefix면 그 한 층. lowercase 기본depth2지만 w없이 사용하면 두 번째 한 층인 현재 내부 동작을 따른다. worker 최종 출력은 GUI가 읽을 수 있는 개별 대문자 층 표기다.

### 12.2 순수 3순환 library

조각 그룹은 (스티커 수,경계가 아닌 좌표들의 abs값 정렬)로 구분한다. 중심24개 orbit은 diagonal/cross로 나뉜다. wing24개도 독립 orbit이다. C# 위치 순서는 AllCubies; Python은 UDLRBF facelet을 순회하며 최초 만난 piece 순서다. 이 차이로 해법 문자열은 달라도 물리 결과와 phase는 같아야 한다.

base를 시뮬레이션해 그 orbit의 정확히3개 조각만 이동하는지 확인한다. source→destination permutation p에서 처음 이동한 a,b=p[a],c=p[b]를 찾는다(Python은 p[c]=a를 명시 확인; C#은 이동 조각이 정확히3개이고 모두 같은 orbit인지만 확인). 최소 index를 첫째로 cyclic canonical. 모든 축/층/cw action의 orbit 위치 mapping으로 triple BFS한다. 첫 setup path를 저장하고 24·23·22/3=**4048개**인지 검사한다. Word=Inverse(setup)+base+setup.

even permutation 풀이:

```text
while p != identity:
  a=첫 misplacement;b=p[a];c=p[b]
  c==a(2cycle)이면 c=다른 misplacement 중 a/b 아닌 첫 index
  Word(a,b,c)를 적용하고 출력에 추가
  (p[a],p[b],p[c])=(p[c],p[a],p[b])
```

parity는 inversion 수 mod2. 홀수이면 이 함수에 넣지 않는다. library는 size/orbit별 cache한다.

### 12.3 센터 정렬

4×4 목표 scheme은 **표준 Reset**의 U W,D Y,L O,R R,B B,F G다. GUI 주황 정면과 다르지만 전체 해법·수순 변환으로 일관되게 처리한다. 5×5는 현재 고정 센터 scheme을 쓴다. 여섯 색이 서로 달라야 한다.

센터 스티커1개 그룹 중24개짜리만 처리한다(5×5 고정 중앙6개는 제외). 현재색이 목표색인 dest는 먼저 자신을 source로 배정한다. 나머지는 같은 목표색의 아직 사용하지 않은 가장 앞 source를 배정한다. desired[dest]=source. 이 순열이 홀수면 첫 목표색과 같은 두 dest의 source를 교환해 even으로 만든다. 같은색 센터는 구별되지 않기 때문이다. inverse desired를 source→dest p로 만들어 위 library로 푼다. orbit key에0이 있으면 CrossCycle,아니면 DiagonalCycle. 완료 후 모든 센터색 검증.

### 12.4 wing 짝·패리티

스티커2개 중 내부 좌표≠0인 wing의 identity는 `(정렬된 ColorId A,B,sign(dot(position,cross(normalA,normalB))))`이다. 색은 다르고 determinant는0이 아니어야 한다. 거울방향을 무시하면 잘못된 wing이 짝지어지므로 sign을 반드시 포함한다.

4×4 목표는 scheme의 색과 방향,5×5는 같은 경계 좌표의 내부 좌표를0으로 만든 midge가 현재 갖는 색/방향이다. target identity 목록과 실제 identity가 각각 unique이고 같은 집합인지 검사해 source→target p를 만든다(Python은 명시 검사,메시지 `Wing edge identities are invalid.`; C#은 ToDictionary 중복 예외·KeyNotFound에 의존). 홀수 p면 WingParity 적용,센터 유지 확인,다시 p 계산. WingCycle library로 even p를 푼다.

4×4 corner ColorSet permutation이 홀수면 PllParity를 적용한다. 마지막에 센터 완성 및 모든 면 네 변의 안쪽 stripe가 각각 단색인지 검사한다. C# 단계명은 `축소법 · 센터 i/n`,필요시 `축소법 · 모서리 패리티 보정`,`축소법 · 모서리 짝 맞추기`,`축소법 · 4×4 PLL 패리티 보정`이다. C# `Append`는 센터 i/n·모서리 짝 맞추기 stage를 수순이 비어도 같은 EndTurn으로 **항상 추가**하고,패리티 두 stage는 적용할 때만 추가한다. Python 단계명은 `센터 정렬 i/n`,`모서리 패리티 보정`,`모서리 짝 맞추기`,`4×4 PLL 패리티 보정`이며 빈 단계는 생략한다.

### 12.5 단순화·virtual3

연속 동일 axis block의 각 layer 횟수를 mod4로 합친다. 0이면 삭제,빈 block이면 제거. layer오름차순,1=true1회/2=true2회/3=false1회로 출력한다. 다른 축을 건너 교환하지 않으며 **단계 경계를 넘어 단순화하지 않는다**. 빈 block을 제거한 뒤 다음 move는 직전 남은 block의 축과 비교해 합친다. Simplify는 축소 단어(C#은 Append마다,Python은 AlphaCube tail 포함)에만 적용하고 LBL/CFOP 마무리 수순은 단순화하지 않는다.

virtual3는 각 면 row/col index[0,N/2,N−1]를 샘플링한다. C# 위치좌표 기준0은 source.layers[N/2]로 매핑한다. AlphaCube 마무리는 outer face만 사용하므로 바깥층으로 바로 재생한다. LBL·CFOP의 virtual middle은 실제 모든 inner layer로 확장한다. 전체 축소+마무리를 원래 N에서 다시 검증한 뒤 반환한다.

<a id="spec-13"></a>

## 13. AlphaCube와 설치 프로토콜

### 13.1 고정 모델 manifest

`ai/requirements.txt`는 다음 세 줄이다.

```text
alphacube==0.1.6
torch==2.15.0
numpy==2.5.5
```

`ai/model-manifest.json`:

```json
{
  "name":"AlphaCube small","model_id":"small","filename":"small.zip",
  "url":"https://github.com/kyo-takano/alphacube/releases/download/assets/small.zip",
  "sha256":"f3410e382983f5b1a5115d18c4d683b2068bc38a537ce62ee16d94c91bed7292",
  "bytes":26721826,"package_version":"0.1.6",
  "source":"https://github.com/kyo-takano/alphacube","license":"MIT"
}
```

모델은 `.ai-models/small.zip`,환경은 `.ai-venv/`,둘 다 git 제외. 평소 추론은 파일만 읽으며 HTTP/API 요청을 하지 않는다. Apple MPS/CPU 선택은 alphacube.device에 맡긴다. 최단 해법 보장은 없다.

### 13.2 C#↔worker

프로젝트 root는 AppContext.BaseDirectory와 cwd 각각의 상위로 걸어 `ai/solve_cube.py`가 있는 곳을 찾는다. `.ai-venv/bin/python`이 없으면 실행하지 않고 `AI 실행 환경이 없습니다. 오른쪽 패널에서 AI 환경을 설치하세요.`. C#은 고정 경로 `.ai-venv/bin/python -u <root>/ai/solve_cube.py`를 UseShellExecute=false,CreateNoWindow=true,cwd=root,UTF8 stdin/out/err 리다이렉트로 실행한다. 이 설치/worker 경로는 macOS/Linux 방식이며 Windows용 Scripts/python.exe 자동 탐색은 현재 없다.

stdin은 JSON한 줄 후 닫는다. stdout은 **한 줄 한 JSON 이벤트**이며 라이브러리 print는 stderr로 보낸다.

```json
{"size":3,"faces":{"U":"WWWWWWWWW","D":"YYYYYYYYY","L":"OOOOOOOOO","R":"RRRRRRRRR","B":"BBBBBBBBB","F":"GGGGGGGGG"},"beam_width":1024}
{"event":"progress","stage":"loading","message":"AlphaCube small 모델을 읽는 중"}
{"event":"result","moves":"","model":"AlphaCube small","device":"cpu","nodes":0,"seconds":0.4,"already_solved":true,"stages":[{"name":"AlphaCube 3×3","end_turn":0}]}
{"event":"error","message":"오류 설명"}
```

위는 요청·progress·완성 상태 result·별도 실패 error의 형태 예시다. error는 성공 result와 함께 보내지 않는다. 유효 progress stages는 loading/searching/centers/edges/parity/reduced 등. 빈 줄은 무시. stage 기본값 loading,model 기본값 `AlphaCube small`,device 기본값 cpu. 미지원 이벤트는 `AlphaCube가 알 수 없는 응답을 보냈습니다.`,잘못된 JSON도 실패. error 이벤트 메시지가 우선하며 stderr가 비고 결과가 없으면 `AlphaCube 결과가 없습니다.`. timeout은 `AlphaCube 풀이 제한 시간(120초)을 넘었습니다.`. nonzero exit/결과없음은 stderr 요약(최대500자) 포함 오류. linked cancellation timeout120초에 process tree를 죽인다. 사용자 취소와 timeout을 구분해 보고한다. stdout/stderr를 함께 읽어 교착을 피한다.

### 13.3 3×3 neural search

worker 입력 face order=UDLRBF,color order=**WYORBG**. 면 키 집합이 UDLRBF이고 문자가 WYORBG 안인지,여섯 면9칸·각색9개·센터서로다름 검사. 반환 키는 `nodes`(num_nodes 값)·`already_solved`. 이미 완성이어도 `loading` progress가 먼저 나간다. searching 메시지 `{DEVICE}에서 풀이 탐색 중 · beam {w}`. 오류 메시지: 모델 없음 `모델이 없습니다. 오른쪽 패널에서 모델을 다운로드하세요.`,SHA 불일치 `모델 파일 검사 실패. 오른쪽 패널에서 모델을 다시 다운로드하세요.`,시간 초과 `탐색 제한 시간(90초)을 넘었습니다. 다시 시도하세요.`,해법 없음 `탐색 범위 안에서 풀이를 찾지 못했습니다. 큐브 상태는 변경하지 않았습니다.`,자체 검증 실패 `모델 수순의 자체 검증에 실패했습니다.`. AlphaCube facelet순서는 row-major가 아닌 **(6,3,0,7,4,1,8,5,2)** 이므로 면별로 이 index순으로 color index를 넣는다.

1. torch threads=min(4,현재 threads),Cube3(allow_wide=false),env.state=np.int64 stickers.
2. env.reset_axes(),env.validate(). env.is_solved이면 모델 로드 없이 빈 해법.
3. checkpoint SHA-256 확인,alphacube.load("small",quantize_on_cpu=false,cache_dir=.ai-models).
4. beam_width는 int128..8192,기본1024. [width,min(8192,width·4)]의 중복을 제거해 순서대로 beam_search(max_depth40). search.predict를 감싸 전체 탐색90초 deadline 검사.
5. 첫 solutions[0]을 별도 Cube3에 적용해 solved 확인. moves/model/device/num_nodes/seconds 반환. 원래 predict는 finally 복원.

4×4·5×5는 Python facelet simulator→12절 reduction→virtual_faces→위 3search→outer 수순 적용→원래 N solved 및 원본에 전체 수순 재적용 solved 검증. reduction stages와 AlphaCube 마무리 EndTurn을 합친다. 3×3 stage는 `AlphaCube 3×3`(end_turn=parse한 quarter 수),N×N 마무리는 `AlphaCube 3×3 마무리`(tail이 비면 생략,tail은 simplify). N×N 결과 model=`축소법 N×N + AlphaCube small`,추가 필드 `reduction_turns`,already_solved=전체 수순 없음,seconds=전체 시간. Python simulator도3절의 좌표/법선/순열을 사용한다. numpy 새 배열의 `new[permutation]=old`로 회전하며 source→dest 방향을 뒤집지 않는다.

### 13.4 설치·다운로드 상태

LocalModelState 순서=Checking,Ready,EnvironmentMissing,ModelMissing,ModelCorrupt,Installing,Downloading,Failed. lock으로 상태/message/progress를 보호한다. 시작 때 백그라운드 CheckAsync. python 실행파일 존재→manifest 크기와 SHA 검사. python만 존재하는 경우 패키지 import까지 확인하는 상태는 아니다.

| 상태 | 표시/버튼 |
|---|---|
| Checking/Ready | 설치 상자 숨김;Ready일 때 local 풀기 허용. Checking 버튼은 `확인 중`·비활성 |
| EnvironmentMissing | 본문 `AI 실행 환경과 모델이 없습니다.\nPython 패키지(PyTorch 등)를 설치하고 모델을 받습니다. 시간이 몇 분 걸릴 수 있습니다.`,버튼 `AI 환경 설치 + 모델 다운로드` |
| ModelMissing/Corrupt | 본문 `{name} 모델이 없습니다 ({size}).\n한 번 받으면 오프라인으로 풉니다.` / `모델 파일이 손상되었거나 버전이 다릅니다.\n다시 받으세요.`(size=manifest bytes/1e6 F1 MB),버튼 `모델 다운로드` |
| Installing/Downloading | 취소,진행률(unknown이면 indeterminate) |
| Failed | 다시 시도,오류 OrangeRed |

설치 상자는 풀이 방식이 LocalModel일 때만 보인다. 그 외 상태 본문은 Message 그대로. Check 메시지: `AI 실행 환경과 모델이 없습니다.`/`{name} 모델이 없습니다.`/`모델 파일이 손상되었거나 버전이 다릅니다.`/`{name} 모델 준비됨`,예외면 Failed. InstallAsync는 먼저 Check를 다시 하고 Installing·Downloading 중이면 무시. Installing은 처음 `AI 실행 환경 설치 중 (Python 패키지)`,이후 stdout 각 줄을 140자로 잘라 표시(progress null). Downloading은 처음 `{name} 다운로드 준비 중`(0),진행 `다운로드 중 {done/1e6:F1} / {total/1e6:F1} MB`,ready 이벤트 때 `모델 검사 중`(1). 설치 후 Ready가 아니면 `설치 후 검사에 실패했습니다. 다시 시도하세요.`. 취소하면 다시 Check 후 메시지 앞에 `취소했습니다. `. nonzero exit는 stderr 마지막 5줄 중 마지막 줄 또는 `종료 코드 N`.

EnvironmentMissing이면 `/bin/bash setup-local-ai.sh`. 이 스크립트는 CUBEGAME_SETUP_PYTHON이 있으면 우선,없으면 python3.13→3.12→3.11 순으로 선택해 venv 생성(`.ai-venv/bin/python`이 실행 가능하지 않을 때만),pip install -r과 prepare_model(--json 없이)은 항상 실행. 쓸 수 있는 Python이 없으면 stderr `Python 3.11–3.13을 설치한 후 다시 실행하세요.`,exit1. python이 있으면 `python -u ai/prepare_model.py --json`으로 모델만 받는다.

prepare_model은 유효 SHA 캐시가 있으면 재사용. 아니라면 User-Agent=CubeGame-local-solver,HTTP timeout60초,256KiB chunk,`.ai-models/small.download`에 기록한다. 크기와 SHA 검증 후 small.zip으로 replace,finally 임시파일 삭제. JSON progress는 percent가 바뀔 때 `{event:progress,done,total}`(total=Content-Length,없으면 manifest bytes),완료 `{event:ready,path}`,실패 `{event:error,message:"{예외형}: {msg}"}`. --json 모드의 로그는 stderr. 일반 실행 stdout은 읽기 쉬운 로그다. 취소는 프로세스 트리 종료 후 다시 Check,환경이나 완성 모델을 임의로 삭제하지 않는다.

AlphaCube 저작권은 Copyright(c)2023 Kyo Takano,MIT. `ai/THIRD_PARTY_NOTICES.md`에 출처 https://github.com/kyo-takano/alphacube,참고 commit d549835d62f56cf7816b0f02a3281fd6f7ff686f 및 MIT 전문을 보존한다. 학습 모델을 직접 생성하지 않으며 위 checksum 가중치를 사용한다.

<a id="spec-14"></a>

## 14. 저장과 이전 상태 호환

### 14.1 파일과 JSON schema

기본 디렉터리는 `.NET Environment.SpecialFolder.LocalApplicationData` 아래 CubeGame. 3×3=`cube-state.json`,4/5=`cube-state-4.json`/`cube-state-5.json`. JSON property는 **PascalCase**,enum은 숫자,색은 unsigned32bit ARGB,WriteIndented=true. 테스트는 MainWindow 내부 생성자의 stateDirectory를 임시 디렉터리로 지정한다.

```text
CubeSaveData {
 Version:int=3, ReferenceVersion:int=1, Size:int,
 SavedAt:string|null, // yyyy-MM-dd HH:mm:ss, 저장 시각의 로컬 시간
 StateCode:{U:string,D:string,L:string,R:string,B:string,F:string}|null,
 View:ViewState|null,
 GreenNotationFrame:int[9]|null,
 ReferenceNotationFrame:int[9]|null,
 ViewPreset:0|1|2|null, // Reference=0,GreenFront=1(`녹색 정면` 버튼),GreenRed=2(버튼 없음). 문자열 enum은 JsonException→Load 실패
 Cubies: [{GX:int,GY:int,GZ:int,FaceColors:uint[6]}] (정확히 N³),
 ConfirmedStickers:[{X:int,Y:int,Z:int,Face:0..5,Color:uint}]
}
ViewState {
 ProjectionVersion:int=1, Zoom:float=1, // 저장값. 누락된 구형 ProjectionVersion은 0
 Xx,Xy,Xz,Yx,Yy,Yz,Zx,Zy,Zz:float
}
```

FaceColors 순서 R,L,U,D,F,B. uint=(A<<24)|(R<<16)|(G<<8)|B. 투명면은 `Colors.Transparent`=0x00FFFFFF(JSON 16777215). 길이가 6이 아닌 FaceColors는 오류 없이 무시되어 그 조각은 모두 투명으로 남는다. 자동 Load는 색을 검사하지 않고 개수 N³·좌표 −r..r·좌표 중복만 거부한다. View의 Xx/Xy/Xz는 viewX,나머지도 각 basis다. GreenNotationFrame은 rightXYZ/upXYZ/backXYZ. 녹색 기준 미사용이면 null이며 Reference preset. 이 schema로 저장한 임의 순서 Cubies도 좌표로 복원한다.

`StateCode`는 면마다 N² 문자를 N글자씩 `|`로 나눈 값이고 **모델의 실제 면 기준**이다. UI에서 녹색 정면 기준으로 복사한 코드와 JSON의 StateCode는 다른 좌표계일 수 있다. JSON에는 프레임과 카메라가 별도로 있으므로,보기와 무관하게 물리 배치를 보존한다. StateCode-only 입력도 실제 모델 면 기준으로 해석한다. property 이름은 대소문자를 구분하고,별도 JsonNamingPolicy나 문자열 enum converter를 사용하지 않는다. Version은 저장 시3이지만 읽을 때 지원 버전을 엄격히 가르는 분기는 없다. Size가 생략되면 DTO 기본값3,ReferenceVersion이 생략되면0,View가 생략되면null이다.

저장 대상은 **실제 배치·카메라·줌·preset·수순 프레임·confirmed**다. 기록/해법/커서/설치진행/autoRotate/섞기 설정은 저장하지 않는다. commit마다,색 입력/조건해제,보기 변경,위아래 바꿈 애니메이션 종료,Quick 섞기 즉시 적용 후,재생 위치 이동 적용 후,JSON 불러오기·큐브 초기화 후,줌 debounce,드래그 종료,크기 전환 전후,창 Closing 때 저장한다. 모든 자동 저장은 last-size도 함께 쓴다. 실패하면 상태줄 `저장 실패: {msg}`. Closing은 도움말·LBL 선택창 닫기·설치취소·솔버취소와 창 배치 저장도 수행한다.

`ui-settings.json`(같은 디렉터리,`Game/UiSettingsStore`) = `{StepPanelX:double|null, StepPanelY:double|null, PlaybackSpeed:double=1, WindowWidth/WindowHeight:double|null(보통 창 클라이언트 DIP), WindowX/WindowY:int|null(픽셀), WindowState:"Normal"|"Maximized"|"FullScreen"|null}`. 읽기 실패는 기본값. 로드 검증: PlaybackSpeed 비유한·≤0→1,StepPanelX/Y 비유한→null,WindowWidth/Height 비유한·≤0→null. WindowX/Y·WindowState는 검증하지 않고 모르는 문자열은 Normal로 처리. 재생 속도·스텝 위치는 바뀔 때 즉시,창 필드는 Closing 때만 저장. 쓰기 실패는 무시한다. 큐브 상태와 별개다.

### 14.2 로드와 migration

먼저 confirmed를 비운다. 파일 없음/잘못된 size·조각수·좌표/JSON 오류면 Load=false. 유효하면 Cube.Restore→RestoreView→프레임 복원→confirmed 복원 순서. 주석 제약만 잘못된 파일은 제약만 버리고 큐브는 유지한다. 프레임이 잘못되면 Identity로 되돌린다. Version 필드는 현재 load에서 별도 분기하지 않는다.

View=null이면 기본각도/Zoom1. ProjectionVersion!=1이면 예전 뒤집힌 투영을 폐기하고 기본각도로,유효한 양수 Zoom은 .4~2.5 clamp해 유지한다. ProjectionVersion1이면 basis9개를 검사 없이 그대로 읽고(NaN·비직교도 수용),Zoom은 finite·>0이면 [0.4,2.5] clamp,아니면1. preset 복원: Green 프레임이 있으면 preset∈{1,2}는 그대로,null/0이면 GreenRed(2); Green 프레임이 없으면 저장 preset과 무관하게 Reference. GreenNotationFrame은 Enabled일 때만,ReferenceNotationFrame은 Identity가 아닐 때만 저장한다. 정의되지 않은 preset 값이나 잘못된 프레임이 하나라도 있으면 Restore(null): 두 프레임 Identity,preset Reference. 프레임 검증: 길이9,값−1..1,각 벡터 단위·직교,right×up=back.

ReferenceVersion이 없는0이고 센터가 R G/L B/U Y/D W/F R/B O인 구형 배치면 모든 X층 true를 두 번 돌린다. confirmed도 같은 회전을 적용한다. 기본각도로 돌아가되 Zoom은 유지한다. 저장 시 ReferenceVersion1이므로 다음 로드에 반복하지 않는다.

크기 선택 시3보다 크면 uniform center groups를 U W/F O/R G 배치로 **proper 전체 회전 BFS** 정렬한다. 각 면 센터색이 혼합이면 손대지 않는다. 목표와 같으면 회전하지 않는다. 색6배열을 X/Y/Z true로 돌리는 BFS로 목표를 찾고 그 경로를 모든 층에 적용한다. 이후 선택 preset/기준을 다시 맞춘다. 크기를 바꾸면 해당 크기 저장 상태는 읽지만 세션 기록은 새로 시작한다.

`CubeSizeStore`는 같은 상태 폴더의 `last-size`에 3/4/5 정수를 저장한다. MainWindow 시작 순서: UiSettings 읽기→창 배치 복원→아이콘→last-size→new CubeNxN→solver.SetCubeSize→ResetForPlay→Load→UI 생성(크기·층 패널은 로드된 크기로 Refresh). 크기 선택/JSON 입력/큐브 저장 때 현재 크기를 함께 저장한다. 파일이 없는 기존 데스크톱 설치는 cube-state.json/cube-state-4.json/cube-state-5.json 중 Size가 파일명과 맞는 가장 최근 UTC 수정 파일을 참고한다. 잘못된 값/읽기 실패는 시작 시3,초기화 시현재 크기를 유지한다. 초기화는 last-size 재읽기→진행 중 회전·반전·섞기·풀이 중단→해당 크기의 완성 배치→선택 보기·표기 복원→모든 크기 UI 동기화→자동 저장 순서다.

**시작·크기 변경·초기화의 차이:**

- 시작: 화면 설정 읽기→last-size 결정→해당 크기 ResetForPlay→자동 저장 Load→저장 카메라·프레임으로 화면 구성. 저장 파일이 없으면 기본 상태다. 이 경로는 별도의 RestoreSelectedView를 호출해 저장된 자유 카메라를 덮어쓰지 않는다. 자동 보기 회전·세션 기록·수순은 새로 시작한다.
- 다른 크기 선택: 현재 큐브 저장→솔버/기록 비움→새 크기 ResetForPlay→카메라 ResetView(Zoom1)→그 크기의 자동 저장 Load→4/5의 단색 센터 전체 방향 정렬→RestoreSelectedView→UI 동기화·저장. 저장한 Zoom은 Load에서 복원되지만 자유 드래그 각도는 선택 보기의 각도로 재설정된다. 대상 저장이 없으면 현재 선택 프레임/preset을 이어서 사용한다.
- 큐브 초기화: last-size를 다시 읽고 해당 크기의 **완성 배치**를 새로 만든다. 해당 크기 저장 배치를 다시 로드하는 동작이 아니다. 현재 Zoom과 선택 preset은 유지하고,그 preset의 보기와 표기 기준을 완성 큐브에서 다시 맞춘다. 기록·지정 조건·준비 수순·계산·층 회전·섞기를 비운다. 초기화 버튼은 확인창만 열며, 예를 선택했을 때만 위 초기화 절차를 실행한다. 아니오·Esc는 큐브·카메라·줌·펼친 면·저장 파일을 그대로 유지한다.
- 시점 초기화: 배치를 유지한 채 Reference preset을 명시적으로 선택한다. 다른 크기의 저장 파일은 읽지 않는다.

last-size가 **없는 경우만** 예전 크기별 파일의 수정시각을 조회한다. last-size가 존재하지만 내용이 잘못된 경우에는 과거 파일 검색 없이 fallback을 쓴다. 예전 파일 후보 검사는 JSON 해석과 Size 일치에 한정되며,전체 조각 배치가 정상이라는 검증까지 수행하는 선택기는 아니다. 수정시각 동률은 후보 순서3→4→5에서 먼저 고른 크기를 유지한다. 상태 디렉터리는 필요하면 생성한다.

### 14.3 JSON 내보내기·불러오기

`CubeStateStore.Serialize`는 위 CubeSaveData에 `SavedAt:"yyyy-MM-dd HH:mm:ss"`와 `StateCode:{U,D,L,R,B,F → "행|행|…"}`(CaptureFaces를 N글자씩 `|`로 나눈 고정 실제 면 코드)를 더해 쓴다. 빈 스티커로 코드화에 실패하면 StateCode=null. 자동 저장 파일도 같은 형식이며 기존 Load는 추가 필드를 무시한다.

파일 선택 창은 쓰지 않는다. 두 버튼 모두 고정 파일 `CubeStateStore.SavedJsonFileName`=`cube-saved.json`(상태 디렉터리,`MainWindow.SavedJsonPath`)을 쓴다. **JSON 저장**은 Serialize 결과를 덮어쓰고 `큐브 상태를 저장했습니다 · N×N\ncube-saved.json`을 표시한다(IOException/UnauthorizedAccess만 `JSON 저장 실패: {msg}`). **JSON 불러오기**는 파일이 없으면 `저장된 JSON이 없습니다. 먼저 JSON 저장을 누르세요.\ncube-saved.json` 안내만 하고 큐브를 바꾸지 않으며(읽기·가져오기 실패 `JSON 불러오기 실패: {msg}`; catch 대상 ArgumentException·InvalidOperationException·JsonException; 성공 `JSON 큐브 상태를 불러왔습니다 · N×N\ncube-saved.json · 풀기로 해법을 계산하세요.`),있으면 읽어 `MainWindow.ImportStateJson(json,name)`:

1. 회전·섞기·풀이·색상창 중이면 거부(`회전·섞기·풀이가 끝난 후 불러오세요.`). 이 바쁨 검사가 파일 존재 검사보다 먼저다.
2. `ReadSize`: JSON 오류(0바이트 포함) `JSON 형식이 올바르지 않습니다: …`,JSON 리터럴 null `빈 JSON 파일입니다.`,Size∉{3,4,5} `큐브 크기(Size)는 3, 4, 5 중 하나여야 합니다.`(ArgumentException). Size가 없으면 3.
3. 새 CubeNxN(Size)·임시 renderer(현재 카메라 복사)·임시 confirmed·임시 기준에 `Import`. Import 전에 임시 큐브를 ResetForPlay한다. Cubies가 비어 있지 않으면(Count>0) 정확히 N³개여야 하고(`조각 수가 N×N×N 큐브와 맞지 않습니다.`) 그대로 복원,아니면 비어 있지 않은 StateCode를 `DecodeFaces`(칸 수·팔레트·색별 N²·홀수 중심 6색 검사)로 만든다. `[]`·`{}`는 없는 것과 같다. 둘 다 없으면 `Cubies 또는 StateCode 항목이 없습니다.`. 둘 다 있고 배치가 다르면 `StateCode와 Cubies가 서로 다른 배치입니다. 한쪽만 남기고 다시 불러오세요.`. Fingerprint로 빈/잘못된 색을 거부하고,둘 다 있으면 StateCode 배치가 Cubies와 같아야 한다. 이 단계까지 실패하면 실제 큐브·카메라·기록은 그대로다. 불러온 파일은 ReferenceVersion≥1로 간주해 구형 방향 보정을 하지 않는다. View가 있으면 카메라를 복원한다.
4. 성공: 펼친 면 닫기·반전 취소. 크기가 다르면 현재 크기 상태를 저장하고 SetCubeSize(기록·해법 초기화)·제목 변경,같으면 solver.Reset(기록 포함). 큐브 교체,카메라 적용,기준 Restore(파일에 View가 없으면 RestoreSelectedView),confirmed Restore,섞기 카운터0,자동 회전 off,기준 동기화,자동 저장,상태 메시지.

자동 Load와 사용자 JSON Import의 검증 범위는 다르다. 자동 Load는 Cubies가 있는 저장 파일을 대상으로 크기·조각 수·좌표·JSON을 읽으며 StateCode-only를 처리하지 않는다. 사용자 Import는 StateCode-only를 허용하고,Cubies와 StateCode가 함께 있으면 literal 배치를 비교한다. Cubies-only Import의 Fingerprint 검사는 표면의 빈 칸/비팔레트 색을 찾지만 각 색의 총개수·조각 방향·물리적 도달성을 독립적으로 검사하지 않는다. StateCode를 Decode하는 경로의 개수/홀수 센터 검사는 3.4절을 따른다. 어느 경로도 불완전한 색을 추측해 교정하지 않는다. 도달성·최종 풀이 검증은 색상 편집/솔버의 별도 책임이다.

직접 지정 주석이나 프레임 데이터가 잘못된 경우는 파일 전체를 거부하는 조건으로 쓰지 않는다. 지정 주석은 비우고 큐브를 유지하며,프레임은 기본 Reference/Identity로 되돌린다. Import는 MainWindow의 임시 큐브·renderer·입력·프레임에서 끝까지 처리한 다음 live 객체를 교체하므로,입력 파일 오류로 현재 배치를 부분 교체하지 않는다. View가 없으면 임시 renderer에 현재 Zoom을 복사한 뒤 선택 보기 각도로 재설정한다. SavedAt은 표시용 메타데이터이며 상태 충돌 해결이나 최근 크기 선택에는 쓰지 않는다.

큐브 초기화는 진행중 turn/queue 폐기,solver/history/confirmed 비우기,ResetForPlay,Zoom 유지(ResetViewAngle),선택 preset+기준 복원,autoRotate off,저장이다. 시점 초기화 버튼은 이 동작을 호출하지 않는다.

<a id="spec-15"></a>

## 15. 도움말과 정적 자산

### 15.1 도움말 창·문서 파싱

해법 도움말(H)은 메인 좌상단 버튼 또는 H로 연다. 한 창만 유지하며 재요청은 Activate. 비모달 owner window,1100×820,최소840×600,CenterOwner,Dark,BG10,15,27. 제목 `큐브 해법 도움말 · LBL / CFOP / 축소법`. root margin18,rows Auto/Auto/*,헤더 `큐브 해법 · 3×3 / 4×4 / 5×5`22 SemiBold 및 닫기. 안내 `풀이 방식 탭과 왼쪽 단계를 선택하세요. · SOLVING_GUIDE 문서와 그림 포함 · H / Esc: 닫기` 12px,RGB185,200,220,margin0,8,0,14. `닫기` 버튼 padding18,5. H/Esc로 닫는다.

세 탭: `LBL · 층별 공법`, `CFOP · 2-look`, `4×4 / 5×5 · 축소법`. 탭별 cols218,14,*의 단계 ListBox+본문 ScrollViewer(탭 페이지 grid marginTop12,본문 padding4,0,12,16). 단계 글자13/lineheight20,padding10,8,BG18,26,43. 본문 spacing12,세로Auto/가로Disabled,단계 변경 때 scroll0. 첫 탭/첫 단계로 시작한다.

17.1의 문서를 `docs/SOLVING_GUIDE.md`로 저장한다. CRLF→LF 후 `^## (.+)$`로 절을 나눈다. LBL/CFOP 탭은:

1. 시작하기=해당 절 첫 `###` 전의 소개
2. 그림과 회전 기호=그림 읽는 법+회전 기호 절
3. 각 `###`별 단계
4. LBL과 CFOP 비교
5. 프로그램 조작=17.2의 Controls

축소 탭은17.3의 Overview/Centers/Edges/Parity/Finish/Controls 여섯 페이지이며 ListBox 제목은 `크기 선택과 전체 흐름`,`1단계 · 센터 정렬`,`2단계 · 모서리 짝 맞추기`,`3단계 · 패리티 보정`,`4단계 · 3×3 마무리`,`프로그램 조작`(첫 제목은 상수의 `##` 제목과 다르다). 이 마지막 두 부록은 프로그램에서 raw string 상수로 보관한다.

경량 Markdown renderer는 제목,가로선,목록,문단,표,이미지,**굵게**,`code`,링크 label을 지원한다. 제목은 `###`로 시작하면(#### 포함) 18,그 외 22,SemiBold,marginTop6. 가로선(`---`)은 높이1 RGB55,75,105 margin0,6. 목록 `- `는 `• `로 바꾸고 번호 목록은 그대로,왼쪽 margin6. 문단은 연속 줄을 공백으로 합치되 다음 줄이 `#`,`|`,`![`,`- `,`\d+. `로 시작하면 끊는다. `![..](img/*.svg)`가 든 줄은 그림만 그린다. 표 글자13,첫 행 SemiBold. 본문14px,lineheight=font·1.65,White. code=Menlo/Courier New,RGB140,220,255. 외부 링크는 표시 label만 렌더하며 클릭 네비게이션은 없다. 표는 균등열,cell padding8/border65,85,115 .5,헤더32,47,69/본문16,24,39. 이미지 문법은 `![...](img/name.svg)` 및 본문 `[...](img/name.svg)`이며 basename으로 **포함 PNG**를 읽는다. Stretch.Uniform,MaxWidth=PNG pixelWidth/2,White background,radius8. 그림 cache는 창 종료 때 Dispose한다.

### 15.2 원본 자산을 고정하는 방법

다음 manifest는 현재 아이콘·13개 PNG·13개 SVG·README용 스크린샷 두 개의 원본이다. 앱 구현 소스 다운로드가 아니며,문서만으로 재구현할 때도 이 자산을 그대로 복원한다. base URL은 불변 commit에 고정한다.

```text
https://raw.githubusercontent.com/mokguylee-prog/CubeGame/02d00a16a67493ebf355a4921542100f8f735ab2/
```

각 행은 `경로 바이트수 SHA256`. 다음 스크립트가 이 블록을 읽는다.

```asset-manifest
CubeGame.Avalonia/Assets/Guide/cfop-2-f2l.png 153972 2141e941f92501027ad09d27850c8b4af9fe705fc51e074ddd2ea4ccb7295349
CubeGame.Avalonia/Assets/Guide/cfop-3-oll-corners.png 71828 20436e9110bceb7cd7d6e21dc04864e2d3626859b324b1e59f666cda8e27cdc7
CubeGame.Avalonia/Assets/Guide/cfop-3-oll-edges.png 32408 5035c91cf68a67202f5b56afb369696d6134f1742b30a609c336efbf93b21fc9
CubeGame.Avalonia/Assets/Guide/cfop-4-pll-corners.png 52214 ac8c39396081891c9445783cbbae4c5d619a7f520cd60d32c568ff649386c00c
CubeGame.Avalonia/Assets/Guide/cfop-4-pll-edges.png 54872 84719b95f44ebd0c9c4429a1f65dbcad7179077b6b1646fe09595384eab96e43
CubeGame.Avalonia/Assets/Guide/lbl-1-cross.png 96309 7308022cee2bca69244cfb8c3e949c3d215985fa395c460848398a5b7e56e049
CubeGame.Avalonia/Assets/Guide/lbl-2-corners.png 81670 50bad96f1294f5d09d47feebb4b979fc5af90ebdb77b981fedece69cb45c75d5
CubeGame.Avalonia/Assets/Guide/lbl-3-second-layer.png 63680 d0eb01d36100b32a9a05764c44790d02bc515183555a2dd8d379e52fccfe3b4c
CubeGame.Avalonia/Assets/Guide/lbl-4-yellow-cross.png 41061 bf0dab074e8e9a2fe32509c2b1b787b4046a4da4d7b0dd510e9e47cce5a02af1
CubeGame.Avalonia/Assets/Guide/lbl-5-yellow-face.png 30752 67cdb9d7d00030ad3145aad0d59c73c63ea5cf548984967c2706e6df31100f28
CubeGame.Avalonia/Assets/Guide/lbl-6-corner-position.png 38442 072f5aee91f01e5f1064f248d8827554141164cfd819c4582380b602a07b6453
CubeGame.Avalonia/Assets/Guide/lbl-7-edge-position.png 41920 fc2a264451a7bc69a59fa88d9cf64370d59ef93fa77f8d0656038f4a88e6f330
CubeGame.Avalonia/Assets/Guide/notation.png 176024 fff82fd85140601c32d5123fa9a6fa74e6f6c35307a064858155ad1560028370
CubeGame.Avalonia/Assets/icon.icns 255069 1616844f15a52c63d5f56e8209704d4348c9e3e68582feed7577f1eff864c5b5
CubeGame.Avalonia/Assets/icon.png 20345 38902bc88926c896bffbad8bc150704201ca74a284e7f3d5605d7edd93973f48
docs/img/cfop-2-f2l.svg 19759 789d6ede95a9dfc8252f2820eab0b3efc3dd3d7a9ab325440a9cfbb7643d722c
docs/img/cfop-3-oll-corners.svg 17915 72ab4b7c6d6d981b23244b7181e5abf0f1865636fc9cffd5caeede8a06c79626
docs/img/cfop-3-oll-edges.svg 8127 3ea8ca947ba10cd47ad91519139588cc1947fee0f0a46cbf96b864213539081c
docs/img/cfop-4-pll-corners.svg 7542 18a78b6928e858d2874563f0a5aa25835d04770f029d54a55bcb72008e5d5001
docs/img/cfop-4-pll-edges.svg 12947 5c11222e57023caac92f29d264a6c9cd8c96e879d5defaecfd54a5957caf6bc7
docs/img/lbl-1-cross.svg 9600 dc757b481b28819dd5d3cb69abb7081aea7d1754da83ac12431c6798bece2170
docs/img/lbl-2-corners.svg 10326 4c1fff9db74c6422a01eda95157a33ad9bdfeb3301025544c840df886b69c54c
docs/img/lbl-3-second-layer.svg 7163 6abb47b4b32a445782c0e135aebb8c94cbdbb0b4718ee5d94d00b32264c7fb03
docs/img/lbl-4-yellow-cross.svg 8702 4a307af1be3659ab9343b8eefc1a2985cdd138b41314451a87656945388c923f
docs/img/lbl-5-yellow-face.svg 6095 bfa98ce791de25911613eaf92a31e264fe9d224c44bc86fd065baea4066300ae
docs/img/lbl-6-corner-position.svg 4198 45f70d64d89874f8e20d69eb664ca516c74d9ef26300aca5de15ee01f11b39cb
docs/img/lbl-7-edge-position.svg 7524 dac481315661207d6071907f17b79d8350d9bbad3744316c4c977aaebb2d35cb
docs/img/notation.svg 23398 089ba209fcea6fca01a77273932f0142124f7303fc0e0cedcdfe0ff0fa6cfd69
screenshots/screenshot.png 771626 838e21093d4153d0fc029425773ff8391e094b59bd875175f5d55f5f55b9ec3c
screenshots/screenshot2.png 818939 cf6c16a1b50bc973310a2e925d7567d959c88e744e003b3756f4cfaa5ea480b0
```

아래를 새 프로젝트 root에서 실행하면 **이 SPEC.md 한 파일**을 입력으로 자산과 도움말 Markdown을 복원한다. 다운로드 결과를 길이/SHA로 검사한 뒤 파일로 쓴다. 모델은13절의 별도 manifest를 쓴다.

```python
from pathlib import Path
import hashlib, re, urllib.request

spec = Path("SPEC.md").read_text(encoding="utf-8")
base = "https://raw.githubusercontent.com/mokguylee-prog/CubeGame/02d00a16a67493ebf355a4921542100f8f735ab2/"
block = re.search(r"```asset-manifest\n(.*?)\n```", spec, re.S).group(1)
for line in block.splitlines():
    name, length, digest = line.split()
    data = urllib.request.urlopen(base + name, timeout=60).read()
    assert len(data) == int(length), name
    assert hashlib.sha256(data).hexdigest() == digest, name
    path = Path(name)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)
guide = re.search(r"<!-- embedded-guide:start -->\n~~~~markdown\n(.*?)\n~~~~\n<!-- embedded-guide:end -->", spec, re.S).group(1)
Path("docs/SOLVING_GUIDE.md").write_text(guide + "\n", encoding="utf-8")
```

그림은 이미 완성된 SVG/PNG이므로 앱 빌드에 CairoSVG가 필요 없다. 재생성 도구를 구현할 경우 make_cube_svgs는3×3 시뮬레이터에서 각 공식의 역수순으로 상황을 생성하고,하층 보존/OLL노란코너수/PLL윗면 보존을 assert한 뒤 SVG를 만든다. render_guide_assets는 각SVG font-family의 mono 여부로 macOS Menlo/Apple SD Gothic Neo,다른OS DejaVu Sans Mono/Noto Sans CJK KR를 지정하고 CairoSVG.svg2png(scale=2)로 Assets/Guide에 쓴다. **현재와 같은 비트맵이 필요할 때는 재렌더보다 manifest 원본을 쓴다.**

<a id="spec-16"></a>

## 16. 빌드·실행과 구현 경계

### 16.1 실행 스크립트와 macOS 번들

`run-avalonia.sh`는 bash,set -euo pipefail,스크립트 폴더를 root로 삼는다. `~/.local/share/dotnet9/dotnet`이 실행 가능하면 DOTNET_ROOT와 PATH에 우선한다. root에서 다음을 수행한다.

```bash
python3 scripts/build-version.py prepare
dotnet build CubeGame.Avalonia/CubeGame.Avalonia.csproj /property:GenerateFullPaths=true /consoleloggerparameters:NoSummary
python3 scripts/build-version.py commit
open -n "$ROOT_DIR/CubeGame.app"
```

빌드가 실패하면 set -e로 commit 단계를 건너뛰어 version.txt만 준비값으로 남고 카운터는 유지된다.

앱 csproj는 macOS에서만 `Target Name="CreateAppBundle" AfterTargets="Build"`(앱 프로젝트가 빌드될 때마다,솔루션·테스트 빌드 포함)로 `bash build-app-bundle.sh appDir outDir icns rootDir` 순서로 호출하고 끝나면 `▶ CubeGame.app 생성됨: {appDir}`을 낸다. 인자는 **절대경로** appDir(root/CubeGame.app),outDir(OutputPath),icon.icns,rootDir를 전달한다. bundle script는 `dotnet --list-sdks` 첫 행의 bracket 경로 부모를 DOTNET_ROOT로 사용한다. Contents/MacOS와 Resources 생성,icon.icns→Resources/AppIcon.icns 복사,다음 Info.plist와 실행권한 launcher 생성,app touch를 한다.

```xml
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleExecutable</key><string>CubeGame</string>
  <key>CFBundleIdentifier</key><string>local.cubegame.avalonia</string>
  <key>CFBundleName</key><string>CubeGame</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
```

launcher는 root/.run 생성,stdout/stderr→`.run/CubeGame.log`,DOTNET_ROOT/PATH 설정,outDir로 cd한 뒤 outDir/CubeGame.Avalonia를 exec한다. 이 번들은 .NET runtime과 원래 빌드 출력 폴더를 사용하는 개발 실행기다. self-contained 배포 파일은 아니다. 빌드마다 로컬 절대경로가 바뀌는 launcher를 기능 변경 commit에 섞지 않는다.

```bash
dotnet restore CubeGame.sln
dotnet build CubeGame.sln
dotnet test CubeGame.sln
./run-avalonia.sh                              # macOS
dotnet run --project CubeGame.Avalonia           # 다른 데스크톱 OS
./setup-local-ai.sh                             # 선택적 모델 준비
```

현재 머신처럼 사용자 SDK를 명시할 경우:

```bash
DOTNET_ROOT="$HOME/.local/share/dotnet9" "$HOME/.local/share/dotnet9/dotnet" test CubeGame.sln
```

실행권한을 세 shell 스크립트에 부여한다. git 제외 대상(.gitignore): bin/ obj/ *.user *.suo *.DotSettings *.csproj.user *.dbmdl *.jfm [Ll]og/ [Rr]elease/ [Dd]ebug/ packages/ *.nupkg **/[Pp]ackages/* .vs/ .idea/ .vscode/ *.swp *.swo *~ .run/ .ai-venv/ .ai-models/ __pycache__/ *.pyc .env .env.* 및 macOS/Windows OS 임시파일. `CubeGame.app/`(Info.plist,MacOS/CubeGame,Resources/AppIcon.icns)은 git이 **추적**한다(launcher 경로 변경분만 기능 commit에서 뺀다). 모델/venv/사용자 큐브 저장 데이터를 commit하지 않는다. README는 사용법,AGENTS는 유지보수 안내,SPEC은 이 재구현 계약으로 역할을 나눈다.

### 16.2 독립 구현 순서

1. 2절 프로젝트·리소스 선언,15절 자산과17절 문서를 준비한다.
2. 3절 정수 모델·색 배열·facelet codec·clone·완성 검증을 만든다. 회전4회/역수순 불변부터 검사한다.
3. 4절 parser·proper frame·양방향 move/면/문자열/상태 변환을 만든다.
4. 5절 카메라·둥근 quad·commit animation,6절 단일 힌지 장면을 구현한다.
5. 7절 native overlays·focus/input/busy 규칙을 연결한다.
6. 8절 누적 DP와3순환 편집,9절 기록/섞기,14절 JSON/migration을 연결한다.
7. 10절 준비·fingerprint·version 취소·navigation 상태를 만든다. 먼저 History/직접 입력으로 검증한다.
8. 11절 LBL·CFOP,12절 reduction을 구현해 Python 없는 상태에서3~5를 푼다.
9. 13절 선택 설치/NDJSON worker/AlphaCube를 연결하고 원래 크기의 C# 검증을 반드시 거친다.
10. 창 수명주기·상태 저장·입력 잠금·오류 표시를 연결해 완성한다. 기존 테스트 파일이나 원본 앱 실행을 구현 의존성으로 삼지 않는다.

### 16.3 현재 구현의 경계

이 문서에서 완성 상태란 원래 크기의 모든 면이 각각 단색인 상태다. 특정 면에 특정 색을 강제하는 조건은 초기 배치·보기 프레임·각 솔버의 작업 목표에만 적용한다. 세션 기록을 거꾸로 실행하거나 직접 입력을 재생한 뒤 미완성 상태에 도착해도 입력 수순 재생은 정상 종료다. 로컬 모델·LBL·CFOP는 독립 검증을 통과한 완성 수순만 준비한다.

물리 큐브는 사용자가 몇 칸 입력했다고 유일하게 결정되지 않는다. 3×3 미지정 칸은 합법성 및 최소 변경 비용으로 정한 한 배치다. 4×4·5×5 편집은 누적 지정 조건을 유지하지 않는다. 모든 크기의 센터를 클릭해 직접 바꾸는 기능은 없다. JSON은 외부 데이터를 그대로 읽는 경로이고,형식 검사와 물리적 도달성 검사는 동일한 개념이 아니다.

최단 수순·같은 길이의 해법·항상 같은 AlphaCube 탐색 문자열을 보장하지 않는다. LBL/CFOP는 위 고정 공식과 패턴 탐색을 사용하고,NxN은 센터와 날개를 순환시켜 축소한다. 해법 단계 경계는 누적 quarter 수이며,사용자 수순에 없는 단계 이름을 임의로 붙이지 않는다. 무작위 섞기는 실행별 난수를 쓰며 난수 seed를 저장하거나 사용자에게 노출하지 않는다.

카메라 전환·위아래 바꿈·면 펼침은 표시 변환이다. 카메라의 현재 각도에서 수순 기준을 매 tick 다시 만들지 않는다. 프레임은 명시적인 보기 선택·저장 복원·초기화/크기 전환에서 정하고,센터를 움직이는 층 회전 뒤에도 다음 명시적 선택까지 유지한다. 그래서 중심색이 이동하는 중에도 준비 수순과 커서를 계속 사용할 수 있다.

창 최소 크기와 양쪽 패널 폭은 데스크톱 기준이다. 모바일 재배치·터치 제스처·브라우저 저장·Android ONNX 추론은 별도 제품의 동작이며 이 데스크톱 명세에 합치지 않는다. 화면 크기나 배율에 따라 픽셀 글꼴 모양은 달라도 본문에 지정한 DIP 크기·문구·투영식·색·배치 우선순위는 유지한다.

모델을 설치하기 전에도 LBL·CFOP·기록 역순·색상 입력·저장·도움말은 사용 가능하다. 로컬 모델 실행만 Python 환경·고정 checkpoint를 필요로 한다. 설치 확인은 실행파일과 모델 파일 검사를 수행하며,모든 Python 의존성의 import 성공까지 보장하는 검사는 아니다. 현재 worker 경로는 POSIX venv 구조이고,macOS .app은 빌드 출력과 .NET 런타임을 참조하는 실행기다.

15절의 고정 자산은 비트맵·벡터·아이콘만 복원하고 앱 구현 소스를 가져오지 않는다. 17절은 도움말 원문이며 제품 화면을 구성하는 콘텐츠다. 본문 1~16절의 동작 규정과 도움말의 사용자용 설명이 충돌할 경우,세부 좌표·입력 조건·계산·저장 규칙은 1~16절을 적용한다.

<a id="spec-17"></a>

## 17. 도움말 원문과 화면 문자열

아래 본문은 실행 파일에 포함되는 도움말 내용이다. fence 안의 Markdown을 그대로 사용한다. 그림은15절 manifest의 동명 PNG로 연결한다.

### 17.1 docs/SOLVING_GUIDE.md

<!-- embedded-guide:start -->
~~~~markdown
# 3×3 큐브 해법: LBL과 CFOP

사람이 외워서 쓰는 두 가지 단계별 해법을 그림으로 정리했습니다. **LBL**(Layer By Layer, 층별 공법)은 공식이 적어 처음 배우기 좋습니다. **CFOP**(Cross → F2L → OLL → PLL)는 LBL을 발전시킨 방법으로, 스피드큐버 대부분이 씁니다.

컴퓨터 솔버(Kociemba, AlphaCube 등)는 상태마다 짧은 경로를 계산합니다. 이 문서의 공식은 상황을 보고 골라 쓰는 고정된 패턴입니다.

## 그림 읽는 법

- **색 배치:** 흰색 아래, 노란색 위, 초록 앞, 파랑 뒤, 주황 오른쪽, 빨강 왼쪽. 흰 면을 아래로 들고 푸는 일반적인 자세입니다.
- **회색 칸:** 그 단계에서 신경 쓰지 않아도 되는 스티커입니다.
- **위에서 본 그림:** 가운데 3×3이 윗면이고, 바깥 막대는 옆면의 맨 윗줄입니다. 아래쪽 막대가 앞면입니다.
- **화살표:** 조각이 공식을 실행하면 이동하는 방향입니다. 양쪽 화살표는 두 조각이 서로 자리를 바꾼다는 뜻입니다. PLL 그림에서 검은 화살표는 코너, 파란 화살표는 모서리입니다.
- **상황 그림의 의미:** 각 상황 그림은 맞춰진 큐브에 그 공식을 거꾸로 실행해서 만들었습니다. 그림과 같은 상태에서 아래 공식을 실행하면 해당 단계가 끝납니다.

## 회전 기호

![회전 기호](img/notation.svg)

| 기호 | 뜻 |
|---|---|
| `R` `L` `U` `D` `F` `B` | 오른쪽·왼쪽·위·아래·앞·뒤 면을, 그 면을 정면으로 볼 때 시계 방향으로 90° |
| `R'` | 반시계 방향 90° (프라임) |
| `R2` | 180° (방향 무관) |
| `r` `f` | 소문자는 두 층을 함께 돌림 (`r`은 오른쪽 면 + 가운데 층) |
| `M` | 왼쪽·오른쪽 사이 가운데 층. `L`과 같은 방향 |

`L`은 왼쪽 면을 왼쪽에서 볼 때 시계 방향입니다. 그래서 앞에서 보면 `L`은 앞면 왼쪽 줄을 아래로 내리고, `R`은 오른쪽 줄을 위로 올립니다.

---

## LBL (층별 공법)

아래층 → 가운데층 → 윗층 순서로 맞춥니다. 외울 공식은 일곱 개 정도입니다.

앱에서는 **LBL 방식으로 풀기 → 풀기 → 스텝 패널의 순방향**으로 이 순서의 해법을 계산하고 재생할 수 있습니다. 모델이나 Python 설치는 필요 없습니다. 스텝 패널은 현재 단계와 회전 순번을 보여 주며, **중지** 후 **순방향**으로 이어서 실행합니다. 흰색 아래·초록색 앞의 기준 방향을 맞추는 전체 층 회전도 수순에 포함됩니다. 회전 수는 90° 기준으로 표시하므로 `R2`는 2회입니다.

### 1단계 · 흰색 십자

![LBL 1단계](img/lbl-1-cross.svg)

흰 모서리 네 개를 아랫면에 십자로 놓습니다. 각 모서리의 옆면 색이 옆면 센터 색과 같아야 합니다.

1. 흰 모서리를 윗층으로 가져옵니다.
2. `U`를 돌려 옆면 색을 같은 색 센터 위에 맞춥니다.
3. 흰색이 위를 보면 `F2`, 앞을 보면 `U' R' F R`을 실행합니다. 앞 모서리 기준이므로, 해당 모서리가 앞 위(UF)에 오도록 큐브를 돌려 잡습니다.

이 단계는 공식보다 직관으로 푸는 부분이 큽니다. 이미 맞춘 십자 모서리를 건드리지 않는지 확인하면서 진행하세요.

### 2단계 · 흰색 코너 (첫 층 완성)

![LBL 2단계](img/lbl-2-corners.svg)

1. 흰 코너를 윗층에서 찾습니다.
2. `U`를 돌려 코너를 들어갈 자리(코너의 세 색과 맞는 자리) 바로 위인 오른쪽 앞 위(UFR)에 둡니다.
3. `R U R' U'`를 코너가 제자리에 맞을 때까지 반복합니다. 흰색이 오른쪽을 보면 1번, 위를 보면 3번, 앞을 보면 5번입니다.

흰 코너가 아래층의 다른 자리에 끼어 있으면, 그 코너를 오른쪽 앞 아래에 두고 `R U R' U'`를 한 번 실행해 윗층으로 꺼냅니다.

### 3단계 · 두 번째 층 모서리

![LBL 3단계](img/lbl-3-second-layer.svg)

노란색이 없는 윗층 모서리를 찾아, 앞면 색이 앞 센터와 같도록 `U`로 맞춥니다.

| 위를 보는 색 | 공식 |
|---|---|
| 오른쪽 센터 색 | `U R U' R' U' F' U F` |
| 왼쪽 센터 색 | `U' L' U L U F U' F'` |

모서리가 가운데층에 잘못 끼어 있으면, 아무 윗층 모서리로 위 공식을 한 번 실행해 꺼낸 뒤 다시 넣습니다.

### 4단계 · 노란 십자

![LBL 4단계](img/lbl-4-yellow-cross.svg)

모서리 방향만 봅니다(코너는 무시). 공식은 `F R U R' U' F'` 하나입니다.

- **점:** 실행하면 L 모양이 됩니다.
- **L 모양:** L이 왼쪽 뒤(뒤·왼쪽 모서리)에 오도록 `U`로 맞추고 실행하면 가로줄이 됩니다.
- **가로줄:** 가로로 놓고 실행하면 십자가 됩니다.

### 5단계 · 노란 면

![LBL 5단계](img/lbl-5-yellow-face.svg)

공식은 Sune `R U R' U R U2 R'` 하나입니다. 실행할 때마다 위를 보는 노란 코너 수를 세어 왼쪽 앞 위 코너(UFL)를 다음처럼 둡니다.

| 위를 보는 노란 코너 | 왼쪽 앞 위 코너(UFL)를 두는 방법 |
|---|---|
| 0개 | 노란색이 왼쪽을 보게 |
| 1개 (물고기) | 위를 보는 그 코너를 여기에 |
| 2개 | 노란색이 앞을 보게 |

Sune은 많아야 세 번이면 노란 면이 완성됩니다. 반대 방향 물고기는 Antisune `R U2 R' U' R U' R'`으로 한 번에 끝낼 수 있습니다.

### 6단계 · 노란 코너 자리 맞추기

![LBL 6단계](img/lbl-6-corner-position.svg)

옆면을 보고 같은 면의 두 코너 옆 색이 같은 곳(헤드라이트)을 찾습니다.

- **헤드라이트가 있으면:** 뒤쪽으로 보내고 `R' F R' B2 R F' R' B2 R2`.
- **없으면:** 아무 방향에서 한 번 실행한 뒤 헤드라이트를 찾아 다시 실행합니다.

이 공식은 노란 면을 유지하며 코너 세 개를 돌립니다. 많아야 두 번입니다.

### 7단계 · 노란 모서리 자리 맞추기

![LBL 7단계](img/lbl-7-edge-position.svg)

코너를 맞춘 뒤, 한 줄 전체가 맞은 옆면을 뒤쪽에 둡니다. 나머지 세 모서리가 도는 방향에 따라 Ua 또는 Ub를 씁니다.

| 순환 방향 (위에서 볼 때) | 공식 |
|---|---|
| 반시계 | Ua `R U' R U R U R U' R' U' R2` |
| 시계 | Ub `R2 U R U R' U' R' U' R' U R'` |

다 맞은 면이 없으면 Ua를 한 번 실행하면 생깁니다. 마지막으로 `U`를 돌려 맞추면 완성입니다.

---

## CFOP

LBL과 순서는 같지만 단계를 합쳐 회전 수를 줄입니다. 처음에는 OLL과 PLL을 각각 두 번에 나눠 푸는 **2-look** 방식으로 배웁니다(공식 약 16개). 이후 OLL 57개, PLL 21개를 모두 외우는 **풀 CFOP**로 넘어갑니다.

앱에서는 오른쪽 **CFOP 방식으로 풀기 → 풀기**, 스텝 패널의 **순방향**으로 실행합니다. 모델이나 Python 설치 없이 **Cross → F2L → OLL → PLL** 네 단계로 계산합니다. F2L은 코너·모서리를 한 쌍씩 맞추며 완성한 쌍을 보존하고, OLL·PLL은 아래의 **2-look** 공식을 사용합니다. 4×4·5×5는 센터·모서리 축소 후 CFOP로 마무리합니다. 단계마다 빈 줄로 구분된 수순을 복사해 직접 입력으로 실행할 수 있습니다. **중지·이전·다음**도 지원하며, 풀 CFOP 전체 공식을 쓰는 최단 수순 솔버는 아닙니다.

### 1단계 · Cross (십자)

LBL 1단계와 목표가 같습니다([그림](img/lbl-1-cross.svg)). 차이는 관찰 시간 동안 십자 전체를 머릿속에 계획하고 **8수 이내**로 맞추는 것입니다. 큐브를 뒤집지 않고 바로 아랫면에 십자를 만드는 연습을 합니다.

### 2단계 · F2L (First Two Layers)

![CFOP F2L](img/cfop-2-f2l.svg)

흰 코너와 그 옆의 가운데층 모서리를 윗층에서 **짝(pair)으로 만든 뒤 한 번에 슬롯에 넣습니다**. LBL의 2·3단계를 동시에 하는 셈입니다. 그림은 오른쪽 앞 슬롯 기준입니다. 왼쪽 슬롯은 좌우를 바꾼 공식(`R`↔`L'`, `F`↔`F'` 등)이나 큐브를 돌려서 처리합니다.

- `R U R'`과 `F' U' F`는 짝이 이미 만들어진 상태에서 바로 넣는 기본 삽입입니다.
- `U R U' R'`과 `U' F' U F`는 `U`로 짝을 맞추며 넣습니다.
- 흰색이 위를 보는 코너는 `R U2 R' U' R U R'`처럼 먼저 짝을 만든 뒤 넣습니다.
- 코너가 슬롯에 있지만 틀린 경우는 `R U' R' U R U' R'`처럼 꺼냈다가 다시 넣습니다.

F2L 상황은 모두 41가지입니다. 외우기보다 짝을 만들고 넣는 원리를 익히는 것이 핵심입니다.

### 3단계 · OLL (윗면 노란색 맞추기)

2-look OLL은 모서리(십자) → 코너 순서로 맞춥니다.

![OLL 노란 십자](img/cfop-3-oll-edges.svg)

LBL 4단계와 같지만, L 모양과 점은 `f`(두 층)를 쓴 공식으로 한 번에 십자를 만듭니다.

![OLL 노란 면](img/cfop-3-oll-corners.svg)

십자가 된 뒤 코너 패턴 일곱 가지를 각각의 공식으로 한 번에 맞춥니다. 그림과 같은 방향이 되도록 `U`로 돌려 놓고 실행합니다. Sune과 Antisune만 알아도 LBL 5단계처럼 반복해서 풀 수 있습니다.

### 4단계 · PLL (윗층 조각 자리 맞추기)

2-look PLL은 코너 → 모서리 순서입니다.

![PLL 코너](img/cfop-4-pll-corners.svg)

- **헤드라이트가 있으면:** 뒤쪽에 두고 A perm.
- **없으면(대각선 교환):** Y perm. Y perm은 공식이 길어 두 줄로 나눠 적었습니다. 이어서 실행합니다.

![PLL 모서리](img/cfop-4-pll-edges.svg)

Ua와 Ub는 세 모서리 순환(LBL 7단계와 같음), H는 마주 보는 모서리 두 쌍 교환, Z는 이웃한 모서리 두 쌍 교환입니다. 마지막에 `U`를 돌려 맞춥니다.

---

## LBL과 CFOP 비교

| 항목 | LBL | 2-look CFOP | 풀 CFOP |
|---|---|---|---|
| 외울 공식 | 약 7개 | 약 16개 + F2L 직관 | 78개 + F2L 41가지 |
| 평균 회전 수 | 100~120수 | 60~70수 | 55~60수 |
| 적합한 단계 | 처음 맞추기 | LBL 다음 단계 | 스피드큐빙 |

회전 수는 대략적인 일반 수치이며, 연습 정도에 따라 달라집니다.

## 그림 다시 만들기

`img/`의 SVG는 [make_cube_svgs.py](make_cube_svgs.py)가 만듭니다. 이 스크립트에는 3×3 큐브 시뮬레이터가 들어 있어, 그림을 만들면서 다음을 함께 검증합니다.

- 각 공식이 이미 맞춘 층을 깨뜨리지 않는지
- OLL 그림의 노란 코너 수가 상황 이름과 맞는지
- PLL이 노란 면을 유지하는지

```sh
python3 docs/make_cube_svgs.py   # CubeGame 폴더에서 실행, 표준 라이브러리만 사용
```

공식을 바꾸거나 추가하면 스크립트를 수정한 뒤 다시 실행합니다. 검증에 실패하면 SVG를 만들지 않고 오류를 냅니다.
~~~~
<!-- embedded-guide:end -->

### 17.2 Controls 상수

~~~~markdown
## 프로그램 조작

- 왼쪽 **3×3 / 4×4 / 5×5** 버튼으로 크기를 선택합니다. 초기화와 앱 재실행에는 마지막 선택 크기를 사용하며, 처음 사용할 때는 **3×3**입니다.
- **실물 기준 방향:** 좌상단 **기본 방향**에 표시된 U/F/R에 맞춰 실물 큐브를 잡고 수순을 따라 돌립니다. 시점 초기화는 흰색 위·주황 앞·녹색 오른쪽, 녹색 정면 버튼은 흰색 위·녹색 앞·빨강 오른쪽 기준을 적용합니다. 마우스·방향키로 둘러볼 때는 선택한 기준을 유지합니다.
- 크기별 큐브 상태는 따로 저장합니다. 크기를 바꾸면 이동 기록은 새로 시작합니다.
- 하단의 캡슐형 **☰** 버튼으로 층 회전 패널을 여닫습니다. 각 층은 버튼 하나이며 보기 버튼으로 선택한 기준을 따릅니다. 큐브 보드 좌상단에 주황/녹색 정면 기준을 표시합니다. **왼쪽 클릭**은 정방향, **오른쪽 클릭 / Shift+왼쪽 클릭**은 역방향입니다.
- 방향키: 큐브를 보는 방향 회전
- 큐브 화면에서 **마우스 휠 위/아래**: 확대/축소 (40~250%). 아래에 현재 배율을 표시하고 크기별로 저장합니다. **큐브 초기화**를 해도 배율은 그대로 유지됩니다.
- 왼쪽의 큰 **보기 조절** 버튼: ▲▼◀▶는 앞면을 화살표 방향으로(오른쪽 버튼 드래그와 같은 방향), ↻·↺는 화면 기준 시계·반시계 방향으로 한 번에 5°씩 돌립니다. 각도는 저장되고 색·수순·회전 표기는 바뀌지 않습니다.
- 큐브 화면에서 마우스 **오른쪽 버튼을 누른 채 드래그**: 큐브 시점 회전. 상하 움직임은 반전되어 있습니다. 실제 배치와 회전 기록은 바뀌지 않습니다.
- `U` / `I` / `O`: 화면 기준 위 / 가운데 / 아래층 회전
- `J` / `K` / `L`: 화면 기준 왼쪽 / 가운데 / 오른쪽층 회전
- `Shift` + 층 키: 반대 방향 회전
- `T`: 자동 보기 회전
- **시점 초기화 / 녹색 정면**: 보기와 회전 표기 기준을 함께 바꿉니다. 녹색 정면은 녹색 면을 정면 중앙에서 보고 흰색이 위를 향합니다. 녹색 정면은 녹색 F·빨강 R로, 시점 초기화는 주황 F·녹색 R로 자동 전환합니다. 체크박스는 없습니다. 좌상단 안내·층 회전·해법·직접 입력·면 이름이 같은 기준을 사용하며 자동 회전을 멈춥니다. 색 배치·직접 지정 조건·배율·해법 진행·회전 기록은 유지됩니다.
- **위아래 바꿈**: 보기 변경의 아래쪽 넓은 버튼입니다. 정면을 유지하면서 큐브를 위아래로 뒤집어 봅니다. 한 번 더 누르면 돌아오며 실제 색 배치·수순·회전 표기는 바뀌지 않습니다.
- **버전 정보**: 화면 하단 왼쪽에 `년월일_빌드번호` 형식으로 표시합니다.
- **안 보이는 면 펼쳐 보기:** 시점에 따라 숨은 세 면만 버튼으로 표시합니다. 주황 정면 기준에서는 오른쪽 면이 보이면 왼쪽 버튼=L·오른쪽 버튼=B, 왼쪽 면이 보이면 왼쪽 버튼=B·오른쪽 버튼=R입니다. 녹색 보기 버튼을 누르면 면 이름도 녹색 정면 기준으로 바뀝니다. 위·아래도 숨은 반대쪽 면만 표시합니다. 면은 큐브의 공유 모서리에 붙어 문처럼 열리고 인접 면에서 약 45도 꺾여 보입니다. 시점 초기화에서 B면은 오른쪽 뒤 모서리에 연결됩니다. 펼친 칸을 눌러 색을 바꿀 수 있습니다. 같은 버튼·Esc로 접고, 시점을 돌려도 펼친 상태를 유지합니다. 배치와 회전 기록은 유지됩니다.
- **4×4·5×5 초기 보기:** 크기 선택 시 균일한 센터를 전체 회전으로 흰색 위·주황색 앞·녹색 오른쪽에 맞추고 기본 각도를 적용합니다. 섞인 센터는 유지합니다.
- 모서리·꼭짓점의 색 칸 왼쪽 클릭: 3×3은 직접 지정한 칸을 기억하고, 실제 조각의 색 조합·방향·교환 조건에 맞춰 나머지를 계산합니다. 같은 색을 다시 선택해도 그 칸을 확정합니다. 미지정 칸은 가능한 배치 중 하나이므로 실물과 다르면 추가로 지정하세요. 불가능한 입력은 적용하지 않고 큐브 바로 위에 경고를 띄웁니다(8초 뒤·클릭·올바른 입력·조건 해제·큐브 초기화 시 닫힘). 선택창에서 이 칸 또는 전체 입력 조건을 해제할 수 있으며 해제만으로 색은 바뀌지 않습니다. 중심색은 고정이고, 실제 색 변경 후 해법·회전 기록은 초기화됩니다. 4×4·5×5는 같은 종류 조각의 합법적인 3순환 편집을 사용합니다.
- `H`: 해법 도움말, `Escape`: 현재 창 닫기

### LBL 계산 방식 선택

**LBL 방식으로 풀기 → 풀기**를 누르면 **기존 방식 / 근접 단계부터 / 취소**를 선택합니다. 기존 방식은 흰색 아래·녹색 앞 기준의 기존 7단계 계산입니다. 근접 단계는 현재 완성한 연속 단계를 판별하고 남은 단계만 계산합니다. 두 층과 남은 면의 색이 맞춰져 있으면 **6단계**, 코너 자리까지 맞으면 **7단계**부터 시작합니다. 옆면과 센터의 일치도 함께 검사하므로 남은 면이 단색이라는 조건만으로 단계를 건너뛰지 않습니다.

근접 단계는 큐브나 카메라를 먼저 돌려 놓지 않습니다. 현재 회전 표기 기준으로 수순을 표시하며, 각 공식·단계 완료 시 이미 맞춘 층을 유지합니다. 4×4·5×5의 센터·모서리·패리티 처리가 필요하면 축소를 먼저 진행합니다. **취소**는 현재 배치와 준비된 수순을 유지합니다. 두 방식 모두 준비만 하므로 **스텝 → 순방향**으로 재생하세요.

### 큐브 섞기

**고정 회전**은 입력한 횟수만큼 매번 섞습니다. **랜덤 회전**은 최소~최대 범위(양 끝 포함)에서 누를 때마다 횟수를 정합니다. 범위가 두 값 이상이면 직전 랜덤 횟수와 다르게 정합니다. 각 회전은 90° 기준이며, 회전 수는 1~1000회로 설정할 수 있습니다.

여러 번 섞은 기록은 누적됩니다. 기본 고정 25회로 두 번 섞으면 50회의 회전 기록이 남습니다. **큐브 초기화**는 **예 / 아니오** 확인창을 표시합니다. **예**를 누르면 큐브·기록·직접 지정한 색상 조건을 함께 초기화하고, 선택한 보기와 회전 기준을 다시 적용합니다. 녹색 정면을 선택했다면 녹색 정면 보기로 돌아갑니다. 배율은 그대로 유지되고 자동 회전은 꺼집니다. 시작할 때도 자동 회전은 꺼져 있어 저장한 각도가 유지됩니다.

### 네 가지 풀이 방식

**로컬 모델로 풀기 / LBL 방식으로 풀기 / CFOP 방식으로 풀기 / 기록 역순으로 풀기** 중 하나를 선택합니다. **LBL과 CFOP**는 모델이나 Python 설치 없이 C#으로 계산합니다. 4×4·5×5도 먼저 축소한 뒤 선택한 방식으로 마무리합니다.

**기록 역순으로 풀기**를 선택하면 실행하지 않고 역수순을 먼저 표시합니다. 기록 40회는 단축하지 않은 역수순 40회로 표시합니다. **역수순 재생 시작**을 눌러 실행하세요. 역수순은 기록을 시작하기 전 상태로 되돌립니다.

**로컬 모델·LBL·CFOP**는 오른쪽 **풀기**와 큐브 화면의 **스텝 패널**을 사용합니다. **풀기**는 현재 6면 스티커 상태로 해법을 계산해 표시하며 큐브를 돌리지 않습니다. 스텝 패널의 **순방향 ▶▶**은 검증된 수순을 실행하고, **◀◀ 역방향**은 진행한 수순을 처음(0회)까지 거꾸로 되돌립니다. **■ 중지**는 계산이나 실행을 멈추며, 진행 중인 한 회전은 마무리합니다. 전체 해법은 계속 남고, **순방향**을 다시 누르면 남은 수순을 이어서 실행합니다. **재생 속도**(0.25×~4×)로 재생 회전 속도를 조절하며, 위쪽 손잡이를 끌어 패널을 옮길 수 있습니다. 준비 후 큐브를 직접 돌리거나 다시 섞었거나 풀이 방식을 바꿨다면 **풀기**로 해법을 새로 계산하세요. **중지**로 섞기를 멈출 수도 있습니다.

LBL은 **흰 십자 → 흰 코너 → 2층 모서리 → 노란 십자 → 노란 면 → 노란 코너 자리 → 노란 모서리 자리** 순서입니다. 처음에 흰색 아래·초록색 앞이 되도록 전체 층의 방향을 맞추는 회전도 수순에 포함합니다. 배너에 현재 단계, 실행 순번, 남은 회전 수를 표시합니다. 표시 횟수는 90° 기준이므로 `R2`는 2회입니다. 무작위 3×3 상태 360개에서는 97~217회가 나왔으며 최단 해법은 아닙니다.

CFOP는 **Cross → F2L → OLL → PLL** 네 단계입니다. F2L은 코너와 모서리를 한 쌍씩 맞추며 이미 완성한 쌍을 보존합니다. OLL·PLL은 도움말의 **2-look** 공식을 사용합니다. 두 방식 모두 단계 사이를 빈 줄로 나누고, 복사한 수순에는 회전 기호만 있어 그대로 직접 입력으로 실행할 수 있습니다. 최단 수순은 보장하지 않습니다.

**해법 수순 → 복사**는 전체 수순을 클립보드에 저장하면서 **솔루션 직접 입력**란에도 채웁니다. 입력란의 **붙여넣기** 버튼은 클립보드 텍스트로 입력 내용을 바꿉니다. 입력란에서 `⌘V`(Mac) 또는 `Ctrl+V`도 사용할 수 있습니다. **▶ 실행**을 눌러야 회전하며, **지우기**는 입력란만 비웁니다.

전체 수순에서 현재 처리하는 기호는 **노란 배경·검은 글자**로 강조 표시합니다. 상단 **이전 / 다음**은 90° 한 회전씩 이동합니다. **이전**은 직전 회전을 역방향으로 되돌립니다. 자동 재생 중 누르면 진행 중인 회전이 끝난 뒤 한 단계 이동하고 멈춥니다. `R2` 같은 180° 기호는 두 회전 동안 같은 기호를 표시합니다. 완료 뒤에도 이전으로 돌아갈 수 있으며, **순방향/역방향**은 현재 위치부터 이어서 재생합니다. 전체 표시 수순과 복사 내용은 유지합니다.

상단 **수순 위치 슬라이더**의 손잡이를 끌면 원하는 회전 위치로 바로 이동합니다. **처음으로**는 수순을 적용하기 전인 **0회**, **마지막으로**는 전체 수순 적용 후의 배치입니다. 큐브 초기화와는 다른 동작이며, 시점·배율·전체 해법은 유지됩니다. 재생 도중에는 진행 중인 한 회전을 마무리한 뒤 마지막으로 지정한 위치로 이동하고 멈춥니다. **순방향/역방향**으로 그 위치부터 이어서 실행하세요. 이동할 때 직접 지정한 색상 조건과 회전 기록도 함께 맞춥니다. `R2`는 슬라이더에서도 두 회전입니다.

**큐브 현재 상태 코드**와 **해법 수순**은 각각 복사할 수 있습니다. 현재 상태 코드는 회전이 끝날 때 갱신됩니다. 수순 입력창에서는 면 고정 기준의 `U D R L F B`, 안쪽 한 층(`2R`, `2U` 등), 프라임(`'`), 180°(`2`) 표기를 지원합니다. `2R`은 오른쪽에서 두 번째 한 층을 90° 돌리고, `R2`는 바깥 오른쪽 면을 180° 돌립니다. `2R2`는 두 번째 한 층을 180° 돌립니다. 홀수 크기의 가운데 층은 `M E S`로 표시합니다. 4×4에는 한 개의 가운데 층이 없으므로 이 기호를 사용하지 않습니다. 소문자 두 층 표기는 입력창에서 지원하지 않습니다.
~~~~

### 17.3 축소법 페이지 상수

#### ReductionOverview

~~~~markdown
## 4×4 · 5×5 축소법

기본은 3×3이며 왼쪽 버튼으로 크기를 바꿉니다. 4×4·5×5의 현재 스티커 상태를 읽어 **센터 → 모서리 짝 → 패리티 → 3×3 마무리** 순서로 풉니다. 로컬 모델은 AlphaCube로, LBL은 7단계, CFOP는 4단계 공식으로 마무리합니다. 섞은 이동 기록 없이도 계산합니다.

| 크기 | 스티커 수 | 센터 영역 | 모서리 한 묶음 |
|---|---|---|---|
| 3×3 | 54개 | 면마다 1개 | 1개 |
| 4×4 | 96개 | 면마다 2×2 | 2개 |
| 5×5 | 150개 | 면마다 3×3 | 3개 |

**풀기**로 전체 수순을 계산한 뒤 스텝 패널의 **순방향**으로 실행합니다. 재생 중 현재 단계와 완료 회전 수를 표시합니다. **중지** 후 **순방향**으로 남은 부분을 이어갈 수 있습니다. 축소 수순은 최단 경로를 보장하지 않아 수백 회가 될 수 있습니다.
~~~~

#### ReductionCenters

~~~~markdown
## 1단계 · 센터 정렬

4×4는 면마다 가운데 네 칸을 같은 색으로 맞춥니다. 5×5는 고정된 가운데 칸을 기준으로 대각선 센터와 십자 센터를 각각 맞춥니다.

이미 맞춘 조각을 보존하는 세 조각 순환 수순을 사용합니다. 4×4의 목표 색 배치는 위 흰색·아래 노랑·앞 초록·뒤 파랑·왼쪽 주황·오른쪽 빨강입니다. 5×5는 현재 고정 센터의 색 배치를 따릅니다.
~~~~

#### ReductionEdges

~~~~markdown
## 2단계 · 모서리 짝 맞추기

4×4는 같은 두 색을 가진 모서리 조각 두 개를 붙입니다. 5×5는 가운데 모서리 조각의 색과 방향에 맞춰 양쪽 날개 조각을 붙입니다.

센터를 보존하는 세 조각 순환 수순으로 모서리를 맞춥니다. 완료되면 각 모서리 묶음이 하나의 3×3 모서리처럼 움직입니다. 조각의 위치뿐 아니라 색이 향하는 방향도 검사합니다.
~~~~

#### ReductionParity

~~~~markdown
## 3단계 · 패리티 보정

4×4에서는 일반 3×3에 없는 모서리 뒤집힘이나 교환 패리티가 생길 수 있습니다. 필요한 경우 보정 수순을 넣고 센터·모서리 묶음이 유지되는지 확인합니다.

5×5는 축소 완료 후 4×4와 같은 최종 OLL·PLL 패리티가 없지만, 모서리를 세 조각으로 맞추는 과정에서 날개 조각의 홀수 순열을 보정해야 할 수 있습니다. 필요 여부는 현재 상태로 판단합니다.
~~~~

#### ReductionFinish

~~~~markdown
## 4단계 · 3×3 마무리

맞춰진 센터 영역을 하나의 센터로, 모서리 묶음을 하나의 모서리로 취급해 가상 3×3 상태를 만듭니다. **로컬 모델로 풀기**는 AlphaCube 신경망으로 마무리합니다. **LBL 방식으로 풀기**는 모델 없이 7단계, **CFOP 방식으로 풀기**는 Cross·F2L·OLL·PLL 4단계 공식을 적용합니다. LBL·CFOP의 가상 가운데 층 회전은 원래 큐브의 모든 안쪽 층으로 확장합니다.

변환한 수순을 실제 4×4·5×5 큐브에 적용합니다. **전체 축소·마무리 수순을 원래 크기의 C# 큐브에서 다시 검증한 뒤** 순방향 버튼을 활성화합니다. 완료 표시는 원래 크기의 여섯 면이 모두 단색일 때만 나옵니다.
~~~~

### 17.4 화면·상태·오류 문자열 원문

아래는 소스의 한글 문자열 리터럴을 포함한 줄을 파일별로 모은 것이다(주석·17.1~17.3 도움말 상수·보관용 AiSolverService 제외). 툴팁·접근성 이름·상태 문구·오류 메시지는 이 원문과 글자 단위로 같아야 한다. `{…}`는 C# 보간식이며 줄의 코드는 문맥 확인용이다(구조를 그대로 따를 필요는 없다).

#### `CubeGame.Avalonia/AI/CfopCubeSolver.cs`

```text
=> TeachingCubeSolver.SolveAsync(snapshot, progress, cancellationToken, "cfop", "CFOP 4단계 · 2-look",
```

#### `CubeGame.Avalonia/AI/CfopSolver.cs`

```text
if (cube.Size != 3) throw new ArgumentException("CFOP 마무리에는 3×3 상태가 필요합니다.");
Phase(1, "Cross · 흰색 십자", () =>
Phase(2, "F2L · 코너·모서리 네 쌍", SolvePairs, () => FirstTwoLayers(cube));
Phase(3, "OLL · 윗면 방향 (2-look)", () =>
Phase(4, "PLL · 윗층 자리 (2-look)", () =>
string name = $"CFOP {number}단계 · {title}";
if (!check()) throw new InvalidOperationException($"{name} 검증에 실패했습니다.");
throw new InvalidOperationException("CFOP F2L 조각의 위치·방향이 올바르지 않습니다.");
if (!PairHome(slot)) throw new InvalidOperationException("CFOP F2L 쌍 삽입 검증에 실패했습니다.");
throw new InvalidOperationException("CFOP F2L 공식이 완료한 쌍을 보존하지 않습니다.");
throw new InvalidOperationException("CFOP F2L의 모든 쌍 위치·방향을 구성하지 못했습니다.");
if (seen.Count > 600) throw new InvalidOperationException("CFOP 공식 패턴 범위를 벗어났습니다.");
throw new InvalidOperationException("CFOP 공식으로 다음 단계에 도달할 수 없는 상태입니다.");
```

#### `CubeGame.Avalonia/AI/CubeColorInput.cs`

```text
if (cube.Size != 3) throw new ArgumentException("누적 색상 입력은 3×3에서 사용합니다.");
throw new InvalidOperationException("여섯 중심색이 올바르지 않습니다.");
throw new InvalidOperationException("기존 입력과 함께 만족할 수 없는 색입니다. 조각 중복·꼬임·뒤집힘·교환 홀짝 조건을 확인하세요.\n잘못 지정한 칸을 수정하거나 입력 조건을 해제하세요. 기존 배치는 유지합니다.");
throw new ArgumentException("저장된 색상 입력 좌표가 올바르지 않습니다.");
throw new ArgumentException("저장된 색상 입력이 큐브와 다릅니다.");
throw new ArgumentException("저장된 색상 입력이 중복됩니다.");
if (!IsColor(color)) throw new ArgumentException("큐브의 여섯 기본 색만 사용할 수 있습니다.");
throw new ArgumentException("선택한 큐브 조각을 찾을 수 없습니다.");
if (StickerCount(piece) == 1) throw new InvalidOperationException("가운데 조각은 기준색이므로 변경할 수 없습니다.");
```

#### `CubeGame.Avalonia/AI/CubeNotationFrame.cs`

```text
if (axes.Length != 9 || axes.Any(x => x is < -1 or > 1)) throw new ArgumentException("회전 표기 기준이 올바르지 않습니다.");
throw new ArgumentException("회전 표기 기준이 올바르지 않습니다.");
```

#### `CubeGame.Avalonia/AI/CubeNotationReference.cs`

```text
if (viewPreset is { } preset && !Enum.IsDefined(preset)) throw new ArgumentException("저장된 보기 종류가 올바르지 않습니다.");
```

#### `CubeGame.Avalonia/AI/CubeSolvePanel.cs`

```text
controls.Children.Add(Label("풀이 방식", 15, true));
_localMode = ModeOption("로컬 모델로 풀기", solver.Method == SolveMethod.LocalModel);
_lblMode = ModeOption("LBL 방식으로 풀기", solver.UseLblMode);
_cfopMode = ModeOption("CFOP 방식으로 풀기", solver.UseCfopMode);
_historyMode = ModeOption("기록 역순으로 풀기", solver.UseHistoryMode);
ToolTip.SetTip(_lblMode, "풀기를 누르면 기존 방식 또는 완료된 근접 단계부터 계산할지 선택합니다. 4×4·5×5는 필요하면 축소 후 LBL로 마무리합니다.");
ToolTip.SetTip(_cfopMode, "모델 없이 Cross → F2L 쌍 맞추기 → OLL → PLL로 풉니다. OLL·PLL은 2-look이며 4×4·5×5는 축소 후 마무리합니다.");
_setupButton = ActionButton("모델 다운로드", Color.FromRgb(160, 95, 20));
_solve = ActionButton("풀기", Color.FromRgb(22, 190, 80));
ToolTip.SetTip(_solve, "로컬 모델로 해법을 계산하여 표시합니다.");
"각 면을 정면에서 보며 왼쪽 위부터 읽은 9개 색입니다. |는 행 구분입니다.\n" +
"W 흰색, Y 노랑, O 주황, R 빨강, B 파랑, G 초록.\n" +
"화면을 돌려 보는 것과 관계없이 고정된 U/D/L/R/B/F 면을 사용합니다.");
state.Children.Add(Heading("큐브 현재 상태 코드", _copyState));
var legend = Label("U 위 · D 아래 · L 왼쪽 · R 오른쪽 · B 뒤 · F 앞\n" +
"W 흰색 · Y 노랑 · O 주황 · R 빨강 · B 파랑 · G 초록", 10);
_saveJson = ActionButton("JSON 저장", Color.FromRgb(30, 80, 95));
_loadJson = ActionButton("JSON 불러오기", Color.FromRgb(70, 60, 110));
ToolTip.SetTip(_saveJson, "현재 큐브 상태 코드(여섯 면)와 조각 배치·보기·입력 조건을 고정 파일 cube-saved.json에 저장합니다.\n" +
"파일 선택 창 없이 바로 저장하며, 이전 저장 내용은 덮어씁니다.");
ToolTip.SetTip(_loadJson, "고정 파일 cube-saved.json의 큐브 상태를 바로 불러옵니다. 크기가 다르면 그 크기로 바꾸며,\n" +
"준비된 해법과 회전 기록은 새 상태에 맞지 않으므로 지웁니다.");
_solutionTitle = Label("해법 수순", 13, true);
_solutionNote = Label("풀이 시작 시점의 전체 수순", 11);
_solutionCode = CodeBox("풀이를 시작하면 해법 수순이 표시됩니다.", 14);
ToolTip.SetTip(_solutionCode, "회전 기호를 클릭하면 그 회전까지 진행한 배치로 바로 이동합니다(재생 중이면 멈춤).\n" +
"LBL·CFOP 단계는 빈 줄로 구분합니다. 회전 기호만 있어 그대로 복사해 실행할 수 있습니다.\n중지·이전·다음·완료 후에도 전체 해법을 유지하며, 현재 기호는 노란 배경·검은 글자로 표시합니다.");
ToolTip.SetTip(_stateCode, $"각 면을 정면에서 보며 왼쪽 위부터 읽은 {_solver.CubeSize * _solver.CubeSize}개 색입니다. |는 행 구분입니다.\n" +
"U 위 · D 아래 · L 왼쪽 · R 오른쪽 · B 뒤 · F 앞\nW 흰색 · Y 노랑 · O 주황 · R 빨강 · B 파랑 · G 초록");
string solveLabel = _solver.UseHistoryMode ? "역수순 재생 시작" : "풀기";
string model = _solver.UseHistoryMode ? $"누적 회전 기록: {_solver.HistoryCount}회\n선택하면 역수순을 미리 보여줍니다."
? "풀이 방식을 선택한 뒤 시작하세요." : _solver.StatusMessage;
string title = _solver.IsHistorySolution ? $"역수순 · {_solver.SolutionTurnCount}회"
: _solver.SolutionTurnCount > 0 ? $"해법 수순 · {_solver.SolutionTurnCount}회" : "해법 수순";
string note = _solver.IsHistorySolution ? "기록을 줄이지 않고 순서·방향을 반대로"
: "풀이 시작 시점의 전체 수순";
note += " · 단계별 빈 줄 구분";
note += _greenFront ? "\n흰색 U · 녹색 F · 빨강 R (보기 기준)" : "\n흰색 U · 주황 F · 녹색 R (보기 기준)";
string solveTip = _solver.UseHistoryMode ? "표시된 역수순을 재생합니다."
: _solver.UseLblMode ? "기존 방식 또는 현재 완료된 근접 단계부터 계산할지 선택합니다."
: _solver.UseCfopMode ? "모델 없이 CFOP 4단계 해법을 계산하여 표시합니다."
: _setup.IsReady ? "로컬 모델로 해법을 계산하여 표시합니다."
: state == LocalModelState.Checking ? "모델 파일을 확인하는 중입니다." : "먼저 위에서 모델을 받으세요.";
"AI 실행 환경과 모델이 없습니다.\nPython 패키지(PyTorch 등)를 설치하고 모델을 받습니다. 시간이 몇 분 걸릴 수 있습니다.",
LocalModelState.ModelMissing => $"{_setup.ModelName} 모델이 없습니다 ({size}).\n한 번 받으면 오프라인으로 풉니다.",
LocalModelState.ModelCorrupt => "모델 파일이 손상되었거나 버전이 다릅니다.\n다시 받으세요.",
LocalModelState.Installing or LocalModelState.Downloading => "취소",
LocalModelState.EnvironmentMissing => "AI 환경 설치 + 모델 다운로드",
LocalModelState.Failed => "다시 시도",
LocalModelState.Checking => "확인 중",
_ => $"모델 다운로드 ({size})",
PipelineStep.Analysis => "1. 현재 상태 분석 중",
PipelineStep.Centers => "센터 정렬 중",
PipelineStep.Edges => "모서리 짝 맞추기 중",
PipelineStep.Parity => "패리티 보정 중",
PipelineStep.MovesGen => "2. 해법 탐색 중",
PipelineStep.Verifying => "3. 해법 검증 중",
PipelineStep.Ready => "해법 준비 완료 · 스텝 패널 순방향으로 실행",
PipelineStep.Executing => "4. 해법 재생 중",
PipelineStep.Done => "풀이 완료",
PipelineStep.Failed => "풀이 오류",
_ => $"현재 {6 * size * size}개 스티커로 해법을 계산합니다.",
Content = "복사", Width = 62, Height = 26, FontSize = 11,
string text = DateTime.UtcNow < until ? "복사됨" : "복사";
```

#### `CubeGame.Avalonia/AI/CubeStateCodec.cs`

```text
throw new ArgumentException("U·D·L·R·B·F 여섯 면을 모두 입력해야 합니다.", nameof(faces));
throw new ArgumentException($"각 면에 정확히 {size * size}칸이 필요합니다.", nameof(faces));
throw new ArgumentException("색 기호는 W·Y·O·R·B·G만 사용할 수 있습니다.", nameof(faces));
throw new ArgumentException($"각 색은 정확히 {size * size}칸이어야 합니다.", nameof(faces));
throw new ArgumentException("여섯 고정 중심색이 서로 달라야 합니다.", nameof(faces));
_ => throw new InvalidOperationException("큐브 표면에 올바르지 않은 색 또는 빈 스티커가 있습니다."),
```

#### `CubeGame.Avalonia/AI/CubieColorEditor.cs`

```text
throw new ArgumentException("큐브의 여섯 기본 색만 사용할 수 있습니다.");
throw new ArgumentException("선택한 큐브 조각을 찾을 수 없습니다.");
if (IsCenter(selected)) throw new InvalidOperationException("가운데 조각은 기준색이므로 변경할 수 없습니다.");
throw new InvalidOperationException("가운데를 고정한 채 선택한 색으로 바꿀 조각 교환을 찾지 못했습니다.");
if (guard >= 4) throw new InvalidOperationException("날개 조각 보정에 실패했습니다.");
if (poses.Count != 24) throw new InvalidOperationException("조각 방향 기준이 올바르지 않습니다.");
throw new InvalidOperationException("조각 교환이 가운데를 보존하는 순수 3순환이 아닙니다.");
var triple = MovedCycle(word) ?? throw new InvalidOperationException("교환할 조각이 없습니다.");
if (Paths.Count != expected) throw new InvalidOperationException("모든 조각 위치·방향의 교환을 구성하지 못했습니다.");
throw new InvalidOperationException("조각 방향 교환이 3순환이 아닙니다.");
```

#### `CubeGame.Avalonia/AI/LayerByLayerSolver.cs`

```text
if (cube.Size != 3) throw new ArgumentException("LBL 마무리에는 3×3 상태가 필요합니다.");
Phase(1, "흰색 십자", () => { if (!keepOrientation) OrientWhiteDown(); _scheme = Centers(cube); SolveCross(); }, () => CrossSolved(cube));
Phase(2, "흰색 코너", SolveCorners, () => BottomSolved(cube));
Phase(3, "2층 모서리", SolveMiddle, () => FirstTwoLayers(cube));
Phase(4, "노란 십자", () => MacroSearch(EdgeOrientationKey,
Phase(5, "노란 면", () => MacroSearch(CornerOrientationKey,
Phase(6, "노란 코너 자리", () => MacroSearch(c => PermutationKey(c, corners: true),
Phase(7, "노란 모서리 자리", () => MacroSearch(c => PermutationKey(c, corners: false),
if (!check()) throw new InvalidOperationException($"이미 완료된 LBL {number}단계의 조건이 맞지 않습니다.");
1 => "아랫면 십자", 2 => "아랫면 코너", 3 => "2층 모서리", 4 => "윗면 십자",
5 => "윗면", 6 => "윗층 코너 자리", _ => "윗층 모서리 자리",
string name = $"LBL {number}단계 · {title}";
if (!check()) throw new InvalidOperationException($"{name} 검증에 실패했습니다.");
throw new InvalidOperationException("센터 색을 흰색 아래·초록 앞 방향으로 정렬할 수 없습니다.");
if (action < 0) throw new InvalidOperationException("흰 십자 조각 상태가 유효하지 않습니다.");
if (i == 4) throw new InvalidOperationException("흰 코너를 윗층에 놓지 못했습니다.");
if (repeat == 6) throw new InvalidOperationException("흰 코너 삽입 공식이 종료되지 않았습니다.");
if (!inserted || !Home(piece, _scheme)) throw new InvalidOperationException("2층 모서리 삽입 검증에 실패했습니다.");
if (seen.Count > 600) throw new InvalidOperationException("LBL 공식 패턴 범위를 벗어났습니다.");
throw new InvalidOperationException("LBL 공식으로 다음 단계에 도달할 수 없는 상태입니다.");
```

#### `CubeGame.Avalonia/AI/LblCubeSolver.cs`

```text
startMode == LblStartMode.NearestStage ? "LBL 근접 단계" : "LBL 7단계",
```

#### `CubeGame.Avalonia/AI/LblStageAnalysis.cs`

```text
? "센터·모서리·패리티 축소를 먼저 진행한 뒤 완료된 LBL 단계를 판단합니다."
: CompletedStages == 7 ? "이미 여섯 면이 완성되어 있습니다."
: CompletedStages == 0 ? "완료된 LBL 단계가 없어 1단계부터 계산합니다."
: $"LBL {CompletedStages}단계까지 완료 · {CompletedStages + 1}단계부터 계산할 수 있습니다." +
(CompletedStages >= 5 ? "\n아래 두 층과 윗면 색상이 이미 맞춰져 있습니다." : "");
throw new InvalidOperationException("조각 방향이나 교환 조건이 맞지 않는 큐브입니다. 입력한 색상을 확인하세요.");
```

#### `CubeGame.Avalonia/AI/LocalCubeSolver.cs`

```text
throw new InvalidOperationException("AI 실행 환경이 없습니다. 오른쪽 패널에서 AI 환경을 설치하세요.");
if (!process.Start()) throw new InvalidOperationException("AlphaCube 실행에 실패했습니다.");
?? throw new InvalidDataException("AlphaCube 응답을 읽을 수 없습니다.");
throw new InvalidDataException("AlphaCube가 알 수 없는 응답을 보냈습니다.");
if (timeout.IsCancellationRequested) throw new TimeoutException("AlphaCube 풀이 제한 시간(120초)을 넘었습니다.");
(string.IsNullOrWhiteSpace(diagnostic) ? "AlphaCube 결과가 없습니다." : diagnostic[..Math.Min(500, diagnostic.Length)]));
throw new TimeoutException("AlphaCube 풀이 제한 시간(120초)을 넘었습니다.");
throw new InvalidOperationException("ai/solve_cube.py를 찾을 수 없습니다. CubeGame 폴더에서 실행하세요.");
```

#### `CubeGame.Avalonia/AI/LocalModelSetup.cs`

```text
private string _message = "모델 확인 중";
Set(LocalModelState.Installing, "AI 실행 환경 설치 중 (Python 패키지)", null);
Set(LocalModelState.Downloading, $"{ModelName} 다운로드 준비 중", 0);
Set(LocalModelState.Failed, "설치 후 검사에 실패했습니다. 다시 시도하세요.", null);
lock (_gate) _message = "취소했습니다. " + _message;
return Set(LocalModelState.EnvironmentMissing, "AI 실행 환경과 모델이 없습니다.", null);
return Set(LocalModelState.ModelMissing, $"{ModelName} 모델이 없습니다.", null);
return Set(LocalModelState.ModelCorrupt, "모델 파일이 손상되었거나 버전이 다릅니다.", null);
return Set(LocalModelState.Ready, $"{ModelName} 모델 준비됨", null);
$"다운로드 중 {done / 1_000_000.0:F1} / {total / 1_000_000.0:F1} MB", (double)done / total);
Set(LocalModelState.Downloading, "모델 검사 중", 1);
throw new InvalidOperationException(root.GetProperty("message").GetString() ?? "다운로드 실패");
if (!process.Start()) throw new InvalidOperationException($"{Path.GetFileName(program)} 실행에 실패했습니다.");
lock (tail) detail = tail.Count > 0 ? tail.ToArray()[^1] : $"종료 코드 {process.ExitCode}";
```

#### `CubeGame.Avalonia/AI/ReductionSolver.cs`

```text
if (cube.Size is not (4 or 5)) throw new ArgumentException("축소법은 4×4·5×5에서 사용합니다.");
if (scheme.Values.Distinct().Count() != 6) throw new InvalidOperationException("센터 색이 유효하지 않습니다.");
string name = $"축소법 · 센터 {i + 1}/{centers.Length}";
Require(CentersSolved(cube, scheme), "센터 정렬 검증 실패");
progress("축소법 · 모서리 패리티 보정");
Apply(cube, word); Append("축소법 · 모서리 패리티 보정", word);
Require(CentersSolved(cube, scheme), "패리티 공식이 센터를 바꿨습니다.");
progress("축소법 · 모서리 짝 맞추기");
Append("축소법 · 모서리 짝 맞추기", SolveEven(wings, wingsPermutation, WingCycle, "wings"));
progress("축소법 · 4×4 PLL 패리티 보정");
Apply(cube, word); Append("축소법 · 4×4 PLL 패리티 보정", word);
Require(CentersSolved(cube, scheme) && EdgesPaired(cube), "3×3 축소 검증에 실패했습니다.");
Require(!Parity(permutation), "홀수 순열은 3순환으로 풀 수 없습니다.");
Require(ordered.Length == 2 && ordered[0].Color != ordered[1].Color && determinant != 0, "모서리 날개 색이 유효하지 않습니다.");
Require(affected.Length == 3 && affected.All(c => index.ContainsKey(Position(c))), "축소 교환자가 순수 3순환이 아닙니다.");
Require(_paths.Count == 4048, "축소 3순환이 모든 조각 배치를 포함하지 않습니다.");
```

#### `CubeGame.Avalonia/AI/RubikNotation.cs`

```text
if (size is not (3 or 4 or 5)) { error = "지원하지 않는 큐브 크기입니다."; return false; }
if (string.IsNullOrWhiteSpace(text)) { error = "큐브 수순이 비어 있습니다."; return false; }
error = $"지원하지 않는 수순: {raw}. 면 기호, 안쪽 층(2R 등), '·2 표기를 사용하세요.";
error = $"{size}×{size}에서 사용할 수 없는 층입니다: {raw}";
```

#### `CubeGame.Avalonia/AI/SolutionPanelOverlay.cs`

```text
DrawSmallText(dc, "솔루션 직접 입력", p.X + 9, p.Y + 9,
DrawSmallText(dc, "싱마스터 표기", p.Right - 9 - 80, p.Y + 10,
```

#### `CubeGame.Avalonia/AI/SolveController.cs`

```text
private string _executionLabel = "수순 재생";
public string ModelDescription { get; private set; } = "AlphaCube small · 로컬 신경망";
SolveMethod.Lbl => "모델 없이 LBL 7단계 해법을 계산합니다. 풀기를 누르세요.",
SolveMethod.Cfop => "모델 없이 CFOP 4단계 해법을 계산합니다. 풀기를 누르세요.",
_ => "현재 상태의 AlphaCube 해법을 계산합니다. 풀기를 누르세요.",
SolveMethod.Lbl => CubeSize == 3 ? "LBL 7단계 · 모델 없이 계산" : $"축소법 {CubeSize}×{CubeSize} + LBL 7단계",
SolveMethod.Cfop => CubeSize == 3 ? "CFOP 4단계 · 2-look · 모델 없이 계산" : $"축소법 {CubeSize}×{CubeSize} + CFOP 4단계 · 2-look",
_ => CubeSize == 3 ? "AlphaCube small · 로컬 신경망" : $"축소법 {CubeSize}×{CubeSize} + AlphaCube small",
ReportStatus("큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.");
ReportStatus($"역방향 재생 완료 · 처음 위치 0/{SolutionTurnCount}회\n순방향으로 다시 재생하거나 다음으로 한 회전씩 이동하세요.");
string action = playback.StopRequested ? "중지했습니다" : direction < 0 ? "이전 회전으로 되돌림" : "한 회전 진행 완료";
ReportStatus($"{action} · {playback.Position}/{SolutionTurnCount}회\n" +
"이전·다음으로 이동하거나 순방향/역방향으로 이어서 재생하세요.");
?? SolutionStages.LastOrDefault()?.Name ?? "해법 재생";
string mode = playback.AutoPlay && playback.AutoDirection < 0 ? "역방향 처리 중" : "처리 중";
ReportStatus($"{mode} · {stage}\n{done}/{SolutionTurnCount}회 회전 완료");
throw new InvalidOperationException("역수순과 실제 회전 기록이 일치하지 않습니다.");
? $"누적 회전 기록 {HistoryCount}회 · 역수순 {HistoryCount}회\n수순을 확인한 뒤 재생 시작을 누르세요."
: "되돌릴 회전 기록이 없습니다. 먼저 큐브를 섞거나 회전하세요.");
ReportStatus("현재 큐브 상태를 읽을 수 없습니다.");
ReportStatus("✅ 이미 여섯 면이 완성되어 있습니다.");
ReportStatus($"큐브 상태 오류: {error.Message}");
SolveMethod.Lbl when lblStartMode == LblStartMode.NearestStage => "현재 완료된 LBL 단계를 판별해 남은 단계를 계산합니다.",
SolveMethod.Lbl => "현재 6면 상태로 LBL 7단계 풀이를 시작합니다.",
SolveMethod.Cfop => "현재 6면 상태로 CFOP 4단계 풀이를 시작합니다.",
_ => "현재 6면 상태로 AlphaCube 로컬 풀이를 시작합니다.",
_playback = new PlaybackState(moves, cube is null ? "" : CubeStateCodec.Fingerprint(cube), "기록 복원", false, history: true)
_executionLabel = "기록 복원";
LastRequest = $"이동 기록 {moves.Length}회 역방향 재생";
ReportStatus($"기록 {moves.Length}회를 역순으로 복원합니다.");
SolveMethod.Lbl when lblStartMode == LblStartMode.NearestStage => "LBL 근접 단계",
ReportStatus("해법 수순을 C# 큐브에서 검증하는 중");
throw new InvalidOperationException("해법 수순이 여섯 면을 완성하지 못해 실행하지 않았습니다.");
ReportStatus("계산 중 큐브가 변경되었습니다. 현재 상태로 다시 풀어 주세요.");
string label = name + " 풀이";
ReportStatus($"✅ 해법 준비 완료 · {moves.Count}회 회전\n" +
$"{result.Device.ToUpperInvariant()} · {result.Seconds:F1}초 · {result.Nodes:N0}개 탐색\n" +
"스텝 패널의 순방향 ▶▶ 버튼을 누르면 수순을 실행합니다.");
ReportStatus($"{name} 풀이 실패: {error.Message}");
ReportStatus("먼저 풀기 버튼으로 현재 큐브의 해법을 계산하세요.");
ReportStatus("이미 수순의 마지막 위치입니다. 역방향이나 처음으로를 사용하세요.");
ReportStatus("이미 수순의 처음 위치입니다. 순방향으로 재생하세요.");
throw new InvalidOperationException("큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.");
ReportStatus(direction > 0 ? $"해법 순방향 처리 중 · 남은 {playback.Moves.Length - playback.Position}회 회전"
: $"해법 역방향 처리 중 · 처음까지 {playback.Position}회 회전");
ReportStatus(direction < 0 ? "현재 회전 완료 후 이전 회전을 역방향으로 되돌립니다." : "다음 회전을 한 번 진행합니다.");
if (cube.Size != CubeSize) { ReportStatus("큐브 크기가 달라 수순을 이동할 수 없습니다."); return null; }
_playback = new PlaybackState(moves, CubeStateCodec.Fingerprint(cube), "기록 복원", false, history: true);
if (_playback is not { } playback) { ReportStatus("먼저 풀기로 수순을 준비하세요."); return null; }
ReportStatus("큐브가 변경되었습니다. 현재 상태로 수순을 다시 준비하세요.");
ReportStatus($"수순 위치 이동 · {position}/{SolutionTurnCount}회");
throw new InvalidOperationException("큐브가 변경되었습니다. 현재 상태로 수순을 다시 준비하세요.");
throw new InvalidOperationException("수순 마지막 상태 검증에 실패했습니다. 현재 배치를 유지합니다.");
ReportStatus($"수순 위치 이동 완료 · {target}/{SolutionTurnCount}회\n순방향/역방향을 누르면 이 위치에서 이어서 재생합니다.");
ReportStatus(solved ? $"✅ {_executionLabel} 완료 · 여섯 면 완성!"
: $"{_executionLabel} 재생 완료 · 큐브는 아직 미완성입니다.");
? $"중지했습니다. 전체 해법은 위에 남아 있습니다.\n순방향을 누르면 남은 {RemainingLocalTurns}회를 이어서 실행합니다."
? "풀이를 중지했습니다. 아직 계산된 해법이 없습니다."
: "풀이를 중지했습니다. 계산된 전체 해법은 위에 남아 있습니다.");
SolutionStatus = "현재 풀이가 진행 중입니다. 중지한 후 다시 시도하세요.";
_playback = new PlaybackState(moves, cube is null ? "" : CubeStateCodec.Fingerprint(cube), "입력 수순", false)
_executionLabel = "입력 수순";
SolutionStatus = verified ? $"✅ 완성 수순 검증 · {moves.Count}회 회전"
: $"{moves.Count}회 회전 재생 · 완성 수순은 아닙니다.";
```

#### `CubeGame.Avalonia/AI/TeachingCubeSolver.cs`

```text
throw new InvalidOperationException($"{description} 전체 수순이 원래 크기의 큐브를 완성하지 못했습니다.");
snapshot.Size == 3 ? description + " · 모델 없이 계산" : $"축소법 {snapshot.Size}×{snapshot.Size} + {description}",
"규칙", finish.Nodes, watch.Elapsed.TotalSeconds, stages.ToArray());
```

#### `CubeGame.Avalonia/AppVersion.cs`

```text
?? throw new InvalidDataException("빌드 버전 정보가 없습니다.");
```

#### `CubeGame.Avalonia/Game/CubeStateStore.cs`

```text
catch (JsonException error) { throw new ArgumentException($"JSON 형식이 올바르지 않습니다: {error.Message}"); }
if (data is null) throw new ArgumentException("빈 JSON 파일입니다.");
if (data.Size is not (3 or 4 or 5)) throw new ArgumentException("큐브 크기(Size)는 3, 4, 5 중 하나여야 합니다.");
if (ReadSize(json) != cube.Size) throw new ArgumentException("파일의 큐브 크기가 현재 큐브와 다릅니다.");
throw new ArgumentException($"조각 수가 {cube.Size}×{cube.Size}×{cube.Size} 큐브와 맞지 않습니다.");
else throw new ArgumentException("Cubies 또는 StateCode 항목이 없습니다.");
throw new ArgumentException("StateCode와 Cubies가 서로 다른 배치입니다. 한쪽만 남기고 다시 불러오세요.");
```

#### `CubeGame.Avalonia/Game/ScrambleSettings.cs`

```text
if (Minimum > Maximum) throw new ArgumentException("최소 회전 수는 최대 회전 수보다 클 수 없습니다.");
throw new ArgumentOutOfRangeException(nameof(count), $"회전 수는 1~{CountLimit}회로 입력하세요.");
```

#### `CubeGame.Avalonia/MainWindow.cs`

```text
PlaceholderText          = "예: R U R' U' F' B L2 D ...",
Content = "해법 도움말 (H)", FontSize = 13, Width = LeftPanelLayout.Width, Height = LeftPanelLayout.ButtonHeight,
ToolTip.SetTip(help, "LBL·CFOP·4×4/5×5 축소법 도움말을 엽니다. 단축키: H");
ToolTip.SetTip(_cubeWarning, "클릭하면 닫힙니다.");
? $"직접 지정 {_colorInput.Count}칸 유지 · 조각 {changedPieces}개 갱신\n미지정 칸은 가능한 배치로 계산합니다. 실물과 다르면 그 칸도 지정하세요."
: $"조각 {changedPieces}개 교환 · 가운데 기준색 유지\n풀기로 해법을 다시 계산하세요.");
_solver.ReportStatus("센터색이 섞여 있어 녹색·빨강 기준 시점을 정할 수 없습니다. 시점 초기화 또는 마우스 드래그를 사용하세요.");
string guide = _solver.UseHistoryMode ? "섞거나 회전하여 이 크기의 새 기록을 만드세요."
: size == 3 ? $"풀기로 {finish} 해법을 계산하세요." : $"센터 → 모서리 → 패리티 → {finish} 순서로 풉니다.";
_solver.ReportStatus($"{size}×{size} 선택 · {(loaded ? "저장 상태 불러옴" : "새 큐브")}\n" + guide);
_solver.ReportStatus($"Quick 섞기 완료 · {count}회 즉시 적용\n누적 회전 기록: {_solver.HistoryCount}회");
_solver.ReportStatus($"{(settings.Mode == ScrambleCountMode.Fixed ? "고정" : "랜덤")} {count}회 섞기를 시작합니다.");
_solver.ReportStatus($"섞기 {(_scrambleStopRequested ? "중지" : "완료")} · 실제 {_scrambleCompleted}회\n" +
$"누적 회전 기록: {_solver.HistoryCount}회");
_solver.ReportStatus("회전이나 섞기가 끝난 후 풀이를 시작하세요.");
_solver.ReportStatus("선택 중 큐브나 풀이 방식이 바뀌었습니다. 풀기를 다시 눌러 주세요.");
{ _solver.ReportStatus($"LBL 단계 확인 실패: {error.Message}"); return; }
_solver.ReportStatus("회전이나 섞기가 끝난 후 재생을 시작하세요.");
_solver.ReportStatus("수동 회전이나 섞기가 끝난 후 수순을 이동하세요.");
_solver.ReportStatus($"큐브 상태를 저장했습니다 · {_cube.Size}×{_cube.Size}\n{CubeStateStore.SavedJsonFileName}");
_solver.ReportStatus($"JSON 저장 실패: {error.Message}");
if (IsStateBusy) { _solver.ReportStatus("회전·섞기·풀이가 끝난 후 불러오세요."); return false; }
_solver.ReportStatus($"저장된 JSON이 없습니다. 먼저 JSON 저장을 누르세요.\n{CubeStateStore.SavedJsonFileName}");
_solver.ReportStatus($"JSON 불러오기 실패: {error.Message}");
_solver.ReportStatus($"JSON 큐브 상태를 불러왔습니다 · {_cube.Size}×{_cube.Size}" +
(string.IsNullOrEmpty(name) ? "" : $"\n{name}") + " · 풀기로 해법을 계산하세요.");
_solver.SolutionStatus = "해법을 복사하고 직접 입력란에 넣었습니다.";
_solver.SolutionStatus = "클립보드에 붙여넣을 텍스트가 없습니다.";
_solver.SolutionStatus = "클립보드 수순을 붙여넣었습니다. 실행을 누르세요.";
catch { _solver.SolutionStatus = "클립보드를 읽지 못했습니다. 다시 시도하세요."; }
var paste = SolutionButton("붙여넣기", Color.FromRgb(25, 65, 115));
var run = SolutionButton("▶ 실행", Color.FromRgb(20, 110, 55));
var clear = SolutionButton("지우기", Color.FromRgb(65, 35, 35));
ToolTip.SetTip(paste, "클립보드의 텍스트로 입력 내용을 바꿉니다. 입력란에서 ⌘V / Ctrl+V도 사용할 수 있습니다.");
_solver.SolutionStatus = "회전이나 섞기가 끝난 후 수순을 실행하세요.";
catch (Exception error) { _solver.ReportStatus($"저장 실패: {error.Message}"); }
? "흰색 위(U) · 녹색 앞(F) · 빨강 오른쪽(R) 기준으로 수순을 입력하세요."
: "흰색 위(U) · 주황 앞(F) · 녹색 오른쪽(R) 기준으로 수순을 입력하세요.");
_w._solver.ReportStatus("가운데 조각은 기준색이므로 고정되어 있습니다.");
_w._solver.ReportStatus($"직접 지정 {_w._colorInput.Count}칸 · 현재 색상은 유지합니다.\n다음 색상 선택부터 남은 입력 조건으로 계산합니다.");
? "숨은 면 편집 중 · 접으면 원래 크기로 복귀"
: $"휠 확대/축소 · {_shownZoom * 100:F0}%";
```

#### `CubeGame.Avalonia/Render/CubeRenderer.FacePeek.cs`

```text
FaceDir.Front => "앞면 F", FaceDir.Back => "뒷면 B", FaceDir.Left => "왼쪽 면 L",
FaceDir.Right => "오른쪽 면 R", FaceDir.Up => "윗면 U", _ => "아랫면 D",
```

#### `CubeGame.Avalonia/Scene/CubeColorScheme.cs`

```text
new Choice("흰색", 'W', Colors.White),
new Choice("노랑", 'Y', Color.FromRgb(255, 230, 0)),
new Choice("초록", 'G', Color.FromRgb(50, 200, 50)),
new Choice("파랑", 'B', Color.FromRgb(50, 100, 255)),
new Choice("빨강", 'R', Color.FromRgb(200, 50, 50)),
new Choice("주황", 'O', Color.FromRgb(255, 150, 0)),
```

#### `CubeGame.Avalonia/Scene/CubeNxN.cs`

```text
throw new ArgumentException("저장된 큐브의 크기 또는 조각 좌표가 올바르지 않습니다.");
```

#### `CubeGame.Avalonia/UI/CubeSizePanel.cs`

```text
ToolTip.SetTip(button, size == 3 ? "기본 3×3 큐브" : $"{size}×{size} 큐브 · 축소법 + AlphaCube / LBL / CFOP");
```

#### `CubeGame.Avalonia/UI/FacePeekPanel.cs`

```text
ToolTip.SetTip(button, "이 방향으로 면을 약 45도 펼칩니다. 다시 누르면 접힙니다. 펼친 칸을 눌러 색상을 변경하세요.");
string name = displayed switch { FaceDir.Left => "왼쪽 L", FaceDir.Right => "오른쪽 R", FaceDir.Back => "뒷면 B",
FaceDir.Down => "아래 D", FaceDir.Up => "위 U", _ => "앞면 F" };
button.Content = expanded == face ? name + " 접기" : name;
```

#### `CubeGame.Avalonia/UI/FrontReferenceCaption.cs`

```text
Margin = new Thickness(312, 10, 0, 0);
FontSize = 16;
Inlines.Add(new Run(" 정면 기준"));
string name = greenFront ? "녹색" : "주황";
_colorName.Text = name;
AutomationProperties.SetName(this, $"{name} 정면 기준");
```

#### `CubeGame.Avalonia/UI/LayerControlPanel.cs`

```text
Text = "층 회전", Foreground = Brushes.White, FontSize = expandedLayout ? 16 : 12,
Text = "우클릭: 역방향", Foreground = Brushes.White, FontSize = expandedLayout ? 12 : 10,
ToolTip.SetTip(button, $"{label}: 해당 면에서 {(Math.Abs(coordinates[index]) == cube.Radius ? "바깥" : "안쪽")} 층을 90° 회전\n" +
"왼쪽 클릭: 정방향 · 오른쪽 클릭 / Shift+왼쪽 클릭: 역방향");
```

#### `CubeGame.Avalonia/UI/LblSolveChoiceWindow.cs`

```text
Title = "LBL 계산 방식 선택";
Text = "LBL을 어디서부터 계산할까요?", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
AddChoice("기존 방식", "흰색 아래·녹색 앞 기준으로 기존 7단계 방식으로 계산합니다.", LblStartMode.FromBeginning);
AddChoice("근접 단계부터", "현재 맞춘 층과 윗면을 판단하고, 완료된 단계는 건너뜁니다.", LblStartMode.NearestStage);
Content = "취소", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(20, 8),
```

#### `CubeGame.Avalonia/UI/Overlay.cs`

```text
"위치 변경: 마우스 오른쪽 버튼으로 끌거나",
"왼쪽 보기 버튼으로 5°씩 조절하세요.",
? "기본 방향: U 흰색 · F 녹색 · R 빨강"
: "기본 방향: U 흰색 · F 주황 · R 녹색";
DrawText(dc, $"현재 정면: {letter}", new Typeface("Segoe UI"), 12,
string text = $"이다안 큐브 by 월평동 이상목 · {AppVersion.Display}";
```

#### `CubeGame.Avalonia/UI/PlaybackBanner.cs`

```text
Text = "⠿  스텝 · 끌어서 이동", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(170, 210, 250)),
AutomationProperties.SetName(_handle, "스텝 패널 이동 손잡이");
ToolTip.SetTip(_handle, "손잡이를 끌어 스텝 패널을 큐브 화면 안의 원하는 위치로 옮깁니다. 위치는 저장됩니다.");
AutomationProperties.SetName(_position, "수순 위치");
ToolTip.SetTip(_position, "손잡이를 끌어 원하는 회전 위치로 이동합니다. 0은 처음, 오른쪽 끝은 마지막이며 R2는 두 회전입니다.");
_first = NavigationButton("처음으로");
_previous = NavigationButton("◀ 이전");
_next = NavigationButton("다음 ▶");
_last = NavigationButton("마지막으로");
ToolTip.SetTip(_first, "수순 시작 전 배치(0회)로 바로 이동합니다.");
ToolTip.SetTip(_last, "전체 수순을 적용한 마지막 배치로 바로 이동합니다.");
ToolTip.SetTip(_previous, "자동 재생을 멈추고 직전 90° 회전을 역방향으로 되돌립니다.");
ToolTip.SetTip(_next, "자동 재생을 멈추고 다음 90° 회전을 한 번 진행합니다. R2는 두 회전입니다.");
_reverse = NavigationButton("◀◀ 역방향", Color.FromRgb(120, 75, 20));
_stop = NavigationButton("■ 중지", Color.FromRgb(135, 35, 35));
_forward = NavigationButton("순방향 ▶▶", Color.FromRgb(25, 105, 65));
ToolTip.SetTip(_reverse, "현재 위치에서 처음(0회)까지 수순을 거꾸로 자동 재생합니다.");
ToolTip.SetTip(_stop, "해법 계산, 수순 재생 또는 섞기를 중지합니다. 해법과 현재 위치는 유지됩니다.");
ToolTip.SetTip(_forward, "현재 위치에서 마지막까지 수순을 자동 재생합니다. 중지 후에는 남은 수순을 이어서 실행합니다.");
Text = "재생 속도", FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
AutomationProperties.SetName(_speed, "재생 속도");
ToolTip.SetTip(_speed, "순방향·역방향·이전·다음 회전 애니메이션 속도입니다 (0.25× ~ 4×). 수동 회전 속도는 바뀌지 않습니다.");
string state = scrambling ? "섞는 중 · 중지로 멈출 수 있습니다"
: computing ? "해법 계산 중 · 중지로 취소할 수 있습니다"
: solver.PlaybackSeekTarget is { } target ? $"수순 위치 이동 · {target}회"
: solver.Step == PipelineStep.Done ? "재생 완료 · 역방향/처음/슬라이더로 이동 가능"
: solver.IsPlaybackPaused ? "중지됨 · 순방향/역방향으로 이어서 재생"
: solver.IsReversePlayback ? $"{solver.ExecutionLabel} 역방향 재생 중"
: solver.IsRunning ? $"{solver.ExecutionLabel} 재생 중" : "수순 준비 · 순방향 ▶▶ 또는 다음으로 이동";
_count.Text = total > 0 ? $"{position} / {total}회 · 남은 {remaining}회" : "수순 없음";
```

#### `CubeGame.Avalonia/UI/ScramblePanel.cs`

```text
Text = "큐브 섞기", Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeight.SemiBold,
_fixedMode = Mode("고정 회전", true);
_randomMode = Mode("랜덤 회전", false);
_fixedCount = Number(25, "고정 회전 수");
_minimum = Number(10, "최소 회전 수");
_maximum = Number(100, "최대 회전 수");
var unit = new TextBlock { Text = "회", Foreground = Brushes.White, Margin = new Thickness(6, 6, 0, 0) };
Content = "회전으로 섞기", Height = 30, FontSize = 13,
Content = "Quick 섞기", Height = 30, FontSize = 13,
ToolTip.SetTip(_start, "회전 애니메이션을 보면서 한 번씩 섞습니다.");
ToolTip.SetTip(_quick, "같은 무작위 수순을 애니메이션 없이 즉시 적용합니다. 회전 기록은 그대로 남습니다.");
_error = "회전 수를 입력하세요.";
_error = "최소 회전 수가 최대보다 큽니다.";
: scrambling ? $"섞는 중 {completed}/{total}회 · 누적 {historyCount}회"
: total > 0 ? $"이번 {completed}/{total}회 · 누적 회전 기록 {historyCount}회"
: $"범위는 양 끝 포함 · 누적 회전 기록 {historyCount}회";
ToolTip.SetTip(control, $"{name} (1~{ScrambleSettings.CountLimit}회)");
```

#### `CubeGame.Avalonia/UI/SolvingGuideWindow.cs`

```text
Title = "큐브 해법 도움말 · LBL / CFOP / 축소법";
Text = "큐브 해법 · 3×3 / 4×4 / 5×5", Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeight.SemiBold,
var close = new Button { Content = "닫기", Foreground = Brushes.White, Padding = new Thickness(18, 5) };
Text = "풀이 방식 탭과 왼쪽 단계를 선택하세요. · SOLVING_GUIDE 문서와 그림 포함 · H / Esc: 닫기",
AutomationProperties.SetName(navigation, method.Name + " 단계");
```

#### `CubeGame.Avalonia/UI/StickerColorPicker.cs`

```text
Text = "조각 색상 변경", Foreground = Brushes.White, FontSize = 13,
AutomationProperties.SetName(dismiss, "색상 선택 닫기");
ToolTip.SetTip(button, $"선택한 조각의 이 칸을 {choice.Name}으로 변경 · 가운데 기준색 유지");
_release = new Button { Content = "이 칸 입력 해제", FontSize = 11, Padding = new Thickness(7, 3),
_clear = new Button { Content = "입력 조건 전체 해제", FontSize = 11, Padding = new Thickness(7, 3),
ToolTip.SetTip(_release, "현재 색상은 유지하고 이 칸의 지정 조건만 해제합니다.");
ToolTip.SetTip(_clear, "현재 색상은 유지하고 직접 지정한 모든 조건을 해제합니다.");
_hint.Text = cumulative ? "직접 고른 칸은 유지하고\n나머지는 가능한 배치로 계산합니다." : "조각 구성·교환 조건을 맞춥니다.";
_footer.Text = cumulative ? $"직접 지정 {count}칸 · 이 칸 {(confirmed ? "직접 지정됨" : "자동 계산됨")}" : "가운데 고정 · 해법·회전 기록 초기화";
```

#### `CubeGame.Avalonia/UI/ViewNudgePanel.cs`

```text
Text = $"보기 조절 · {StepDegrees:0}°", FontSize = largeLayout ? 14 : 11, FontWeight = FontWeight.SemiBold,
Add(RotateIcon(clockwise: false), Nudge.CounterClockwise, largeLayout ? 2 : 1, 0, "반시계 방향 회전", "큐브를 화면에서 반시계 방향으로 돌립니다.");
Add("▲", Nudge.Up, largeLayout ? 2 : 1, 2, "위로 돌리기", "큐브 앞면을 위로 굴려 아랫면이 더 보이게 합니다(오른쪽 버튼으로 위로 끄는 방향).");
Add(RotateIcon(clockwise: true), Nudge.Clockwise, largeLayout ? 2 : 1, 4, "시계 방향 회전", "큐브를 화면에서 시계 방향으로 돌립니다.");
Add("◀", Nudge.Left, largeLayout ? 4 : 3, 0, "왼쪽으로 돌리기", "큐브 앞면을 세로축 기준으로 왼쪽으로 돌립니다(오른쪽 버튼으로 왼쪽으로 끄는 방향).");
Add("▶", Nudge.Right, largeLayout ? 4 : 3, 4, "오른쪽으로 돌리기", "큐브 앞면을 세로축 기준으로 오른쪽으로 돌립니다(오른쪽 버튼으로 오른쪽으로 끄는 방향).");
Add("▼", Nudge.Down, largeLayout ? 4 : 5, 2, "아래로 돌리기", "큐브 앞면을 아래로 굴려 윗면이 더 보이게 합니다(오른쪽 버튼으로 아래로 끄는 방향).");
ToolTip.SetTip(button, $"{tip} 한 번에 {StepDegrees:0}°씩 움직입니다.");
```

#### `CubeGame.Avalonia/UI/ViewPresetPanel.cs`

```text
Text = "보기 변경", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
Add("시점 초기화", CubeViewPreset.Reference, 0, 2);
Add("녹색 정면", CubeViewPreset.GreenFront, 2, 2);
Content = "위아래 바꿈", FontSize = 12, Padding = new Thickness(3),
AutomationProperties.SetName(_flip, "위아래 바꿈 보기");
ToolTip.SetTip(_flip, "큐브를 위아래로 180° 뒤집어 흰색과 노랑의 위치를 바꿔 봅니다. 정면 면과 기울기는 그대로이며 좌우 면도 바뀝니다.\n" +
"한 번 더 누르면 원래 보기로 돌아옵니다. " +
"회전 표기 기준·색상·해법 진행·회전 기록은 바뀌지 않습니다.");
_autoRotate = AddAction("자동 회전: 꺼짐", toggleAutoRotate, 6);
ToolTip.SetTip(_autoRotate, "큐브 시점의 자동 회전을 켜거나 끕니다.");
? "흰색 위(U) · 주황 앞(F) · 녹색 오른쪽(R) 기준으로 보기와 회전 표기를 맞춥니다."
: "흰색 위(U) · 녹색 앞(F) · 빨강 오른쪽(R) 기준으로 보기와 회전 표기를 맞춥니다.") +
"\n색상·입력 조건·배율·해법 진행·회전 기록을 유지하고 자동 회전을 멈춥니다.");
string label = enabled ? "자동 회전: 켜짐" : "자동 회전: 꺼짐";
```

#### `ai/reduction.py`

```text
label = f"센터 정렬 {i + 1}/{len(groups)}"
progress(stage="parity", message="모서리 패리티를 보정하는 중")
append("모서리 패리티 보정", word)
progress(stage="edges", message=f"{cube.size}×{cube.size} 모서리 {'짝' if cube.size == 4 else '세 조각'} 맞추는 중")
append("모서리 짝 맞추기", solve_even_permutation(cube, group, p))
progress(stage="parity", message="4×4 PLL 패리티를 보정하는 중")
append("4×4 PLL 패리티 보정", word)
progress(stage="reduced", message=f"3×3 축소 검증 완료 · 축소 수순 {len(moves)}회")
```

#### `ai/solve_cube.py`

```text
emit("progress", stage="loading", message="AlphaCube small 모델을 읽는 중")
raise RuntimeError("모델이 없습니다. 오른쪽 패널에서 모델을 다운로드하세요.")
raise RuntimeError("모델 파일 검사 실패. 오른쪽 패널에서 모델을 다시 다운로드하세요.")
raise TimeoutError("탐색 제한 시간(90초)을 넘었습니다. 다시 시도하세요.")
emit("progress", stage="searching", message=f"{device.upper()}에서 풀이 탐색 중 · beam {width}")
raise RuntimeError("탐색 범위 안에서 풀이를 찾지 못했습니다. 큐브 상태는 변경하지 않았습니다.")
raise RuntimeError("모델 수순의 자체 검증에 실패했습니다.")
raise ValueError("지원하는 크기는 3×3, 4×4, 5×5입니다.")
emit("progress", stage="reduced", message=f"{size}×{size}를 3×3 상태로 축소했습니다. AlphaCube로 마무리합니다.")
stages.append({"name": "AlphaCube 3×3 마무리", "end_turn": len(all_moves)})
raise RuntimeError("축소법 + AlphaCube 수순이 원래 크기의 큐브를 완성하지 못했습니다.")
raise RuntimeError("전체 N×N 수순의 독립 재생 검증에 실패했습니다.")
return {**result, "moves": cube.g.notation(all_moves), "model": f"축소법 {size}×{size} + AlphaCube small",
```

#### `setup-local-ai.sh`

```text
echo "Python 3.11–3.13을 설치한 후 다시 실행하세요." >&2
```
