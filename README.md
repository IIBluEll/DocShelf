# DocShelf

[English](#english)

DocShelf는 Windows와 macOS에서 Markdown과 TXT 문서를 읽고 관리하는 로컬 앱입니다. 프로젝트마다 흩어진 기획서, 기술 문서, README를 폴더 단위로 모아 읽을 수 있습니다.

Codex나 에디터에서 계속 수정하는 문서를 옆에 열어 두고 검토하거나, 읽는 도중 발견한 오타를 바로 고칠 때 사용할 수 있습니다. 파일은 원래 위치에서 열며, 문서는 계정 없이 로컬에서 처리합니다.

## 핵심 기능과 사용법

### 파일과 프로젝트 폴더 열기

- 문서 하나를 보려면 **파일 열기**를 누르거나 파일을 홈 화면에 끌어 놓습니다. `.md`, `.markdown`, `.txt`를 열 수 있습니다.
- 관련 문서를 함께 보려면 **워크스페이스 추가**에서 프로젝트 폴더를 선택하고 표시 이름을 확인한 뒤 **추가**를 누릅니다. 등록한 폴더를 왼쪽 트리에서 펼쳐 문서를 엽니다.

![파일 열기, 워크스페이스 추가, 파일 끌어 놓기 버튼이 있는 홈](src/DocShelf.Desktop/Guide/images/home.png)

### 문서 찾기와 읽기

- 왼쪽 **검색** 또는 `Ctrl+K`에서 **파일 이름**, **섹션 제목**, **문서 본문** 중 검색 범위를 고릅니다. 섹션 제목 검색 결과를 선택하면 해당 위치로 이동합니다.
- **읽기**에서는 Markdown의 표, 코드 블록, Mermaid 다이어그램을 볼 수 있고, **원본**에서는 Markdown 문법이 포함된 텍스트를 확인할 수 있습니다.
- 오른쪽 **문서 개요**에서 제목을 눌러 해당 위치로 이동합니다. 열어 둔 문서는 상단 탭에서 전환하고, 자주 보는 문서는 별표를 눌러 즐겨찾기에 추가합니다.
- 자주 보는 섹션은 오른쪽 **문서 개요**에서 제목을 우클릭해 **섹션 즐겨찾기에 추가**를 선택합니다. 왼쪽 **즐겨찾기**에서 해당 섹션을 다시 열 수 있습니다.
- 두 문서를 함께 읽으려면 참조 문서의 탭을 우클릭해 **오른쪽에 고정**을 선택합니다.

![읽기·원본 전환과 오른쪽 문서 개요](src/DocShelf.Desktop/Guide/images/reader.png)

### 자동 갱신과 변경 이력

**파일 변경 시 자동 갱신**이 켜져 있으면 Codex나 다른 에디터에서 파일을 저장했을 때 읽던 위치를 유지하며 화면이 갱신됩니다.

1. Markdown 문서 상단의 **변경 이력**을 누릅니다.
2. 오른쪽 목록에서 기록과 바뀐 제목을 선택해 해당 변경의 직전과 직후를 나란히 확인합니다.
3. **문서로 돌아가기**를 눌러 읽기를 이어갑니다.

### Markdown 편집하기

1. 문서 상단의 **편집**을 누릅니다.
2. Markdown 원문을 고친 뒤 **저장**을 누르면 읽기 화면에 수정 내용이 반영됩니다.
3. 편집 중 다른 프로그램에서 원본을 바꿨다면 **다른 이름으로 저장**으로 편집 내용을 별도 파일에 저장할 수 있습니다.

![Markdown 원문과 저장 버튼이 있는 편집 창](src/DocShelf.Desktop/Guide/images/edit.png)

### HTML·PDF로 내보내기

1. 문서 상단의 **내보내기**를 누릅니다.
2. 브라우저에서 열 문서는 **HTML**, 인쇄하거나 공유할 문서는 **PDF**를 선택합니다.
3. **파일 이름**과 **저장 위치**를 지정하고 **내보내기**를 누릅니다.

![PDF와 HTML 형식, 파일 이름, 저장 위치를 선택하는 내보내기 창](src/DocShelf.Desktop/Guide/images/export.png)

### 시작 화면과 폴더 표시 설정

- **설정 → 일반 → 시작 화면**에서 **홈 화면** 또는 **마지막으로 보던 문서**를 고릅니다. 기본값은 홈 화면입니다.
- **설정 → 워크스페이스**에서 **문서가 없는 폴더도 표시**를 켜면 Markdown이나 TXT가 없는 폴더도 트리에 나타납니다. 탐색과 검색에서 제외할 폴더는 **제외 폴더**에서 지정합니다.

![일반 설정의 시작 화면과 파일 변경 자동 갱신 옵션](src/DocShelf.Desktop/Guide/images/settings.png)

![워크스페이스의 폴더 표시 옵션과 제외 폴더 버튼](src/DocShelf.Desktop/Guide/images/workspaces.png)

첫 실행에는 사용 설명서가 열립니다. 다음에 도움말이 필요하면 왼쪽 아래 **사용 설명서**를 누르세요. [사용 설명서 목차](src/DocShelf.Desktop/Guide/Quick-Start.md)

## 라이선스

DocShelf는 MIT 라이선스로 배포되며 사용, 수정, 재배포할 수 있습니다. 소프트웨어의 사본이나 상당 부분에는 저작권 고지와 라이선스 내용을 포함해야 합니다. [라이선스 전문](LICENSE)

Copyright (c) 2026 HyunminLee

## 후원

DocShelf가 문서를 읽고 검토하는 데 도움이 되었다면 Buy Me a Coffee에서 개발을 후원할 수 있습니다. [DocShelf 후원하기](https://buymeacoffee.com/hmlee4135)

---

## English

DocShelf is a local app for reading and managing Markdown and plain text files on Windows and macOS. Browse design documents, technical documentation, and README files by project folder.

Keep a document open in DocShelf while Codex or another editor updates it, or fix a typo as you read. DocShelf opens files in place and processes them locally without requiring an account.

### Features and usage

The screenshots show the Korean interface. The instructions use the English labels in the app.

#### Open files and project folders

- To open a single document, choose **Open File** or drag the file onto the Home screen. DocShelf supports `.md`, `.markdown`, and `.txt`.
- To browse related documents together, choose **Add Workspace**, select a project folder, confirm its display name, and click **Add**. Expand the folder in the left sidebar to open its documents.

![Home screen with controls to open files, add a workspace, or drop a file](src/DocShelf.Desktop/Guide/images/home.png)

#### Find and read documents

- Open **Search** in the left sidebar or press `Ctrl+K` and choose **File name**, **Section heading**, or **Document contents**. Selecting a section heading result goes directly to that section.
- Use **Read** to view Markdown tables, code blocks, and Mermaid diagrams. Use **Source** to see the original Markdown syntax.
- Select a heading in **Document Outline** on the right to jump to it. Switch between open documents using the tabs at the top, or click the star to add a document to your favorites.
- To save a specific section, right-click a heading in **Document Outline** and choose **Add to favorite sections**. Open it again from **Favorites** in the left sidebar.
- To read two documents together, right-click the reference document's tab and choose **Pin to the Right**.

![Read and Source controls and the Document Outline on the right](src/DocShelf.Desktop/Guide/images/reader.png)

#### Refresh and view change history

With **Refresh when files change** enabled, DocShelf reloads a document when Codex or another editor saves it and keeps your reading position.

1. Click **Change History** at the top of a Markdown document.
2. Select a change and a section on the right to compare its text immediately before and after that change.
3. Click **Back to document** to resume reading.

#### Edit Markdown

1. Click **Edit** at the top of the document.
2. Edit the Markdown source and click **Save**. The reading view updates with your changes.
3. If another program changes the original while you are editing, use **Save a copy** to keep your edits in a separate file.

![Markdown editor with source text and a Save button](src/DocShelf.Desktop/Guide/images/edit.png)

#### Export to HTML or PDF

1. Click **Export** at the top of the document.
2. Choose **HTML** to open the document in a browser or **PDF** to print or share it.
3. Set **File name** and **Save to**, then click **Export**.

![Export dialog with format, file name, and destination options](src/DocShelf.Desktop/Guide/images/export.png)

#### Set the startup screen and folder visibility

- Under **Settings → General → Startup screen**, choose **Home** or **Last viewed document**. Home is the default.
- Under **Settings → Workspaces**, enable **Show folders without documents** to display folders that contain no Markdown or TXT files. Use **Excluded Folders…** to omit folders from browsing and search.

![General settings for the startup screen and automatic refresh](src/DocShelf.Desktop/Guide/images/settings.png)

![Workspace settings for folder visibility and excluded folders](src/DocShelf.Desktop/Guide/images/workspaces.png)

The User Guide opens on first launch. To reopen it, choose **User Guide** at the bottom of the sidebar. [Browse the guide in English](src/DocShelf.Desktop/Guide/Quick-Start.md#english)

### License

DocShelf is available under the MIT License. You may use, modify, and redistribute it. Include the copyright and license notices in all copies or substantial portions of the software. [Read the full license](LICENSE)

Copyright (c) 2026 HyunminLee

### Support

If DocShelf helps you read and review documents, you can support its development through Buy Me a Coffee. [Support DocShelf](https://buymeacoffee.com/hmlee4135)
