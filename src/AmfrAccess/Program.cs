namespace AmfrAccess;

internal static class Program
{
    private static int Main()
    {
        try
        {
            new AccessMod().Run();
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Fatal error: " + ex);
            return 1;
        }
    }
}
