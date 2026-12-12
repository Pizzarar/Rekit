namespace Rebuild.Core.Models;

/// <summary>How an app will come back on the new install (spec §5).</summary>
public enum Tier
{
    /// <summary>winget community repo.</summary>
    A,
    /// <summary>Microsoft Store via winget (--source msstore).</summary>
    B,
    /// <summary>Curated recipe with a hash-checked vendor installer.</summary>
    C,
    /// <summary>Unmatched: manual reinstall, listed on the checklist.</summary>
    D,
    /// <summary>Portable folder copied back to its original path.</summary>
    E,
}

public enum AppCategory
{
    App,
    Runtime,
    StoreApp,
    Portable,
    /// <summary>GPU/chipset/audio driver packages. Spec §8: install fresh from the vendor.</summary>
    DriverPackage,
}

public enum MatchConfidence
{
    /// <summary>No winget match.</summary>
    None,
    /// <summary>Found by heuristics or winget search. Needs a human to confirm on the review screen.</summary>
    Likely,
    /// <summary>Correlated by winget itself (export / list), or confirmed by the user earlier.</summary>
    Exact,
    /// <summary>Confirmed (or set) by the user in this or an earlier review.</summary>
    Confirmed,
}

public enum InstallScope
{
    Unknown,
    Machine,
    User,
}

public enum Severity
{
    Info,
    Warning,
    Error,
}
