using Microsoft.Extensions.Logging;

namespace OnlineChatRoomWinClient.Infrastructure
{
    /// <summary>
    /// 将 SignalR / 框架日志桥接到 <see cref="FileLogger"/>，便于诊断连接断开等问题。
    /// </summary>
    public sealed class FileLoggerProvider : ILoggerProvider
    {
        private readonly LogLevel _minLevel;

        public FileLoggerProvider(LogLevel minLevel = LogLevel.Information)
        {
            _minLevel = minLevel;
        }

        public ILogger CreateLogger(string categoryName) => new FileLogAdapter(categoryName, _minLevel);

        public void Dispose() { }

        private sealed class FileLogAdapter : ILogger
        {
            private readonly string _category;
            private readonly LogLevel _minLevel;

            public FileLogAdapter(string category, LogLevel minLevel)
            {
                _category = category;
                _minLevel = minLevel;
            }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= _minLevel;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel)) return;
                var message = $"[{_category}] {formatter(state, exception)}";
                if (logLevel >= LogLevel.Error)
                {
                    FileLogger.Error(message, exception);
                }
                else
                {
                    FileLogger.Info(message);
                }
            }
        }
    }
}
