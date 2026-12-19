using Acrol.App.Backends;

namespace Acrol.App.Tests;

/// <summary>Talks to real programs: small scripts that print what a backend would.</summary>
public sealed class BackendTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "acrol-app-backend " + Guid.NewGuid().ToString("N"));
    public BackendTests() => Directory.CreateDirectory(_folder);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Backend Script(string text)
    {
        string file = Path.Combine(_folder, "acrol-test.cmd");
        File.WriteAllText(file, "@echo off\r\n" + text.ReplaceLineEndings("\r\n"));
        return new Backend(file);
    }

    private static readonly Dictionary<string, string> None = [];

    [Fact]
    public async Task Reads_the_status()
    {
        StatusReport report = await Script("""
            echo {"protocol":1,"gameName":"G \u00e9","warning":"W","gameFolder":null,"stationsFolder":"%~4","installed":false,"needsSync":true,"new":1,
            """.TrimEnd() + """
            "stations":[{"id":"a","name":"A","state":"new","place":null,"file":"f"}],"brokenPacks":[],"checks":[{"code":"c","title":"T","ok":null,"blocksSync":true,"message":"M","choose":null,"links":[{"text":"t","url":"u"}]},{"code":"d","title":"T","ok":false,"blocksSync":false,"message":"M","choose":null,"links":[],"detail":"How."}],"problems":[]}
            """).Status(new Dictionary<string, string> { ["--stations"] = "My stations" });
        Assert.Equal(("G é", null, "My stations"), (report.GameName, report.GameFolder, report.StationsFolder));
        Assert.Equal("new", Assert.Single(report.Stations).State);
        Assert.Equal([(null, null), (false, "How.")], report.Checks.Select(c => (c.Ok, c.Detail)));       // a backend of before 0.5 sends no detail
    }

    [Fact]
    public async Task Reads_the_games() => Assert.Equal([new GameInfo("a", "Game A", @"C:\A"), new GameInfo("b", "Game B", null)], await Script("""
            echo {"protocol":1,"games":[{"id":"a","name":"Game A","folder":"C:\\A"},{"id":"b","name":"Game B","folder":null}]}
            """).Games());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Passes_the_answer_on(bool answer)
    {
        var log = new List<string>();
        var steps = new List<Step>();
        bool done = await Script("""
            echo {"type":"progress","done":1,"total":3,"text":"P"}
            echo {"type":"unknown"}
            echo {"type":"question","question":"install","changes":[{"path":"p","text":"t"}],"warnings":["w"]}
            set /p answer=
            echo {"type":"log","text":"%answer%"}
            if "%answer%"=="yes" (echo {"type":"result","done":true}) else (echo {"type":"result","done":false})
            """).Run("sync", None, q =>
        {
            Assert.Equal("p", Assert.Single(q.Changes).Path);
            Assert.Equal("w", Assert.Single(q.Warnings));
            return Task.FromResult(answer);
        }, steps.Add, log.Add);
        Assert.Equal(answer, done);
        Assert.Equal(answer ? "yes" : "no", Assert.Single(log));
        Assert.Equal(new Step(1, 3, "P"), Assert.Single(steps));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Windows_is_asked_after_the_player_and_only_when_needed(bool player, bool windows)
    {
        var order = new List<string>();
        Backend script = Script("""
            echo {"type":"question","question":"install","changes":[],"warnings":[],"permission":["permit","--game","C:\\My Game"]}
            set /p answer=
            echo {"type":"log","text":"%answer%"}
            if "%answer%"=="yes" (echo {"type":"result","done":true}) else (echo {"type":"result","done":false})
            """);
        var backend = new Backend(Path.Combine(_folder, script.Name + ".cmd"))
        {
            AskWindows = (program, arguments) =>
            {
                Assert.EndsWith("acrol-test.cmd", program);
                Assert.Equal(["permit", "--game", @"C:\My Game"], arguments);
                order.Add("windows");
                return Task.FromResult(windows);
            }
        };
        Task<bool> run = backend.Run("sync", None, q =>
        {
            Assert.True(q.NeedsPermission);
            order.Add("player");
            return Task.FromResult(player);
        }, _ => { }, order.Add);
        if (player && !windows) Assert.Equal("permission-refused", (await Assert.ThrowsAsync<BackendException>(() => run)).Code);
        else Assert.Equal(player, await run);
        Assert.Equal(player ? ["player", "windows", windows ? "yes" : "no"] : ["player", "no"], order);
    }

    [Theory]
    [InlineData("""echo {"type":"error","code":"game-running","message":"Close it."}""" + "\nexit /b 1", "game-running", "Close it.")]
    [InlineData("echo Hello", "failed", "does not understand")]
    [InlineData("""echo {"protocol":2}""", "failed", "does not fit")]
    [InlineData("exit /b 1", "failed", "without saying why")]
    [InlineData("echo You must install .NET 1>&2\nexit /b 131", "failed", "You must install .NET")]
    public async Task Failures_become_one_kind_of_error(string script, string code, string message)
    {
        BackendException e = await Assert.ThrowsAsync<BackendException>(() => Script(script).Status(None));
        Assert.Equal(code, e.Code);
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public async Task A_program_that_is_missing_is_an_error_too() =>
        Assert.Contains("could not be started", (await Assert.ThrowsAsync<BackendException>(() => new Backend(Path.Combine(_folder, "acrol-none.exe")).Status(None))).Message);

    [Fact]
    public void Backends_are_found_by_name()
    {
        foreach (string name in new[] { "acrol.exe", "acrol-app.exe", "acrol-gta5.exe", "acrol-gta5.dll", "other.exe" }) File.WriteAllText(Path.Combine(_folder, name), "");
        Assert.Equal("acrol-gta5", Assert.Single(Backend.FindAll(_folder)).Name);
    }
}
