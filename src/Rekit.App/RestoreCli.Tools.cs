namespace Rekit.App;

public static partial class RestoreCli
{
    public static Task<int> RevertAsync(string[] args) => NotYet();
    public static int Checklist(string[] args) => NotYet().Result;
    public static int Autounattend(string[] args) => NotYet().Result;
    public static int Verify(string[] args) => NotYet().Result;
    public static int NvidiaDiff(string[] args) => NotYet().Result;
    public static Task<int> ExportDriversAsync(string[] args) => NotYet();

    private static Task<int> NotYet()
    {
        Console.Error.WriteLine("Not in this build yet.");
        return Task.FromResult(2);
    }
}
