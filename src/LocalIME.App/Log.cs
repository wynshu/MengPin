using System.Text;

namespace LocalIME.App;

internal static class Log
{
    public static readonly bool Enabled = Environment.GetEnvironmentVariable("LOCALIME_DEBUG") == "1";
    private static readonly string? FilePath;

    static Log()
    {
        try
        {
            FilePath = Path.Combine(AppPaths.FindDataDir(), "ime.log");
        }
        catch
        {
            FilePath = null;
        }
    }

    public static void Write(string message)
    {
        if (FilePath == null) return;
        try
        {
            File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n", new UTF8Encoding(false));
        }
        catch
        {
        }
    }
}