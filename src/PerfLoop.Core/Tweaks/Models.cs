namespace PerfLoop.Core.Tweaks;

public enum Risk { Low, Medium, High }
public enum Profile { Safe = 0, Gaming = 1, Extreme = 2 }
/// <summary>Honest expectation of what a tweak does for games. We have no tweak whose FPS gain is independently proven for every PC.</summary>
public enum Impact { Small, Situational, Quality, Unproven }

public sealed record RegistryOp(string Path, string Name, string Type, string Value)
{
    public const string RemoveEntry = "<RemoveEntry>";
}

public sealed record ServiceOp(string Name, string Startup);

/// <summary>A fixed, reviewed command with its exact opposite (e.g. powercfg /hibernate off|on). Only whitelisted executables run.</summary>
public sealed record CommandOp(string Exe, string ApplyArgs, string UndoArgs);

/// <summary>A reversible system change. Registry + service + power-plan operations only (no free-form scripts).</summary>
public sealed class Tweak
{
    public string Id { get; init; } = "";
    public string Source { get; init; } = "perfloop";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public Risk Risk { get; init; } = Risk.Low;
    public Profile MinProfile { get; init; } = Profile.Safe;
    public string[] Tags { get; init; } = Array.Empty<string>();
    public List<RegistryOp> Registry { get; init; } = new();
    public List<ServiceOp> Services { get; init; } = new();
    public List<CommandOp> Commands { get; init; } = new();
    /// <summary>If set, activates this power scheme GUID (previous one is journaled).</summary>
    public string? PowerScheme { get; init; }
    public string Note { get; init; } = "";
    /// <summary>Plain explanation of what the tweak changes in Windows and what that does (Arabic, shown under "كيف يشتغل؟").</summary>
    public string How { get; set; } = "";
    public Impact Impact { get; init; } = Impact.Small;
    /// <summary>One honest sentence on expected effect + what the evidence says (Arabic, shown to the user).</summary>
    public string Evidence { get; init; } = "";
    /// <summary>Hidden on laptops (battery/thermals).</summary>
    public bool LaptopUnsafe { get; init; }
    /// <summary>Windows build the setting first exists in (0 = any). Below it the tweak is not offered, because writing it would change nothing.</summary>
    public int MinWindowsBuild { get; init; }
}

/// <summary>What one applied tweak changed, so it can be undone exactly.</summary>
public sealed class UndoRecord
{
    public string TweakId { get; set; } = "";
    public DateTime AppliedUtc { get; set; } = DateTime.UtcNow;
    public List<RegUndo> Registry { get; set; } = new();
    public List<SvcUndo> Services { get; set; } = new();
    public string? PreviousPowerScheme { get; set; }
    public List<CmdUndo> Commands { get; set; } = new();
}

public sealed class CmdUndo { public string Exe { get; set; } = ""; public string Args { get; set; } = ""; }

public sealed class RegUndo
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Existed { get; set; }
    public string Kind { get; set; } = "";   // RegistryValueKind name
    public string Data { get; set; } = "";   // string form (binary = base64)
}

public sealed class SvcUndo
{
    public string Name { get; set; } = "";
    public bool Existed { get; set; }
    public string Startup { get; set; } = ""; // Automatic / AutomaticDelayedStart / Manual / Disabled
}
