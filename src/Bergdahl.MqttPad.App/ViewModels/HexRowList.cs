using System.Collections;
using Bergdahl.MqttPad.Core.Payloads;

namespace Bergdahl.MqttPad.App.ViewModels;

/// <summary>
/// The rows of a hex dump as a read-only list that formats each row only when asked for it,
/// so a virtualizing list only formats the rows on screen.
/// </summary>
public sealed class HexRowList(ReadOnlyMemory<byte> payload) : IList, IReadOnlyList<HexRow>
{
    public static HexRowList Empty { get; } = new(ReadOnlyMemory<byte>.Empty);

    public int Count { get; } = HexDump.RowCount(payload.Length);

    public HexRow this[int index] => HexDump.FormatRow(payload.Span, index);

    object? IList.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    public IEnumerator<HexRow> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool IsReadOnly => true;

    public bool IsFixedSize => true;

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public bool Contains(object? value) => IndexOf(value) >= 0;

    // Rows are values; find one by its offset.
    public int IndexOf(object? value)
        => value is HexRow row && int.TryParse(row.Offset, System.Globalization.NumberStyles.HexNumber, null, out var offset)
           && offset % HexDump.BytesPerRow == 0 && offset / HexDump.BytesPerRow < Count
            ? offset / HexDump.BytesPerRow
            : -1;

    public void CopyTo(Array array, int index)
    {
        for (var i = 0; i < Count; i++)
        {
            array.SetValue(this[i], index + i);
        }
    }

    public int Add(object? value) => throw new NotSupportedException();

    public void Clear() => throw new NotSupportedException();

    public void Insert(int index, object? value) => throw new NotSupportedException();

    public void Remove(object? value) => throw new NotSupportedException();

    public void RemoveAt(int index) => throw new NotSupportedException();
}
