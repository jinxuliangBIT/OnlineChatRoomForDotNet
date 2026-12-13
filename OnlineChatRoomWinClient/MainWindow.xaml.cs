using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http.Json;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OnlineChatRoomWinClient.Chat;
using OnlineChatRoomWinClient.Dialogs;
using OnlineChatRoomWinClient.Infrastructure;
using OnlineChatRoomWinClient.Messaging;

namespace OnlineChatRoomWinClient
{
    public partial class MainWindow : Window
    {
        private readonly IChatSessionService _sessionService;
        private readonly IAppUpdateService _updateService;
        private readonly ObservableCollection<string> _onlineUsers = new();

        public string UserName => _sessionService.UserName ?? "";

        public MainWindow()
        {
            InitializeComponent();
            UpdateService.CleanupUpdaterTempDirs();
            OnlineUsersListBox.ItemsSource = _onlineUsers;

            _sessionService = new ChatSessionService(UpdateService.SharedHttpClient);
            _updateService = new AppUpdateService();

            SubscribeToSessionEvents();

            Loaded += Window_Loaded;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            await _sessionService.InitializeAsync();
            await ConnectAsync();
        }

        private void SubscribeToSessionEvents()
        {
            _sessionService.MessageReceived += (user, message) =>
            {
                Dispatcher.InvokeAsync(() =>
                    MessageList.AddMessage(message,
                        MessageKind.Human, user, user == UserName));
            };

            _sessionService.ImageReceived += (user, imageData, contentType) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    try
                    {
                        var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                        bitmap.BeginInit();
                        bitmap.StreamSource = new MemoryStream(imageData);
                        bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                        bitmap.EndInit();
                        bitmap.Freeze();

                        var msg = MessageList.AddMessage(string.Empty, MessageKind.Human, user, user == UserName);
                        msg.ImageSource = bitmap;
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Error($"解码来自 {user} 的图片失败（contentType={contentType}，大小={imageData?.Length ?? 0} 字节）。", ex);
                        MessageList.AddMessage($"{user} 发送了一张无法显示的图片（{ex.Message}）", MessageKind.Notice);
                    }
                });
            };

            _sessionService.AudioReceived += (user, audioData, contentType) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (audioData is null || audioData.Length == 0)
                    {
                        MessageList.AddMessage($"{user} 发来了一段音频，但数据为空，无法播放", MessageKind.Notice);
                        return;
                    }

                    var msg = MessageList.AddMessage("发来了一段音频", MessageKind.Human, user, user == UserName);
                    msg.AudioData = audioData;

                    var tempPath = Path.Combine(Path.GetTempPath(), $"chatroom_audio_{Guid.NewGuid()}{AudioExtension(contentType)}");
                    File.WriteAllBytes(tempPath, audioData);
                    MessageList.RegisterAudioTempFile(msg, tempPath);
                });
            };

            _sessionService.UserOnline += user =>
            {
                Dispatcher.InvokeAsync(() => MessageList.AddMessage($"【{user}】上线了", MessageKind.Notice));
            };

            _sessionService.UserOffline += user =>
            {
                Dispatcher.InvokeAsync(() => MessageList.AddMessage($"【{user}】下线了", MessageKind.Notice));
            };

            _sessionService.UserRenamed += (oldName, newName) =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    MessageList.AddMessage($"【{oldName}】，改名为【{newName}】", MessageKind.Notice);

                    // 更新本地用户列表中的名字
                    var index = _onlineUsers.IndexOf(oldName);
                    if (index >= 0)
                    {
                        _onlineUsers[index] = newName;
                    }
                });
            };

            _sessionService.ConnectionClosed += error =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    ApplyUIState(isConnected: false);
                    UpdateConnectionState("已离线");
                    _onlineUsers.Clear();
                    OnlineUsersHeader.Text = "在线用户（0）";
                    var notice = error is null
                        ? "已与服务器断开连接"
                        : $"已与服务器断开连接：{error.Message}";
                    MessageList.AddMessage(notice, MessageKind.Notice);
                });
            };

            _sessionService.OnlineUsersUpdated += users =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    _onlineUsers.Clear();
                    foreach (var u in users.OrderBy(x => x)) _onlineUsers.Add(u);
                    OnlineUsersHeader.Text = $"在线用户（{_onlineUsers.Count}）";
                });
            };
        }

        private bool _announcementAreaShown;

        private async Task ConnectAsync()
        {
            ConnectButton.IsEnabled = false;
            try
            {
                await _sessionService.ConnectAsync();
                ApplyUIState(isConnected: true);
                _ = ReceiveAnnouncementAsync();
            }
            catch (Exception ex)
            {
                ApplyUIState(isConnected: false);
                MessageBox.Show($"连接服务器失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            await ConnectAsync();
        }

        private async void DisconnectButton_Click(object sender, RoutedEventArgs e)
        {
            await _sessionService.DisconnectAsync();
        }

        private void ClearMessagesButton_Click(object sender, RoutedEventArgs e)
        {
            MessageList.ClearMessages();
        }

        private async Task ReceiveAnnouncementAsync()
        {
            try
            {
                if (!_announcementAreaShown)
                {
                    AnnouncementBorder.Visibility = Visibility.Visible;
                    _announcementAreaShown = true;
                }

                AnnouncementTextBlock.Text = "【公告】";
                var buffer = new System.Text.StringBuilder();
                var flushInterval = TimeSpan.FromMilliseconds(200);
                var lastFlush = DateTime.UtcNow;

                void FlushBuffer()
                {
                    if (buffer.Length == 0) return;
                    var text = buffer.ToString();
                    buffer.Clear();
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        AnnouncementTextBlock.Text += text;
                    });
                }

                await foreach (var chunk in _sessionService.StreamAnnouncementAsync())
                {
                    buffer.Append(chunk);
                    if ((DateTime.UtcNow - lastFlush) >= flushInterval)
                    {
                        FlushBuffer();
                        lastFlush = DateTime.UtcNow;
                    }
                }

                FlushBuffer();
            }
            catch
            {
                // Connection interrupted; Closed event handles notification
            }
        }

        private void UpdateConnectionState(string state)
        {
            var display = UserName.Length == 0 ? "（未获取）" : UserName;
            UserNameTextBlock.Text = $"当前用户：{display}（{state}）";
            UserNameTextBlock.Foreground = Brushes.Black;
        }

        private void ApplyUIState(bool isConnected)
        {
            UserNameTextBlock.Foreground = Brushes.Black;
            ConnectButton.IsEnabled = !isConnected;
            DisconnectButton.IsEnabled = isConnected;
            MessageTextBox.IsEnabled = isConnected;
            SendButton.IsEnabled = isConnected;
            SendImageButton.IsEnabled = isConnected;
            SendAudioButton.IsEnabled = isConnected;
            UpdateConnectionState(isConnected ? "已连接" : "未连接");
        }

        protected override void OnClosed(EventArgs e)
        {
            _sessionService.Dispose();
            base.OnClosed(e);
        }

        private async void RenameMenuItem_Click(object sender, RoutedEventArgs e)
        {
            await DoRenameAsync();
        }

        private async void RenameButton_Click(object sender, RoutedEventArgs e)
        {
            await DoRenameAsync();
        }

        private async Task DoRenameAsync()
        {
            var dialog = new RenameDialog(UserName, IsUserNameTakenAsync) { Owner = this };
            if (dialog.ShowDialog() != true) return;

            var oldName = UserName;
            var newName = dialog.NewUserName;

            if (_sessionService.IsConnected)
            {
                try
                {
                    var (success, message) = await _sessionService.RenameAsync(oldName, newName);
                    UpdateConnectionState("已连接");
                    MessageBox.Show(this, message, "改名结果",
                        MessageBoxButton.OK,
                        success ? MessageBoxImage.Information : MessageBoxImage.Warning);

                    if (!success) return;

                    MessageList.AddMessage($"我已改名为{newName}", MessageKind.Notice);

                    // 更新本地用户列表中的名字（服务器只向其他用户广播，自己收不到 UserRenamed 事件）
                    // 整体刷新以触发 DataTrigger 重新评估（UserName 非 DependencyProperty）
                    var index = _onlineUsers.IndexOf(oldName);
                    if (index >= 0) _onlineUsers[index] = newName;
                    var saved = new List<string>(_onlineUsers);
                    _onlineUsers.Clear();
                    foreach (var u in saved.OrderBy(x => x)) _onlineUsers.Add(u);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"改名失败：{ex.Message}", "错误",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                // Not connected: just update local username
                typeof(ChatSessionService).GetProperty(nameof(ChatSessionService.UserName))?
                    .SetValue(_sessionService, newName);
                UpdateConnectionState("未连接");
            }
        }

        private async Task<bool> IsUserNameTakenAsync(string userName)
        {
#if DEBUG
            const string url = "https://localhost:7021/api/username/check";
#else
            const string url = "https://jinxuliang.com/OnlineChatRoomServer/api/username/check";
#endif
            var fullUrl = $"{url}?userName={Uri.EscapeDataString(userName)}";
            var response = await UpdateService.SharedHttpClient.GetFromJsonAsync<UserNameCheckResponse>(fullUrl);
            return response?.Exist ?? false;
        }

        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void AboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var version = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion ?? "未知";
            MessageBox.Show($"金老师网站聊天室客户端\n版本：{version}", "关于",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private async void CheckUpdateMenuItem_Click(object sender, RoutedEventArgs e)
        {
            CheckUpdateMenuItem.IsEnabled = false;
            try
            {
                var latest = await _updateService.CheckForUpdatesAsync(UpdateService.AppName);
                if (latest is null)
                {
                    MessageBox.Show(this, "未找到该应用的版本信息。", "检查更新",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (new Version(latest.Version) <= UpdateService.CurrentVersion)
                {
                    MessageBox.Show(this, $"当前已是最新版本（{UpdateService.CurrentVersion}）", "检查更新",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var notes = string.IsNullOrWhiteSpace(latest.ReleaseNotes)
                    ? "（无）"
                    : latest.ReleaseNotes;
                var result = MessageBox.Show(this,
                    $"发现新版本 {latest.Version}（当前版本 {UpdateService.CurrentVersion}）\n\n" +
                    $"更新内容：\n{notes}\n\n是否立即更新？",
                    "检查更新",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (result != MessageBoxResult.Yes) return;

                var packagePath = await _updateService.DownloadPackageAsync(latest);
                var updaterPath = await _updateService.PrepareUpdaterAsync(latest);
                _updateService.StartUpdater(updaterPath, packagePath);
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"检查更新失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                CheckUpdateMenuItem.IsEnabled = true;
            }
        }

        private async void SendImageButton_Click(object sender, RoutedEventArgs e)
        {
            if (_onlineUsers.Count < 2)
            {
                MessageBox.Show("聊天室中没人，发送的图片无意义，没人可以看到。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new SendImageDialog { Owner = this };
            if (dialog.ShowDialog() != true || dialog.SelectedFilePath is null) return;

            if (!_sessionService.IsConnected)
            {
                MessageBox.Show("尚未连接服务器，请先点击\"连接\"。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var bytes = await File.ReadAllBytesAsync(dialog.SelectedFilePath);
                var contentType = GetContentType(dialog.SelectedFilePath);
                var prepared = await Task.Run(() => ImageCompressor.PrepareForSend(bytes, contentType));
                if (prepared is null)
                {
                    // 本机 WIC 都解不开，就没法转成另外两端认得的格式：照原样发出去，
                    // 对面收到的就是一张破图，而自己这边预览还正常
                    MessageBox.Show("本机无法解码这张图片，转不成另外两端认得的格式，未发送。", "提示",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                var (data, type) = prepared.Value;
                await _sessionService.SendImageAsync(data, type);

                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.StreamSource = new MemoryStream(data);
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                var msg = MessageList.AddMessage(string.Empty, MessageKind.Human, UserName, alignRight: true);
                msg.ImageSource = bitmap;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"图片发送失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void SendAudioButton_Click(object sender, RoutedEventArgs e)
        {
            var voiceRecordWindow = new VoiceRecordWindow(this) { Owner = this };
            voiceRecordWindow.ShowDialog();
        }

        // 供VoiceRecordWindow调用的公共方法
        public int GetOnlineUsersCount() => _onlineUsers.Count;

        public bool IsConnected() => _sessionService.IsConnected;

        public async Task SendAudioAsync(byte[] audioData, string contentType)
        {
            await _sessionService.SendAudioAsync(audioData, contentType);
        }

        public Chat.ChatMessage AddAudioMessage(string text, byte[] audioData)
        {
            var msg = MessageList.AddMessage(text, MessageKind.Human, UserName, alignRight: true);
            msg.AudioData = audioData;
            return msg;
        }

        public void RegisterAudioTempFile(Chat.ChatMessage msg, string tempPath)
        {
            MessageList.RegisterAudioTempFile(msg, tempPath);
        }

        private async void SendButton_Click(object sender, RoutedEventArgs e)
        {
            var message = MessageTextBox.Text.Trim();
            if (message.Length == 0)
            {
                MessageBox.Show("不能发空消息。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!_sessionService.IsConnected)
            {
                MessageBox.Show("尚未连接服务器，请先点击\"连接\"。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_onlineUsers.Count < 2)
            {
                MessageBox.Show("聊天室中没人，发送的消息，没人可以看到。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (message.StartsWith("@ai", StringComparison.OrdinalIgnoreCase))
            {
                var question = message[3..].Trim();
                if (question.Length == 0)
                {
                    MessageBox.Show("请在 @AI 后面输入你的问题。", "提示",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                MessageList.AddMessage(message, MessageKind.Human, UserName, alignRight: true);
                MessageTextBox.Clear();
                MessageTextBox.Focus();

                SendButton.IsEnabled = false;
                try
                {
                    await MessageList.RenderTypewriterLineAsync(
                        _sessionService.AskAIAsync(question), string.Empty, MessageKind.Ai, alignRight: true);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"AI 回答失败：{ex.Message}", "错误",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    SendButton.IsEnabled = _sessionService.IsConnected;
                }
                return;
            }

            SendButton.IsEnabled = false;
            try
            {
                await _sessionService.SendTextAsync(message);
                MessageTextBox.Clear();
                MessageTextBox.Focus();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"发送失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SendButton.IsEnabled = _sessionService.IsConnected;
            }
        }

        private static string GetContentType(string filePath)
        {
            return Path.GetExtension(filePath).ToLowerInvariant() switch
            {
                ".bmp" or ".dib" => "image/bmp",
                ".jpg" or ".jpeg" or ".jpe" or ".jfif" => "image/jpeg",
                ".gif" => "image/gif",
                ".png" => "image/png",
                ".tif" or ".tiff" => "image/tiff",
                ".ico" => "image/x-icon",
                ".webp" => "image/webp",
                ".heic" => "image/heic",
                ".heif" => "image/heif",
                ".m4a" or ".mp4" => "audio/mp4",
                ".wav" => "audio/wav",
                _ => "application/octet-stream",
            };
        }

        private static string AudioExtension(string contentType)
        {
            var mimeType = contentType.Split(';')[0].Trim().ToLowerInvariant();
            return mimeType switch
            {
                "audio/mp4" or "audio/aac" => ".m4a",
                "audio/wav" or "audio/wave" or "audio/x-wav" => ".wav",
                "audio/webm" => ".webm",
                "audio/ogg" => ".ogg",
                _ => ".m4a",
            };
        }
    }
}
