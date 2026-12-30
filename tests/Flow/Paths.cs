namespace Flow;

public static class Paths
{
    public static int Select(int x)
    {
        switch (x)
        {
            case 0: return 7;
            case 1: return 1;
            case 2: return 8;
            case 3: return 3;
            case 4: return 0;
            case 5: return 5;
            default: return -1;
        }
    }

    public static int Filter(int x)
    {
        try
        {
            return 12 / x;
        }
        catch (DivideByZeroException) when (x == 0)
        {
            return 0;
        }
        finally
        {
            GC.KeepAlive(x);
        }
    }

    public static async Task<int> Fetch()
    {
        await Task.Yield();
        return Select(3);
    }
}
