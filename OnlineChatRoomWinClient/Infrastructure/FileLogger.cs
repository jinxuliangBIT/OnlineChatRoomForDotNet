using System.IO;

namespace OnlineChatRoomWinClient.Infrastructure
{
    /// <summary>
    /// 轻量文件日志，写入 %LocalAppData%\OnlineChatRoomWinClient\logs\client-yyyyMMdd.log。
    /// 线程安全，写入失败时静默忽略，避免影响主流程。
    /// </summary>
    public static class FileLogger
    {
        private static readonly object _lock = new();
        private static readonly string LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnlineChatRoomWinClient",
            "logs");

        static FileLogger()
        {
            Directory.CreateDirectory(LogDirectory);
        }

        public static void Info(string message) => Write("INFO", message, null);

        public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

        private static void Write(string level, string message, Exception? ex)
        {
            try
            {
                lock (_lock)
                {
                    var path = Path.Combine(LogDirectory, $"client-{DateTime.Now:yyyyMMdd}.log");
                    var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
                    if (ex is not null)
                    {
                        line += Environment.NewLine + ex;
                    }
                    File.AppendAllText(path, line + Environment.NewLine);
                }
            }
            catch
            {
                // 日志写入失败不应影响业务
            }
        }
    }
}
