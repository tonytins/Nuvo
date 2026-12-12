namespace Nuvo.Gui;

/// <summary>
/// The keys of Nuvo's words in <c>uitext/english.dir/_100_nuvo.cst</c>, in the table's order. Every key here
/// is in the table, which a test checks.
/// </summary>
public static class TextKeys
{
    // The window's title
    public const string AppName = "app name";
    public const string TitlePage = "title page";
    public const string TitlePageEdited = "title page edited";
    public const string PageUntitled = "page untitled";
    public const string PageUntitledNumbered = "page untitled numbered";

    // The title bar
    public const string BarMenuTip = "bar menu tip";
    public const string WindowClose = "window close";
    public const string WindowMinimize = "window minimize";
    public const string WindowMaximize = "window maximize";
    public const string WindowRestore = "window restore";

    // The views, in the title bar and the View menu
    public const string ViewDesign = "view design";
    public const string ViewDesignTip = "view design tip";
    public const string ViewCode = "view code";
    public const string ViewCodeTip = "view code tip";
    public const string ViewSplit = "view split";
    public const string ViewSplitTip = "view split tip";

    // The menus
    public const string MenuFile = "menu file";
    public const string MenuEdit = "menu edit";
    public const string MenuView = "menu view";
    public const string MenuFormat = "menu format";
    public const string ItemNewPage = "item new page";
    public const string ItemOpen = "item open";
    public const string ItemOpenRecent = "item open recent";
    public const string ItemClearRecent = "item clear recent";
    public const string ItemRecentPage = "item recent page";
    public const string ItemSave = "item save";
    public const string ItemSaveAs = "item save as";
    public const string ItemClosePage = "item close page";
    public const string ItemCloseWindow = "item close window";
    public const string ItemQuit = "item quit";
    public const string ItemUndo = "item undo";
    public const string ItemRedo = "item redo";
    public const string ItemOutline = "item outline";
    public const string ItemInspector = "item inspector";
    public const string ItemProperties = "item properties";
    public const string ItemStrong = "item strong";
    public const string ItemEmphasis = "item emphasis";
    public const string ItemMakeLink = "item make link";
    public const string ItemRemoveLink = "item remove link";

    // Choosing files
    public const string ChooseOpen = "choose open";
    public const string ChooseSaveAs = "choose save as";
    public const string FilesPages = "files pages";
    public const string FilesAll = "files all";

    // Unsaved changes
    public const string UnsavedTitle = "unsaved title";
    public const string UnsavedQuestion = "unsaved question";
    public const string UnsavedQuestionMany = "unsaved question many";
    public const string UnsavedNote = "unsaved note";
    public const string UnsavedSave = "unsaved save";
    public const string UnsavedSaveAll = "unsaved save all";
    public const string UnsavedDontSave = "unsaved dont save";
    public const string UnsavedCancel = "unsaved cancel";

    // The panes
    public const string DesignNoRenderer = "design no renderer";
    public const string DesignCantStart = "design cant start";
    public const string DesignNoFolder = "design no folder";
    public const string PaneOutline = "pane outline";
    public const string PaneWarnings = "pane warnings";
    public const string OutlineEmpty = "outline empty";
    public const string WarningsNone = "warnings none";
    public const string PaneFiles = "pane files";
    public const string FilesUntitled = "files untitled";
    public const string FilesEmpty = "files empty";
    public const string FilesCut = "files cut";
    public const string FilesUnreadable = "files unreadable";
    public const string FilesFolderUnreadable = "files folder unreadable";
    public const string FilesNotPage = "files not page";
    public const string FilesTip = "files tip";
    public const string EdgeHideOutline = "edge hide outline";
    public const string EdgeShowOutline = "edge show outline";
    public const string EdgeHideInspector = "edge hide inspector";
    public const string EdgeShowInspector = "edge show inspector";
    public const string EdgeHideProperties = "edge hide properties";
    public const string EdgeShowProperties = "edge show properties";

    // The inspector
    public const string PaneInspector = "pane inspector";
    public const string InspectorHint = "inspector hint";
    public const string InspectorElement = "inspector element";
    public const string InspectorNoAttributes = "inspector no attributes";
    public const string InspectorAddHeading = "inspector add heading";
    public const string InspectorName = "inspector name";
    public const string InspectorValue = "inspector value";
    public const string InspectorAdd = "inspector add";
    public const string InspectorRemoveTip = "inspector remove tip";
    public const string InspectorValueTip = "inspector value tip";

    // The bottom panel, under the page in Design and Split views
    public const string PaneProperties = "pane properties";
    public const string PropertiesHint = "properties hint";
    public const string PropertiesFormat = "properties format";
    public const string PropertiesLink = "properties link";
    public const string PropertiesLinkTip = "properties link tip";
    public const string PropertiesTarget = "properties target";
    public const string PropertiesTargetNone = "properties target none";
    public const string PropertiesAlignLeft = "properties align left";
    public const string PropertiesAlignCenter = "properties align center";
    public const string PropertiesAlignRight = "properties align right";
    public const string PropertiesAlignJustify = "properties align justify";
    public const string PropertiesBulletedList = "properties bulleted list";
    public const string PropertiesNumberedList = "properties numbered list";
    public const string PropertiesMore = "properties more";
    public const string PropertiesLess = "properties less";
    public const string FormatParagraph = "format paragraph";
    public const string FormatHeading = "format heading";
    public const string FormatPreformatted = "format preformatted";

    // What looks wrong in a page's markup
    public const string WarningNoStartTag = "warning no start tag";
    public const string WarningNotClosed = "warning not closed";
    public const string WarningEndTagNotNeeded = "warning end tag not needed";
    public const string WarningEndTagNotAllowed = "warning end tag not allowed";
    public const string WarningOther = "warning other";

    // The status bar
    public const string StatusStart = "status start";
    public const string StatusNewPage = "status new page";
    public const string StatusOpening = "status opening";
    public const string StatusOpened = "status opened";
    public const string StatusOpenedEncoding = "status opened encoding";
    public const string StatusSaved = "status saved";
    public const string StatusUnsavedFailed = "status unsaved failed";
    public const string StatusStructureFailed = "status structure failed";
    public const string AttributeInvalidName = "attribute invalid name";
    public const string AttributeAlreadyThere = "attribute already there";
    public const string TagNotChanged = "tag not changed";
    public const string AttributeBehind = "attribute behind";
    public const string TagInvalidName = "tag invalid name";
    public const string TypingNotInText = "typing not in text";
    public const string TypingCrossesBlock = "typing crosses block";
    public const string FormatNothingSelected = "format nothing selected";
    public const string FormatNoBlock = "format no block";
    public const string FormatNoLink = "format no link";
    public const string StatusDesignFailed = "status design failed";
    public const string StatusRendererStopped = "status renderer stopped";
    public const string StatusRendererStoppedSaying = "status renderer stopped saying";
    public const string StatusRendererTimedOut = "status renderer timed out";
    public const string StatusUnexpected = "status unexpected";

    // Why a page couldn't be opened or saved
    public const string PageMissing = "page missing";
    public const string PageUnreadable = "page unreadable";
    public const string PageTooLarge = "page too large";
    public const string PageNotText = "page not text";
    public const string PageUnencodable = "page unencodable";
    public const string PageUnwritable = "page unwritable";
    public const string PageAlreadyOpen = "page already open";

    // The Insert buttons in the title bar
    public const string CommonLink = "common link";
    public const string CommonImage = "common image";
    public const string CommonTable = "common table";
    public const string CommonRule = "common rule";
    public const string CommonLineBreak = "common line break";
    public const string CommonDivision = "common division";
    public const string CommonLinkWords = "common link words";
    public const string ChooseImage = "choose image";
    public const string FilesImages = "files images";

    // The Snippets group; each snippet's name is its key in Nuvo.Core's Pieces, and its tooltip that key and " tip".
    public const string PaneSnippets = "pane snippets";
    public const string SnippetsInsert = "snippets insert";
    public const string SnippetSection = "snippet section";
    public const string SnippetSectionTip = "snippet section tip";
    public const string SnippetNavigation = "snippet navigation";
    public const string SnippetNavigationTip = "snippet navigation tip";
    public const string SnippetFigure = "snippet figure";
    public const string SnippetFigureTip = "snippet figure tip";
    public const string SnippetQuotation = "snippet quotation";
    public const string SnippetQuotationTip = "snippet quotation tip";
    public const string SnippetDefinitions = "snippet definitions";
    public const string SnippetDefinitionsTip = "snippet definitions tip";
    public const string SnippetAddress = "snippet address";
    public const string SnippetAddressTip = "snippet address tip";

    // The Styles group
    public const string PaneStyles = "pane styles";
    public const string StylesHint = "styles hint";
    public const string StylesNone = "styles none";
    public const string StylesAttribute = "styles attribute";
    public const string StylesAttributeSelector = "styles attribute selector";
    public const string StylesInPage = "styles in page";
    public const string StylesUnread = "styles unread";
    public const string StylesDeclaration = "styles declaration";
    public const string StylesDeclarationImportant = "styles declaration important";

    // The tabs over the page
    public const string TabClose = "tab close";

    // The start page, shown as the Start tab
    public const string TabStart = "tab start";
    public const string ItemStartPage = "item start page";
    public const string StartVersion = "start version";
    public const string StartRecent = "start recent";
    public const string StartNone = "start none";
    public const string StartRemove = "start remove";
    public const string StartOpen = "start open";
    public const string StartCreate = "start create";
    public const string StartBlank = "start blank";
    public const string StartDontShow = "start dont show";
    public const string NoPage = "no page";

    // Nuvo's settings, which hold the recent pages
    public const string SettingsUnreadable = "settings unreadable";
    public const string SettingsTooLarge = "settings too large";
    public const string SettingsNotXml = "settings not xml";
    public const string SettingsNotNuvo = "settings not nuvo";
    public const string SettingsNewer = "settings newer";
    public const string SettingsSkipped = "settings skipped";
    public const string SettingsUnsaved = "settings unsaved";

    // The log
    public const string LogStarted = "log started";
    public const string LogCantKeep = "log cant keep";
}
