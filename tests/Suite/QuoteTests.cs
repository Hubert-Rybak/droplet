using Ledger;
using Xunit;

public class QuoteTests
{
    [Fact]
    public void ChargesThreePerItem() => Assert.Equal(12, Quote.Price(4));
}
