using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;

namespace OmniPage.Gui;

/// <summary>
/// Centres macOS's close, minimize, and zoom buttons in a title bar taller than the standard one, as native apps with
/// a toolbar in the title bar have them, by giving the window an empty, compact <c>NSToolbar</c>. macOS then makes the
/// title bar the toolbar's height and centres the buttons in it, and OmniPage's bar takes that height.
/// </summary>
/// <remarks>
/// Avalonia 11 did this itself; Avalonia 12 leaves the buttons where a standard title bar has them, at the top of a
/// taller bar, and offers no setting for it, so OmniPage asks the Objective-C runtime directly. It only adds a toolbar
/// Avalonia removes again if the window stops extending into its title bar, which OmniPage's never does.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static class MacTitleBar
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

    // NSWindowToolbarStyleUnifiedCompact, macOS 11 and later: the title bar and toolbar as one bar, of a toolbar's
    // compact height, nearest to OmniPage's own.
    private const nint UnifiedCompact = 4;

    /// <summary>
    /// Gives <paramref name="window"/> an empty compact toolbar, so its window buttons are centred in the taller title
    /// bar. Call it once the window is open.
    /// </summary>
    /// <returns>
    /// Whether it did; when it didn't, such as on a macOS too old for toolbar styles or a window without a native
    /// handle, the window is left as it was.
    /// </returns>
    public static bool CentreButtons(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "NSWindow", Handle: var nsWindow } || nsWindow == IntPtr.Zero)
            return false;

        try
        {
            if (!RespondsTo(nsWindow, "setToolbarStyle:"))
                return false;

            var toolbar = Send(Send(objc_getClass("NSToolbar"), Selector("alloc")), Selector("init"));
            if (toolbar == IntPtr.Zero)
                return false;
            SendBool(toolbar, Selector("setShowsBaselineSeparator:"), false);
            SendPointer(nsWindow, Selector("setToolbar:"), toolbar);
            // The window keeps the toolbar now.
            Send(toolbar, Selector("release"));
            SendInteger(nsWindow, Selector("setToolbarStyle:"), UnifiedCompact);
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // No Objective-C runtime to ask: the buttons stay where Avalonia put them.
            return false;
        }
    }

    private static IntPtr Selector(string name) => sel_registerName(name);

    private static bool RespondsTo(IntPtr receiver, string selector) =>
        SendReturningBool(receiver, Selector("respondsToSelector:"), Selector(selector));

    [DllImport(ObjectiveC)]
    private static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC)]
    private static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendPointer(IntPtr receiver, IntPtr selector, IntPtr argument);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendInteger(IntPtr receiver, IntPtr selector, nint argument);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static extern void SendBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool argument);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SendReturningBool(IntPtr receiver, IntPtr selector, IntPtr argument);
}
