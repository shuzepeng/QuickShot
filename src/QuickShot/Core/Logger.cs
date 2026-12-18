using System.IO;

namespace QuickShot.Core;

public static class Logger
{
    private static readonly object Gate = new();
    private static string LogPath => Path.Combine(AppSettings.Dir, "logs", "app.log");

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(string msg, Exception? ex = null) =>
        Write("ERROR", msg + (ex == null ? "" : " | " + ex));

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { /* 日志失败不影响主流程 */ }
    }
}
