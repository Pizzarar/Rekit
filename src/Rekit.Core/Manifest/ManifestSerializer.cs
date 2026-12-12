using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rekit.Core.Manifest;

public static class ManifestSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(RekitManifest m) => JsonSerializer.Serialize(m, Options);

    public static RekitManifest Deserialize(string json)
    {
        var m = JsonSerializer.Deserialize<RekitManifest>(json, Options) ?? throw new InvalidDataException("Empty manifest.");
        if (m.Schema > RekitManifest.CurrentSchema)
            throw new InvalidDataException($"manifest.json schema {m.Schema} is newer than this Rekit understands ({RekitManifest.CurrentSchema}).");
        return m;
    }
}
