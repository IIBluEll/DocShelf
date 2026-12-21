# DocShelf 개인정보 처리방침

DocShelf는 사용자가 선택한 Markdown 및 텍스트 파일과 문서에 연결된 로컬 이미지를 표시합니다. 앱은 문서 내용을 개발자 서버로 전송하지 않으며, 계정 생성 없이 사용할 수 있습니다.

## PC에 저장하는 정보

DocShelf는 작업공간과 제외 폴더, 최근 열람 및 즐겨찾기 문서의 경로, 열려 있던 탭과 읽던 위치, 앱 설정을 현재 Windows 사용자의 로컬 앱 데이터에 저장합니다. 이 정보는 앱을 다시 열었을 때 이전 작업을 이어가는 데 사용합니다. 문서 내보내기 파일은 사용자가 고른 위치에 저장합니다.

즐겨찾기에 추가한 섹션의 문서 경로, 제목, 이동에 사용하는 제목 식별자도 로컬 앱 데이터에 저장합니다.

DocShelf는 등록한 Markdown 문서의 변경 이력을 위해 원문 사본과 변경을 확인한 시각을 로컬 앱 데이터의 `review-baselines` 폴더에 저장합니다. 문서당 최근 변경 20건과 가장 오래된 변경을 비교하는 데 필요한 직전 버전을 보관합니다. **변경 이력 → 이력 지우기**를 선택하면 해당 문서의 과거 사본을 지우고 현재 내용을 새 기준으로 저장합니다. 폴더를 삭제하면 저장된 사본을 모두 제거할 수 있습니다.

즐겨찾기와 작업공간은 앱에서 삭제할 수 있습니다. 앱에 남아 있는 설정과 기록은 Windows 사용자 프로필의 DocShelf 앱 데이터를 삭제해 제거할 수 있습니다. 원본 문서와 내보낸 파일은 사용자가 저장한 위치에서 관리합니다.

## 외부 서비스

DocShelf는 문서 표시를 위해 Microsoft Edge WebView2를 사용합니다. 문서의 외부 링크나 후원 버튼을 누르면 기본 브라우저에서 해당 사이트가 열립니다. 해당 사이트에는 각 운영자의 개인정보 처리방침이 적용됩니다. 후원 결제 정보는 DocShelf가 처리하지 않습니다.

개인정보 관련 문의는 [DocShelf GitHub Issues](https://github.com/IIBluEll/DocShelf/issues)로 남겨주세요. 공개 이슈에 문서 내용이나 개인정보를 첨부하지 마세요.

# DocShelf Privacy Policy

DocShelf displays Markdown and text files you select and local images referenced by those documents. DocShelf does not send your document contents to a developer server. You can use the app without an account.

## Information stored on your PC

DocShelf stores workspace and excluded-folder paths, paths for recently opened and favorite documents, open tabs and reading positions, and app settings in the current Windows user's local app data. This lets you resume your work when you reopen the app. Exported documents are saved in the location you choose.

DocShelf also stores the file path, heading, and heading identifier of sections added to favorites in local app data.

DocShelf stores text snapshots and the times it detected changes for registered Markdown documents in the local app data `review-baselines` folder. It keeps the 20 latest changes per document and the version needed to compare the oldest retained change. **Change History → Clear history** removes older snapshots for that document and keeps its current text as the new baseline. Deleting the folder removes all saved snapshots.

You can remove favorites and workspaces from the app. To remove saved settings and history, delete DocShelf's app data from your Windows user profile. Your original documents and exports remain in the locations you chose.

## External services

DocShelf uses Microsoft Edge WebView2 to display documents. Selecting an external document link or the donation button opens the website in your default browser. Those websites have their own privacy policies. DocShelf does not process donation payment information.

For privacy questions, contact us through [DocShelf GitHub Issues](https://github.com/IIBluEll/DocShelf/issues). Please keep document contents and personal information out of public issues.
