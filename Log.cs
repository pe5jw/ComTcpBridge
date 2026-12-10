namespace ComTcpBridge;

static class Log
{
    static readonly object Gate = new();
    public static string FilePath => Path.Combine(AppConfig.DataDir, "log.txt");

    public static void Write(string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppConfig.DataDir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 512 * 1024)
                    File.Delete(FilePath);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {msg}{Environment.NewLine}");
            }
        }
        catch { /* logging mag nooit crashen */ }
    }
}
