namespace Bergdahl.MqttPad.Core.Topics;

/// <summary>
/// Orders topic levels for display: case-insensitive, with numbers compared by value so that
/// <c>sensor2</c> comes before <c>sensor10</c>. Names that only differ in case are ordered by case
/// so the order is stable.
/// </summary>
public sealed class TopicNameComparer : IComparer<string>
{
    public static TopicNameComparer Instance { get; } = new();

    internal static IComparer<TopicNode> Nodes { get; } =
        Comparer<TopicNode>.Create((a, b) => Instance.Compare(a.Name, b.Name));

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        var result = CompareNatural(x, y);
        return result != 0 ? result : string.CompareOrdinal(x, y);
    }

    private static int CompareNatural(string x, string y)
    {
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var result = CompareNumbers(x, ref i, y, ref j);
                if (result != 0) return result;
                continue;
            }

            var c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
            if (c != 0) return c;
            i++;
            j++;
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }

    // Compares the runs of digits starting at i and j by value, without parsing, so any length works.
    private static int CompareNumbers(string x, ref int i, string y, ref int j)
    {
        var startX = i;
        var startY = j;
        while (i < x.Length && char.IsAsciiDigit(x[i])) i++;
        while (j < y.Length && char.IsAsciiDigit(y[j])) j++;

        var digitsX = x.AsSpan(startX, i - startX).TrimStart('0');
        var digitsY = y.AsSpan(startY, j - startY).TrimStart('0');
        if (digitsX.Length != digitsY.Length) return digitsX.Length.CompareTo(digitsY.Length);

        var result = digitsX.SequenceCompareTo(digitsY);
        if (result != 0) return Math.Sign(result);

        // Same value: fewer leading zeros first, so "1" comes before "01".
        return (i - startX).CompareTo(j - startY);
    }
}
