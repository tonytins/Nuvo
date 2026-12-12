using Nuvo.Core.Rendering;
using Nuvo.Gui.Logging;

namespace Nuvo.Gui.Design;

/// <summary>
/// The pgmk the app draws its pages with: one process, found where <see cref="RendererLocation"/> looks,
/// started with the first page drawn, and again after it fails. Tests put a stand-in in its place.
/// </summary>
/// <remarks>Use it from the window's thread.</remarks>
public static class DesignRenderer
{
    private static Renderer? renderer;
    private static bool looked;
    private static Func<RenderRequest, Task<RenderReply>>? standIn;

    /// <summary>What draws a request, or <see langword="null"/> when pgmk isn't found.</summary>
    public static Func<RenderRequest, Task<RenderReply>>? Render
    {
        get
        {
            if (standIn is not null)
                return standIn;
            if (!looked)
            {
                looked = true;
                if (RendererLocation.Find() is { } path)
                {
                    renderer = new Renderer(path);
                    renderer.Said += NuvoLog.FromRenderer;
                }
            }

            // Off the window's thread: a long page's request and map take a while to write and read.
            return renderer is { } found ? request => Task.Run(() => found.RenderAsync(request)) : null;
        }
    }

    /// <summary>Draws with <paramref name="render"/> instead, as tests do, so they never start pgmk.</summary>
    internal static void UseInstead(Func<RenderRequest, Task<RenderReply>> render) => standIn = render;

    /// <summary>Stops pgmk, as the app closes.</summary>
    public static void Close()
    {
        renderer?.Dispose();
        renderer = null;
    }
}
