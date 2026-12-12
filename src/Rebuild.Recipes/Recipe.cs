using YamlDotNet.Serialization;

namespace Rebuild.Recipes;

/// <summary>One YAML file per app in recipes/ (spec §6).</summary>
public sealed class Recipe
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public RecipeMatch Match { get; set; } = new();
    /// <summary>Tier C: vendor installer downloaded during capture (M3).</summary>
    public RecipeInstaller? Installer { get; set; }
    public RecipeCapture Capture { get; set; } = new();
    public RecipeRestore Restore { get; set; } = new();
    public List<string> Exclude { get; set; } = new();
    /// <summary>Optional supported version range, e.g. ">=1.80" (spec §14 config drift).</summary>
    public string? Versions { get; set; }
    /// <summary>"starter", "user" or "suggested". Not read from YAML.</summary>
    [YamlIgnore] public string Origin { get; set; } = "user";
    [YamlIgnore] public string? SourcePath { get; set; }
}

public sealed class RecipeMatch
{
    public string? WingetId { get; set; }
    /// <summary>Glob against the registry DisplayName, e.g. "MSI Afterburner*".</summary>
    public string? DisplayName { get; set; }
    public string? Publisher { get; set; }
    /// <summary>Match when this path exists (for apps with no uninstall entry, like RuneLite's .runelite).</summary>
    public string? PathExists { get; set; }
}

public sealed class RecipeInstaller
{
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string? Args { get; set; }
    /// <summary>machine or user (per-user installers run de-elevated, spec §10).</summary>
    public string Scope { get; set; } = "machine";
}

public sealed class RecipeCapture
{
    public List<RecipePath> Files { get; set; } = new();
    public List<string> Registry { get; set; } = new();
    public List<RecipeCommand> Commands { get; set; } = new();
}

public sealed class RecipePath
{
    public string Path { get; set; } = "";
    public bool Optional { get; set; }
}

public sealed class RecipeCommand
{
    public string Run { get; set; } = "";
    /// <summary>File in the bundle the command's output is saved to.</summary>
    public string? Output { get; set; }
}

public sealed class RecipeRestore
{
    public List<string> RequiresAppClosed { get; set; } = new();
    public bool RequiresFirstRun { get; set; }
    public bool PathRewrite { get; set; } = true;
    public List<RecipeCommand> Commands { get; set; } = new();
}
