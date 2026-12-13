using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NAudio.Wave;
using OnlineChatRoomWinClient.Chat;

namespace OnlineChatRoomWinClient.Messaging
{
    public partial class MessageListControl : UserControl
    {
        private readonly ObservableCollection<ChatMessage> _messages = new();
        private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private ChatMessage? _currentAudioMessage;
        private IWavePlayer? _wavePlayer;
        private IWaveProvider? _audioSource;
        private int _playbackGeneration;
        private readonly Dictionary<ChatMessage, string> _audioTempFiles = new();
        private DateTime _lastImageClickTime;

        public MessageListControl()
        {
            InitializeComponent();
            MessagesListBox.ItemsSource = _messages;
            _progressTimer.Tick += OnProgressTimerTick;
            Unloaded += (_, _) =>
            {
                _progressTimer.Stop();
                DisposeAudioPlayer();
                foreach (var tempFile in _audioTempFiles.Values)
                {
                    try { File.Delete(tempFile); } catch { }
                }
            };
        }

        public ObservableCollection<ChatMessage> Messages => _messages;

        public void ClearMessages()
        {
            StopCurrentAudio();
            _messages.Clear();
            foreach (var tempFile in _audioTempFiles.Values)
            {
                try { File.Delete(tempFile); } catch { }
            }
            _audioTempFiles.Clear();
        }

        public void RegisterAudioTempFile(ChatMessage message, string tempPath)
        {
            _audioTempFiles[message] = tempPath;
        }

        public ChatMessage AddMessage(string text, MessageKind kind, string? sender = null, bool alignRight = false)
        {
            var message = new ChatMessage
            {
                Text = text,
                Kind = kind,
                AlignRight = alignRight,
                Sender = sender is null ? null : alignRight ? "我" : sender,
                Background = kind == MessageKind.Human && sender is not null
                    ? ChatMessage.UserBrush(sender)
                    : ChatMessage.KindBrush(kind),
            };
            _messages.Add(message);
            MessagesListBox.ScrollIntoView(message);
            return message;
        }

        public async Task RenderTypewriterLineAsync(IAsyncEnumerable<string> stream, string prefix, MessageKind kind, bool alignRight = false)
        {
            var message = AddMessage(prefix, kind, alignRight: alignRight);
            if (kind == MessageKind.Ai) message.IsLoading = true;
            ScrollViewer? scroller = null;
            var everFollowed = false;
            var buffer = new System.Text.StringBuilder();
            var flushInterval = TimeSpan.FromMilliseconds(200);
            var lastFlush = DateTime.UtcNow;
            var isFirstChunk = true;

            void FlushBuffer()
            {
                if (buffer.Length == 0) return;
                var text = buffer.ToString();
                buffer.Clear();
                _ = Dispatcher.InvokeAsync(() =>
                {
                    scroller ??= FindMessageScroller(message);
                    var stickToBottom = !everFollowed || scroller is null ||
                        scroller.VerticalOffset + scroller.ViewportHeight >= scroller.ExtentHeight - 1;
                    everFollowed = scroller is not null;

                    message.Text += text;
                    if (stickToBottom && scroller is not null)
                    {
                        scroller.UpdateLayout();
                        scroller.ScrollToEnd();
                    }
                    MessagesListBox.ScrollIntoView(message);
                });
            }

            await foreach (var chunk in stream)
            {
                if (isFirstChunk)
                {
                    isFirstChunk = false;
                    message.IsLoading = false;
                }
                buffer.Append(chunk);
                if ((DateTime.UtcNow - lastFlush) >= flushInterval)
                {
                    FlushBuffer();
                    lastFlush = DateTime.UtcNow;
                }
            }

            FlushBuffer();
        }

        private ScrollViewer? FindMessageScroller(ChatMessage message)
        {
            return MessagesListBox.ItemContainerGenerator.ContainerFromItem(message) is ListBoxItem item
                ? FindVisualChild<ScrollViewer>(item)
                : null;
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T matched)
                {
                    return matched;
                }
                var descendant = FindVisualChild<T>(child);
                if (descendant is not null)
                {
                    return descendant;
                }
            }
            return null;
        }

        private void MessageCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2)
                return;

            if (IsWithinScrollBar(e.OriginalSource as DependencyObject))
                return;

            if ((sender as FrameworkElement)?.DataContext is not ChatMessage message
                || message.HasImage || message.HasAudio || string.IsNullOrWhiteSpace(message.Text))
                return;

            Clipboard.SetText(message.Text);
            MessageBox.Show("文本已复制到剪贴板", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static bool IsWithinScrollBar(DependencyObject? source)
        {
            while (source is not null)
            {
                if (source is ScrollBar)
                    return true;
                source = source is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        private void ImageContent_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Image image || image.Source is null)
                return;

            var now = DateTime.UtcNow;
            if ((now - _lastImageClickTime).TotalMilliseconds < 500)
            {
                var owner = Window.GetWindow(this);
                new ImageViewer(image.Source) { Owner = owner }.Show();
            }
            _lastImageClickTime = now;
        }

        private void AudioPlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.DataContext is not ChatMessage message || message.AudioData is null)
                return;

            if (_currentAudioMessage == message && _wavePlayer is not null)
            {
                if (_wavePlayer.PlaybackState == PlaybackState.Paused)
                    _wavePlayer.Play();
                else if (_wavePlayer.PlaybackState == PlaybackState.Playing)
                    _wavePlayer.Pause();
                else
                {
                    DisposeAudioPlayer();
                    StartAudio(message);
                }
            }
            else
            {
                StopCurrentAudio();
                StartAudio(message);
            }
        }

        private void StartAudio(ChatMessage message)
        {
            if (!_audioTempFiles.TryGetValue(message, out var filePath))
                return;

            try
            {
                WaveFormat waveFormat;
                var pcm = new MemoryStream();
                using (var decoder = new MediaFoundationReader(filePath))
                {
                    waveFormat = decoder.WaveFormat;
                    var buffer = new byte[waveFormat.AverageBytesPerSecond];
                    int read;
                    while ((read = decoder.Read(buffer, 0, buffer.Length)) > 0)
                        pcm.Write(buffer, 0, read);
                }

                pcm.Position = 0;
                _audioSource = new RawSourceWaveStream(pcm, waveFormat);

                _wavePlayer = new WaveOut();
                _wavePlayer.Init(_audioSource);
                _playbackGeneration++;
                var gen = _playbackGeneration;
                _wavePlayer.PlaybackStopped += (_, _) => OnPlaybackStopped(gen);
                _wavePlayer.Play();

                _currentAudioMessage = message;
                message.IsProgressVisible = true;
                message.AudioProgress = 0;
                _progressTimer.Start();
            }
            catch
            {
                DisposeAudioPlayer();
            }
        }

        private void StopCurrentAudio()
        {
            if (_currentAudioMessage is null)
                return;

            _playbackGeneration++;
            _progressTimer.Stop();
            _currentAudioMessage.IsProgressVisible = false;
            _currentAudioMessage.AudioProgress = 0;
            _currentAudioMessage = null;
            DisposeAudioPlayer();
        }

        private void DisposeAudioPlayer()
        {
            if (_wavePlayer is not null)
            {
                _wavePlayer.Stop();
                _wavePlayer.Dispose();
                _wavePlayer = null;
            }
            (_audioSource as IDisposable)?.Dispose();
            _audioSource = null;
        }

        private void OnPlaybackStopped(int generation)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (generation != _playbackGeneration) return;
                if (_currentAudioMessage is not null)
                {
                    _progressTimer.Stop();
                    _currentAudioMessage.IsProgressVisible = false;
                    _currentAudioMessage.AudioProgress = 0;
                    _currentAudioMessage = null;
                }
                DisposeAudioPlayer();
            });
        }

        private void OnProgressTimerTick(object? sender, EventArgs e)
        {
            if (_currentAudioMessage is null || _audioSource is null)
                return;

            if (_audioSource is WaveStream ws && ws.Length > 0)
            {
                var progress = ws.Position / (double)ws.Length * 100;
                _currentAudioMessage.AudioProgress = Math.Min(Math.Max(progress, 0), 100);
            }
        }
    }
}
