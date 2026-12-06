using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CubeGame.Avalonia.UI;

public sealed record GuideSection(string Title, string Markdown);
public sealed record GuideMethod(string Name, IReadOnlyList<GuideSection> Sections);

/// <summary>The document and its diagrams are embedded, so Help also works without the repo.</summary>
public static class SolvingGuide
{
    public static string ReadDocument()
    {
        using var stream = typeof(SolvingGuide).Assembly.GetManifestResourceStream("CubeGame.Guide.Document")
            ?? throw new InvalidOperationException("포함된 큐브 해법 문서를 찾을 수 없습니다.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static Stream OpenDiagram(string relativePath)
    {
        string name = Path.GetFileNameWithoutExtension(relativePath);
        return typeof(SolvingGuide).Assembly.GetManifestResourceStream($"CubeGame.Guide.Image.{name}.png")
            ?? throw new InvalidOperationException($"포함된 해법 그림을 찾을 수 없습니다: {name}");
    }

    public static IReadOnlyList<GuideMethod> Load() => Parse(ReadDocument());

    public static IReadOnlyList<GuideMethod> Parse(string document)
    {
        document = document.Replace("\r\n", "\n");
        var sections = new Dictionary<string, string>(StringComparer.Ordinal);
        var headings = Regex.Matches(document, @"(?m)^## (.+)$");
        for (int i = 0; i < headings.Count; i++)
        {
            var heading = headings[i];
            int end = i + 1 < headings.Count ? headings[i + 1].Index : document.Length;
            sections[heading.Groups[1].Value] = document[heading.Index..end].Trim();
        }

        GuideMethod Method(string key, string name)
        {
            string markdown = sections[key];
            var steps = Regex.Matches(markdown, @"(?m)^### (.+)$");
            int introEnd = steps.Count > 0 ? steps[0].Index : markdown.Length;
            var pages = new List<GuideSection>
            {
                new("시작하기", markdown[..introEnd].Trim()),
                new("그림과 회전 기호", sections["그림 읽는 법"] + "\n\n" + sections["회전 기호"]),
            };
            for (int i = 0; i < steps.Count; i++)
            {
                int end = i + 1 < steps.Count ? steps[i + 1].Index : markdown.Length;
                pages.Add(new GuideSection(steps[i].Groups[1].Value, markdown[steps[i].Index..end].Trim()));
            }
            pages.Add(new GuideSection("LBL과 CFOP 비교", sections["LBL과 CFOP 비교"]));
            pages.Add(new GuideSection("프로그램 조작", Controls));
            return new GuideMethod(name, pages);
        }

        return new[]
        {
            Method("LBL (층별 공법)", "LBL · 층별 공법"), Method("CFOP", "CFOP · 2-look"),
            new GuideMethod("4×4 / 5×5 · 축소법", new[]
            {
                new GuideSection("크기 선택과 전체 흐름", ReductionOverview),
                new GuideSection("1단계 · 센터 정렬", ReductionCenters),
                new GuideSection("2단계 · 모서리 짝 맞추기", ReductionEdges),
                new GuideSection("3단계 · 패리티 보정", ReductionParity),
                new GuideSection("4단계 · 3×3 마무리", ReductionFinish),
                new GuideSection("프로그램 조작", Controls),
            }),
        };
    }

    public const string Controls = """
        ## 프로그램 조작

        - 왼쪽 **3×3 / 4×4 / 5×5** 버튼으로 크기를 선택합니다. 초기화와 앱 재실행에는 마지막 선택 크기를 사용하며, 처음 사용할 때는 **3×3**입니다.
        - **실물 기준 방향:** 좌상단 **기본 방향**에 표시된 U/F/R에 맞춰 실물 큐브를 잡고 수순을 따라 돌립니다. 시점 초기화는 흰색 위·주황 앞·녹색 오른쪽, 녹색 정면 버튼은 흰색 위·녹색 앞·빨강 오른쪽 기준을 적용합니다. 마우스·방향키로 둘러볼 때는 선택한 기준을 유지합니다.
        - 크기별 큐브 상태는 따로 저장합니다. 크기를 바꾸면 이동 기록은 새로 시작합니다.
        - 왼쪽 층 회전 버튼은 보기 버튼으로 선택한 기준을 따릅니다. 제목에 주황/녹색 정면 기준을 표시합니다. **왼쪽 클릭**은 정방향, **오른쪽 클릭 / Shift+왼쪽 클릭**은 역방향입니다.
        - 방향키: 큐브를 보는 방향 회전
        - 큐브 화면에서 **마우스 휠 위/아래**: 확대/축소 (40~250%). 아래에 현재 배율을 표시하고 크기별로 저장합니다. **큐브 초기화**는 기본 100% 보기로 돌아갑니다.
        - 큐브 화면에서 마우스 **오른쪽 버튼을 누른 채 드래그**: 큐브 시점 회전. 상하 움직임은 반전되어 있습니다. 실제 배치와 회전 기록은 바뀌지 않습니다.
        - `U` / `I` / `O`: 화면 기준 위 / 가운데 / 아래층 회전
        - `J` / `K` / `L`: 화면 기준 왼쪽 / 가운데 / 오른쪽층 회전
        - `Shift` + 층 키: 반대 방향 회전
        - `T`: 자동 보기 회전
        - **시점 초기화 / 녹색 정면**: 보기와 회전 표기 기준을 함께 바꿉니다. 녹색 정면은 녹색 면을 정면 중앙에서 보고 흰색이 위를 향합니다. 녹색 정면은 녹색 F·빨강 R로, 시점 초기화는 주황 F·녹색 R로 자동 전환합니다. 체크박스는 없습니다. 좌상단 안내·층 회전·해법·직접 입력·면 이름이 같은 기준을 사용하며 자동 회전을 멈춥니다. 색 배치·직접 지정 조건·배율·해법 진행·회전 기록은 유지됩니다.
        - **180° 반전**: 보기 변경의 아래쪽 넓은 버튼입니다. 정면을 유지하면서 큐브를 위아래로 뒤집어 봅니다. 한 번 더 누르면 돌아오며 실제 색 배치·수순·회전 표기는 바뀌지 않습니다.
        - **버전 정보**: 화면 하단 왼쪽에 `년월일_빌드번호` 형식으로 표시합니다.
        - **안 보이는 면 펼쳐 보기:** 시점에 따라 숨은 세 면만 버튼으로 표시합니다. 주황 정면 기준에서는 오른쪽 면이 보이면 왼쪽 버튼=L·오른쪽 버튼=B, 왼쪽 면이 보이면 왼쪽 버튼=B·오른쪽 버튼=R입니다. 녹색 보기 버튼을 누르면 면 이름도 녹색 정면 기준으로 바뀝니다. 위·아래도 숨은 반대쪽 면만 표시합니다. 면은 큐브의 공유 모서리에 붙어 문처럼 열리고 인접 면에서 약 45도 꺾여 보입니다. 시점 초기화에서 B면은 오른쪽 뒤 모서리에 연결됩니다. 펼친 칸을 눌러 색을 바꿀 수 있습니다. 같은 버튼·Esc로 접고 시점을 돌리면 자동으로 접힙니다. 배치와 회전 기록은 유지됩니다.
        - **4×4·5×5 초기 보기:** 크기 선택 시 균일한 센터를 전체 회전으로 흰색 위·주황색 앞·녹색 오른쪽에 맞추고 기본 각도를 적용합니다. 섞인 센터는 유지합니다.
        - 모서리·꼭짓점의 색 칸 왼쪽 클릭: 3×3은 직접 지정한 칸을 기억하고, 실제 조각의 색 조합·방향·교환 조건에 맞춰 나머지를 계산합니다. 같은 색을 다시 선택해도 그 칸을 확정합니다. 미지정 칸은 가능한 배치 중 하나이므로 실물과 다르면 추가로 지정하세요. 불가능한 입력은 적용하지 않습니다. 선택창에서 이 칸 또는 전체 입력 조건을 해제할 수 있으며 해제만으로 색은 바뀌지 않습니다. 중심색은 고정이고, 실제 색 변경 후 해법·회전 기록은 초기화됩니다. 4×4·5×5는 같은 종류 조각의 합법적인 3순환 편집을 사용합니다.
        - `H`: 해법 도움말, `Escape`: 현재 창 닫기

        ### 큐브 섞기

        **고정 회전**은 입력한 횟수만큼 매번 섞습니다. **랜덤 회전**은 최소~최대 범위(양 끝 포함)에서 누를 때마다 횟수를 정합니다. 범위가 두 값 이상이면 직전 랜덤 횟수와 다르게 정합니다. 각 회전은 90° 기준이며, 회전 수는 1~1000회로 설정할 수 있습니다.

        여러 번 섞은 기록은 누적됩니다. 고정 20회로 두 번 섞으면 40회의 회전 기록이 남습니다. **큐브 초기화**는 큐브·기록·직접 지정한 색상 조건을 함께 초기화하고, 선택한 보기와 회전 기준을 다시 적용합니다. 녹색 정면을 선택했다면 녹색 정면 보기로 돌아갑니다. 배율은 100%가 되고 자동 회전은 꺼집니다. 시작할 때도 자동 회전은 꺼져 있어 저장한 각도가 유지됩니다.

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
        """;

    private const string ReductionOverview = """
        ## 4×4 · 5×5 축소법

        기본은 3×3이며 왼쪽 버튼으로 크기를 바꿉니다. 4×4·5×5의 현재 스티커 상태를 읽어 **센터 → 모서리 짝 → 패리티 → 3×3 마무리** 순서로 풉니다. 로컬 모델은 AlphaCube로, LBL은 7단계, CFOP는 4단계 공식으로 마무리합니다. 섞은 이동 기록 없이도 계산합니다.

        | 크기 | 스티커 수 | 센터 영역 | 모서리 한 묶음 |
        |---|---|---|---|
        | 3×3 | 54개 | 면마다 1개 | 1개 |
        | 4×4 | 96개 | 면마다 2×2 | 2개 |
        | 5×5 | 150개 | 면마다 3×3 | 3개 |

        **풀기**로 전체 수순을 계산한 뒤 스텝 패널의 **순방향**으로 실행합니다. 재생 중 현재 단계와 완료 회전 수를 표시합니다. **중지** 후 **순방향**으로 남은 부분을 이어갈 수 있습니다. 축소 수순은 최단 경로를 보장하지 않아 수백 회가 될 수 있습니다.
        """;

    private const string ReductionCenters = """
        ## 1단계 · 센터 정렬

        4×4는 면마다 가운데 네 칸을 같은 색으로 맞춥니다. 5×5는 고정된 가운데 칸을 기준으로 대각선 센터와 십자 센터를 각각 맞춥니다.

        이미 맞춘 조각을 보존하는 세 조각 순환 수순을 사용합니다. 4×4의 목표 색 배치는 위 흰색·아래 노랑·앞 초록·뒤 파랑·왼쪽 주황·오른쪽 빨강입니다. 5×5는 현재 고정 센터의 색 배치를 따릅니다.
        """;

    private const string ReductionEdges = """
        ## 2단계 · 모서리 짝 맞추기

        4×4는 같은 두 색을 가진 모서리 조각 두 개를 붙입니다. 5×5는 가운데 모서리 조각의 색과 방향에 맞춰 양쪽 날개 조각을 붙입니다.

        센터를 보존하는 세 조각 순환 수순으로 모서리를 맞춥니다. 완료되면 각 모서리 묶음이 하나의 3×3 모서리처럼 움직입니다. 조각의 위치뿐 아니라 색이 향하는 방향도 검사합니다.
        """;

    private const string ReductionParity = """
        ## 3단계 · 패리티 보정

        4×4에서는 일반 3×3에 없는 모서리 뒤집힘이나 교환 패리티가 생길 수 있습니다. 필요한 경우 보정 수순을 넣고 센터·모서리 묶음이 유지되는지 확인합니다.

        5×5는 축소 완료 후 4×4와 같은 최종 OLL·PLL 패리티가 없지만, 모서리를 세 조각으로 맞추는 과정에서 날개 조각의 홀수 순열을 보정해야 할 수 있습니다. 필요 여부는 현재 상태로 판단합니다.
        """;

    private const string ReductionFinish = """
        ## 4단계 · 3×3 마무리

        맞춰진 센터 영역을 하나의 센터로, 모서리 묶음을 하나의 모서리로 취급해 가상 3×3 상태를 만듭니다. **로컬 모델로 풀기**는 AlphaCube 신경망으로 마무리합니다. **LBL 방식으로 풀기**는 모델 없이 7단계, **CFOP 방식으로 풀기**는 Cross·F2L·OLL·PLL 4단계 공식을 적용합니다. LBL·CFOP의 가상 가운데 층 회전은 원래 큐브의 모든 안쪽 층으로 확장합니다.

        변환한 수순을 실제 4×4·5×5 큐브에 적용합니다. **전체 축소·마무리 수순을 원래 크기의 C# 큐브에서 다시 검증한 뒤** 순방향 버튼을 활성화합니다. 완료 표시는 원래 크기의 여섯 면이 모두 단색일 때만 나옵니다.
        """;
}
