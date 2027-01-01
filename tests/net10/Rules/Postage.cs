using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Http;

namespace Shipping;

[AttributeUsage(AttributeTargets.Method)]
public sealed class OmitAttribute : Attribute;

public sealed class Postage
{
    public int Bonus { get; set; } = 1;

    // A hit on the return by fall-through must not imply a taken jump.
    public int Calculate(int quantity)
    {
        if (quantity > 1)
            quantity += Bonus;
        return quantity;
    }

    public static bool Valid(HttpRequest request) =>
        request.Method is "GET" or "POST";

    public static int Local(int value)
    {
        return Adjust(value);

        static int Adjust(int x) => x > 0 ? x : -x;
    }

    public static int Parse(string input)
    {
        try
        {
            return int.Parse(input);
        }
        catch (FormatException)
        {
            return input.Length > 0 ? -1 : -2;
        }
    }

    // Release emits an open-ended finally and a jump to the instruction
    // immediately before try. Older collectors can emit invalid IL for this
    // shape. Only the unfiltered 10.1.1 Console check runs this method.
    [Omit]
    public void Dispatch(int priority, Action send)
    {
        while (true)
        {
            if (priority > 0) Bonus++;
            try
            {
                send();
            }
            finally
            {
                Bonus++;
            }
        }
    }

    [ExcludeFromCodeCoverage]
    public static int Omitted() => 23;

    [Omit]
    public static async Task<int> Background()
    {
        await Task.Delay(1);
        return 37;
    }
}

public sealed class Infrastructure
{
    public int Status(bool live) => live ? 200 : 503;
}
