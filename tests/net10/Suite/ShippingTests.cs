using System;
using Microsoft.AspNetCore.Http;
using Shipping;
using Xunit;

public class ShippingTests
{
    [Fact]
    public void ChargesForExtraItem()
    {
        Assert.Equal(4, new Postage().Calculate(3));
        Assert.Equal(2, Postage.Local(2));
        Assert.Equal(-1, Postage.Parse("invalid"));
        var request = new DefaultHttpContext().Request;
        request.Method = "GET";
        Assert.True(Postage.Valid(request));
    }

    [Fact, Trait("Category", "Slow")]
    public void OnlyIncludedWithoutFilter()
    {
        Assert.Equal(1, new Postage().Calculate(1));
        Assert.Equal(3, Postage.Local(-3));
        var queue = new Postage();
        Assert.Throws<OperationCanceledException>(() =>
            queue.Dispatch(1, () => throw new OperationCanceledException()));
        Assert.Equal(3, queue.Bonus);
    }
}
