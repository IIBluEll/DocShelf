using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using System.Globalization;

namespace DocShelf.Desktop
{
    internal static class AppText
    {
        private static bool s_isKorean = UsesKoreanUi();
        private static ResourceDictionary? s_activeResources;

        public static string LanguageCode => s_isKorean ? "ko" : "en";

        public static bool Apply(APP_LANGUAGE language)
        {
            bool korean = language switch
            {
                APP_LANGUAGE.KOREAN => true,
                APP_LANGUAGE.ENGLISH => false,
                _ => UsesKoreanUi()
            };
            if (s_activeResources is not null && s_isKorean == korean)
            {
                return false;
            }

            s_isKorean = korean;
            var resources = new ResourceDictionary();
            foreach (var (key, text) in STRINGS)
            {
                resources.Add(key, korean ? text.Korean : text.English);
            }

            var dictionaries = Application.Current!.Resources.MergedDictionaries;
            if (s_activeResources is null)
            {
                dictionaries.Add(resources);
            }
            else
            {
                dictionaries[dictionaries.IndexOf(s_activeResources)] = resources;
            }
            s_activeResources = resources;
            return true;
        }

        public static string Get(string key)
        {
            var text = STRINGS[key];
            return s_isKorean ? text.Korean : text.English;
        }

        public static string Format(string key, params object?[] values)
        {
            return string.Format(CultureInfo.CurrentCulture, Get(key), values);
        }

        private static bool UsesKoreanUi()
        {
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko";
        }

        private static readonly IReadOnlyDictionary<string, (string Korean, string English)> STRINGS =
            new Dictionary<string, (string Korean, string English)>
            {
                ["UiExcludedFoldersTitle"] = ("Workspace 제외 폴더", "Workspace Excluded Folders"),
                ["UiExcludedFoldersDescription"] = ("제외할 폴더 이름을 한 줄에 하나씩 입력하세요. 모든 Workspace의 탐색과 검색에 적용됩니다.", "Enter one folder name per line. This applies to browsing and searching in every workspace."),
                ["UiCancel"] = ("취소", "Cancel"),
                ["UiApply"] = ("적용", "Apply"),
                ["UiRestoreDefaults"] = ("기본값 복원", "Restore Defaults"),
                ["UiExcludedFoldersList"] = ("제외할 폴더 이름 목록", "Excluded folder names"),
                ["UiRenameWorkspaceTitle"] = ("워크스페이스 이름 변경", "Rename Workspace"),
                ["UiDisplayName"] = ("표시 이름", "Display name"),
                ["UiWorkspaceDisplayName"] = ("워크스페이스 표시 이름", "Workspace display name"),
                ["UiWorkspaceDefaultNameHint"] = ("비워 두면 폴더 이름을 사용합니다.", "Leave blank to use the folder name."),
                ["UiSave"] = ("저장", "Save"),
                ["UiSettings"] = ("설정", "Settings"),
                ["UiSettingsCategories"] = ("설정 분류", "Settings categories"),
                ["UiGeneral"] = ("일반", "General"),
                ["UiGeneralDescription"] = ("앱을 시작할 때와 파일이 변경될 때의 동작을 설정합니다.", "Set what happens at startup and when documents change."),
                ["UiStartupView"] = ("시작 화면", "Startup screen"),
                ["UiStartupHome"] = ("홈 화면", "Home"),
                ["UiStartupLastDocument"] = ("마지막으로 보던 문서", "Last viewed document"),
                ["UiRestoreSession"] = ("이전에 열어 둔 탭 유지", "Keep previous tabs"),
                ["UiRestoreSessionHint"] = ("어떤 시작 화면을 선택하든 이전에 열어 둔 탭을 불러옵니다.", "Restore previously open tabs with either startup screen."),
                ["UiAutoRefresh"] = ("파일 변경 시 자동 갱신", "Refresh when files change"),
                ["UiAutoRefreshHint"] = ("외부에서 저장한 문서의 변경을 알리고, 읽고 있는 문서는 위치를 유지하며 갱신합니다.", "Show notifications for files saved outside DocShelf and reload the current document at your reading position."),
                ["UiDocumentUpdated"] = ("{0} 업데이트됨", "{0} updated"),
                ["UiDocumentsUpdated"] = ("{0} 외 {1}개 문서 업데이트됨", "{0} and {1} other file(s) updated"),
                ["UiUnreadDocumentUpdate"] = ("확인하지 않은 업데이트", "Unread document update"),
                ["UiDocumentHistory"] = ("변경 이력", "Change History"),
                ["UiHistoryAfter"] = ("변경 직후", "After this change"),
                ["UiHistoryCapturedAt"] = ("변경 확인 {0:G}", "Change detected {0:G}"),
                ["UiHistoryRecovered"] = ("문서를 다시 열거나 새로고침할 때 확인됨", "Detected on reopening or refreshing"),
                ["UiHistoryRecoveredShort"] = ("다시 읽을 때 확인", "Detected on read"),
                ["UiHistoryLoading"] = ("변경 이력을 읽는 중입니다.", "Loading change history."),
                ["UiHistoryEmpty"] = ("기록된 변경이 없습니다.", "No changes recorded."),
                ["UiHistoryReadError"] = ("변경 이력을 읽지 못했습니다.", "Could not read change history."),
                ["UiHistoryClear"] = ("이력 지우기…", "Clear history…"),
                ["UiHistoryClearQuestion"] = ("이 문서의 변경 이력을 지우시겠습니까?", "Clear the change history for this document?"),
                ["UiHistoryClearError"] = ("변경 이력을 지우지 못했습니다.", "Could not clear change history."),
                ["UiHistoryConfirmClear"] = ("이력 지우기", "Clear history"),
                ["UiPinDocumentRight"] = ("오른쪽에 고정", "Pin to the Right"),
                ["UiUnpinDocument"] = ("고정 해제", "Unpin"),
                ["UiPinNeedsOtherTab"] = ("나란히 읽으려면 문서 탭을 하나 더 여세요.", "Open a second document tab to read side by side."),
                ["UiPinnedPreviewError"] = ("고정한 문서를 읽지 못했습니다. {0}", "Could not read the pinned document. {0}"),
                ["UiReviewChangedSections"] = ("변경된 섹션 {0}개", "Changed sections ({0})"),
                ["UiReviewBackToDocument"] = ("문서로 돌아가기", "Back to document"),
                ["UiReviewPrevious"] = ("이전 버전", "Previous version"),
                ["UiReviewMissingPrevious"] = ("이전 버전에 없던 내용입니다.", "This content was absent from the previous version."),
                ["UiReviewMissingCurrent"] = ("이 버전에서 삭제된 내용입니다.", "This content was deleted in this version."),
                ["UiReviewAdded"] = ("추가", "Added"),
                ["UiReviewModified"] = ("수정", "Modified"),
                ["UiReviewDeleted"] = ("삭제", "Deleted"),
                ["UiReviewUntitledSection"] = ("제목 없는 본문", "Text without a heading"),
                ["UiReviewWholeDocument"] = ("문서 전체", "Full document"),
                ["UiAppearance"] = ("모양", "Appearance"),
                ["UiAppearanceDescription"] = ("앱의 테마와 강조색, 문서에 사용할 글꼴을 설정합니다.", "Choose the app theme, accent color, and document fonts."),
                ["UiTheme"] = ("테마", "Theme"),
                ["UiLight"] = ("라이트", "Light"),
                ["UiDark"] = ("다크", "Dark"),
                ["UiFollowSystem"] = ("시스템 설정 따름", "Use system setting"),
                ["UiAccentColor"] = ("강조색", "Accent color"),
                ["UiAccentColorHint"] = ("선택한 항목, 주요 버튼, 문서 링크에 적용합니다.", "Applies to selected items, primary buttons, and document links."),
                ["UiPurple"] = ("보라색", "Purple"),
                ["UiBlue"] = ("파란색", "Blue"),
                ["UiSkyBlue"] = ("하늘색", "Sky blue"),
                ["UiMint"] = ("민트색", "Mint"),
                ["UiOlive"] = ("올리브색", "Olive"),
                ["UiOrange"] = ("주황색", "Orange"),
                ["UiPink"] = ("분홍색", "Pink"),
                ["UiLilac"] = ("연보라색", "Lilac"),
                ["UiBodyFont"] = ("본문 글꼴", "Body font"),
                ["UiSystemFont"] = ("시스템 글꼴", "System font"),
                ["UiSansSerif"] = ("고딕", "Sans serif"),
                ["UiSerif"] = ("명조", "Serif"),
                ["UiFontSize"] = ("글자 크기", "Text size"),
                ["UiBodyFontSize"] = ("본문 글자 크기", "Document text size"),
                ["UiContentWidth"] = ("콘텐츠 너비", "Content width"),
                ["UiBodyMaxWidth"] = ("본문 최대 너비", "Maximum document width"),
                ["UiCodeFont"] = ("코드 글꼴", "Code font"),
                ["UiDocumentDisplay"] = ("문서 표시", "Display"),
                ["UiDocumentDisplayHint"] = ("문서 본문과 Markdown 코드 블록이 표시되는 방식을 설정합니다.", "Set how documents and Markdown code blocks are displayed."),
                ["UiDocumentStyle"] = ("문서 스타일", "Document style"),
                ["UiLineHeight"] = ("줄 간격", "Line spacing"),
                ["UiBodyLineHeight"] = ("본문 줄 간격", "Document line spacing"),
                ["UiCodeTheme"] = ("코드 블록 테마", "Code theme"),
                ["UiFollowDocument"] = ("문서 스타일 따름", "Match document style"),
                ["UiShowOutlineAutomatically"] = ("문서 개요 자동 표시", "Show the outline automatically"),
                ["UiShowCodeLineNumbers"] = ("코드 블록 줄 번호 표시", "Show line numbers in code blocks"),
                ["UiKeepHighlightOnExport"] = ("내보낼 때 코드 하이라이트 유지", "Keep syntax highlighting on export"),
                ["UiKeepHighlightDefaultHint"] = ("PDF·HTML 내보내기 창의 기본값에 적용합니다.", "Sets the default for PDF and HTML exports."),
                ["UiDocumentPreview"] = ("문서 미리보기", "Document preview"),
                ["UiDocumentPreviewHint"] = ("읽기 화면에 적용할 글자 크기와 줄 간격을 확인할 수 있습니다.", "Preview text size and line spacing for the reader."),
                ["UiWorkspaces"] = ("워크스페이스", "Workspaces"),
                ["UiManageWorkspacesHint"] = ("등록한 프로젝트 폴더를 관리합니다. 워크스페이스 목록의 변경은 즉시 저장됩니다.", "Manage project folders. Changes to this list are saved immediately."),
                ["UiAdd"] = ("추가", "Add"),
                ["UiRenameWorkspace"] = ("이름 변경…", "Rename…"),
                ["UiRemoveWorkspace"] = ("등록 해제", "Remove"),
                ["UiExcludedFoldersButton"] = ("제외 폴더…", "Excluded Folders…"),
                ["UiShowFoldersWithoutDocuments"] = ("문서가 없는 폴더도 표시", "Show folders without documents"),
                ["UiNoWorkspaces"] = ("등록된 워크스페이스가 없습니다.", "No workspaces added."),
                ["UiRegisteredWorkspaces"] = ("등록된 워크스페이스", "Registered workspaces"),
                ["UiShortcuts"] = ("단축키", "Shortcuts"),
                ["UiOpenFile"] = ("파일 열기", "Open File"),
                ["UiSearchWorkspaces"] = ("워크스페이스 검색", "Search workspaces"),
                ["UiFindDocument"] = ("현재 문서 검색", "Find in Document"),
                ["UiToggleWorkspaces"] = ("왼쪽 사이드바 접기·펼치기", "Toggle left sidebar"),
                ["UiCloseCurrentTab"] = ("현재 탭 닫기", "Close current tab"),
                ["UiNextTab"] = ("다음 탭", "Next tab"),
                ["UiPreviousTab"] = ("이전 탭", "Previous tab"),
                ["UiReopenTab"] = ("닫은 탭 다시 열기", "Reopen closed tab"),
                ["UiRefreshCurrentDocument"] = ("현재 문서 새로고침", "Reload current document"),
                ["UiAbout"] = ("정보", "About"),
                ["UiAboutTagline"] = ("DocShelf — 문서를 더 편리하게.", "DocShelf — Documents made easier."),
                ["UiAboutDescription"] = (
                    "DocShelf는 Markdown 문서를 보다 쉽고 편리하게 읽고 관리할 수 있도록 만들어진 데스크톱 애플리케이션입니다.\n\n"
                    + "흩어져 있는 문서를 워크스페이스 단위로 정리하고, 복잡한 Markdown 문법 대신 깔끔하고 직관적인 화면에서 문서의 내용에 집중할 수 있도록 설계되었습니다.\n\n"
                    + "모든 문서는 사용자의 로컬 환경에서 관리되며, 별도의 서버 연결이나 회원가입 없이 사용할 수 있습니다.\n\n"
                    + "DocShelf는 개발 과정에서 느꼈던 작은 불편함을 해결하기 위해 시작되었습니다. 그 과정에서 얻은 편리함을 더 많은 사람과 나누고자 MIT 라이선스 기반의 무료 오픈소스 소프트웨어로 공개합니다.\n\n"
                    + "더 편리한 문서 관리 경험을 제공하기 위해 지속적으로 개선해 나가겠습니다.\n\n"
                    + "DocShelf를 이용해 주셔서 감사합니다.",
                    "DocShelf is a desktop app that makes it easier to read and manage Markdown documents.\n\n"
                    + "Organize scattered documents into workspaces and focus on what they say with a clean, easy-to-use reader that renders Markdown for you.\n\n"
                    + "Your documents are managed locally. You can use DocShelf without connecting to a server or creating an account.\n\n"
                    + "DocShelf started as a way to solve a small frustration I ran into while developing software. I wanted to share what made my work easier, so I'm releasing it as free, open-source software under the MIT License.\n\n"
                    + "I'll continue improving DocShelf to make managing documents easier.\n\n"
                    + "Thank you for using DocShelf."),
                ["UiExportDocument"] = ("문서 내보내기", "Export Document"),
                ["UiClose"] = ("닫기", "Close"),
                ["UiExportDescription"] = ("내보낼 형식과 저장 위치를 선택하세요.", "Choose the export format and where to save the file."),
                ["UiExport"] = ("내보내기", "Export"),
                ["UiExportFormat"] = ("내보내기 형식", "Export format"),
                ["UiPdfFormatHint"] = ("인쇄 및 공유", "Print and share"),
                ["UiHtmlFormatHint"] = ("웹에서 열람", "View in a browser"),
                ["UiFileName"] = ("파일 이름", "File name"),
                ["UiSaveLocation"] = ("저장 위치", "Save to"),
                ["UiBrowse"] = ("찾아보기…", "Browse…"),
                ["UiKeepSyntaxHighlighting"] = ("코드 하이라이트 스타일 유지", "Keep syntax highlighting"),
                ["UiKeepSyntaxHighlightingHint"] = ("코드 블록의 구문 강조를 내보낸 파일에 적용합니다.", "Applies syntax highlighting to code blocks in the exported file."),
                ["UiPdfOptions"] = ("PDF 세부 설정", "PDF Options"),
                ["UiPaperSize"] = ("용지 크기", "Paper size"),
                ["UiPageOrientation"] = ("페이지 방향", "Orientation"),
                ["UiPortrait"] = ("세로", "Portrait"),
                ["UiLandscape"] = ("가로", "Landscape"),
                ["UiPageMargins"] = ("여백 (mm)", "Margins (mm)"),
                ["UiTop"] = ("위", "Top"),
                ["UiTopMargin"] = ("위쪽 여백 (mm)", "Top margin (mm)"),
                ["UiRight"] = ("오른쪽", "Right"),
                ["UiRightMargin"] = ("오른쪽 여백 (mm)", "Right margin (mm)"),
                ["UiBottom"] = ("아래", "Bottom"),
                ["UiBottomMargin"] = ("아래쪽 여백 (mm)", "Bottom margin (mm)"),
                ["UiLeft"] = ("왼쪽", "Left"),
                ["UiLeftMargin"] = ("왼쪽 여백 (mm)", "Left margin (mm)"),
                ["UiShowPageNumbers"] = ("페이지 번호 표시", "Show page numbers"),
                ["UiToggleChildItems"] = ("하위 항목 펼치기 또는 접기", "Expand or collapse child items"),
                ["UiCloseTab"] = ("탭 닫기", "Close Tab"),
                ["UiCloseOtherTabs"] = ("다른 탭 닫기", "Close Other Tabs"),
                ["UiMoveTabLeft"] = ("왼쪽으로 이동", "Move Left"),
                ["UiMoveTabRight"] = ("오른쪽으로 이동", "Move Right"),
                ["UiMinimize"] = ("최소화", "Minimize"),
                ["UiMaximize"] = ("최대화", "Maximize"),
                ["UiMoreMenu"] = ("추가 메뉴", "More options"),
                ["UiFileMenu"] = ("파일", "File"),
                ["UiOpenDocumentMenu"] = ("문서 열기…", "Open Document…"),
                ["UiAddWorkspaceMenu"] = ("워크스페이스 추가…", "Add Workspace…"),
                ["UiExportMenu"] = ("내보내기…", "Export…"),
                ["UiRevealDocument"] = ("폴더에서 열기", "Show in Folder"),
                ["UiViewMenu"] = ("보기", "View"),
                ["UiReloadDocument"] = ("문서 새로고침", "Reload Document"),
                ["UiCollapseWorkspaces"] = ("왼쪽 사이드바 접기", "Collapse left sidebar"),
                ["UiCollapseOutline"] = ("문서 개요 접기", "Collapse Outline"),
                ["UiToolsMenu"] = ("도구", "Tools"),
                ["UiToggleFavorite"] = ("현재 문서 즐겨찾기 추가·해제", "Toggle Document Favorite"),
                ["UiSettingsMenu"] = ("환경 설정…", "Settings…"),
                ["UiEmptyDocumentStatus"] = ("파일을 열거나 워크스페이스 폴더를 등록하세요.", "Open a file or add a workspace folder."),
                ["UiHome"] = ("홈", "Home"),
                ["UiQuickStart"] = ("시작 안내서", "Quick start (Korean)"),
                ["UiSearch"] = ("검색", "Search"),
                ["UiAddWorkspace"] = ("워크스페이스 추가", "Add Workspace"),
                ["UiFind"] = ("찾기", "Find"),
                ["UiWorkspaceQuery"] = ("워크스페이스 검색어", "Workspace search query"),
                ["UiWorkspaceSearchScope"] = ("검색 범위", "Search scope"),
                ["UiSearchFileNames"] = ("파일 이름", "File name"),
                ["UiSearchHeadings"] = ("섹션 제목", "Section heading"),
                ["UiSearchDocumentContents"] = ("문서 본문", "Document contents"),
                ["UiNoMatchingHeadings"] = ("일치하는 섹션 제목이 없습니다.", "No matching section headings."),
                ["UiHeadingSearchResultCount"] = ("섹션 {0}개", "Matching sections ({0})"),
                ["UiHeadingSearchLimit"] = ("처음 {0}개 섹션을 표시합니다.", "Showing the first {0} matching sections."),
                ["UiRefreshWorkspaceTree"] = ("워크스페이스 트리 새로고침", "Refresh Workspace Tree"),
                ["UiNoWorkspaceFolders"] = ("등록된 폴더가 없습니다.", "No folders added."),
                ["UiExcludedFoldersMenu"] = ("제외 폴더 설정…", "Excluded Folder Settings…"),
                ["UiStandaloneDocuments"] = ("독립 문서", "Standalone Documents"),
                ["UiNoStandaloneDocuments"] = ("독립 문서가 없습니다.", "No standalone documents."),
                ["UiRemoveStandalone"] = ("독립 문서 목록에서 제거", "Remove from standalone documents"),
                ["UiFavorites"] = ("즐겨찾기", "Favorites"),
                ["UiSectionFavorites"] = ("섹션 즐겨찾기", "Favorite sections"),
                ["UiNoSectionFavorites"] = ("목차에서 제목을 우클릭해 섹션을 추가하세요.", "Right-click a heading in the outline to add it."),
                ["UiSectionFavoritesLoadError"] = ("섹션 즐겨찾기를 불러올 수 없습니다.", "Could not load favorite sections."),
                ["UiAddSectionFavorite"] = ("섹션 즐겨찾기에 추가", "Add to favorite sections"),
                ["UiRemoveSectionFavorite"] = ("섹션 즐겨찾기에서 제거", "Remove from favorite sections"),
                ["UiSectionUnavailable"] = ("이 문서에서 ‘{0}’ 섹션을 찾을 수 없습니다.", "Could not find the section “{0}” in this document."),
                ["UiRemoveFavorite"] = ("즐겨찾기에서 제거", "Remove from favorites"),
                ["UiOpenDocument"] = ("문서 열기", "Open Document"),
                ["UiOpenDocumentInTab"] = ("탭에 문서 열기", "Open document in a new tab"),
                ["UiOpenTabs"] = ("열린 문서 탭", "Open document tabs"),
                ["UiAddFavorite"] = ("현재 문서를 즐겨찾기에 추가", "Add current document to favorites"),
                ["UiReadingMode"] = ("문서 열람 모드", "Reading mode"),
                ["UiReadMode"] = ("읽기", "Read"),
                ["UiSourceMode"] = ("원본", "Source"),
                ["UiEditDocument"] = ("편집", "Edit"),
                ["UiEditMarkdown"] = ("Markdown 편집", "Edit Markdown"),
                ["UiEditUnsaved"] = ("저장하지 않은 변경 사항", "Unsaved changes"),
                ["UiEditSaving"] = ("저장 중…", "Saving…"),
                ["UiEditDiscardPrompt"] = ("저장하지 않은 변경 사항이 있습니다. 저장하거나 변경을 버릴 수 있습니다.", "You have unsaved changes. Save or discard your edits."),
                ["UiEditContinue"] = ("계속 편집", "Keep editing"),
                ["UiEditDiscard"] = ("변경 버리기", "Discard changes"),
                ["UiEditSaveCopy"] = ("다른 이름으로 저장", "Save a copy"),
                ["UiEditCopyName"] = ("{0} 편집본.md", "{0} edited.md"),
                ["UiEditCopyPath"] = ("로컬 Markdown 파일 경로를 선택해 주세요.", "Choose a local Markdown file path."),
                ["UiEditCopyExists"] = ("이미 있는 파일입니다. 새 파일 이름을 선택해 주세요.", "That file already exists. Choose a new file name."),
                ["UiEditConflict"] = ("편집을 시작한 뒤 원본이 변경되었거나 이동했습니다. 편집 내용은 다른 이름으로 저장할 수 있습니다.", "The original changed or was moved after you started editing. You can save your edits as a copy."),
                ["UiEditReadOnly"] = ("원본 파일이 읽기 전용입니다.", "The original file is read-only."),
                ["UiEditUnsupportedEncoding"] = ("이 문서는 안전하게 편집할 수 없습니다. UTF-8, CP949 또는 BOM이 있는 UTF-16/32 파일을 사용해 주세요.", "This document cannot be edited safely. Use UTF-8, CP949, or UTF-16/32 with a byte order mark."),
                ["UiEditUnencodableText"] = ("원래 인코딩으로 저장할 수 없는 문자가 있습니다. 다른 이름으로 저장하면 UTF-8로 저장합니다.", "Some characters cannot be saved in the original encoding. Save a copy to keep them in UTF-8."),
                ["UiEditOpenError"] = ("편집할 문서를 열 수 없습니다. {0}", "Could not open the document for editing. {0}"),
                ["UiEditSaveError"] = ("편집 내용을 저장할 수 없습니다. {0}", "Could not save your edits. {0}"),
                ["UiHomeIntro"] = ("로컬 Markdown·텍스트 문서를 읽고 프로젝트별로 정리할 수 있습니다.", "Read local Markdown and text documents and organize them by project."),
                ["UiChooseDocumentHint"] = ("Markdown 또는 텍스트 파일을 선택합니다.", "Choose a Markdown or text file."),
                ["UiAddWorkspaceHint"] = ("프로젝트 폴더를 등록합니다.", "Add a project folder."),
                ["UiDropFileAction"] = ("문서 드래그 앤 드롭 또는 파일 선택", "Drop or choose a document"),
                ["UiDropFileHere"] = ("파일을 여기에 놓으세요", "Drop a file here"),
                ["UiClickToChoose"] = ("또는 클릭하여 선택", "or click to choose"),
                ["UiWorkspacesZero"] = ("워크스페이스 (0)", "Workspaces (0)"),
                ["UiRecentDocuments"] = ("최근 문서", "Recent Documents"),
                ["UiLoading"] = ("불러오는 중…", "Loading…"),
                ["UiDocumentOutline"] = ("문서 개요", "Document Outline"),
                ["UiNoHeadings"] = ("표시할 제목이 없습니다.", "No headings to display."),
                ["UiExpandOutline"] = ("문서 개요 펼치기", "Expand Outline"),
                ["UiCheckFolderName"] = ("폴더 이름을 확인하세요. {0}", "Check the folder name: {0}"),
                ["UiPreviewClosedDuringExport"] = ("문서 미리보기가 종료되어 내보내기를 완료할 수 없습니다.", "The document preview closed before export completed."),
                ["UiPdfGenerationFailed"] = ("PDF 파일을 생성하지 못했습니다.", "Could not generate the PDF."),
                ["UiDocumentNotReadyToExport"] = ("현재 문서를 내보낼 준비가 되지 않았습니다.", "The current document is not ready to export."),
                ["UiStartExportFailed"] = ("문서 내보내기를 시작할 수 없습니다.", "Could not start the export."),
                ["UiCreateExportBodyFailed"] = ("내보낼 문서 본문을 만들 수 없습니다.", "Could not prepare the document for export."),
                ["UiTextSource"] = ("텍스트 원본", "Text source"),
                ["UiMarkdownSource"] = ("Markdown 원본", "Markdown source"),
                ["UiOutsideAllowedDocumentPath"] = ("허용된 문서 경로 밖의 파일입니다.", "The file is outside the allowed document folder."),
                ["UiFolderLinksUnsupported"] = ("폴더 연결을 통한 문서 접근은 지원하지 않습니다.", "Documents cannot be opened through folder links."),
                ["UiActualFileLocationUnknown"] = ("열린 파일의 실제 위치를 확인할 수 없습니다.", "Could not resolve the actual location of the open file."),
                ["UiOpenedFileOutsideAllowedPath"] = ("열린 파일의 실제 위치가 허용 범위를 벗어납니다.", "The open file resolves to a location outside the allowed folder."),
                ["UiLastOpened"] = ("{0}\n마지막 열람 {1:g}", "{0}\nLast opened {1:g}"),
                ["UiInvalidExportImagePath"] = ("내보내기 이미지 경로를 확인할 수 없습니다.", "Could not resolve an image path for export."),
                ["UiLoadSettingsLog"] = ("DocShelf 환경 설정을 읽을 수 없습니다. {0}", "DocShelf could not load settings. {0}"),
                ["UiSaveSettingsError"] = ("설정을 저장할 수 없습니다. {0}", "Could not save settings. {0}"),
                ["UiApplyDocumentStyleError"] = ("본문 스타일을 표시할 수 없습니다.", "Could not apply the document style."),
                ["UiCodeCopied"] = ("코드를 복사했습니다.", "Code copied."),
                ["UiClipboardUnavailable"] = ("클립보드를 사용할 수 없습니다.", "The clipboard is unavailable."),
                ["UiWatchingDocument"] = ("파일 변경 감지 활성화", "Watching for file changes"),
                ["UiCannotWatchDocument"] = ("파일 변경을 감지할 수 없습니다.", "Could not watch this file for changes."),
                ["UiAutoRefreshOff"] = ("자동 갱신 꺼짐", "Automatic refresh off"),
                ["UiRevealDocumentError"] = ("탐색기에서 문서를 표시할 수 없습니다.", "Could not show the document in File Explorer."),
                ["UiRestoreWindow"] = ("이전 크기로 복원", "Restore window"),
                ["UiPageNumbersUnavailable"] = ("페이지 번호 표시 (Windows에서 지원)", "Page numbers are available on Windows"),
                ["UiChooseSaveFolder"] = ("저장 위치 선택", "Choose a save location"),
                ["UiInvalidFileName"] = ("올바른 파일 이름을 입력하세요.", "Enter a valid file name."),
                ["UiSelectExistingSaveFolder"] = ("존재하는 저장 폴더를 선택하세요.", "Choose an existing folder."),
                ["UiCheckSavePath"] = ("저장 경로나 파일 이름을 확인하세요.", "Check the save location and file name."),
                ["UiSameNamedFolder"] = ("같은 이름의 폴더가 있습니다. 파일 이름을 바꿔 주세요.", "A folder with that name already exists. Choose a different file name."),
                ["UiOverwritePrompt"] = ("'{0}' 파일을 덮어쓸까요?", "Replace the existing file '{0}'?"),
                ["UiOverwriteTitle"] = ("파일 덮어쓰기", "Replace File"),
                ["UiInvalidMargin"] = ("여백은 0 이상의 숫자로 입력하세요.", "Enter a number of zero or greater for each margin."),
                ["UiMarginsTooLarge"] = ("선택한 용지에 본문이 들어갈 수 있도록 여백을 줄이세요.", "Reduce the margins so the document fits on the selected paper."),
                ["UiPageNumberMargin"] = ("페이지 번호를 표시하려면 아래쪽 여백이 8mm 이상이어야 합니다.", "Use a bottom margin of at least 8 mm for page numbers."),
                ["UiVersion"] = ("버전 {0}", "Version {0}"),
                ["UiSelectSupportedDocument"] = ("Markdown 또는 텍스트 파일(.md, .markdown, .txt)을 선택하세요.", "Choose a Markdown or text file (.md, .markdown, .txt)."),
                ["UiChooseSupportedDocument"] = ("Markdown 또는 텍스트 파일(.md, .markdown, .txt)을 지정해 주세요.", "Specify a Markdown or text file (.md, .markdown, .txt)."),
                ["UiClosedDocumentMissing"] = ("닫은 문서를 찾을 수 없습니다. {0}", "Could not find the closed document. {0}"),
                ["UiReadSessionError"] = ("이전 문서 세션을 읽을 수 없습니다.", "Could not read the previous document session."),
                ["UiSaveSessionLog"] = ("DocShelf 문서 세션을 저장할 수 없습니다. {0}", "DocShelf could not save the document session. {0}"),
                ["UiDocument"] = ("문서", "Document"),
                ["UiCreatingExport"] = ("{0} 파일을 만드는 중…", "Creating {0} file…"),
                ["UiSavedExport"] = ("{0} 파일을 저장했습니다. {1}{2}", "Saved the {0} file. {1}{2}"),
                ["UiExportCanceledByChange"] = ("문서 또는 워크스페이스가 변경되어 내보내기를 중단했습니다. 다시 시도하세요.", "The document or workspace changed before export finished. Try again."),
                ["UiExportFailed"] = ("{0} 파일을 내보낼 수 없습니다. {1}", "Could not export the {0} file. {1}"),
                ["UiDeleteTemporaryPdfLog"] = ("DocShelf PDF 임시 파일을 삭제할 수 없습니다. {0}", "DocShelf could not delete a temporary PDF. {0}"),
                ["UiExportMissingImages"] = ("읽을 수 없는 이미지 {0}개", "Images unavailable: {0}"),
                ["UiExportFailedDiagrams"] = ("렌더링 실패로 원본을 포함한 Mermaid {0}개", "Mermaid diagrams included as source: {0}"),
                ["UiWorkspaceCountUnavailable"] = ("문서 수 확인 불가 · {0}", "Document count unavailable · {0}"),
                ["UiWorkspaceKnownCount"] = ("확인된 문서 {0:N0}개 · {1}", "Documents found: {0:N0} · {1}"),
                ["UiWorkspaceDocumentCount"] = ("문서 {0:N0}개 · {1}", "Documents: {0:N0} · {1}"),
                ["UiWorkspacesTotal"] = ("워크스페이스 ({0:N0})", "Workspaces ({0:N0})"),
                ["UiStandaloneLoadError"] = ("독립 문서 목록을 불러올 수 없습니다.", "Could not load standalone documents."),
                ["UiJustNow"] = ("방금 전", "Just now"),
                ["UiMinutesAgo"] = ("{0}분 전", "{0} min ago"),
                ["UiHoursAgo"] = ("{0}시간 전", "{0} hr ago"),
                ["UiLoadDocumentListLog"] = ("DocShelf 문서 목록을 불러올 수 없습니다. {0}", "DocShelf could not load the document list. {0}"),
                ["UiNoRecentDocuments"] = ("최근에 열람한 문서가 없습니다.", "No recently opened documents."),
                ["UiRecentDocumentsLoadError"] = ("최근 열람 목록을 불러올 수 없습니다.", "Could not load recent documents."),
                ["UiNoFavorites"] = ("즐겨찾기에 추가한 문서가 없습니다.", "No favorite documents."),
                ["UiFavoritesLoadError"] = ("즐겨찾기 목록을 불러올 수 없습니다.", "Could not load favorites."),
                ["UiRemoveCurrentFavorite"] = ("현재 문서를 즐겨찾기에서 제거", "Remove the current document from favorites"),
                ["UiDocumentUnavailable"] = ("문서가 이동·삭제되었거나 접근할 수 없습니다. {0}", "The document was moved, deleted, or is inaccessible. {0}"),
                ["UiDocumentEncodingError"] = ("문서의 인코딩을 읽을 수 없습니다. UTF-8, CP949 또는 BOM이 있는 UTF-16/32 파일을 사용해 주세요.", "Could not read the document encoding. Use UTF-8, CP949, or UTF-16/32 with a byte order mark."),
                ["UiWorkspaceSearchLine"] = ("{0}행", "Line {0}"),
                ["UiRecentList"] = ("최근 열람", "Recent documents"),
                ["UiSaveDocumentListError"] = ("{0} 목록을 저장할 수 없습니다. {1}", "Could not save this list: {0}. {1}"),
                ["UiSaveDocumentListLog"] = ("DocShelf {0} 목록을 저장할 수 없습니다. {1}", "DocShelf could not save this list: {0}. {1}"),
                ["UiExpandWorkspaces"] = ("왼쪽 사이드바 펼치기", "Expand left sidebar"),
                ["UiAddWorkspaceFirst"] = ("먼저 Workspace를 등록하세요.", "Add a workspace first."),
                ["UiEnterWorkspaceQuery"] = ("Workspace 검색어를 입력하세요.", "Enter a workspace search query."),
                ["UiSearching"] = ("검색 중…", "Searching…"),
                ["UiNoMatchingFiles"] = ("일치하는 파일이 없습니다.", "No matching files."),
                ["UiSearchLimit"] = ("최대 {0}개까지 표시합니다.", "Showing up to {0} results."),
                ["UiSearchResultCount"] = ("{0}개 파일", "Files found ({0})"),
                ["UiSearchSkipped"] = ("{0} 일부 폴더 또는 파일을 읽을 수 없었습니다.", "{0} Some folders or files could not be read."),
                ["UiLoadWorkspacesError"] = ("Workspace 목록을 읽을 수 없습니다. {0}", "Could not read the workspace list. {0}"),
                ["UiOneDocumentPath"] = ("열 문서의 파일 경로를 한 개만 지정해 주세요.", "Specify one document path."),
                ["UiFileUnavailable"] = ("파일을 찾을 수 없거나 접근할 수 없습니다. {0}", "The file was not found or is inaccessible. {0}"),
                ["UiChooseWorkspaceFolder"] = ("Workspace 폴더 선택", "Choose a Workspace Folder"),
                ["UiSaveWorkspacesError"] = ("Workspace 목록을 저장할 수 없습니다. {0}", "Could not save the workspace list. {0}"),
                ["UiExclusionsLoadError"] = ("제외 폴더 설정을 읽을 수 없어 기본값을 적용했습니다.", "Could not read the excluded folders. Default exclusions were applied."),
                ["UiSaveExclusionsError"] = ("제외 폴더 설정을 저장할 수 없습니다. {0}", "Could not save the excluded folders. {0}"),
                ["UiWorkspaceFoldersSkipped"] = ("일부 폴더를 읽을 수 없습니다.", "Some folders could not be read."),
                ["UiScanningDocuments"] = ("문서를 확인하는 중…", "Scanning for documents…"),
                ["UiExpandToSeeDocuments"] = ("폴더를 펼쳐 문서를 확인하세요.", "Expand the folder to see its documents."),
                ["UiNoSupportedDocuments"] = ("표시할 Markdown 또는 TXT 문서가 없습니다.", "No Markdown or text documents to display."),
                ["UiDocumentFileFilter"] = ("지원하는 문서 (*.md;*.markdown;*.txt)|*.md;*.markdown;*.txt", "Supported documents (*.md;*.markdown;*.txt)|*.md;*.markdown;*.txt"),
                ["UiReadingFile"] = ("{0} · 읽는 중…", "{0} · Loading…"),
                ["UiDocumentLostManualReload"] = ("파일이 사라졌습니다. 경로가 복구되면 문서 새로고침을 누르세요.", "The file disappeared. Reload the document after restoring it."),
                ["UiDocumentLostAutoReload"] = ("파일이 사라졌습니다. 파일이 다시 생기면 갱신합니다.", "The file disappeared. It will reload when it is available again."),
                ["UiOpenFindError"] = ("본문 검색창을 열 수 없습니다.", "Could not open the document search bar."),
                ["UiPreviewError"] = ("{0} · 문서 미리보기를 표시할 수 없습니다.", "{0} · Could not show the document preview."),
                ["UiOpenBrowserError"] = ("브라우저를 열 수 없습니다. {0}", "Could not open the browser. {0}"),
                ["UiJumpToHeadingError"] = ("목차로 이동하지 못했습니다.", "Could not jump to the heading."),
                ["UiSupportNav"] = ("후원", "Support"),
                ["UiSupportTitle"] = ("DocShelf 후원", "Support DocShelf"),
                ["UiSupportMessage"] = ("안녕하세요, DocShelf 개발자입니다!\n\n제가 느꼈던 불편함을 해결하고, 그 편리함을 여러분과도 나누고 싶어 DocShelf를 만들었습니다.\n\nDocShelf가 도움이 되셨다면 커피 한 잔으로 응원해 주세요. 여러분의 응원을 원동력 삼아 더욱 편리하고 좋은 프로그램으로 발전시켜 나가겠습니다.\n\n감사합니다!", "Hi, I'm the developer of DocShelf!\n\nI built DocShelf to solve a problem I'd run into and to share a more convenient way to read documents with others.\n\nIf DocShelf has helped you, please consider supporting it with a cup of coffee. Your support motivates me to keep improving DocShelf and making it easier to use.\n\nThank you!"),
                ["UiSupportLink"] = ("브라우저에서 후원 페이지 열기", "Open the support page in your browser"),
                ["UiSupportError"] = ("브라우저에서 후원 페이지를 열 수 없습니다.", "The support page couldn't be opened in your browser."),
                ["UiLanguage"] = ("언어", "Language"),
                ["UiWindowsDisplayLanguage"] = ("Windows 표시 언어 따름", "Follow Windows display language"),
                ["UiLanguageHint"] = ("저장하면 앱의 표시 언어가 바뀝니다.", "Save to change the app's display language."),
                ["UiKorean"] = ("한국어", "한국어"),
                ["UiEnglish"] = ("English", "English"),
                ["UiWebMermaidUnavailable"] = ("Mermaid 라이브러리를 불러올 수 없습니다.", "Could not load Mermaid."),
                ["UiWebMermaidDiagram"] = ("Mermaid 다이어그램", "Mermaid diagram"),
                ["UiWebDiagramUnavailable"] = ("다이어그램을 표시할 수 없습니다.", "Could not display the diagram."),
                ["UiWebMermaidError"] = ("Mermaid 렌더링 오류", "Mermaid rendering error"),
                ["UiWebCode"] = ("코드", "Code"),
                ["UiWebCopyCode"] = ("코드 복사", "Copy code"),
                ["UiWebCopy"] = ("복사", "Copy"),
                ["UiWebImageUnavailable"] = ("이미지를 표시할 수 없습니다.", "Could not display the image."),
                ["UiWebExportPreparationError"] = ("문서 내보내기 준비에 실패했습니다.", "Could not prepare the document for export."),
            };
    }
}
