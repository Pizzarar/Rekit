using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rebuild.Core.Manifest;

public static class ManifestSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(RebuildManifest m) => JsonSerializer.Serialize(m, Options);

    public static RebuildManifest Deserialize(string json)
    {
        var m = JsonSerializer.Deserialize<RebuildManifest>(json, Options) ?? throw new InvalidDataException("Empty manifest.");
        if (m.Schema > RebuildManifest.CurrentSchema)
            throw new InvalidDataException($"manifest.json schema {m.Schema} is newer than this Rebuild understands ({RebuildManifest.CurrentSchema}).");
        return m;
    }
}
