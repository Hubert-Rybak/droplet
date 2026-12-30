using Ledger;

if (Quote.Price(4) != 12) return 7;
if (args.Contains("negative"))
{
    try { Quote.Price(-1); return 8; }
    catch (ArgumentOutOfRangeException) { }
}
if (args.Contains("flow"))
{
    var expected = new[] { 7, 1, 8, 3, 0, 5, -1 };
    Parallel.For(0, 7000, i =>
    {
        if (Flow.Paths.Select(i % 7) != expected[i % 7]) throw new Exception();
    });
    if (Flow.Paths.Filter(0) != 0 || Flow.Paths.Filter(2) != 6 ||
        await Flow.Paths.Fetch() != 3 || Flow.Other.Twice(8) != 16) return 9;
}
if (args.Contains("hot"))
{
    long sum = 0;
    for (int i = 0; i < 20_000_000; i++) sum += Quote.Price(i);
    if (sum != 599_999_970_000_000L) return 10;
}
return args.Contains("fail") ? 17 : 0;
