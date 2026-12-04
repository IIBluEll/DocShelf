DocShelf는 Windows와 macOS를 대상으로 프로젝트의 Markdown 문서를 읽는 로컬 앱입니다. 기존 파일을 그대로 열고, Codex나 다른 프로그램이 문서를 수정하면 읽던 위치에서 최신 내용을 확인할 수 있도록 합니다.

Avalonia와 NativeWebView를 사용합니다. Windows에서는 WebView2, macOS에서는 WKWebView가 본문을 표시합니다.

## 배포 및 파일 열기

| 플랫폼 | 패키지 빌드 | Markdown 파일 열기 |
| --- | --- | --- |
| Windows | PowerShell에서 `installer/Build-Installer.ps1`로 설치 프로그램을, `installer/Build-StorePackage.ps1`로 Store 제출용 MSIX를 만듭니다. | 설치 후 탐색기에서 `.md` 또는 `.markdown` 파일의 **연결 프로그램 → DocShelf**를 선택합니다. |
| macOS | Mac에서 `bash installer/Build-MacApp.sh`로 앱 번들을 만듭니다. 다른 사용자에게 배포하려면 Developer ID 서명과 Apple 공증이 필요합니다. | Finder에서 `.md` 또는 `.markdown` 파일의 **다음으로 열기 → DocShelf**를 선택합니다. |

두 플랫폼에서 PDF로 내보낼 수 있으며, PDF 페이지 번호 옵션은 Windows에서 지원합니다.

### Microsoft Store 제출 설명

> DocShelf is an Avalonia desktop application that runs with the current user's permissions. It reads user-selected Markdown and text files, watches local documents for changes, and exports documents to user-selected locations. It does not request administrator access.
