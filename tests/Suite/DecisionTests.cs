using System.Threading.Tasks;
using Decisions;
using Xunit;

public class DecisionTests
{
    [Fact]
    public async Task EvaluatesDecisions()
    {
        Assert.Equal(4, Prices.Length("text", null));
        Assert.Equal(20, Prices.Adjust(1));
        Assert.Equal(new[] { 1 }, Prices.Filter(new[] { 1, 5 }, 2));
        Assert.Equal(new[] { 1, 2 }, Prices.Read(new[] { 1, -3, 2 }));
        Assert.Equal(6, await Prices.Total(new[] { 1, 2, 3 }));
        // Only the second method supplies a hit to the shared branch key.
        Assert.Equal(3, Prices.Second(1));
    }
}
