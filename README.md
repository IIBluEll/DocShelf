# DocShelf 프로젝트 기획서

DocShelf는 Windows에서 프로젝트의 Markdown 문서를 읽는 로컬 앱입니다. 기존 파일을 그대로 열고, Codex나 다른 프로그램이 문서를 수정하면 읽던 위치에서 최신 내용을 확인할 수 있도록 합니다.

| 항목 | 내용 |
| --- | --- |
| 주요 사용자 | 개발자와 AI 코딩 도구 사용자 |
| 지원 환경 | Windows 데스크톱 |
| 이용 방식 | 로컬 파일 열기, 프로젝트 폴더 탐색, 오프라인 열람 |
| 배포 방식 | Windows 설치 프로그램, Portable ZIP |
| 개발 목표 | 개인 개발 생산성 향상 및 오픈소스 배포 |

## 다른 PC에서 이어서 개발하기

Fork의 Clone 기능에서 `https://github.com/IIBluEll/DocShelf.git`을 사용하거나 PowerShell에서 다음 명령을 실행합니다.

```powershell
git clone https://github.com/IIBluEll/DocShelf.git
cd DocShelf
```

Windows 개발 환경에는 .NET 10 SDK와 WebView2 런타임을 사용합니다. 솔루션을 받은 상태라면 `dotnet build DocShelf.sln`로 빌드합니다.

### 다음 작업 — Windows에서 Markdown 한 파일 열기

- [ ] 솔루션에 `DocShelf.Core`, `DocShelf.UI`, `DocShelf.Desktop` 프로젝트를 구성합니다.
- [ ] WPF 창에 `BlazorWebView`를 연결하고 `DocShelf.UI`의 Razor 컴포넌트가 표시되는지 확인합니다.
- [ ] 파일 선택으로 Markdown 한 개를 열고, Markdig로 변환한 본문과 클릭 가능한 목차를 표시합니다.
- [ ] 한글 제목, 표, 코드 블록, 상대 경로 이미지, Mermaid가 포함된 샘플을 검증합니다.

## 1. 핵심 사용 흐름

1. 파일 선택, 드래그 앤 드롭 또는 Windows의 `.md` 파일 연결로 문서를 엽니다. 프로젝트 폴더는 Workspace로 등록해 탐색합니다.
2. 좌측에서 폴더와 문서를 선택하고, 중앙에서 본문을 읽고, 우측 목차로 제목 사이를 이동합니다. 좌우 패널은 접을 수 있습니다.
3. 외부 프로그램이 열린 문서를 저장하면 본문과 목차가 갱신됩니다. 같은 제목이 남아 있으면 읽던 섹션을 복원합니다.

Markdown 원본과 이미지는 기존 경로에서 읽습니다. 설정과 Workspace 목록은 `%LocalAppData%/DocShelf/` 아래 JSON으로 관리합니다.

## 2. 기능 범위

### 문서 뷰어

- 제목, 표, 목록, 체크리스트, 인용문, 이미지, 링크를 렌더링합니다.
- 코드 블록의 구문 강조와 복사, Mermaid 다이어그램, 자동 목차와 현재 섹션 표시를 지원합니다. Mermaid 문법 오류는 해당 블록에 표시합니다.
- 상대 경로 이미지와 Markdown 링크는 현재 문서의 위치를 기준으로 찾습니다. 문서가 포함한 스크립트는 실행을 차단하고, 렌더링에 필요한 JavaScript와 폰트는 앱에 포함합니다.
- Light·Dark 테마를 기본으로 두고 글꼴 크기, 줄 간격, 본문 너비 설정을 단계적으로 추가합니다.

### 로컬 문서 탐색과 자동 갱신

- Workspace 내 Markdown 파일을 탐색합니다. `.git`, `Library`, `Temp`, `node_modules` 등을 기본 탐색에서 제외하고 목록을 조정할 수 있게 합니다.
- `FileSystemWatcher`로 열린 파일의 변경을 감지합니다. 연속 이벤트를 모아서 처리하고, 임시 파일 교체와 이름 변경을 이용하는 저장 방식도 검증합니다.
- 멀티탭, 세션 복원, 최근 열람, 즐겨찾기, 본문 검색·Workspace 검색, 원본 보기와 분할 보기, 단축키를 추가합니다.
- 문서 비교, HTML·PDF 내보내기, KaTeX 수식과 Callout은 기본 열람 기능이 안정화된 뒤 추가합니다.

## 3. 기술 구성

| 프로젝트 | 역할 |
| --- | --- |
| `DocShelf.Core` | .NET 10 클래스 라이브러리. Markdig 파싱, 문서 모델, 목차 생성 |
| `DocShelf.UI` | Razor Class Library. 문서 본문·목차·테마, Mermaid.js, Highlight.js |
| `DocShelf.Desktop` | WPF Blazor Hybrid와 WebView2. Windows 창, 로컬 파일 접근, Workspace와 파일 변경 감지 |

`Desktop → UI → Core` 순서로 참조합니다. WebView2는 앱 창 내부에서 Razor 화면을 표시합니다. 파일 선택과 변경 감지는 Desktop이 맡습니다. 설정 저장은 JSON으로 시작하고 검색 색인이 필요해질 때 SQLite를 검토합니다.

## 4. 개발 순서와 완료 기준

| 단계 | 구현 범위 | 완료 기준 |
| --- | --- | --- |
| 1. 문서 한 파일 열기 | WPF·Razor 연결, Markdown 파싱, 본문·목차·표·코드·이미지·Mermaid | Windows 앱에서 샘플 파일을 직접 열고, 목차로 이동하며 각 요소의 렌더링을 확인합니다. |
| 2. Desktop 첫 배포 | 파일 열기와 드래그 앤 드롭, Workspace, 자동 갱신, 읽던 위치 복원, `.md` 연결 | Unity 프로젝트의 `Docs`를 열어 며칠간 사용합니다. 인터넷을 끈 상태에서 로컬 문서를 읽고, 연속 저장과 파일 교체 후에도 최신 내용이 표시되는지 확인합니다. |
| 3. 문서 관리와 배포 개선 | 멀티탭, 세션 복원, 최근 열람, 검색, 즐겨찾기, Windows 설치형·Portable ZIP, GitHub Actions 릴리스 자동화 | 설치한 PC에서 `.md`를 바로 열 수 있고, 배포 과정을 재현할 수 있습니다. |
| 4. 고급 열람 기능 | 원본·분할 보기, 문서 비교, HTML·PDF 내보내기, 테마 확장, KaTeX·Callout | 실제 문서의 열람과 공유 흐름에 맞춰 기능별로 검증합니다. |

## 5. 초기 범위 제외

- WYSIWYG 편집과 AI 기반 요약·재작성
- macOS·Linux 및 Android·iOS 앱
- 플러그인 시스템

소스는 공개 GitHub 저장소에서 관리하며 Windows 앱은 GitHub Releases로 배포합니다. 라이선스 후보는 MIT입니다.
