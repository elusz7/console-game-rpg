using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace ConsoleGame.Diagnostics.Random;

// One instance per simulation; synchronous, non-reentrant use only.
public sealed class DiagnosticCanonicalJsonWriter : IDisposable
{
    private readonly ArrayBufferWriter<byte> _buffer = new(4096);
    private readonly Utf8JsonWriter _writer;
    private readonly List<List<PropertyEntry>> _propertiesByDepth = new();
    private bool _disposed;

    private readonly record struct PropertyEntry(string Name, JsonElement Value, int Index);

    private static readonly Comparison<PropertyEntry> PropertyOrder = static (left, right) =>
    {
        var comparison = StringComparer.Ordinal.Compare(left.Name, right.Name);
        return comparison != 0 ? comparison : left.Index.CompareTo(right.Index);
    };

    public DiagnosticCanonicalJsonWriter() => _writer = new Utf8JsonWriter(_buffer);

    // The returned span remains valid only until the next Write or Dispose.
    public ReadOnlySpan<byte> Write(JsonElement element)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _buffer.ResetWrittenCount();
        _writer.Reset(_buffer);
        WriteCanonical(element, 0);
        _writer.Flush();
        return _buffer.WrittenSpan;
    }

    private void WriteCanonical(JsonElement element, int objectDepth)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                WriteObject(element, objectDepth);
                break;

            case JsonValueKind.Array:
                _writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) WriteCanonical(item, objectDepth);
                _writer.WriteEndArray();
                break;

            case JsonValueKind.Number:
                WriteCanonicalNumber(element);
                break;

            default:
                element.WriteTo(_writer);
                break;
        }
    }
    
    private void WriteCanonicalNumber(JsonElement element)
    {
        if (element.TryGetInt64(out var integer))
        {
            _writer.WriteNumberValue(integer);
            return;
        }

        if (element.TryGetDecimal(out var number))
        {
            var normalized = number == 0m ? "0" : number.ToString("G29", CultureInfo.InvariantCulture);
            _writer.WriteRawValue(normalized);
            return;
        }

        element.WriteTo(_writer);
    }

    private void WriteObject(JsonElement element, int depth)
    {
        while (_propertiesByDepth.Count <= depth) _propertiesByDepth.Add(new List<PropertyEntry>());
        var properties = _propertiesByDepth[depth];
        try
        {
            // Decode each name once. Original index makes the sort stable even
            // for duplicate names, matching OrderBy(..., StringComparer.Ordinal).
            foreach (var property in element.EnumerateObject()) properties.Add(new PropertyEntry(property.Name, property.Value, properties.Count));
            if (properties.Count > 1) properties.Sort(PropertyOrder);

            _writer.WriteStartObject();
            foreach (var property in properties)
            {
                _writer.WritePropertyName(property.Name);
                WriteCanonical(property.Value, depth + 1);
            }
            _writer.WriteEndObject();
        }
        finally
        {
            // Release references to names and the caller's JsonDocument while
            // retaining list capacity for the next object at this depth.
            properties.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        // Discard any partial output left by an unsuccessful write.
        _writer.Reset(_buffer);
        _writer.Dispose();
        _buffer.ResetWrittenCount();
        _propertiesByDepth.Clear();
        _disposed = true;
    }
}
