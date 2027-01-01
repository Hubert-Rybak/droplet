using System.Runtime.CompilerServices;

namespace Decisions;

public static class Prices
{
    // Both jumps can reach the same return. Tests exercise one input only.
    public static int Length(string? text, string? fallback) => (text ?? fallback ?? "").Length;

    public static int Adjust(int x) => x switch
    {
        < 0 => throw new ArgumentOutOfRangeException(nameof(x)),
        0 => 10,
        1 => 20,
        _ => x + 1,
    };

    public static int[] Filter(int[] values, int limit) =>
        values.Where(v =>
        {
            if (v == 0)
                return false;
            return v <= limit;
        }).ToArray();

    public static IEnumerable<int> Read(IEnumerable<int> values)
    {
        foreach (var value in values)
            if (value > 0) yield return value;
    }

    public static async IAsyncEnumerable<T> Stream<T>(IEnumerable<T> input,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        foreach (var item in input)
        {
            await Task.Yield();
            if (token.IsCancellationRequested)
                yield break;
            yield return item;
        }
    }

    public static async Task<int> Total(int[] values, IAsyncDisposable? lease = null)
    {
        await using var lifetime = lease;
        var total = 0;
        await foreach (var value in Stream(values))
            total += value;
        return total;
    }

    // Both methods intentionally share a source line and branch ordinals.
    public static int First(int x) => x > 0 ? 1 : 2; public static int Second(int x) => x > 0 ? 3 : 4;
}

public sealed class PriceLabel(string? currency)
{
    // The getter owns this line. The primary constructor owns both outcomes.
    public string Currency { get; } = currency ?? "USD";
}
