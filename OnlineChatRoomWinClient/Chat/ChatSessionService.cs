using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OnlineChatRoomWinClient.Infrastructure;
using System.Net.Http;
using System.Net.Http.Json;

namespace OnlineChatRoomWinClient.Chat
{
    public class ChatSessionService : IChatSessionService
    {
#if DEBUG
        private const string HubUrl = "https://localhost:7021/messageHub";
        private const string UserNameApiUrl = "https://localhost:7021/api/username";
#else
        private const string HubUrl = "https://jinxuliang.com/OnlineChatRoomServer/messageHub";
        private const string UserNameApiUrl = "https://jinxuliang.com/OnlineChatRoomServer/api/username";
#endif

        private readonly HttpClient _httpClient;
        private HubConnection? _connection;
        private bool _disposed;
        private CancellationTokenSource? _refreshDebounceCts;

        private static readonly IConfiguration Configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .Build();

        private static LogLevel FileMinLogLevel =>
            Enum.TryParse<LogLevel>(Configuration["Logging:FileMinLevel"], true, out var level)
                ? level
                : LogLevel.Information;

        /// <summary>服务端 RenameResult.Message 中表示改名成功的固定文案。</summary>
        private const string RenameSuccessMessage = "改名成功";

        public bool IsConnected => _connection?.State == HubConnectionState.Connected;
        public string? UserName { get; private set; }

        public event Action<string, string>? MessageReceived;
        public event Action<string, byte[], string>? ImageReceived;
        public event Action<string, byte[], string>? AudioReceived;
        public event Action<string>? UserOnline;
        public event Action<string>? UserOffline;
        public event Action<string, string>? UserRenamed;
        public event Action<Exception?>? ConnectionClosed;
        public event Action<IReadOnlyList<string>>? OnlineUsersUpdated;

        public ChatSessionService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task InitializeAsync()
        {
            try
            {
                var response = await _httpClient.GetFromJsonAsync<UserNameResponse>(UserNameApiUrl + "?clientType=PC");
                if (!string.IsNullOrEmpty(response?.UserName))
                {
                    UserName = response.UserName;
                }
            }
            catch
            {
                // Silently fail; will retry on ConnectAsync
            }
        }

        public async Task ConnectAsync()
        {
            if (IsConnected) return;

            if (string.IsNullOrEmpty(UserName))
            {
                var response = await _httpClient.GetFromJsonAsync<UserNameResponse>(UserNameApiUrl + "?clientType=PC");
                var name = response?.UserName;
                if (string.IsNullOrEmpty(name))
                {
                    throw new InvalidOperationException("服务端未返回用户名。");
                }
                UserName = name;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            _connection = new HubConnectionBuilder()
                .WithUrl(HubUrl)
                .AddMessagePackProtocol()
                .WithAutomaticReconnect()
                // ping 间隔须 ≤ 服务端 ClientTimeoutInterval(15s) 的一半，否则空闲时会被服务端误判超时
                .WithKeepAliveInterval(TimeSpan.FromSeconds(5))
                .ConfigureLogging(logging => logging
                    .ClearProviders()
                    .AddProvider(new FileLoggerProvider(FileMinLogLevel))
                    .SetMinimumLevel(FileMinLogLevel))
                .Build();

            FileLogger.Info($"开始连接服务器 {HubUrl}。");

            SubscribeToServerEvents();

            _connection.Closed += OnConnectionClosedInternal;
            _connection.Reconnecting += ex =>
            {
                FileLogger.Info($"正在尝试重新连接服务器（{ex?.Message}）。");
                return Task.CompletedTask;
            };
            _connection.Reconnected += connectionId =>
            {
                FileLogger.Info($"重新连接成功，用户名 {UserName}。");
                _ = ReconnectSetupAsync();
                return Task.CompletedTask;
            };

            await _connection.StartAsync();
            await _connection.InvokeAsync("Register", UserName);
            FileLogger.Info($"连接成功，用户名 {UserName}。");

            // 连接成功后立即拉取一次在线用户列表，确保当前客户端能看到已在线的用户
            await RefreshOnlineUsersAsync();
        }

        private async Task ReconnectSetupAsync()
        {
            if (_connection is null || !IsConnected) return;

            // 旧连接可能尚未被服务端释放（心跳超时），同名注册会被拒绝，重试到幽灵连接清理
            for (var attempt = 1; attempt <= 10; attempt++)
            {
                try
                {
                    await _connection.InvokeAsync("Register", UserName);
                    break;
                }
                catch (Exception ex)
                {
                    FileLogger.Info($"重连后重新注册失败（第 {attempt} 次）：{ex.Message}");
                    if (_connection is null || !IsConnected) return;
                    await Task.Delay(2000);
                }
            }

            await RefreshOnlineUsersAsync();
        }

        public async Task DisconnectAsync()
        {
            if (_connection is not null && _connection.State != HubConnectionState.Disconnected)
            {
                await _connection.StopAsync();
            }
        }

        public async Task<(bool Success, string Message)> RenameAsync(string oldName, string newName)
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            var result = await _connection.InvokeAsync<RenameResult>("Rename", oldName, newName);

            // 服务端失败时并未改名，本地 UserName 必须保持原值
            var success = result.Message == RenameSuccessMessage;
            if (success)
            {
                UserName = newName;
            }

            return (success, result.Message);
        }

        public async Task<IReadOnlyList<string>> GetOnlineUsersAsync()
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            return await _connection.InvokeAsync<IReadOnlyList<string>>("GetOnlineUsers");
        }

        public IAsyncEnumerable<string> StreamAnnouncementAsync()
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            return _connection.StreamAsync<string>("StreamAnnouncement");
        }

        public IAsyncEnumerable<string> AskAIAsync(string question)
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            return _connection.StreamAsync<string>("AskAI", question);
        }

        public async Task SendTextAsync(string message)
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            await _connection.InvokeAsync("SendMessage", message);
        }

        public async Task SendImageAsync(byte[] imageData, string contentType)
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            await _connection.InvokeAsync("SendImage", imageData, contentType);
        }

        public async Task SendAudioAsync(byte[] audioData, string contentType)
        {
            if (_connection is null || !IsConnected)
                throw new InvalidOperationException("未连接服务器。");

            await _connection.InvokeAsync("SendAudio", audioData, contentType);
        }

        private void SubscribeToServerEvents()
        {
            if (_connection is null) return;

            _connection.On<string, string>("ReceiveMessage", (user, message) =>
            {
                MessageReceived?.Invoke(user, message);
                return Task.CompletedTask;
            });

            _connection.On<string, byte[], string>("ReceiveImage", (user, imageData, contentType) =>
            {
                try
                {
                    FileLogger.Info($"收到来自 {user} 的图片，contentType={contentType}，大小={imageData?.Length ?? 0} 字节。");
                    ImageReceived?.Invoke(user, imageData!, contentType);
                }
                catch (Exception ex)
                {
                    FileLogger.Error($"处理来自 {user} 的图片时发生异常。", ex);
                }
                return Task.CompletedTask;
            });

            _connection.On<string, byte[], string>("ReceiveAudio", (user, audioData, contentType) =>
            {
                try
                {
                    FileLogger.Info($"收到来自 {user} 的音频，contentType={contentType}，大小={audioData?.Length ?? 0} 字节。");
                    AudioReceived?.Invoke(user, audioData!, contentType);
                }
                catch (Exception ex)
                {
                    FileLogger.Error($"处理来自 {user} 的音频时发生异常。", ex);
                }
                return Task.CompletedTask;
            });

            _connection.On<string>("UserOnline", user =>
            {
                UserOnline?.Invoke(user);
                ScheduleRefreshOnlineUsers();
                return Task.CompletedTask;
            });

            _connection.On<string>("UserOffline", user =>
            {
                UserOffline?.Invoke(user);
                ScheduleRefreshOnlineUsers();
                return Task.CompletedTask;
            });

            _connection.On<string, string>("UserRenamed", (oldName, newName) =>
            {
                UserRenamed?.Invoke(oldName, newName);
                ScheduleRefreshOnlineUsers();
                return Task.CompletedTask;
            });
        }

        private void ScheduleRefreshOnlineUsers()
        {
            _refreshDebounceCts?.Cancel();
            var cts = new CancellationTokenSource();
            _refreshDebounceCts = cts;
            _ = DebouncedRefreshAsync(cts.Token);
        }

        private async Task DebouncedRefreshAsync(CancellationToken ct)
        {
            try
            {
                await Task.Delay(300, ct);
                await RefreshOnlineUsersAsync();
            }
            catch (TaskCanceledException)
            {
            }
        }

        private async Task RefreshOnlineUsersAsync()
        {
            try
            {
                if (_connection is null || !IsConnected) return;
                var users = await _connection.InvokeAsync<IReadOnlyList<string>>("GetOnlineUsers");
                OnlineUsersUpdated?.Invoke(users);
            }
            catch
            {
                // Ignore failures during disconnect
            }
        }

        private Task OnConnectionClosedInternal(Exception? error)
        {
            if (error is not null)
            {
                FileLogger.Error("连接已关闭（异常导致断开）。", error);
            }
            else
            {
                FileLogger.Info("连接已关闭（正常关闭）。");
            }
            ConnectionClosed?.Invoke(error);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_connection is not null)
            {
                Task.Run(() => _connection.DisposeAsync().AsTask()).GetAwaiter().GetResult();
            }
        }
    }
}
