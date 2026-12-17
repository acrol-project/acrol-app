using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace Acrol.App.Backends;

/// <summary>The program that puts stations into a game, or into several that are closely related.</summary>
public interface IBackend
{
    /// <summary>Such as "acrol-gta5".</summary>
    string Name { get; }

    /// <summary>Every game it can handle, installed or not.</summary>
    Task<IReadOnlyList<GameInfo>> Games();

    Task<StatusReport> Status(IReadOnlyDictionary<string, string> options);

    /// <summary>Runs "sync" or "uninstall".</summary>
    /// <param name="ask">Whether to go ahead. Nothing is changed in the game before it says yes.</param>
    /// <returns>Whether it was done; false when the answer was no.</returns>
    Task<bool> Run(string command, IReadOnlyDictionary<string, string> options, Func<Question, Task<bool>> ask, Action<Step> progress, Action<string> log);
}

public sealed class Backend(string program) : IBackend
{
    private const int Protocol = 1;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Runs the program with these arguments as administrator, after Windows asked the player. Returns whether that was allowed.</summary>
    public Func<string, IReadOnlyList<string>, Task<bool>> AskWindows { get; init; } = RunAsAdministrator;

    public string Name => Path.GetFileNameWithoutExtension(program);

    /// <summary>Every "acrol-something" program in the folder, apart from this one.</summary>
    public static IReadOnlyList<IBackend> FindAll(string folder) =>
        Directory.GetFiles(folder, "acrol-*.exe").Order(StringComparer.OrdinalIgnoreCase).Select(f => new Backend(f)).Where(b => b.Name != "acrol-app").ToList<IBackend>();

    public async Task<IReadOnlyList<GameInfo>> Games() => (await Report<GamesReport>("games", new Dictionary<string, string>())).Games;

    public Task<StatusReport> Status(IReadOnlyDictionary<string, string> options) => Report<StatusReport>("status", options);

    private async Task<T> Report<T>(string command, IReadOnlyDictionary<string, string> options) where T : class
    {
        T? report = null;
        await Talk(command, options, (message, _) =>
        {
            if (message.TryGetProperty("protocol", out JsonElement protocol))
                report = protocol.GetInt32() == Protocol ? message.Deserialize<T>(Json)
                    : throw new BackendException($"{Name} does not fit this version of the app. Use both from the same download.");
            return Task.CompletedTask;
        });
        return report ?? throw Silent();
    }

    public async Task<bool> Run(string command, IReadOnlyDictionary<string, string> options, Func<Question, Task<bool>> ask, Action<Step> progress, Action<string> log)
    {
        bool? done = null;
        bool refused = false;
        await Talk(command, options, async (message, answer) =>
        {
            switch (Text(message, "type"))
            {
                case "log": log(Text(message, "text")); break;
                case "progress": progress(message.Deserialize<Step>(Json)!); break;
                case "question":
                    Question question = message.Deserialize<Question>(Json)!;
                    bool go = await ask(question);
                    if (go && question.NeedsPermission) refused = !(go = await AskWindows(program, question.Permission!));
                    await answer.WriteLineAsync(go ? "yes" : "no");
                    break;
                case "result": done = message.GetProperty("done").GetBoolean(); break;
            }
        });
        return refused ? throw new BackendException("Windows did not give permission.", "permission-refused") : done ?? throw Silent();
    }

    /// <summary>The app asks, not the backend: Windows shows the question on top only for the program in front.</summary>
    private static async Task<bool> RunAsAdministrator(string program, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        try
        {
            using Process? process = await Task.Run(() => Process.Start(start));
            if (process != null) await process.WaitForExitAsync();
            return true;        // whether it helped, the backend finds out itself
        }
        catch (Win32Exception) { return false; }
    }

    private static string Text(JsonElement message, string name) => message.TryGetProperty(name, out JsonElement v) ? v.GetString() ?? "" : "";
    private BackendException Silent() => new($"{Name} stopped without saying why.");

    private async Task Talk(string command, IReadOnlyDictionary<string, string> options, Func<JsonElement, StreamWriter, Task> receive)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(command);
        start.ArgumentList.Add("--json");
        foreach ((string name, string value) in options)
        {
            start.ArgumentList.Add(name);
            if (value.Length > 0) start.ArgumentList.Add(value);
        }

        Process process;
        try { process = Process.Start(start)!; }
        catch (Win32Exception e) { throw new BackendException($"{Name} could not be started: {e.Message}"); }
        using (process)
        {
            process.StandardInput.AutoFlush = true;
            Task<string> errors = process.StandardError.ReadToEndAsync();
            BackendException? problem = null;
            try
            {
                while (await process.StandardOutput.ReadLineAsync() is { } line)
                {
                    if (line.Length == 0) continue;
                    JsonElement message;
                    try { message = JsonDocument.Parse(line).RootElement; }
                    catch (JsonException) { throw new BackendException($"{Name} sent something the app does not understand."); }
                    if (Text(message, "type") == "error") problem = new BackendException(Text(message, "message"), Text(message, "code"));
                    else await receive(message, process.StandardInput);
                }
            }
            finally
            {
                process.StandardInput.Close();      // a question without an answer means no, so it never waits forever
            }
            await process.WaitForExitAsync();
            if (problem != null) throw problem;
            // Without the .NET runtime, the program only gets as far as explaining that.
            if (process.ExitCode is not (0 or 1) && (await errors).Trim() is { Length: > 0 } text) throw new BackendException(text);
        }
    }
}
