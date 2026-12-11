namespace OmniPage.Gui;

/// <summary>
/// The keys of OmniPage's words in <c>uitext/english.dir/_100_omnipage.cst</c>, in the table's order. Every key here
/// is in the table, which a test checks.
/// </summary>
public static class TextKeys
{
    // The window's title
    public const string AppName = "app name";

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
    public const string MenuView = "menu view";
    public const string ItemCloseWindow = "item close window";
    public const string ItemQuit = "item quit";

    // The panes
    public const string DesignEmpty = "design empty";
    public const string CodeEmpty = "code empty";

    // The status bar
    public const string StatusStart = "status start";
    public const string StatusUnexpected = "status unexpected";
}
