using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Bergdahl.MqttPad.Core.Payloads;

/// <summary>A payload parsed as JSON.</summary>
/// <param name="IsValid">True when the payload is valid JSON.</param>
/// <param name="Formatted">The JSON, indented, when valid.</param>
/// <param name="Error">Why the payload isn't valid JSON, when it isn't.</param>
/// <param name="RootKind">The kind of the top-level value, when valid.</param>
public sealed record JsonPayload(bool IsValid, string? Formatted, string? Error, JsonValueKind RootKind)
{
    private static readonly JsonDocumentOptions ParseOptions = new()
    {
        // Payloads written by hand or by small devices often have these; show them rather than refuse.
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly JsonWriterOptions WriteOptions = new()
    {
        Indented = true,
        // Keep non-ASCII text readable instead of escaping it as \uXXXX.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>True for an object or an array, the JSON that's worth showing as JSON by default.</summary>
    public bool IsStructured => IsValid && RootKind is JsonValueKind.Object or JsonValueKind.Array;

    public static JsonPayload Parse(ReadOnlyMemory<byte> payload)
    {
        var bytes = payload;
        if (Utf8Bom.Strip(bytes.Span).Length != bytes.Length)
        {
            bytes = bytes[3..];
        }

        if (bytes.IsEmpty)
        {
            return Invalid("The payload is empty.");
        }

        try
        {
            using var document = JsonDocument.Parse(bytes, ParseOptions);
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer, WriteOptions))
            {
                document.WriteTo(writer);
            }

            return new JsonPayload(true, Encoding.UTF8.GetString(buffer.WrittenSpan), null, document.RootElement.ValueKind);
        }
        catch (JsonException ex)
        {
            return Invalid(ex.Message);
        }
    }

    /// <summary>Checks that text is valid JSON, for the publish pane.</summary>
    public static JsonPayload Parse(string text) => Parse(Encoding.UTF8.GetBytes(text));

    private static JsonPayload Invalid(string error) => new(false, null, error, JsonValueKind.Undefined);
}
