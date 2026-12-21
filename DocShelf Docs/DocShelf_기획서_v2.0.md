# DocShelf — 프로젝트 기획서 v2.0

> Windows 로컬 전용 · 읽기 전용 Markdown 문서 탐색기

## 1. 프로젝트 개요

| 항목 | 내용 |
|---|---|
| 프로젝트명 | DocShelf (가칭) |
| 분류 | Markdown 문서 뷰어 및 관리 도구 |
| 플랫폼 | Windows Desktop |
| 개발 언어 | C# / .NET |
| 프레임워크 | WPF |
| 실행 환경 | 로컬 독립 실행 |
| 네트워크 | 인터넷 연결 불필요 |
| 배포 | Windows Installer / Portable ZIP |
| 사용자 | 개발자, AI 코딩 도구 사용자 |
| 목적 | 개인 개발 생산성 향상 및 오픈소스 배포 |
| 디자인 | GitBook + Notion 스타일의 생산성 도구 |

### 1.1. 개발 배경

Codex, Claude Code 등의 AI 코딩 도구를 활용하는 과정에서 기획서, 기술 명세서, 아키텍처 설계서, 개발 보고서 등이 Markdown 파일로 생성된다. 그러나 원본 Markdown은 긴 문서를 읽기에 불편하며 여러 프로젝트의 문서를 한곳에서 탐색하기 어렵다.

DocShelf는 원본 파일을 가독성 높은 문서로 표시하고 로컬 프로젝트의 문서를 편리하게 탐색하고 관리할 수 있는 환경을 제공한다. 서버 및 웹 버전은 보안 문제로 폐지한다.

### 1.2. 핵심 원칙

- 문서 작성보다 열람 및 탐색에 집중한다.
- 원본 Markdown 파일을 수정하거나 훼손하지 않는다.
- 업로드, 파일 복사, 계정 생성, 서버 연결, 외부 API를 요구하지 않는다.
- 모든 문서 처리는 로컬 PC에서 이루어진다.
- 외부 도구의 파일 변경을 자동으로 반영한다.
- DocShelf가 없는 사용자에게도 HTML/PDF로 문서를 공유할 수 있도록 한다.

## 2. UI/UX 컨셉

### 2.1. 디자인 방향

GitBook의 문서 가독성과 목차 구조, Obsidian의 로컬 파일 탐색 및 Workspace 관리 방식을 참고한다. Notion처럼 정돈된 타이포그래피와 여백을 사용하며 장식적 요소와 애니메이션은 최소화한다.

| 항목 | 방향 |
|---|---|
| 기본 색상 | 화이트, 그레이, 저채도 블루 |
| 레이아웃 | 3단 문서 열람 구조 |
| 스타일 | 미니멀한 생산성 소프트웨어 |
| 테마 | Light / Dark / System |
| 아이콘 | 일관된 Line Icon |
| 타이포그래피 | 한글·영문 가독성 중심 |
| 화면 크기 | 창 크기에 따라 유동적으로 대응 |

### 2.2. 메인 화면

![DocShelf 메인 화면 와이어프레임](assets/main.png)

| 영역 | 구성 요소 |
|---|---|
| 타이틀 바 | 프로그램 이름, 창 제어 |
| 상단 메뉴 | 파일 열기, 검색, 보기, 도구 |
| 좌측 사이드바 | Workspace, 폴더 탐색, 즐겨찾기, 최근 열람 |
| 탭 영역 | 현재 열려 있는 문서 목록 |
| 중앙 본문 | 렌더링된 Markdown 문서 |
| 우측 사이드바 | 자동 목차, 문서 관련 기능 |
| 하단 상태 바 | 파일 감지 상태, 인코딩, 확대 비율 |

좌우 사이드바는 너비 조절 및 접기를 지원한다. 전체 화면 모드에서는 본문에 집중할 수 있도록 한다.

### 2.3. 초기 실행 화면

![초기 실행 화면 와이어프레임](assets/welcome.png)

파일 드래그 앤 드롭, 파일 열기, Workspace 등록을 제공한다. Workspace 등록은 선택 사항이며 단일 문서를 바로 열 수 있다.

### 2.4. 테마 및 문서 스타일

![Light 및 Dark 테마와 문서 스타일](assets/themes.png)

앱의 테마(Light / Dark / System)와 문서 본문 스타일은 별개로 설정할 수 있다.

| 스타일 | 용도 |
|---|---|
| Clean | 기획서 및 일반 문서 |
| Developer | 기술 및 코드 문서 |
| Paper | 보고서 및 인쇄 |

글꼴, 글자 크기, 줄 간격, 본문 최대 너비, 코드 블록 테마를 설정할 수 있도록 한다.

## 3. 핵심 기능 — Markdown 렌더링

### 3.1. 지원 문법

| 문법 | 지원 내용 | 우선순위 |
|---|---|---|
| Headings | 제목 및 계층 구조 | 필수 |
| Paragraph | 일반 본문 | 필수 |
| List | 순서 및 비순서 목록 | 필수 |
| Table | 표 렌더링 | 필수 |
| Code Block | 코드 구문 강조 | 필수 |
| Inline Code | 인라인 코드 강조 | 필수 |
| Blockquote | 인용문 | 필수 |
| Task List | 체크리스트 | 필수 |
| Image | 로컬 이미지 표시 | 필수 |
| Link | 외부 및 내부 문서 연결 | 필수 |
| Mermaid | 다이어그램 시각화 | 필수 |
| Strikethrough | 취소선 | 필수 |
| Callout | 참고, 주의, 경고 | 후순위 |
| LaTeX | 수학 수식 | 후순위 |
| Footnote | 각주 | 후순위 |
| Front Matter | 문서 메타데이터 | 후순위 |

Markdown은 Markdig로 HTML로 변환한 뒤 안전 처리를 거쳐 CSS를 적용한다. 체크리스트 역시 읽기 전용으로 제공한다.

### 3.2. 코드 블록

언어별 Syntax Highlighting, 코드 복사, 긴 코드의 가로 스크롤을 지원한다. 줄 번호는 사용자 설정으로 제공한다.

```csharp
public class GameManager
{
    public void Initialize()
    {
        InitializePlayer();
        InitializeEnemy();
    }
}
```

### 3.3. Mermaid 지원

Markdown의 Mermaid 코드 블록을 실제 다이어그램으로 렌더링한다.

```mermaid
flowchart TD
    A[Game Manager] --> B[Player]
    A --> C[Enemy Manager]
    A --> D[UI Manager]
    C --> E[Enemy AI]
```

![Mermaid 렌더링 예시](assets/mermaid.png)

Flowchart, Class Diagram, Sequence Diagram, State Diagram, ER Diagram, Gantt Chart 등을 지원 대상으로 한다. 확대·축소, 원본 코드 확인, 이미지 내보내기는 후속 기능이다. 문법 오류가 발생해도 프로그램이 종료되지 않으며 원본과 오류를 표시한다.

## 4. 파일 및 Workspace 관리

### 4.1. 파일 열기

| 방식 | 설명 |
|---|---|
| 파일 선택 | Windows 파일 선택 창 |
| Drag & Drop | 파일 또는 폴더 드래그 |
| 파일 확장자 연결 | .md 더블 클릭으로 실행 |
| Workspace | 등록된 프로젝트 내부 문서 탐색 |
| 최근 열람 | 이전에 열었던 문서 다시 열기 |

### 4.2. Workspace 시스템

로컬 프로젝트 폴더의 경로를 등록하고 Markdown 파일을 트리 구조로 표시한다. 원본 파일은 복사하거나 이동하지 않는다.

```text
WreckingBall/
├── Docs/
│   ├── GameDesign.md
│   ├── Architecture.md
│   ├── CombatSystem.md
│   └── DevelopmentPlan.md
├── README.md
├── AGENTS.md
└── CHANGELOG.md
```

여러 Workspace를 등록할 수 있으며, 등록 해제는 앱의 경로 정보만 제거하고 실제 폴더나 파일을 삭제하지 않는다.

#### 등록 시 표시 이름 지정

1. **워크스페이스 추가**에서 새 폴더를 선택하면 등록 전에 표시 이름을 입력하는 창을 연다. 기본값은 폴더명이며, 바로 덮어쓸 수 있도록 이름 전체를 선택한다. 선택한 폴더 경로는 입력란 아래에 표시한다.
2. **추가** 또는 Enter를 누르면 입력한 이름으로 등록한다. 이름을 비워 두면 폴더명을 사용한다. **취소** 또는 Esc를 누르면 등록을 취소한다.
3. 입력한 이름은 DocShelf의 워크스페이스 목록과 트리에 표시한다. 등록한 경로는 문서 탐색에 사용한다. 이미 등록한 경로를 다시 선택하면 기존 항목을 선택한다.

### 4.3. 폴더 탐색 규칙

기본 제외 폴더: `.git`, `.vs`, `.idea`, `node_modules`, `Library`, `Temp`, `Obj`, `Logs`, `bin`, `obj`.

사용자가 제외 폴더를 추가하거나 제거할 수 있다. 문서가 존재하는 폴더를 중심으로 표시하고 일반 소스 코드 및 바이너리 파일은 탐색기에 표시하지 않는다.

### 4.4. 즐겨찾기 및 최근 열람

Workspace와 별개로 자주 사용하는 파일을 즐겨찾기에 등록한다. 파일 경로, 마지막 열람 시간, 스크롤 위치를 저장한다. 삭제되거나 이동된 파일은 상태를 안내한다.

## 5. 실시간 문서 갱신

Codex 등 외부 프로그램이 문서를 수정하면 자동으로 변경 사항을 반영한다.

```mermaid
flowchart TD
    A[Codex 또는 외부 프로그램] --> B[로컬 Markdown 파일 수정]
    B --> C[FileSystemWatcher]
    C --> D[Debounce 및 파일 읽기]
    D --> E[Markdown 재파싱 및 HTML 생성]
    E --> F[문서 갱신 및 열람 위치 복원]
```

| 이벤트 | 처리 방식 |
|---|---|
| 파일 수정 | 자동 재렌더링 |
| 파일 추가 | Workspace 목록 갱신 |
| 파일 삭제 | 문서 삭제 상태 표시 |
| 파일 이름 변경 | 경로 갱신 또는 다시 탐색 |
| 연속 수정 | Debounce 처리 |
| 파일 쓰기 중 | 짧은 간격으로 읽기 재시도 |
| 스크롤 위치 | 가능한 한 기존 열람 위치 유지 |
| 감지 실패 | 수동 새로고침 및 Workspace 재탐색 |

![자동 갱신 처리 흐름](assets/watcher.png)

임시 파일 생성 후 기존 파일 교체 방식의 저장도 고려한다.

## 6. 문서 열람 편의 기능

### 6.1. 멀티탭

여러 문서를 열고 탭으로 전환한다. 탭 순서 변경, 현재 탭 닫기, 다른 탭 닫기, 이전 세션 복원을 지원한다.

### 6.2. 자동 목차

제목 계층에 따라 목차를 생성하고 클릭하면 해당 문단으로 이동한다. Scroll Spy로 현재 열람 중인 영역을 강조한다. 중복 제목은 서로 다른 Anchor ID를 사용한다.

### 6.3. 열람 모드

![Reading, Source, Split 모드](assets/modes.png)

| 모드 | 설명 |
|---|---|
| Reading | 렌더링된 문서 |
| Source | Markdown 원본 |
| Split | 원본과 렌더링 화면 동시 표시 |

모든 모드는 읽기 전용이며 Markdown 에디터는 구현하지 않는다.

### 6.4. 검색 시스템

현재 문서 검색, Workspace 파일 이름 검색, Workspace Markdown 본문 검색을 지원한다. 검색 결과에서 문서를 즉시 열고 일치하는 텍스트를 강조한다.

### 6.5. 상대 경로 지원

```text
Project/
├── Docs/
│   ├── GameDesign.md
│   ├── Architecture.md
│   └── Images/
│       └── Gameplay.png
└── README.md
```

```markdown
![Gameplay](./Images/Gameplay.png)
[시스템 설계서](./Architecture.md)
```

현재 문서 위치를 기준으로 상대 경로를 해석한다. 등록 또는 허용된 로컬 경로 밖의 파일에 자동 접근하지 않는다.

### 6.6. 두 문서 나란히 읽기

한 문서를 오른쪽에 고정하고 왼쪽에서 관련 문서를 바꿔 가며 읽는다. 예를 들어 AI 상태 전이도를 오른쪽에 열어 둔 채 왼쪽에서 경비병과 시민의 행동 규칙을 번갈아 확인한다.

1. 열어 둔 참조 문서의 탭 메뉴에서 **오른쪽에 고정**을 선택한다.
2. 왼쪽은 탭을 전환하면 선택한 문서로 바뀐다. 오른쪽은 고정한 문서를 계속 표시하며, 두 화면은 각각 스크롤할 수 있다.
3. 오른쪽 화면에서 **고정 해제**를 누르면 한 문서 보기로 돌아간다. 참조 문서를 다시 볼 때는 일반 탭에서 선택한다.

## 7. 문서 내보내기 및 공유

| 형식 | 설명 |
|---|---|
| Markdown (.md) | 원본 문서 공유 및 복사 |
| HTML (.html) | 일반 브라우저에서 열람 가능한 문서 |
| PDF (.pdf) | 보고서, 기획서 및 인쇄 |

HTML은 CSS, 로컬 이미지, 렌더링된 다이어그램을 가능한 한 하나의 파일에 포함한다. PDF는 앱 UI(메뉴, 탭, 사이드바)를 제외하고 문서 본문만 출력한다.

| 내보내기 설정 | 지원 내용 |
|---|---|
| 문서 스타일 | Clean / Developer / Paper |
| 용지 크기 | A4 / Letter |
| 페이지 방향 | 가로 / 세로 |
| 여백 | 사용자 설정 |
| 목차 포함 | 선택 가능 |
| 페이지 번호 | 선택 가능 |
| 이미지 | 지원 |
| Mermaid | 지원 목표 |

## 8. 문서 비교 기능

![Side-by-side 문서 비교](assets/diff.png)

Markdown 문서의 변경 이력을 열면 선택한 변경의 직전과 직후 상태를 제목 단위로 비교할 수 있다.

### 8.1. 문서별 변경 이력

등록된 Markdown 문서에서 언제, 어느 부분이, 어떻게 바뀌었는지 저장 시점별로 확인한다. 기존의 제목별 비교 화면에 이력 목록을 연결한다.

#### 열람 흐름

1. 문서 상단에서 **변경 이력**을 열면 오른쪽에 변경 기록이 최신순으로 표시된다. 각 기록에는 DocShelf가 변경을 확인한 시각과 바뀐 제목을 표시한다.
2. 기록을 선택하면 해당 변경의 직전과 직후 원문을 나란히 표시하고 추가·삭제된 줄을 강조한다.
3. 변경된 제목을 선택하면 해당 섹션으로 이동한다. 제목이 없는 문서는 본문 전체를 기준으로 비교한다. 이력을 열거나 항목을 선택해도 기록은 갱신되지 않는다.

#### 기록 및 보관

| 상황 | 처리 방식 |
|---|---|
| 처음 발견한 문서 | 현재 내용을 시작 버전으로 저장한다. 기존 변경 비교 기준이 있으면 시작 버전으로 이어서 사용한다. |
| 외부 프로그램에서 저장 | 등록한 워크스페이스와 개별 등록 문서의 변경을 감시한다. 파일별로 약 1초 동안 변경 신호가 잠잠해진 뒤 읽고, 직전 내용과 다를 때 한 건을 기록한다. 가까운 간격의 여러 저장은 한 건으로 묶일 수 있다. |
| DocShelf에서 저장 | 저장에 성공하면 기록한다. 같은 내용이 파일 감시에서도 감지되면 중복 기록을 만들지 않는다. |
| 앱 종료 등으로 변경을 관측하지 못한 경우 | 문서를 다시 열거나 수동으로 새로고침할 때 마지막 기록과 현재 내용을 비교한다. 차이가 있으면 **다시 열거나 새로고침할 때 확인된 변경** 한 건으로 표시한다. |
| 이력 보관 | 문서별 최근 20건을 로컬 앱 데이터에 보관한다. 가장 오래된 항목도 비교할 수 있도록 직전 버전을 함께 보관한다. 사용자가 문서별 이력을 지우면 현재 파일 내용부터 새로 기록한다. |

약 1초와 최근 20건은 초기 값이다. 표시 시각은 DocShelf가 내용을 확인한 시각이며, 관측하지 못한 개별 저장 시각은 알 수 없다.

#### 완료 기준

- 같은 Markdown 문서의 서로 다른 변경을 세 번 기록한 뒤 앱을 재시작해도 세 건을 각각 열 수 있다.
- 각 항목에서 그때 바뀐 제목과 추가·삭제된 줄을 확인할 수 있다.
- 동일한 저장의 중복 감지나 이력 열람으로 새 기록이 생기지 않는다.
- 앱 종료 중 여러 번 변경했다면 재실행 후 문서를 열 때 확인 가능한 차이가 한 건으로 표시된다.

### 8.2. 후속 비교 기능 후보

서로 다른 두 Markdown 파일의 추가·수정·삭제 비교와 Git History 연동은 후속 기능 후보로 둔다.

## 9. 환경 설정

![환경 설정 화면](assets/settings.png)

| 설정 | 초기값 / 선택지 |
|---|---|
| 앱 테마 | System / Light / Dark |
| 문서 스타일 | Clean / Developer / Paper |
| 본문 글자 크기 | 16px (12~26px) |
| 줄 간격 | 1.7 (1.2~2.2) |
| 본문 최대 너비 | 960px (600~1600px) |
| 코드 블록 줄 번호 | 기본 비활성 |
| 자동 목차 | 기본 활성 |
| 파일 변경 자동 갱신 | 기본 활성 |
| 시작 시 이전 문서 복원 | 기본 활성 |
| 탐색 제외 폴더 | 사용자 편집 가능 |

설정은 로컬에 저장하고 재실행 시 복원한다. 기본값 복원 및 적용 결과 미리보기를 제공한다. 수치는 UI 시안의 초기 제안값이며 구현 과정에서 조정할 수 있다.

## 10. 단축키

| 단축키 | 기능 |
|---|---|
| Ctrl + O | 파일 열기 |
| Ctrl + Shift + O | Workspace 등록 |
| Ctrl + F | 현재 문서 검색 |
| Ctrl + K | 전체 문서 검색 |
| Ctrl + W | 현재 탭 닫기 |
| Ctrl + Tab | 다음 탭 이동 |
| Ctrl + Shift + Tab | 이전 탭 이동 |
| Ctrl + Shift + T | 최근 닫은 탭 복원 |
| Ctrl + B | 좌측 사이드바 전환 |
| Ctrl + P | 인쇄 및 PDF 저장 |
| Ctrl + + | 글자 확대 |
| Ctrl + - | 글자 축소 |
| Ctrl + 0 | 기본 배율 복원 |
| F5 | 문서 새로고침 |
| F11 | 전체 화면 전환 |

## 11. 기술 스택

| 구분 | 기술 | 용도 |
|---|---|---|
| Language | C# | 애플리케이션 개발 |
| Framework | .NET | 실행 환경 |
| UI Framework | WPF | 데스크톱 UI |
| Architecture | MVVM | UI 및 로직 분리 |
| MVVM Toolkit | CommunityToolkit.Mvvm | 바인딩 및 Command |
| Web Rendering | WebView2 | HTML 문서 표시 |
| Markdown Parser | Markdig | Markdown → HTML |
| Syntax Highlighting | Highlight.js | 코드 구문 강조 |
| Diagram Rendering | Mermaid.js | 다이어그램 렌더링 |
| Math Rendering | KaTeX | 수식 렌더링 |
| HTML Sanitizing | HtmlSanitizer 등 | 위험한 HTML 제거 |
| Document Diff | DiffPlex | 문서 비교 |
| File Monitoring | FileSystemWatcher | 파일 변경 감지 |
| Data Storage | JSON | 설정 및 메타데이터 |
| Styling | XAML / HTML / CSS | 앱 및 문서 디자인 |
| Installer | Inno Setup 또는 MSIX | 설치 프로그램 |
| CI/CD | GitHub Actions | 빌드 및 배포 자동화 |

### 11.1. WPF와 WebView2의 역할 분리

![WPF와 WebView2 역할 분리](assets/architecture.png)

WPF는 타이틀 바, 툴바, 탐색기, 탭, 목차, 상태 바, 설정을 담당한다. WebView2는 문서 본문 HTML/CSS 렌더링과 Mermaid, Highlight.js를 담당한다. JavaScript는 신뢰할 수 있는 앱 내 스크립트로 제한한다.

ASP.NET Core나 로컬 HTTP 서버를 실행하지 않는 구조를 목표로 한다.

## 12. 소프트웨어 아키텍처

### 12.1. 전체 구조

```mermaid
flowchart TD
    V[View - MainWindow, DocumentView, SettingsView] --> VM[ViewModel - State, Command, Binding]
    VM --> S[Services - Markdown, Workspace, Watcher, Search, Settings, Export]
    S --> F[Local File System - Markdown, Images, JSON]
```

![MVVM 계층 구조](assets/layers.png)

WPF MVVM 기반으로 View, ViewModel, Model, Service 역할을 분리한다. 초기에는 단일 앱 프로젝트와 테스트 프로젝트로 구성한다.

### 12.2. 프로젝트 구조

```text
DocShelf/
├── DocShelf.sln
├── src/
│   └── DocShelf/
│       ├── Models/
│       │   ├── Document.cs
│       │   ├── Workspace.cs
│       │   ├── TocItem.cs
│       │   ├── DocumentTab.cs
│       │   ├── FavoriteDocument.cs
│       │   └── UserSettings.cs
│       ├── ViewModels/
│       │   ├── MainViewModel.cs
│       │   ├── DocumentViewModel.cs
│       │   ├── WorkspaceViewModel.cs
│       │   └── SettingsViewModel.cs
│       ├── Views/
│       │   ├── MainWindow.xaml
│       │   ├── DocumentView.xaml
│       │   ├── WorkspaceView.xaml
│       │   ├── TableOfContentsView.xaml
│       │   ├── SearchView.xaml
│       │   ├── WelcomeView.xaml
│       │   └── SettingsWindow.xaml
│       ├── Services/
│       │   ├── MarkdownService.cs
│       │   ├── DocumentService.cs
│       │   ├── WorkspaceService.cs
│       │   ├── FileWatcherService.cs
│       │   ├── SearchService.cs
│       │   ├── ExportService.cs
│       │   ├── SettingsService.cs
│       │   └── SessionService.cs
│       ├── Controls/
│       ├── Converters/
│       ├── Resources/
│       │   ├── Styles/
│       │   ├── Themes/
│       │   ├── Icons/
│       │   └── Fonts/
│       ├── WebAssets/
│       │   ├── viewer.html
│       │   ├── css/
│       │   │   ├── markdown.css
│       │   │   ├── clean.css
│       │   │   ├── developer.css
│       │   │   └── paper.css
│       │   └── js/
│       │       ├── viewer.js
│       │       ├── mermaid.min.js
│       │       └── highlight.min.js
│       ├── App.xaml
│       └── App.xaml.cs
├── tests/
│   └── DocShelf.Tests/
├── installer/
├── docs/
├── README.md
└── LICENSE
```

목표 구조이며 초기 단계에서 모든 클래스와 인터페이스를 미리 생성하지 않는다.

### 12.3. 주요 Service 역할

| 클래스 | 역할 |
|---|---|
| MarkdownService | 파싱, HTML 변환, 안전 처리, 목차 추출 |
| DocumentService | 문서 읽기 및 정보 관리 |
| WorkspaceService | Workspace 등록 및 폴더 탐색 |
| FileWatcherService | 파일 변경 감지 및 이벤트 처리 |
| SearchService | 파일명 및 본문 검색 |
| ExportService | HTML 및 PDF 내보내기 |
| SettingsService | 사용자 설정 저장 및 로드 |
| SessionService | 열린 탭, 최근 열람, 스크롤 위치 복원 |

## 13. 데이터 저장 구조

### 13.1. 문서 저장 방식

원본 Markdown은 기존 경로에 유지한다. 사용자 설정, 메타데이터와 문서별 변경 이력에 필요한 원문 사본은 로컬 앱 데이터에 저장한다.

```text
%LocalAppData%/DocShelf/
├── settings.json
├── workspaces.json
├── favorites.json
├── recent.json
├── session.json
├── WebView2/
└── logs/
```

초기에는 SQLite나 별도 DB를 사용하지 않는다. 대규모 문서 인덱싱 및 전문 검색이 필요할 때 도입을 검토한다.

### 13.2. 주요 데이터 모델

| 모델 | 데이터 |
|---|---|
| Document | 파일 경로, 제목, 수정 시간 |
| Workspace | 이름, 루트 경로, 제외 폴더 |
| DocumentTab | 문서 경로, 열람 모드, 스크롤 위치 |
| TocItem | 제목, 계층, Anchor ID |
| FavoriteDocument | 문서 경로, 등록 시간 |
| RecentDocument | 문서 경로, 마지막 열람 시간 |
| UserSettings | 테마, 글자 크기, 줄 간격, 기능 설정 |

## 14. 보안 및 개인정보 보호

| 항목 | 처리 방식 |
|---|---|
| 네트워크 | 앱 기능 자체의 외부 요청 차단 |
| 인증 | 불필요 |
| 개인정보 수집 | 수집하지 않음 |
| 사용 통계 | Telemetry 미구현 |
| 외부 CDN | 사용하지 않음 |
| HTML 스크립트 | Markdown의 임의 스크립트 실행 차단 |
| XSS | HTML Sanitizing 적용 |
| Mermaid | 제한적인 보안 설정 |
| 외부 이미지 | 기본 자동 로드 차단 |
| 외부 링크 | 사용자 클릭 시 기본 브라우저로 열기 |
| 로컬 파일 접근 | 등록 또는 허용된 경로로 제한 |
| WebView2 탐색 | 임의의 외부 웹페이지 이동 차단 |
| 원본 보호 | 읽기 전용 접근 |

로컬 애플리케이션이라고 해서 악성 Markdown이나 HTML에 자동으로 안전한 것은 아니다. 신뢰할 수 있는 렌더링 스크립트만 실행하고 원격 이미지 및 폰트를 자동으로 요청하지 않는다. WebView2 런타임 업데이트와 운영체제 수준의 통신은 앱의 네트워크 정책과 별도로 고려한다.

## 15. 성능 및 안정성 요구사항

| 항목 | 목표 |
|---|---|
| 프로그램 시작 | 불필요한 초기 작업 최소화 |
| 파일 탐색 | 비동기 처리 |
| 대규모 Workspace | 제외 폴더 및 지연 탐색 |
| 검색 | UI 스레드 차단 방지 |
| 파일 변경 감지 | 중복 이벤트 최소화 |
| 렌더링 | 변경된 문서만 갱신 |
| 멀티탭 | 불필요한 WebView2 인스턴스 생성 방지 |
| 예외 처리 | 잘못된 Markdown으로 인한 종료 방지 |
| 리소스 관리 | 닫힌 탭 및 파일 감시 리소스 해제 |
| 오프라인 | 설치 후 인터넷 없이 핵심 기능 사용 |

초기에는 활성 문서 중심으로 하나의 WebView2를 재사용하고 비활성 탭은 문서 정보와 열람 상태만 유지하는 방식을 우선 검토한다.

## 16. 개발 로드맵

**Phase 2까지를 MVP 개발 범위로 설정한다.**

### Phase 1 — 기본 Markdown 뷰어

- [ ] WPF 프로젝트 구성 및 MVVM 적용
- [ ] WebView2 연동
- [ ] Markdig Markdown 파싱
- [ ] HTML 및 CSS 문서 렌더링
- [ ] 테이블 및 코드 하이라이팅
- [ ] Mermaid 렌더링
- [ ] 로컬 파일 열기 및 Drag & Drop
- [ ] 기본 HTML 보안 처리

### Phase 2 — 문서 탐색 및 UI

- [ ] 3단 메인 화면 구현
- [ ] Workspace 등록 및 폴더 트리
- [ ] 멀티탭 시스템
- [ ] 자동 목차 및 Scroll Spy
- [ ] FileSystemWatcher 및 자동 갱신
- [ ] 로컬 이미지 및 상대 경로 지원
- [ ] 파일 및 본문 검색
- [ ] 즐겨찾기 및 최근 열람

### Phase 3 — 사용자 편의 기능

- [ ] Light / Dark / System 테마
- [ ] 문서 스타일 설정
- [ ] 환경 설정 저장 및 로드
- [ ] 탭 및 스크롤 위치 복원
- [ ] Source / Reading / Split 모드
- [ ] 단축키 및 전체 화면
- [ ] MD 파일 확장자 연결

### Phase 4 — 문서 공유 및 고급 기능

- [ ] HTML 내보내기
- [ ] PDF 내보내기
- [ ] 문서 Diff 비교
- [ ] LaTeX 렌더링
- [ ] Callout 지원
- [ ] Mermaid 확대 및 이미지 내보내기

### Phase 5 — 배포 및 안정화

- [ ] 오프라인 동작 검증
- [ ] HTML 및 로컬 파일 보안 검증
- [ ] 파일 변경 감지 안정성 테스트
- [ ] 대용량 Workspace 성능 테스트
- [ ] Windows 설치 프로그램 제작
- [ ] Portable 버전 제작
- [ ] GitHub README 작성
- [ ] GitHub Releases 배포

## 17. 배포 계획

| 구분 | 배포 방식 |
|---|---|
| 소스 코드 | GitHub Public Repository |
| 설치형 | Windows Installer |
| 무설치형 | Portable ZIP |
| 릴리즈 관리 | GitHub Releases |
| 빌드 자동화 | GitHub Actions |
| 라이선스 | MIT 권장 |
| 사용 설명서 | GitHub README |
| 지원 언어 | 한국어 / 영어 우선 |

설치 프로그램은 WebView2 런타임 설치 여부를 확인하고 필요한 경우 설치할 수 있도록 한다. 오프라인 설치용 배포 방식도 검토한다. 타 사용자는 서버 구축과 계정 생성 없이 프로그램을 다운로드하여 사용한다.

## 18. 개발 범위 제외 사항

| 제외 기능 | 이유 |
|---|---|
| 웹 애플리케이션 | 보안 및 개발 범위 축소 |
| Docker 서버 | 서버 기능 폐지 |
| REST API | 외부 연동 및 서버 불필요 |
| MCP 서버 | 초기 목적과 무관 |
| 회원가입 및 로그인 | 로컬 독립 실행 |
| 클라우드 동기화 | 보안 및 개인정보 보호 |
| WYSIWYG 에디터 | 문서 열람 목적 유지 |
| AI 문서 생성 및 요약 | 외부 API 의존성 제거 |
| 실시간 협업 | 로컬 전용 프로그램 |
| 브랜치 관리 및 과거 버전 복원 | Git과 기능 중복 |
| 플러그인 시스템 | 불필요한 확장 구조 |
| macOS / Linux 지원 | Windows 우선 개발 |
| 모바일 애플리케이션 | 초기 개발 범위 제외 |

## 19. 최종 사용 시나리오

```mermaid
flowchart TD
    A[Codex에서 프로젝트 개발] --> B[로컬 프로젝트 폴더 - README, AGENTS, Architecture]
    B --> C[DocShelf - 자동 갱신, 렌더링, 탐색, 검색]
    C --> D[PDF 내보내기 - 보고서 공유]
    C --> E[HTML 내보내기 - 브라우저 열람]
```

![최종 사용 시나리오](assets/scenario.png)

## 20. 최종 기획 방향

| 핵심 가치 | 설명 |
|---|---|
| Readability | 가독성 높은 Markdown 렌더링 |
| Accessibility | 파일을 열기만 하면 즉시 열람 |
| Organization | 프로젝트 단위 문서 탐색 |
| Live Preview | 외부 프로그램 수정 자동 반영 |
| Privacy | 로컬 처리 및 개인정보 보호 |

**DocShelf는 Markdown 에디터가 아니라 개발자를 위한 읽기 전용 Markdown 문서 탐색기다.**

서버 폐지에 따라 Blazor, ASP.NET Core, Docker, REST API, SQLite를 초기 기술 스택에서 제거한다. WPF 기반으로 단순화하고 Markdown 렌더링 품질, Workspace 및 실시간 갱신에 집중한다.

세부 .NET 버전 및 라이브러리 호환성은 프로젝트 생성 단계에서 확정한다. UI/UX 시안은 구현 전 설계 기준이며 실제 앱의 스크린샷이 아니다.

## 21. 1차 완성 이후 개발

- [x] **문서별 변경 이력** — 변경 기록을 선택하면 해당 시점의 직전·직후 원문과 바뀐 섹션을 확인한다. [8.1절 상세 기획](#81-문서별-변경-이력)
- [x] **두 문서 나란히 읽기** — 참조 문서를 오른쪽에 고정하고 왼쪽에서 관련 문서 탭을 전환한다. 두 화면은 독립적으로 스크롤한다. [6.6절 상세 기획](#66-두-문서-나란히-읽기)
- [x] **워크스페이스 등록 시 표시 이름 지정** — 폴더 선택 후 기본 폴더명을 확인하거나 편집한 뒤 워크스페이스를 추가한다. [4.2절 상세 기획](#등록-시-표시-이름-지정)

