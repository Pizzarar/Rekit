using System.Reflection;
using Rebuild.Core.Abstractions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Rebuild.Recipes;

public sealed record RecipeLoadError(string Source, string Message);

public sealed class RecipeSet
{
    public List<Recipe> Recipes { get; } = new();
    public List<RecipeLoadError> Errors { get; } = new();
}

public static class RecipeLoader
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    private static readonly ISerializer Serializer = new SerializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitEmptyCollections | DefaultValuesHandling.OmitNull)
        .Build();

    public static Recipe Parse(string yaml, string source)
    {
        var r = Deserializer.Deserialize<Recipe>(yaml) ?? throw new InvalidDataException("Empty recipe.");
        if (string.IsNullOrWhiteSpace(r.Id)) throw new InvalidDataException("Recipe has no id.");
        if (r.Match.WingetId is null && r.Match.DisplayName is null && r.Match.PathExists is null)
            throw new InvalidDataException($"Recipe {r.Id} has no match rule (wingetId, displayName or pathExists).");
        if (r.Installer is not null)
        {
            if (!r.Installer.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Recipe {r.Id}: installer url must be https (spec §12).");
            if (r.Installer.Sha256.Length != 64 || !r.Installer.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException($"Recipe {r.Id}: installer sha256 must be 64 hex characters.");
        }
        r.SourcePath = source;
        return r;
    }

    public static string ToYaml(Recipe r) => Serializer.Serialize(r);

    /// <summary>Recipes shipped inside Rebuild.exe.</summary>
    public static RecipeSet LoadStarter()
    {
        var set = new RecipeSet();
        var asm = typeof(RecipeLoader).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("Rebuild.Recipes.Starter.", StringComparison.Ordinal)).Order())
        {
            try
            {
                using var s = asm.GetManifestResourceStream(name)!;
                using var rd = new StreamReader(s);
                var r = Parse(rd.ReadToEnd(), name);
                r.Origin = "starter";
                set.Recipes.Add(r);
            }
            catch (Exception ex)
            {
                set.Errors.Add(new RecipeLoadError(name, ex.Message));
            }
        }
        return set;
    }

    /// <summary>
    /// Starter recipes plus the user's recipes folder. A user recipe with the same id replaces the starter one.
    /// </summary>
    public static RecipeSet LoadAll(IFileSystem fs, IEnumerable<string> userFolders)
    {
        var set = LoadStarter();
        foreach (var folder in userFolders.Where(fs.DirectoryExists))
        {
            foreach (var e in FsWalker.Files(fs, folder, 2).Where(e => e.Name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var r = Parse(fs.ReadAllText(e.FullPath), e.FullPath);
                    r.Origin = e.FullPath.Contains("\\suggested\\", StringComparison.OrdinalIgnoreCase) ? "suggested" : "user";
                    set.Recipes.RemoveAll(x => x.Id.Equals(r.Id, StringComparison.OrdinalIgnoreCase));
                    set.Recipes.Add(r);
                }
                catch (Exception ex)
                {
                    set.Errors.Add(new RecipeLoadError(e.FullPath, ex.Message));
                }
            }
        }
        return set;
    }
}
