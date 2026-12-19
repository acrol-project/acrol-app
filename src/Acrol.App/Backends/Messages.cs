namespace Acrol.App.Backends;

// What a game backend tells programs. Described in docs/backend-protocol.md in acrol-core.

public sealed record GamesReport(int Protocol, IReadOnlyList<GameInfo> Games);

/// <param name="Folder">Null when the game was not found.</param>
public sealed record GameInfo(string Id, string Name, string? Folder);

public sealed record StatusReport(
    int Protocol, string GameName, string Warning, string? GameFolder, string StationsFolder, bool Installed, bool NeedsSync,
    IReadOnlyList<StationStatus> Stations, IReadOnlyList<BrokenPack> BrokenPacks, IReadOnlyList<SetupCheck> Checks, IReadOnlyList<SetupProblem> Problems);

/// <param name="State">current, changed, new, removed or unknown.</param>
public sealed record StationStatus(string Id, string Name, string State, int? Place, string? File);

public sealed record BrokenPack(string File, string Message);

/// <param name="Message">One short sentence: what it is, or what was found.</param>
/// <param name="Detail">How to do it, when there is more to say. Backends of before 0.5 have none.</param>
public sealed record SetupCheck(string Code, string Title, bool? Ok, bool BlocksSync, string Message, SetupOption? Choose, IReadOnlyList<SetupLink> Links, string? Detail = null);

/// <param name="Shared">Whether the choice holds for all games of the backend.</param>
public sealed record SetupOption(string Option, string Label, string? File, bool Shared = false);

public sealed record SetupLink(string Text, string Url);

public sealed record SetupProblem(string Code, string Message, string? SyncOption);

public sealed record PlannedChange(string Path, string Text)
{
    public string Title => Text.Length == 0 ? "" : char.ToUpperInvariant(Text[0]) + Text[1..];
}

/// <param name="Permission">Null, or the arguments to start the backend with as administrator once the player agreed.</param>
public sealed record Question(IReadOnlyList<PlannedChange> Changes, IReadOnlyList<string> Warnings, IReadOnlyList<string>? Permission = null)
{
    public bool NeedsPermission => Permission is { Count: > 0 };
}

public sealed record Step(int Done, int Total, string Text);

/// <summary>A backend said no, or could not be understood.</summary>
public sealed class BackendException(string message, string code = "failed") : Exception(message)
{
    public string Code => code;
}
