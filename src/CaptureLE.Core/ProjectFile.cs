using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CaptureLE.Core;

/// <summary>Projet CaptureLE (.capturele) : l'image de base et les objets restent modifiables, comme un .snagx de Snagit.
/// Format : signature « CAPLE1 » puis du JSON compressé (GZip). Les types d'objets sont listés sur <see cref="IEditorObject"/>.</summary>
public static class ProjectFile
{
    public const string Extension = ".capturele";
    static readonly byte[] Magic = "CAPLE1"u8.ToArray();

    sealed record Project(PixelBuffer Base, IEditorObject[] Objects, ImageEffects Effects);

    static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter(), new PixelBufferConverter(), new MaskConverter() },
    };

    public static void Save(CaptureDocument doc, Stream output)
    {
        output.Write(Magic);
        using var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
        JsonSerializer.Serialize(gz, new Project(doc.Base, [.. doc.Objects], doc.Effects), Options);
    }

    /// <exception cref="InvalidDataException">Fichier qui n'est pas un projet CaptureLE, ou abîmé.</exception>
    public static CaptureDocument Load(Stream input)
    {
        var head = new byte[Magic.Length];
        if (input.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length || !head.AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Ce fichier n'est pas un projet CaptureLE.");
        try
        {
            using var gz = new GZipStream(input, CompressionMode.Decompress);
            var p = JsonSerializer.Deserialize<Project>(gz, Options) ?? throw new InvalidDataException("Projet vide.");
            return CaptureDocument.FromParts(p.Base, p.Objects, p.Effects);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("Projet CaptureLE abîmé : " + e.Message, e);
        }
    }

    sealed class PixelBufferConverter : JsonConverter<PixelBuffer>
    {
        sealed record Raw(int Width, int Height, byte[] Pixels); // byte[] ⇒ base64

        public override PixelBuffer Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions o)
        {
            var r = JsonSerializer.Deserialize<Raw>(ref reader) ?? throw new JsonException();
            return new PixelBuffer(r.Width, r.Height, r.Pixels);
        }

        public override void Write(Utf8JsonWriter writer, PixelBuffer v, JsonSerializerOptions o) =>
            JsonSerializer.Serialize(writer, new Raw(v.Width, v.Height, v.Pixels));
    }

    /// <summary>Masque de remplissage : un octet par pixel en base64 (GZip le réduit ensuite), plutôt que des millions de « true ».</summary>
    sealed class MaskConverter : JsonConverter<bool[]>
    {
        public override bool[] Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions o) =>
            [.. reader.GetBytesFromBase64().Select(b => b != 0)];

        public override void Write(Utf8JsonWriter writer, bool[] v, JsonSerializerOptions o) =>
            writer.WriteBase64StringValue(v.Select(b => (byte)(b ? 1 : 0)).ToArray());
    }
}
