# DocShelf 열람 기능 구현 설명

Windows용 읽기 전용 Markdown 앱에 로컬 이미지와 문서 링크, Mermaid와 코드 하이라이팅, 변경 감지와 읽던 위치 복원, Workspace 트리와 우측 목차를 연결했습니다. 이 문서는 실행 흐름을 따라 파일별 역할과 구현 판단을 설명합니다.

## 1. 먼저 실행해 보기

1. Visual Studio에서 `DocShelf.sln`을 열어 `DocShelf.Desktop`을 실행합니다. 명령행에서는 `dotnet run --project src/DocShelf.Desktop`을 사용할 수 있습니다.
2. **Markdown 열기…**에서 [기획서 v2.0](DocShelf_기획서_v2.0.md)을 엽니다. 본문에 화면 시안 이미지와 Mermaid 다이어그램이 나오고, 오른쪽에 제목 목록이 표시됩니다.
3. 리포지토리처럼 여러 문서가 있는 폴더는 왼쪽의 **폴더 등록…**에서 Workspace로 등록합니다. 폴더를 펼친 뒤 Markdown 파일을 누르면 가운데에 문서가 열립니다. 트리에 새로 추가된 문서를 확인하려면 왼쪽의 **새로고침**을 누릅니다.
4. 우측 목차에서 문서 중간 제목을 선택합니다. 테스트 문서를 외부 편집기로 수정해 저장하면, DocShelf는 그 제목을 기준으로 화면 위치를 복원합니다. 문서 본문을 수동으로 다시 읽으려면 위쪽의 **문서 새로고침**을 누릅니다.

## 2. 한 문서가 화면에 표시되는 흐름

```mermaid
flowchart LR
    File["파일 선택 또는 Workspace 문서 선택"] --> Window["MainWindow가 파일 읽기"]
    Window --> Core["Markdig로 본문과 제목 목록 만들기"]
    Core --> Page["PreviewPage가 이미지와 링크 연결"]
    Page --> Host["PreviewHost가 WebView2에 전달"]
    Host --> Viewer["viewer.js가 다이어그램과 스크롤 처리"]
    Core --> Toc["WPF 우측 목차"]
    Viewer --> Toc
```

| 파일 | 읽어 볼 코드 | 역할 |
|---|---|---|
| `src/DocShelf.Core/MarkdownRenderer.cs` | `Render`, `GetHeadings` | Markdown을 한 번 파싱해 본문 HTML과 `TocItem` 목록을 만듭니다. |
| `src/DocShelf.Desktop/Shell/MainWindow.xaml` | 가운데 `WebView2`, 좌·우 패널 | 왼쪽의 탐색 트리, 가운데의 문서, 오른쪽의 목차를 배치합니다. 두 경계는 드래그로 폭을 조절할 수 있습니다. |
| `src/DocShelf.Desktop/Shell/MainWindow.xaml.cs`, `src/DocShelf.Desktop/Shell/MainWindow.Documents.cs` | `OpenDocument_async`, `LoadDocument_async` | 파일 선택과 전환, 파일 읽기, 재렌더링, 파일 감시, 창과 미리보기 간 이벤트를 연결합니다. |
| `src/DocShelf.Desktop/Preview/PreviewPage.cs` | `RouteLink`, `ReadingPosition` | 이번 렌더링에 쓰일 HTML, 이미지 및 링크 목록, 시작 스크롤 위치를 묶습니다. |
| `src/DocShelf.Desktop/Documents/LocalDocumentPaths.cs` | `ResolveRelative`, `OpenRead` | 상대 경로의 기준과 허용 범위를 적용하고, 실제 파일을 읽기 전용으로 엽니다. |
| `src/DocShelf.Desktop/Preview/PreviewHost.cs` | `OnResourceRequestedActioned`, `OnMessageReceivedActioned` | WebView2 초기화, 내부 주소에 대한 응답, 스크롤 및 링크 클릭 메시지를 처리합니다. |
| `src/DocShelf.Desktop/WebAssets/viewer.js` | `renderDiagrams`, `getReadingPosition`, `restorePosition` | 본문 DOM에서 다이어그램·하이라이팅을 적용하고 제목 위치를 계산합니다. |
| `src/DocShelf.Desktop/Shell/MainWindow.Workspaces.cs`, `src/DocShelf.Desktop/Shell/MainWindow.WorkspaceTree.cs`, `src/DocShelf.Desktop/Workspaces/WorkspaceStore.cs` | `OnWorkspaceExpandedActioned`, `ListChildren`, `Save_async` | 폴더 트리와 Workspace 경로 등록·해제 및 저장을 담당합니다. |

`Core`는 파일 경로와 Windows UI 없이도 테스트할 수 있습니다. 이전 `RenderHtml` 호출은 본문 위에 목차를 포함한 문자열을 반환하고, 데스크톱 앱은 새 `Render` 결과를 사용해 본문과 목차를 각 패널에 배치합니다. 표, 체크리스트와 함께 취소선도 처리하도록 Markdig 설정에 추가했습니다. 중복 제목은 Markdig가 생성한 서로 다른 앵커를 본문과 목차에 함께 사용합니다.

## 3. 로컬 이미지와 문서 링크

Markdown의 일반 링크, 참조 링크, 이미지, URL 자동 링크는 변환 과정에서 `PreviewPage.RouteLink`를 거칩니다. 본문에서 `![시안](assets/main.png)`를 발견하면 `LocalDocumentPaths.ResolveRelative`가 파일 경로를 계산하고, HTML에는 `/preview/문서ID/image/번호` 형태의 내부 주소를 넣습니다. 클릭 가능한 문서 링크도 내부 번호로 연결합니다. WebView2 요청에 운영체제 경로가 담기지 않으므로, 앱이 현재 미리보기에서 승인한 파일만 제공할 수 있습니다.

| 입력 | 동작 |
|---|---|
| `assets/main.png` | 문서 폴더를 기준으로 파일을 찾아 표시합니다. |
| `../Images/시안.png` | 정규화한 경로가 Workspace 루트 안에 있을 때 표시합니다. 단독 파일 열기의 기본 범위는 그 문서가 있는 폴더입니다. |
| `다른%20문서.md#개요` | 허용 범위 안의 Markdown을 앱에서 열고 지정한 제목으로 이동합니다. |
| `#개요` | 현재 본문의 제목으로 이동합니다. |
| `https://…` 링크 | 사용자가 클릭하면 기본 브라우저로 엽니다. 외부 이미지는 미리보기에서 로드하지 않습니다. |

Windows에서 폴더 연결이나 심볼릭 링크가 있으면 문자열상 폴더 안에 보여도 실제 파일의 위치가 달라질 수 있습니다. 그래서 루트부터 경로 구성 요소를 확인하고, 연결을 만나면 접근을 중단합니다. 파일을 연 뒤에는 `GetFinalPathNameByHandle`로 같은 파일 핸들의 실제 경로를 한 번 더 확인하고 나서 읽습니다.

기존 WebView2의 가상 주소 방식을 유지하면서 `PreviewHost`가 서버 없이 HTML, 정해진 앱 리소스, 현재 문서의 승인된 이미지를 제공합니다. Markdown의 원시 HTML은 Markdig에서 비활성화했고, 응답의 Content Security Policy에는 앱 스크립트 경로와 로컬 이미지 범위를 지정했습니다. 현재 페이지 주소가 일치하는 메시지만 받아들이므로, 이전 문서에서 지연된 메시지가 새 문서에 적용되는 것도 막습니다. [WebView2의 로컬 콘텐츠 방식](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content)

## 4. Mermaid와 Highlight.js

두 라이브러리는 `WebAssets/vendor`에 공식 배포본을 포함합니다. `DocShelf.Desktop.csproj`가 빌드 및 배포 폴더에 복사하므로 설치 후 문서를 렌더링할 때 네트워크나 Node.js가 필요 없습니다. Mermaid 12.4.1, Highlight.js 11.12.0을 사용하며 각 배포본의 라이선스 파일을 함께 둡니다.

- **Mermaid**는 `language-mermaid` 코드 블록을 하나씩 읽습니다. 제한적인 보안 모드로 SVG를 만들고, 결과를 이미지 요소로 표시합니다. 이미지로 표시하기 때문에 다이어그램 안의 인터랙션은 제공되지 않습니다. 변환이 실패하면 원본 코드 블록을 남기고 그 위에 오류 메시지를 추가합니다.
- **Highlight.js**는 지원하는 언어가 코드 펜스에 지정된 블록을 강조합니다. 언어가 없거나 지원하지 않는 블록은 기존 코드 표시를 유지합니다. 이 방식으로 일반 텍스트가 잘못된 언어로 강조되는 일을 피합니다.
- **위치 복원 시점**은 이미지 디코딩과 Mermaid 처리 이후입니다. 그림에 필요한 공간이 뒤늦게 생기면 이전에 맞춰 둔 스크롤 위치가 밀릴 수 있어서, 본문 높이가 정해진 뒤 제목 위치를 계산합니다.

[Mermaid 사용법](https://mermaid.js.org/config/usage.html) · [Highlight.js 공식 저장소](https://github.com/highlightjs/highlight.js)

## 5. 자동 갱신과 읽던 위치 복원

`StartWatching`은 열려 있는 문서의 부모 폴더에서 해당 파일 이름의 변경·생성·삭제·이름 변경을 감시합니다. 프로그램에 따라 기존 파일을 직접 저장하거나 임시 파일을 만들고 이름을 바꿔 교체하므로, `Changed` 이벤트만 처리하면 새 내용이 표시되지 않을 수 있습니다.

1. 이벤트가 오면 UI 스레드에서 `ScheduleRefresh`를 호출합니다. 250ms 타이머를 다시 시작해 연속 저장 이벤트를 묶습니다.
2. `ReadMarkdown_async`가 파일을 읽습니다. 다른 프로그램이 파일에 쓰고 있거나 교체 중이어서 읽지 못하면 최대 5회까지 짧게 기다리며 재시도합니다. 파일이 사라지면 마지막 본문을 표시한 상태로 상태 표시줄에 알립니다.
3. 읽기 또는 파싱 도중 더 새로운 저장·열기 요청이 들어오면 이전 요청을 취소합니다. 파싱 결과를 화면에 넘기기 직전에도 취소 여부를 검사해 늦게 끝난 결과가 최신 문서를 덮어쓰지 않게 합니다.
4. 갱신 전의 WebView2에서 **현재 제목 앵커, 제목과 화면 상단 사이의 거리, 전체 스크롤 위치**를 읽습니다. 새 HTML에서는 같은 제목의 새 위치에 거리를 더합니다. 제목이 없어졌으면 이전 전체 스크롤 위치를 사용합니다.

위치 복원에 스크롤 픽셀만 저장하면 문서 앞부분에 문단이 추가될 때 다른 문단을 보게 됩니다. 제목과의 거리를 같이 저장하면 앞부분의 높이가 바뀌어도 같은 섹션을 계속 볼 수 있습니다. 다만 동일한 제목의 순서가 바뀌면 Markdig가 만든 번호가 다른 섹션을 가리킬 수 있고, 갱신된 섹션 내부가 크게 바뀌었을 때는 문장 단위의 복원까지 보장하지 않습니다. [FileSystemWatcher 동작과 이벤트 중복](https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher?view=net-9.0)

## 6. Workspace 트리와 우측 목차

Workspace 목록은 `%LocalAppData%/DocShelf/workspaces.json`에 폴더 경로만 둡니다. 등록과 해제 시 JSON을 임시 파일에 쓴 뒤 교체해서, 저장 중 앱이 중단되더라도 기존 파일이 읽기 어려운 상태가 될 가능성을 줄였습니다. 실제 폴더에서 Markdown을 직접 열기 때문에 등록을 해제해도 프로젝트 파일은 그대로 남습니다.

트리는 폴더가 펼쳐질 때 바로 아래 항목만 백그라운드에서 읽습니다. `Library`, `node_modules`, `.git` 같은 기본 제외 폴더와 Markdown 외 파일은 목록에서 제외합니다. 프로젝트가 커져도 앱을 시작할 때 전체 디렉터리를 순회하지 않아도 됩니다. 새 문서가 트리에 추가됐거나 이름이 바뀌면 왼쪽의 **새로고침**을 누릅니다. 이미지 파일만 바뀐 경우에는 위쪽의 **문서 새로고침**으로 현재 본문을 다시 읽습니다.

우측 목차의 들여쓰기는 제목 수준으로 결정합니다. 항목을 누르면 WPF가 앵커를 `viewer.js`에 전달하고, 본문을 스크롤하면 스크립트가 현재 제목을 WPF에 알립니다. `_syncingToc`는 스크롤로 인해 목차 선택이 바뀌었을 때 다시 본문을 이동시키는 이벤트가 실행되지 않도록 합니다.

## 7. 검증 결과

| 검증 | 결과 |
|---|---|
| Release 빌드 | 경고와 오류가 없었습니다. |
| Publish 출력 | 앱 스크립트·CSS, Mermaid, Highlight.js, 라이선스 파일이 모두 복사됐습니다. |
| 실제 WPF·WebView2에서 v2 기획서 열기 | WebView2의 외부 통신을 차단한 상태에서 로컬 이미지 11개, Mermaid 4개, 코드 하이라이팅과 우측 목차를 확인했습니다. |
| 이미지와 링크 | 테스트 문서의 한글·공백 경로 이미지, Workspace 내 상위 폴더를 거치는 이미지, 링크 클릭 후 다른 Markdown의 지정 제목으로 이동을 확인했습니다. 원격 이미지와 루트 밖 링크는 차단됐고 Markdown 안의 원시 스크립트는 실행되지 않았습니다. |
| Mermaid 문법 | Flowchart에 더해 Sequence, Class, State, ER, Gantt 예제가 표시됐습니다. 문법 오류 예제는 오류 표시를 남겼습니다. |
| 외부 저장 | 연속 저장, 임시 파일로 같은 경로 교체, 삭제 후 재생성에서 최신 본문이 표시됐습니다. 갱신 전에 문서 상단에 내용을 추가해도 같은 제목 아래의 읽던 위치가 복원됐습니다. |
| Workspace와 목차 | 격리된 설정 파일에서 목록 저장·복원·해제를 확인했습니다. WPF 트리에서 폴더 확장·제외 규칙·문서 열기, 우측 목차에서 본문 이동을 확인했습니다. |

Workspace 등록과 해제의 파일 선택 창, 외부 링크를 눌렀을 때 기본 브라우저가 열리는 장면은 별도로 수동 실행하지 않았습니다.
