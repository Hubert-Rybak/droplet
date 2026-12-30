namespace Ledger;

public static class Quote
{
    public static int Price(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        return count * 3;
    }

    public static int Unused() => 77;

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public static async System.Threading.Tasks.Task<int> HiddenAsync()
    {
        await System.Threading.Tasks.Task.Yield();
        return 42;
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public static int Excluded() => 99;
}
