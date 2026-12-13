using CommunityToolkit.Mvvm.ComponentModel;
using Rekit.Core.Models;
using Rekit.Inventory.Matching;

namespace Rekit.App.ViewModels;

/// <summary>One line of the Apps table. Edits write straight through to the scanned <see cref="AppEntry"/>.</summary>
public sealed class AppRow : ObservableObject
{
    private readonly MatchConfidence _originalMatch;
    private readonly string? _originalMethod;

    public AppRow(AppEntry e)
    {
        E = e;
        _originalMatch = e.Match;
        _originalMethod = e.MatchMethod;
    }

    public AppEntry E { get; }

    public bool Include
    {
        get => E.Include;
        set { if (E.Include != value) { E.Include = value; OnPropertyChanged(); } }
    }

    public string Name => E.Name;
    public string Publisher => E.Publisher ?? "";
    public string Version => E.Version ?? "";
    public string Category => E.Category.ToString();
    public string Tier => E.Tier.ToString();

    public string Source => E.Category == AppCategory.Portable ? "portable"
        : E.WingetId is not null ? E.WingetSource ?? "winget"
        : E.HasInstallerRecipe ? "recipe" : "manual";

    /// <summary>Editable: type a winget or Store id to fix a match, or clear it to make the app manual.</summary>
    public string WingetId
    {
        get => E.WingetId ?? "";
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (v == E.WingetId) return;
            E.WingetId = v;
            E.WingetSource = v is null ? null : IsStoreId(v) ? "msstore" : "winget";
            E.Match = MatchConfidence.Confirmed;
            E.MatchMethod = v is null ? "set to manual on review" : "edited on review";
            E.MatchScore = 1;
            AppMatcher.AssignTier(E);
            RaiseAll();
        }
    }

    public bool NeedsConfirm => _originalMatch == MatchConfidence.Likely;

    public bool Confirmed
    {
        get => E.Match == MatchConfidence.Confirmed;
        set
        {
            if (value == Confirmed) return;
            if (value) E.Match = MatchConfidence.Confirmed;
            else { E.Match = _originalMatch == MatchConfidence.Confirmed ? MatchConfidence.Likely : _originalMatch; E.MatchMethod = _originalMethod; }
            RaiseAll();
        }
    }

    public bool Pin
    {
        get => E.PinVersion;
        set { if (E.PinVersion != value) { E.PinVersion = value; OnPropertyChanged(); } }
    }

    public string MatchText => E.Match switch
    {
        MatchConfidence.None => E.Category == AppCategory.Portable ? "" : "no match",
        _ => $"{E.Match.ToString().ToLowerInvariant()} ({E.MatchMethod})",
    };

    public string Notes => string.Join("; ",
        E.Recipes.Select(r => "recipe: " + r)
            .Concat(E.Notes)
            .Concat(E.LocalInstallers.Select(l => "installer in Downloads: " + System.IO.Path.GetFileName(l))));

    /// <summary>Date the app was last opened, or "unknown" when Windows has no record of it.</summary>
    public string LastUsed => E.LastUsedUtc is null ? "unknown" : Rekit.Core.Text.Format.Date(E.LastUsedUtc);

    public string LastUsedTip => E.LastUsedUtc is null
        ? "Windows has no record of this app starting: it wasn't started from Start, the taskbar or Explorer, and it isn't in Prefetch (only readable as administrator). Unknown apps are never left out for this."
        : $"From {E.LastUsedSource}. Start menu, taskbar and Explorer history records programs started that way; Windows Prefetch records every program start but keeps only the last 1,024.";

    public bool Unused => E.Unused;
    public long? Size => E.SizeBytes;

    public static bool IsStoreId(string id) => id.Length == 12 && id.All(char.IsLetterOrDigit) && !id.Contains('.');

    public void RaiseAll() => OnPropertyChanged(string.Empty);
}

public sealed class ConfigRow(ConfigSuggestion s) : ObservableObject
{
    public ConfigSuggestion S { get; } = s;

    public bool Include
    {
        get => S.Include;
        set { if (S.Include != value) { S.Include = value; OnPropertyChanged(); } }
    }

    public string App => S.AppName ?? "(no app matched)";
    public string Path => S.TokenPath;
    public long Size => S.SizeBytes;
    public long Skipped => S.ExcludedBytes;
    public DateTime? Modified => S.LastModifiedUtc;
    public string Reason => S.CoveredByRecipe is { } r ? $"Already covered by recipe {r}" : S.MatchReason;
    public string Score => S.Score.ToString("0.00");
}

public sealed class UserFolderRow(UserFolderEntry u) : ObservableObject
{
    public UserFolderEntry U { get; } = u;

    public bool Include
    {
        get => U.Include;
        set { if (U.Include != value) { U.Include = value; OnPropertyChanged(); } }
    }

    public bool CanToggle => U.OnOsDrive && !U.InOneDrive;
    public string Name => U.Name;
    public string Path => U.Path;
    public long Size => U.SizeBytes;
    public long Files => U.FileCount;
    public string Action => U.Action;
}

/// <summary>One big file or folder on the OS drive. Include only applies to things the bundle copies.</summary>
public sealed class BigItemRow(BigItem b) : ObservableObject
{
    public BigItem B { get; } = b;

    public bool Include
    {
        get => B.Include;
        set { if (B.Include != value) { B.Include = value; OnPropertyChanged(); OnPropertyChanged(nameof(What)); } }
    }

    public bool CanToggle => B.CopiedByRekit;
    public string Path => B.Path + (B.IsFolder ? "\\" : "");
    public string Kind => B.IsFolder ? "Folder" : "File";
    public long Size => B.SizeBytes;
    public DateTime? Modified => B.LastWriteUtc;
    public string Area => B.Area;
    public string What => B.CopiedByRekit && !B.Include ? "Left out of the bundle" : B.WhatHappens;
    public string Hint => B.Hint ?? "";
    public bool Leftover => B.Leftover;

    public void RaiseAll() => OnPropertyChanged(string.Empty);
}
