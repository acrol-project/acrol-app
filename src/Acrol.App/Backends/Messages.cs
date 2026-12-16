namespace Acrol.App.Backends;

// What a game backend tells programs. Described in docs/backend-protocol.md in acrol-core.

public sealed record StatusReport(
    int Protocol, string GameName, string Warning, string? GameFolder, string StationsFolder, bool Installed, bool NeedsSync,
    IReadOnlyList<StationStatus> Stations, IReadOnlyList<BrokenPack> BrokenPacks, IReadOnlyList<SetupCheck> Checks, IReadOnlyList<SetupProblem> Problems);

/// <param name="State">current, changed, new, removed or unknown.</param>
public sealed record StationStatus(string Id, string Name, string State, int? Place, string? File);

public sealed record BrokenPack(string File, string Message);

public sealed record SetupCheck(string Code, string Title, bool? Ok, bool BlocksSync, string Message, SetupOption? Choose, IReadOnlyList<SetupLink> Links);

public sealed record SetupOption(string Option, string Label, string? File);

public sealed record SetupLink(string Text, string Url);

public sealed record SetupProblem(string Code, string Message, string? SyncOption);

public sealed record PlannedChange(string Path, string Text)
{
    public string Title => Text.Length == 0 ? "" : char.ToUpperInvariant(Text[0]) + Text[1..];
}

public sealed record Question(IReadOnlyList<PlannedChange> Changes, IReadOnlyList<string> Warnings);

public sealed record Step(int Done, int Total, string Text);

/// <summary>A backend said no, or could not be understood.</summary>
public sealed class BackendException(string message, string code = "failed") : Exception(message)
{
    public string Code => code;
}
