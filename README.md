# DocShelf 프로젝트 기획서

DocShelf는 개발 과정에서 만들어지는 Markdown 문서를 읽고 관리하는 도구입니다. Windows에서는 프로젝트의 원본 파일을 그대로 열고, Codex나 다른 도구가 파일을 저장하면 읽던 위치에서 갱신된 내용을 확인할 수 있도록 합니다. 웹에서는 개인 서버에 보관한 문서를 PC와 모바일 브라우저에서 열람합니다.

| 항목 | 내용 |
| --- | --- |
| 개발 목적 | 개인 개발 생산성 향상 및 오픈소스 배포 |
| 주요 사용자 | 개발자, AI 코딩 도구 사용자, Markdown 문서 사용자 |
| 지원 환경 | Windows 데스크톱, PC·모바일 브라우저 |
| 배포 방식 | Windows 설치 프로그램, Portable ZIP, Docker 이미지 |
| 현재 상태 | 기획 단계 |

## 다른 PC에서 이어서 개발하기

**현재 상태** — `main`에는 기획서만 있습니다. 솔루션, 소스 코드, 실행 파일은 아직 없습니다.

새 PC에서는 Fork의 Clone 기능에 `https://github.com/IIBluEll/DocShelf.git`을 입력하거나 아래 명령으로 저장소를 가져옵니다. 저장소 폴더를 IDE에서 열고 이 절부터 읽으면 됩니다.

```powershell
git clone https://github.com/IIBluEll/DocShelf.git
cd DocShelf
```

Windows에서 첫 빌드를 준비할 때는 .NET SDK, .NET 데스크톱 개발 환경, WebView2 런타임을 사용합니다. SDK와 패키지 버전은 첫 빌드에서 호환성을 확인한 뒤 기록합니다.

### 다음 작업 — 공통 뷰어 검증

- [ ] 루트에 `DocShelf` 솔루션을 만들고 `src/` 아래에 `DocShelf.Core`, `DocShelf.UI`, `DocShelf.Desktop`, `DocShelf.Web` 프로젝트를 구성합니다.
- [ ] `samples/`에 한글 제목, 표, 코드 블록, Mermaid, 상대 경로 이미지가 포함된 샘플 Markdown을 추가합니다.
- [ ] Core에서 Markdown을 파싱하고 UI에서 본문과 목차를 표시합니다. Desktop은 로컬 파일 하나를 열고, Web은 동일한 샘플을 표시하는 화면부터 구현합니다.
- [ ] Windows와 웹에서 같은 문서의 본문·이미지·다이어그램·목차 이동을 확인합니다. 성공하면 필요한 SDK와 패키지 버전, 빌드·실행 방법을 README에 기록합니다.

이 단계에서는 문서 렌더링과 공통 UI를 먼저 검증합니다. Workspace 탐색과 자동 갱신은 Desktop 단계에서, 업로드와 로그인은 Web 단계에서 구현합니다.

## 1. 핵심 사용 흐름

1. Windows에서 `.md` 파일을 더블 클릭하거나 프로젝트 폴더를 Workspace로 엽니다.
2. 좌측에서 폴더와 문서를 탐색하고, 중앙에서 본문을 읽고, 우측 목차로 제목 사이를 이동합니다.
3. Codex나 다른 프로그램이 원본 파일을 저장하면 본문과 목차가 갱신됩니다. 같은 제목이 남아 있으면 읽던 섹션을 복원합니다.
4. 외부 기기에서 읽을 문서는 웹에 올려 개인 서버에서 열람합니다.

Desktop과 Web은 독립 실행됩니다. Desktop은 로컬 원본을 읽기 전용으로 열며 계정이나 서버가 필요 없습니다. Web은 업로드된 Markdown과 첨부파일을 서버에 보관합니다.

## 2. 제품 범위

### 공통 문서 뷰어

- 본문, 제목, 표, 목록, 체크리스트, 링크, 이미지, 코드 구문 강조와 복사를 지원합니다.
- Mermaid는 다이어그램으로 표시하고, 문법 오류가 있으면 해당 블록에 오류를 표시합니다.
- 제목에서 목차를 생성하고 현재 읽는 위치를 표시합니다. 상대 경로는 문서 위치를 기준으로 해석하고, 각 실행 환경에서 승인된 파일만 엽니다.
- 문서 목록·본문·목차의 3단 레이아웃과 Light·Dark 테마를 기본으로 구성합니다. 모바일에서는 본문을 중심으로 배치하고 목록과 목차를 접을 수 있게 합니다.

### Desktop

- 파일 선택, 드래그 앤 드롭, Windows `.md` 파일 연결을 지원합니다.
- 등록한 프로젝트 폴더에서 Markdown을 탐색합니다. `.git`, `Library`, `Temp`, `node_modules` 등은 기본 탐색에서 제외하고, 사용자가 제외 목록을 조정할 수 있게 합니다.
- 열린 문서의 변경을 감지합니다. 연속 이벤트는 모아서 처리하고, 임시 파일 교체 및 이름 변경으로 저장하는 경우도 검증합니다.
- 멀티탭, 세션 복원, 최근 열람, 즐겨찾기, 원본 보기, 분할 보기, 단축키는 첫 사용 흐름이 안정화된 뒤 추가합니다.
- 문서 렌더링에 필요한 JavaScript와 폰트는 앱에 포함합니다. 설치형과 Portable ZIP은 WebView2 런타임이 있는 환경과 없는 환경을 구분해 검증합니다.

### Web

- 단일 관리자 계정으로 로그인하고, 프로젝트나 폴더에 Markdown과 첨부파일을 업로드해 PC·모바일에서 열람합니다.
- 업로드한 문서와 이미지가 기존 상대 경로로 연결될 수 있도록 폴더 구조를 보존합니다. 문서 이동이나 이름 변경은 경로 처리 규칙을 정한 뒤 추가합니다.
- Docker Compose로 배포하고, 원본 파일·첨부파일·SQLite 데이터베이스를 영구 저장소에 둡니다. 컨테이너 재생성 후 유지되는지 확인하고 백업과 복구 방법을 문서화합니다.
- 원본 HTML 실행을 차단하고 허용된 링크와 파일 경로만 처리합니다. 인증을 거친 사용자만 문서와 첨부파일에 접근할 수 있게 하고 업로드 크기와 형식을 검증합니다.
- 외부 접속에는 Cloudflare Tunnel과 Access를 후보로 둡니다.

## 3. 기술 구성

| 프로젝트 | 역할과 기술 |
| --- | --- |
| `DocShelf.Core` | C# / .NET 공통 로직. Markdig 파싱, 문서 모델, 목차 생성 |
| `DocShelf.UI` | Razor Class Library. 본문·목차·테마, 공통 CSS, Mermaid.js, Highlight.js |
| `DocShelf.Desktop` | WPF Blazor Hybrid / WebView2. 로컬 파일 열기, Workspace 탐색, FileSystemWatcher, Windows 통합 |
| `DocShelf.Web` | ASP.NET Core Blazor Web App. 서버 파일 저장, 단일 관리자 인증, SQLite / EF Core, Docker 배포 |

Desktop은 원본 경로를 유지합니다. 초기 설정과 Workspace 목록은 `%LocalAppData%/DocShelf/` 아래 JSON으로 저장하고, 검색 색인 등 저장 요구가 늘어날 때 SQLite를 검토합니다. Web은 `/data/`에 원본 파일과 첨부파일을 저장하고 SQLite에 메타데이터를 기록합니다. 공통 UI에는 파일 경로나 저장소에 직접 의존하는 코드를 두지 않습니다.

## 4. 개발 순서와 완료 기준

| 단계 | 구현 범위 | 완료 기준 |
| --- | --- | --- |
| 1. 공통 뷰어 검증 | Markdown 한 파일 열기, 표·코드·Mermaid·목차·상대 경로 이미지 | 같은 샘플 문서를 Windows와 웹에서 열고 주요 요소가 표시되고 목차 링크로 이동할 수 있습니다. |
| 2. Desktop 첫 배포 | Workspace 탐색, 자동 갱신, 읽던 섹션 복원, 파일 연결, Windows 설치 프로그램 | 실제 Unity 프로젝트의 `Docs`를 열어 Codex로 수정하면서 며칠간 사용합니다. 연속 저장과 파일 교체 후에도 최신 내용이 표시되며 인터넷을 끊은 상태에서도 로컬 문서를 읽을 수 있습니다. |
| 3. Web 첫 배포 | 단일 관리자 로그인, Markdown과 이미지 업로드, 모바일 열람, Docker 영구 저장 | 다른 기기에서 로그인해 문서를 읽을 수 있고, 컨테이너를 재생성한 뒤에도 문서와 이미지가 표시됩니다. |
| 4. 문서 관리 및 배포 개선 | 검색, 즐겨찾기, 멀티탭·세션 복원, Portable ZIP, 웹 버전 이력·복원, 문서 Diff, PDF·HTML 내보내기, KaTeX·Callout | 실제 사용에서 필요한 기능부터 추가합니다. 웹 버전 이력은 과거 본문과 참조 이미지의 보존 범위를 정한 뒤 구현합니다. |
| 5. 외부 도구 연동 | REST API, API 토큰, CLI, MCP, GitHub Actions 릴리스 자동화 | 외부 도구로 문서를 등록·갱신할 수 있고 Desktop과 Docker 릴리스를 재현할 수 있습니다. |

## 5. 초기 범위 제외

- WYSIWYG 편집과 AI 기반 요약·재작성
- 실시간 협업 편집, 다중 사용자와 조직별 권한
- Desktop과 Web 사이의 자동 동기화
- macOS·Linux 데스크톱 앱, Android·iOS 네이티브 앱
- 플러그인 시스템

소스는 공개 GitHub 저장소에서 관리합니다. Desktop은 GitHub Releases로, Web은 GHCR 또는 Docker Hub로 배포합니다. 라이선스 후보는 MIT입니다.
