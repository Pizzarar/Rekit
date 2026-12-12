using Rebuild.Core.Abstractions;
using Rebuild.Core.Models;
using Rebuild.Core.Paths;

namespace Rebuild.Recipes;

public static class RecipeMatcher
{
    public static bool Matches(Recipe r, AppEntry app)
    {
        var m = r.Match;
        if (m.WingetId is not null && app.WingetId is not null &&
            string.Equals(m.WingetId, app.WingetId, StringComparison.OrdinalIgnoreCase))
            return true;
        if (m.DisplayName is not null && PathUtil.GlobMatch(app.Name, m.DisplayName))
            return m.Publisher is null || (app.Publisher is not null && PathUtil.GlobMatch(app.Publisher, m.Publisher));
        return false;
    }

    /// <summary>Attach matching recipe ids to apps. Returns recipes that matched via pathExists only (apps without an uninstall entry).</summary>
    public static List<Recipe> Apply(IEnumerable<Recipe> recipes, IList<AppEntry> apps, IFileSystem fs, PathTokens tokens)
    {
        var pathOnly = new List<Recipe>();
        foreach (var r in recipes)
        {
            var hit = false;
            foreach (var app in apps)
            {
                if (!Matches(r, app)) continue;
                hit = true;
                if (!app.Recipes.Contains(r.Id, StringComparer.OrdinalIgnoreCase)) app.Recipes.Add(r.Id);
                if (r.Installer is not null) app.HasInstallerRecipe = true;
            }
            if (!hit && r.Match.PathExists is not null)
            {
                var p = tokens.Expand(r.Match.PathExists);
                if (fs.DirectoryExists(p) || fs.FileExists(p)) pathOnly.Add(r);
            }
        }
        return pathOnly;
    }
}
