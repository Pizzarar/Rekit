using Rebuild.Core.Models;

namespace Rebuild.Recipes;

/// <summary>Turns a ticked recipe-suggester row into a generic copy-folder recipe the user can edit later.</summary>
public static class SuggestedRecipeFactory
{
    public static Recipe FromSuggestion(ConfigSuggestion s) => new()
    {
        Id = s.Id,
        Name = s.AppName is null ? $"Config: {s.TokenPath}" : $"{s.AppName} config",
        Match = new RecipeMatch { PathExists = s.TokenPath },
        Capture = new RecipeCapture { Files = { new RecipePath { Path = s.TokenPath } } },
        Restore = new RecipeRestore { PathRewrite = true },
        Exclude = s.Excludes.ToList(),
    };
}
