# DocShelf 프로젝트 기획서

DocShelf는 Windows와 macOS를 대상으로 프로젝트의 Markdown 문서를 읽는 로컬 앱입니다. 기존 파일을 그대로 열고, Codex나 다른 프로그램이 문서를 수정하면 읽던 위치에서 최신 내용을 확인할 수 있도록 합니다.

| 항목 | 내용 |
| --- | --- |
| 주요 사용자 | 개발자와 AI 코딩 도구 사용자 |
| 대상 환경 | Windows, macOS (Apple Silicon 및 Intel) |
| 이용 방식 | 로컬 파일 열기, 프로젝트 폴더 탐색, 오프라인 열람 |
| 패키지 | Windows 설치 프로그램·MSIX, macOS 앱 번들 |
| 개발 목표 | 개인 개발 생산성 향상 및 오픈소스 배포 |

## 다른 PC에서 이어서 개발하기

Fork의 Clone 기능에서 `https://github.com/IIBluEll/DocShelf.git`을 사용하거나 PowerShell에서 다음 명령을 실행합니다.

```powershell
git clone https://github.com/IIBluEll/DocShelf.git
cd DocShelf
```

Windows와 macOS에서 .NET 9 SDK 9.0.3xx를 사용합니다. Windows에서는 Visual Studio 2022 17.14에서 솔루션을 열 수 있습니다.

```sh
dotnet build DocShelf.sln
dotnet run --project src/DocShelf.Desktop
dotnet run --project src/DocShelf.Desktop -- "/path/to/document.md"
```

## macOS 앱 번들 빌드

저장소 루트에서 실행합니다. 인자를 생략하면 현재 Mac의 CPU에 맞춰 빌드합니다.

```sh
bash installer/Build-MacApp.sh
# 또는 대상 지정
bash installer/Build-MacApp.sh osx-arm64
bash installer/Build-MacApp.sh osx-x64
```

결과는 `artifacts/macos/<대상>/DocShelf.app`에 생성됩니다. 번들에는 .NET 9 런타임이 포함됩니다. Mac에서 스크립트를 실행하면 로컬 테스트용으로 임시 서명합니다. 일반 사용자에게 배포하려면 Developer ID 서명과 Apple 공증 절차가 필요합니다.

## 1. 핵심 사용 흐름

1. 파일 선택, 드래그 앤 드롭 또는 운영체제의 `.md` 파일 연결로 문서를 엽니다. 프로젝트 폴더는 Workspace로 등록해 탐색합니다.
2. 좌측에서 폴더와 문서를 선택하고, 중앙에서 본문을 읽고, 우측 목차로 제목 사이를 이동합니다. 좌우 패널은 접을 수 있습니다.
3. 외부 프로그램이 열린 문서를 저장하면 본문과 목차가 갱신됩니다. 같은 제목이 남아 있으면 읽던 섹션을 복원합니다.

Markdown 원본과 이미지는 기존 경로에서 읽습니다. 설정과 Workspace 목록은 운영체제의 로컬 앱 데이터 디렉터리 아래 `DocShelf` 폴더에 JSON으로 저장합니다.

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
- HTML·PDF 내보내기를 지원합니다. PDF 페이지 번호는 Windows에서 지원합니다.

## 3. 기술 구성 계획

| 프로젝트 | 역할 |
| --- | --- |
| `DocShelf.Core` | .NET 9 클래스 라이브러리. Markdig 파싱, 문서 모델, 목차 생성 |
| `DocShelf.Desktop` | Avalonia와 NativeWebView. 창, 로컬 파일 접근, 문서 본문 표시, Workspace와 파일 변경 감지 |

`Desktop`이 `Core`를 참조합니다. Avalonia가 파일 선택과 탐색을 담당하고, NativeWebView의 WebView2(Windows)와 WKWebView(macOS)가 동일한 문서 HTML과 오프라인 자산을 사용합니다.

## 4. 개발 순서와 완료 기준

| 단계 | 구현 범위 | 완료 기준 |
| --- | --- | --- |
| 1. 문서 한 파일 열기 | Avalonia·NativeWebView 연결, Markdown 파싱, 본문·목차·표·코드·이미지·Mermaid | Windows와 macOS에서 샘플 파일을 직접 열고, 목차로 이동하며 각 요소의 렌더링을 확인합니다. |
| 2. Desktop 첫 배포 | 파일 열기와 드래그 앤 드롭, Workspace, 자동 갱신, 읽던 위치 복원, `.md` 연결 | Unity 프로젝트의 `Docs`를 열어 며칠간 사용합니다. 인터넷을 끈 상태에서 로컬 문서를 읽고, 연속 저장과 파일 교체 후에도 최신 내용이 표시되는지 확인합니다. |
| 3. 문서 관리와 배포 개선 | 멀티탭, 세션 복원, 최근 열람, 검색, 즐겨찾기, Windows 설치형·Portable ZIP, GitHub Actions 릴리스 자동화 | 설치한 PC에서 `.md`를 바로 열 수 있고, 배포 과정을 재현할 수 있습니다. |
| 4. 고급 열람 기능 | 원본·분할 보기, 문서 비교, HTML·PDF 내보내기, 테마 확장, KaTeX·Callout | 실제 문서의 열람과 공유 흐름에 맞춰 기능별로 검증합니다. |

## 5. 초기 범위 제외

- WYSIWYG 편집과 AI 기반 요약·재작성
- Linux 및 Android·iOS 앱
- 플러그인 시스템

소스는 공개 GitHub 저장소에서 관리합니다. Windows 앱은 GitHub Releases용 설치 프로그램과 Microsoft Store용 MSIX로 빌드할 수 있습니다. DocShelf는 [MIT 라이선스](LICENSE)로 배포합니다.

## Windows 설치 프로그램

Windows x64용 설치 파일에는 .NET 9 데스크톱 런타임이 포함됩니다. 설치 시 WebView2 Runtime이 없으면 Microsoft 부트스트래퍼로 설치하므로 이 경우 인터넷 연결이 필요합니다. 인터넷에 연결할 수 없는 PC에는 Microsoft의 [Evergreen Standalone Installer](https://developer.microsoft.com/microsoft-edge/webview2/#download-section)로 WebView2를 먼저 설치할 수 있습니다.

설치 후 탐색기에서 `.md` 또는 `.markdown` 파일을 우클릭하고 **연결 프로그램 → DocShelf**를 선택합니다. 더블 클릭으로 열려면 Windows의 연결 프로그램 대화 상자에서 DocShelf를 기본 앱으로 선택합니다. Windows의 **설정 → 앱 → 설치된 앱**에서 DocShelf를 제거할 수 있으며, 읽던 문서와 `%LocalAppData%\DocShelf`에 저장된 설정은 다시 설치할 때 사용할 수 있습니다.

### 설치 파일 빌드

[Inno Setup 7](https://jrsoftware.org/inno-setup/downloads)과 .NET 9 SDK를 설치한 Windows PC에서 저장소 루트의 PowerShell로 실행합니다. 기본 버전은 `Directory.Build.props`의 `Version`이며, 필요하면 `-Version`으로 지정할 수 있습니다.

```powershell
.\installer\Build-Installer.ps1 -IsccPath 'C:\Program Files\Inno Setup 7\ISCC.exe'
```

`ISCC.exe`가 `PATH`에 있으면 `-IsccPath`를 생략할 수 있습니다. 미리 받은 Microsoft WebView2 Evergreen Bootstrapper는 `-WebView2BootstrapperPath`로 지정합니다. 빌드 후 `artifacts\installer`에서 `DocShelf-<버전>-win-x64-setup.exe`와 `.exe.sha256`을 확인하고 두 파일을 같은 버전의 GitHub Release에 첨부합니다.

## Microsoft Store 패키지

.NET 9 SDK와 [Windows SDK](https://learn.microsoft.com/windows/apps/windows-sdk/downloads)가 설치된 Windows PC에서 빌드합니다.

```powershell
.\installer\Build-StorePackage.ps1
```

기본 경로에 Windows SDK가 없다면 `-MakeAppxPath`로 `MakeAppx.exe` 경로를 지정합니다. 빌드 결과는 `artifacts\store\DocShelf-1.0.0-win-x64.msix`입니다. 패키지에는 .NET 9 데스크톱 런타임이 포함되며, Windows 11에 기본 제공되는 WebView2 Runtime을 사용합니다. 패키지 버전은 `Directory.Build.props`의 앱 버전에 Store용 네 번째 자리 `0`을 붙인 값입니다.

Partner Center에서 DocShelf 제품의 **Packages**에 `.msix`를 업로드합니다. 패키지 ID는 `Team5DD.DocShelf`이고, 게시자 표시 이름은 `Team 5DD`입니다. Microsoft Store가 심사 후 배포용으로 서명합니다. [개인정보 처리방침](PRIVACY.md)의 공개 URL과 앱 설명, 스크린샷, 연령 등급 설문도 제출 정보에 등록합니다.

심사에서 `runFullTrust` 설명이 필요하면 다음 문구를 사용할 수 있습니다.

> DocShelf is a WPF desktop application that runs with the current user's permissions. It opens Markdown and text files selected by the user, watches files for changes, and exports documents to user-selected locations. It does not request administrator access.
