namespace AFMReforge.App;

public static class Browser
{
    public static void Open(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            Console.WriteLine($"Open {url} in a browser. ({e.Message})");
        }
    }
}
