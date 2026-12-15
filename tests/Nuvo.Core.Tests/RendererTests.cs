using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Nuvo.Core.Rendering;

namespace Nuvo.Core.Tests;

/// <summary>
/// Nuvo's half of the conversation with <c>pgmk --serve</c>: over pipes in place of the process, with
/// shell scripts standing in for the program, and where it's looked for.
/// </summary>
public sealed class RendererTests : IDisposable
{
    private const string MapLine = """{"map":{"boxes":[{"height":19.2,"node":0,"width":784,"x":8,"y":16}],"height":51.2,"pieces":[{"advances":[8,8],"end":2,"height":19.2,"node":1,"start":0,"width":16,"x":8,"y":16}],"width":800}}""";

    private readonly TemporaryFolder folder = new();

    public void Dispose() => folder.Dispose();

    private static RenderRequest Request => new()
    {
        Nodes = [new PageNode("p", null, null), new PageNode(null, "Hi\nthere", 0)],
        Width = 800,
        Height = 600,
        Output = "/tmp/out.png",
        Ticket = 7,
    };

    private string Script(string name, string body)
    {
        if (OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The stand-ins for pgmk are shell scripts.");
        var path = folder.File(name, Encoding.UTF8.GetBytes("#!/bin/sh\n" + body + "\n"));
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    private string Make(params string[] parts)
    {
        var path = Path.Combine([folder.Path, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? folder.Path);
        File.WriteAllText(path, "");
        return path;
    }

    private string Folder(params string[] parts)
    {
        var path = Path.Combine([folder.Path, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public async Task ARequestIsOneLineOfTheFieldsItHas()
    {
        StringWriter input = new();
        RenderSession session = new(input, new StringReader(MapLine + "\n"), TimeSpan.FromSeconds(5));

        await session.RenderAsync(Request);

        var line = Assert.Single(input.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        using var json = JsonDocument.Parse(line);
        // No ticket, which is Nuvo's own, and nothing left empty: no name or parent where there's none.
        Assert.Equal(["colorScheme", "coveredTop", "height", "nodes", "output", "top", "width"], json.RootElement.EnumerateObject().Select(property => property.Name).Order());
        var nodes = json.RootElement.GetProperty("nodes");
        Assert.Equal(["name"], nodes[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal("Hi\nthere", nodes[1].GetProperty("text").GetString());
        Assert.Equal(0, nodes[1].GetProperty("parent").GetInt32());
    }

    [Fact]
    public async Task AttributesLinkedStylesheetsAndImagesAreWrittenByNode()
    {
        StringWriter input = new();
        RenderSession session = new(input, new StringReader(MapLine + "\n"), TimeSpan.FromSeconds(5));

        await session.RenderAsync(Request with
        {
            Nodes =
            [
                new PageNode("link", null, null, new Dictionary<string, string> { ["rel"] = "stylesheet" }),
                new PageNode("img", null, null),
            ],
            Stylesheets = new Dictionary<int, string> { [0] = "p { color: red }" },
            Images = new Dictionary<int, string> { [1] = "/pages/logo.png" },
        });

        using var json = JsonDocument.Parse(input.ToString());
        Assert.Equal("stylesheet", json.RootElement.GetProperty("nodes")[0].GetProperty("attributes").GetProperty("rel").GetString());
        Assert.Equal("p { color: red }", json.RootElement.GetProperty("stylesheets").GetProperty("0").GetString());
        Assert.Equal("/pages/logo.png", json.RootElement.GetProperty("images").GetProperty("1").GetString());
    }

    [Fact]
    public async Task TheMapSaysWhereEverythingWent()
    {
        RenderSession session = new(new StringWriter(), new StringReader(MapLine + "\n"), TimeSpan.FromSeconds(5));

        var reply = await session.RenderAsync(Request);

        Assert.Null(reply.Error);
        var map = Assert.IsType<PageMap>(reply.Map);
        Assert.Equal((800f, 51.2f), (map.Width, map.Height));
        Assert.Equal(new MapBox(0, 8, 16, 784, 19.2f), Assert.Single(map.Boxes));
        var piece = Assert.Single(map.Pieces);
        Assert.Equal((1, 0, 2), (piece.Node, piece.Start, piece.End));
        Assert.Equal([8f, 8f], piece.Advances);
    }

    [Fact]
    public async Task WhyItCouldntDrawLeavesTheSessionWorking()
    {
        RenderSession session = new(new StringWriter(), new StringReader("""{"error":"The request can't be drawn."}""" + "\n"), TimeSpan.FromSeconds(5));

        var reply = await session.RenderAsync(Request);

        Assert.Equal("The request can't be drawn.", reply.Error);
        Assert.Null(reply.Map);
        Assert.False(session.IsBroken);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"map":null,"error":null}""")]
    [InlineData("""{"map":{"width":1,"height":1,"boxes":[],"pieces":[]},"error":"both"}""")]
    public async Task AnAnswerItDoesntGiveBreaksTheSession(string line)
    {
        RenderSession session = new(new StringWriter(), new StringReader(line + "\n"), TimeSpan.FromSeconds(5));

        var failure = await Assert.ThrowsAsync<RendererException>(() => session.RenderAsync(Request));

        Assert.Equal(RendererProblem.UnreadableAnswer, failure.Problem);
        Assert.True(session.IsBroken);
        Assert.Equal(RendererProblem.FailedBefore, (await Assert.ThrowsAsync<RendererException>(() => session.RenderAsync(Request))).Problem);
    }

    [Fact]
    public async Task StoppingWithoutAnAnswerBreaksTheSession()
    {
        RenderSession session = new(new StringWriter(), new StringReader(""), TimeSpan.FromSeconds(5));

        var failure = await Assert.ThrowsAsync<RendererException>(() => session.RenderAsync(Request));

        Assert.Equal(RendererProblem.Lost, failure.Problem);
        Assert.True(session.IsBroken);
    }

    [Fact]
    public async Task ALateAnswerBreaksTheSession()
    {
        // A pipe nobody writes to: the answer never comes.
        Pipe silent = new();
        RenderSession session = new(new StringWriter(), new StreamReader(silent.Reader.AsStream()), TimeSpan.FromMilliseconds(100));

        var failure = await Assert.ThrowsAsync<RendererException>(() => session.RenderAsync(Request));

        Assert.Equal(RendererProblem.TimedOut, failure.Problem);
        Assert.True(session.IsBroken);
    }

    [Fact]
    public async Task TheRunningProgramAnswersEveryRequest()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in is a shell script.");
        using Renderer renderer = new(Script("answers", """while read line; do echo '{"error":"seen"}'; done"""));

        Assert.Equal("seen", (await renderer.RenderAsync(Request)).Error);
        Assert.Equal("seen", (await renderer.RenderAsync(Request)).Error);
    }

    [Fact]
    public async Task AFailureSaysWhatItSaidAndTheNextRequestStartsItAgain()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in is a shell script.");
        var count = Path.Combine(folder.Path, "starts");
        // Fails on its first start, saying why; answers once started again.
        using Renderer renderer = new(Script("flaky", $$"""
            echo started >> '{{count}}'
            if [ "$(wc -l < '{{count}}')" -eq 1 ]; then echo 'error: no display' >&2; exit 1; fi
            while read line; do echo '{"error":"second start"}'; done
            """));

        var failure = await Assert.ThrowsAsync<RendererException>(() => renderer.RenderAsync(Request));
        Assert.Contains("no display", failure.Said);
        Assert.DoesNotContain("error:", failure.Said, StringComparison.Ordinal);

        Assert.Equal("second start", (await renderer.RenderAsync(Request)).Error);
        Assert.Equal(2, File.ReadAllLines(count).Length);
    }

    [Fact]
    public async Task EveryLineItSaysIsPassedOnWithItsLevel()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in is a shell script.");
        using Renderer renderer = new(Script("talks", """
            while read line; do
              echo 'warning: Image too large' >&2
              echo 'an old line' >&2
              echo '{"error":"seen"}'
            done
            """));
        List<RendererMessage> said = [];
        renderer.Said += message =>
        {
            lock (said)
                said.Add(message);
        };

        await renderer.RenderAsync(Request);
        // Standard error is read on a thread of its own, and may still be on its way.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            lock (said)
            {
                if (said.Count == 2)
                    break;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        lock (said)
        {
            Assert.Equal(
                [new RendererMessage(RendererLevel.Warning, "Image too large"), new RendererMessage(RendererLevel.Info, "an old line")],
                said);
        }
    }

    [Theory]
    [InlineData("error: no display", RendererLevel.Error, "no display")]
    [InlineData("critical: gone", RendererLevel.Error, "gone")]
    [InlineData("warning: a: b", RendererLevel.Warning, "a: b")]
    [InlineData("notice: hi", RendererLevel.Info, "hi")]
    [InlineData("trace: x", RendererLevel.Debug, "x")]
    [InlineData("timing: read 9 bytes", RendererLevel.Info, "timing: read 9 bytes")]
    [InlineData("Error: capitalized isn't a level", RendererLevel.Info, "Error: capitalized isn't a level")]
    [InlineData(": empty", RendererLevel.Info, ": empty")]
    [InlineData("error:", RendererLevel.Info, "error:")]
    public void ALineIsReadAsLevelThenMessage(string line, RendererLevel level, string text) =>
        Assert.Equal(new RendererMessage(level, text), RendererMessage.Parse(line));

    [Fact]
    public async Task AProgramThatIsntThereCantStart()
    {
        using Renderer renderer = new(Path.Combine(folder.Path, "missing", RendererLocation.FileName));

        var failure = await Assert.ThrowsAsync<RendererException>(() => renderer.RenderAsync(Request));

        Assert.Equal(RendererProblem.CantStart, failure.Problem);
    }

    [Fact]
    public async Task TheQueueDrawsOnlyTheNewestOfWhatWaited()
    {
        TaskCompletionSource<RenderReply> first = new();
        List<int> drawn = [];
        PreviewQueue queue = new(request =>
        {
            drawn.Add(request.Ticket);
            return drawn.Count == 1 ? first.Task : Task.FromResult(new RenderReply(null, "done"));
        });
        List<int> answered = [];
        queue.Answered += (request, _) => answered.Add(request.Ticket);

        queue.Request(Request with { Ticket = 1 });
        queue.Request(Request with { Ticket = 2 });
        queue.Request(Request with { Ticket = 3 });
        first.SetResult(new RenderReply(null, "done"));
        await Task.Yield();

        Assert.Equal([1, 3], drawn);
        Assert.Equal([1, 3], answered);
        Assert.False(queue.IsDrawing);
    }

    [Fact]
    public void TheEnvironmentWinsEvenOverAProgramBesideNuvo()
    {
        var app = Folder("app");
        Make("app", RendererLocation.FileName);

        Assert.Equal("/somewhere/pgmk", RendererLocation.Find("/somewhere/pgmk", app, null));
    }

    [Fact]
    public void BesideNuvoComesFirstOtherwise()
    {
        var app = Folder("app");
        var beside = Make("app", RendererLocation.FileName);
        var onPath = Make("bin", RendererLocation.FileName);

        Assert.Equal(beside, RendererLocation.Find(null, app, Path.GetDirectoryName(onPath)));
    }

    [Fact]
    public void ADevelopmentBuildIsFoundFromNuvosBuildFolder()
    {
        var app = Folder("checkout", "Nuvo.Gui", "bin", "Debug", "net10.0");
        var built = Make("checkout", "PageMake", ".build", "debug", RendererLocation.FileName);

        Assert.Equal(built, RendererLocation.Find("", app, null));
    }

    [Fact]
    public void TheNewerOfTwoBuildsIsUsed()
    {
        var app = Folder("checkout", "Nuvo.Gui", "bin", "Debug", "net10.0");
        var release = Make("checkout", "PageMake", ".build", "release", RendererLocation.FileName);
        var debug = Make("checkout", "PageMake", ".build", "debug", RendererLocation.FileName);
        File.SetLastWriteTimeUtc(release, DateTime.UtcNow.AddHours(-1));

        Assert.Equal(debug, RendererLocation.Find(null, app, null));
    }

    [Fact]
    public void ThePathIsLast()
    {
        var app = Folder("app");
        var onPath = Make("bin", RendererLocation.FileName);

        Assert.Equal(onPath, RendererLocation.Find(null, app, string.Join(Path.PathSeparator, Folder("empty"), Path.GetDirectoryName(onPath))));
    }

    [Fact]
    public void NowhereIsNull() => Assert.Null(RendererLocation.Find(null, Folder("app"), Folder("empty")));
}
