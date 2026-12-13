using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using OnlineChatRoomWinClient.Audio;
using Path = System.IO.Path;

namespace OnlineChatRoomWinClient
{
    public partial class VoiceRecordWindow : Window
    {
        private const int MaxWaveformBars = 200;

        private static readonly SolidColorBrush RecordingBarBrush;
        private static readonly SolidColorBrush CompletedBarBrush;
        private static readonly SolidColorBrush WhiteBrush;
        private static readonly SolidColorBrush BlueBrush;
        private static readonly SolidColorBrush TransparentBrush;
        private static readonly SolidColorBrush BlackBrush;
        private static readonly SolidColorBrush RedBrush;
        private static readonly SolidColorBrush GreenBrush;

        private readonly MainWindow _mainWindow;
        private readonly AudioRecorder _recorder;
        private readonly MediaPlayer _mediaPlayer = new();
        private readonly DispatcherTimer _playbackTimer = new();
        private readonly Rectangle[] _recordingBars = new Rectangle[MaxWaveformBars];
        private readonly Rectangle[] _completedBars = new Rectangle[MaxWaveformBars];
        private RecordState _currentState = RecordState.Ready;
        private byte[]? _recordedAudioData;
        private string _recordedAudioExtension = ".m4a";
        private string? _tempAudioFilePath;
        private readonly List<float> _waveformData = new();
        private bool _isPlaying;
        private TimeSpan _playbackDuration;

        static VoiceRecordWindow()
        {
            RecordingBarBrush = CreateFrozenBrush(Color.FromRgb(82, 196, 26));
            CompletedBarBrush = CreateFrozenBrush(Color.FromRgb(191, 191, 191));
            WhiteBrush = CreateFrozenBrush(Colors.White);
            BlueBrush = CreateFrozenBrush((Color)ColorConverter.ConvertFromString("#1890FF"));
            TransparentBrush = CreateFrozenBrush(Colors.Transparent);
            BlackBrush = CreateFrozenBrush(Colors.Black);
            RedBrush = CreateFrozenBrush((Color)ColorConverter.ConvertFromString("#FF4D4F"));
            GreenBrush = CreateFrozenBrush((Color)ColorConverter.ConvertFromString("#52C41A"));
        }

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private enum RecordState
        {
            Ready,
            Recording,
            Completed
        }

        public VoiceRecordWindow(MainWindow mainWindow)
        {
            InitializeComponent();
            _mainWindow = mainWindow;
            _recorder = new AudioRecorder();
            _recorder.SecondChanged += OnSecondChanged;
            _recorder.WaveformDataAvailable += OnWaveformDataAvailable;

            _playbackTimer.Interval = TimeSpan.FromMilliseconds(100);
            _playbackTimer.Tick += OnPlaybackTimerTick;

            for (int i = 0; i < MaxWaveformBars; i++)
            {
                _recordingBars[i] = new Rectangle { Visibility = Visibility.Collapsed };
                RecordingWaveformCanvas.Children.Add(_recordingBars[i]);

                _completedBars[i] = new Rectangle { Visibility = Visibility.Collapsed };
                CompletedWaveformCanvas.Children.Add(_completedBars[i]);
            }
        }

        private void RecordTabButton_Click(object sender, RoutedEventArgs e)
        {
            RecordTabButton.Background = WhiteBrush;
            RecordTabButton.Foreground = BlueBrush;
            RecordTabButton.FontWeight = FontWeights.Bold;

            FileTabButton.Background = TransparentBrush;
            FileTabButton.Foreground = BlackBrush;
            FileTabButton.FontWeight = FontWeights.Normal;
        }

        private async void FileTabButton_Click(object sender, RoutedEventArgs e)
        {
            FileTabButton.Background = WhiteBrush;
            FileTabButton.Foreground = BlueBrush;
            FileTabButton.FontWeight = FontWeights.Bold;

            RecordTabButton.Background = TransparentBrush;
            RecordTabButton.Foreground = BlackBrush;
            RecordTabButton.FontWeight = FontWeights.Normal;

            await SendAudioFromFile();
        }

        private async Task SendAudioFromFile()
        {
            if (_mainWindow.GetOnlineUsersCount() < 2)
            {
                MessageBox.Show("聊天室中没人，发送的音频无意义，没人可以听到。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new OpenFileDialog
            {
                Title = "选择音频文件",
                Filter = "音频文件 (*.m4a;*.wav)|*.m4a;*.wav|m4a 文件 (*.m4a)|*.m4a|wav 文件 (*.wav)|*.wav"
            };

            if (dialog.ShowDialog() != true) return;

            if (!_mainWindow.IsConnected())
            {
                MessageBox.Show("尚未连接服务器，请先点击\"连接\"。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var bytes = await File.ReadAllBytesAsync(dialog.FileName);
                var contentType = GetContentType(dialog.FileName);
                await _mainWindow.SendAudioAsync(bytes, contentType);

                var fileName = Path.GetFileName(dialog.FileName);
                var msg = _mainWindow.AddAudioMessage($"{fileName} 音频已发送", bytes);

                var tempPath = Path.Combine(Path.GetTempPath(), $"chatroom_audio_{Guid.NewGuid()}{Path.GetExtension(dialog.FileName)}");
                File.WriteAllBytes(tempPath, bytes);
                _mainWindow.RegisterAudioTempFile(msg, tempPath);

                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"音频发送失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static string GetContentType(string filePath)
        {
            return Path.GetExtension(filePath).ToLowerInvariant() switch
            {
                ".m4a" or ".mp4" => "audio/mp4",
                ".wav" => "audio/wav",
                _ => "application/octet-stream",
            };
        }

        private void StartRecordButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _recorder.StartRecording();
                SwitchToRecordingState();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"启动录音失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void StopRecordButton_Click(object sender, RoutedEventArgs e)
        {
            await _recorder.StopRecordingAsync();

            // 获取录音数据（优先M4A，失败则用WAV）
            _recordedAudioData = _recorder.GetRecordedAudioM4a();
            if (_recordedAudioData != null)
            {
                _recordedAudioExtension = ".m4a";
            }
            else
            {
                _recordedAudioData = _recorder.GetRecordedAudioWav();
                _recordedAudioExtension = ".wav";
            }

            SwitchToCompletedState();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _recorder.CancelRecording();
            SwitchToReadyState();
        }

        private void ReRecordButton_Click(object sender, RoutedEventArgs e)
        {
            _recordedAudioData = null;
            StopPlayback();
            SwitchToReadyState();
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (_recordedAudioData == null || _recordedAudioData.Length == 0)
            {
                MessageBox.Show("没有录音数据。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_isPlaying)
            {
                StopPlayback();
            }
            else
            {
                StartPlayback();
            }
        }

        private void StartPlayback()
        {
            try
            {
                // 将录音数据写入临时文件
                _tempAudioFilePath = Path.Combine(Path.GetTempPath(), $"chatroom_playback_{Guid.NewGuid()}{_recordedAudioExtension}");
                File.WriteAllBytes(_tempAudioFilePath, _recordedAudioData!);

                _mediaPlayer.MediaEnded += OnMediaEnded;
                _mediaPlayer.MediaOpened += OnMediaOpened;
                _mediaPlayer.Open(new Uri(_tempAudioFilePath, UriKind.Absolute));
                _mediaPlayer.Play();
                _isPlaying = true;
                PlayButton.Content = "⏸";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"播放失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnMediaOpened(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                _playbackDuration = _mediaPlayer.NaturalDuration.HasTimeSpan
                    ? _mediaPlayer.NaturalDuration.TimeSpan
                    : TimeSpan.FromSeconds(_recorder.ElapsedSeconds);
                _playbackTimer.Start();
            });
        }

        private void OnPlaybackTimerTick(object? sender, EventArgs e)
        {
            if (_playbackDuration.TotalSeconds <= 0) return;

            var position = _mediaPlayer.Position;
            var progress = position.TotalSeconds / _playbackDuration.TotalSeconds * 100;
            PlaybackProgressBar.Value = progress;
            PlaybackTimeTextBlock.Text = FormatTime((int)position.TotalSeconds);
        }

        private void StopPlayback()
        {
            _playbackTimer.Stop();
            _mediaPlayer.Stop();
            _mediaPlayer.MediaEnded -= OnMediaEnded;
            _mediaPlayer.MediaOpened -= OnMediaOpened;
            _mediaPlayer.Close();
            _isPlaying = false;
            PlayButton.Content = "▶";

            // 重置进度
            PlaybackProgressBar.Value = 0;
            PlaybackTimeTextBlock.Text = "0:00";

            // 删除临时文件
            if (_tempAudioFilePath != null)
            {
                try { File.Delete(_tempAudioFilePath); } catch { }
                _tempAudioFilePath = null;
            }
        }

        private void OnMediaEnded(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                _playbackTimer.Stop();
                _isPlaying = false;
                PlayButton.Content = "▶";

                // 重置进度
                PlaybackProgressBar.Value = 0;
                PlaybackTimeTextBlock.Text = "0:00";
            });
        }

        private async void SendVoiceButton_Click(object sender, RoutedEventArgs e)
        {
            if (_recordedAudioData == null || _recordedAudioData.Length == 0)
            {
                MessageBox.Show("没有录音数据。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_mainWindow.GetOnlineUsersCount() < 2)
            {
                MessageBox.Show("聊天室中没人，发送的音频无意义，没人可以听到。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!_mainWindow.IsConnected())
            {
                MessageBox.Show("尚未连接服务器，请先点击\"连接\"。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var contentType = _recordedAudioExtension == ".m4a" ? "audio/mp4" : "audio/wav";
                await _mainWindow.SendAudioAsync(_recordedAudioData, contentType);

                var duration = FormatTime(_recorder.ElapsedSeconds);
                var msg = _mainWindow.AddAudioMessage($"语音消息 ({duration})", _recordedAudioData);

                var tempPath = Path.Combine(Path.GetTempPath(), $"chatroom_audio_{Guid.NewGuid()}{_recordedAudioExtension}");
                File.WriteAllBytes(tempPath, _recordedAudioData);
                _mainWindow.RegisterAudioTempFile(msg, tempPath);

                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"语音发送失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnSecondChanged(int seconds)
        {
            Dispatcher.Invoke(() =>
            {
                TimeTextBlock.Text = FormatTime(seconds);
                RecordProgressBar.Value = seconds;
                RecordDurationTextBlock.Text = $"{seconds}s / 60s";

                // 60秒自动停止
                if (seconds >= 60)
                {
                    StopRecordButton_Click(this, new RoutedEventArgs());
                }
            });
        }

        private void OnWaveformDataAvailable(List<float> waveformData)
        {
            Dispatcher.InvokeAsync(() =>
            {
                _waveformData.AddRange(waveformData);

                if (_waveformData.Count > 200)
                {
                    _waveformData.RemoveRange(0, _waveformData.Count - 200);
                }

                DrawRecordingWaveform();
            });
        }

        private void DrawRecordingWaveform()
        {
            var canvasWidth = RecordingWaveformCanvas.ActualWidth;
            var canvasHeight = RecordingWaveformCanvas.ActualHeight;
            if (canvasWidth <= 0 || canvasHeight <= 0) return;

            var barWidth = Math.Max(2, canvasWidth / MaxWaveformBars);
            var gap = 1;
            var centerY = canvasHeight / 2;
            var count = _waveformData.Count;

            for (int i = 0; i < MaxWaveformBars; i++)
            {
                var bar = _recordingBars[i];
                if (i < count)
                {
                    var amplitude = Math.Abs(_waveformData[i]);
                    var barHeight = Math.Max(2, amplitude * canvasHeight * 0.8);
                    bar.Width = barWidth;
                    bar.Height = barHeight;
                    bar.Fill = RecordingBarBrush;
                    bar.Visibility = Visibility.Visible;
                    Canvas.SetLeft(bar, i * (barWidth + gap));
                    Canvas.SetTop(bar, centerY - barHeight / 2);
                }
                else
                {
                    bar.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void DrawCompletedWaveform()
        {
            var canvasWidth = CompletedWaveformCanvas.ActualWidth;
            var canvasHeight = CompletedWaveformCanvas.ActualHeight;
            if (canvasWidth <= 0 || canvasHeight <= 0) return;

            var count = _waveformData.Count;
            var barWidth = count > 0 ? Math.Max(2, canvasWidth / count) : 2;
            var gap = 1;
            var centerY = canvasHeight / 2;

            for (int i = 0; i < MaxWaveformBars; i++)
            {
                var bar = _completedBars[i];
                if (i < count)
                {
                    var amplitude = Math.Abs(_waveformData[i]);
                    var barHeight = Math.Max(2, amplitude * canvasHeight * 0.8);
                    bar.Width = barWidth;
                    bar.Height = barHeight;
                    bar.Fill = CompletedBarBrush;
                    bar.Visibility = Visibility.Visible;
                    Canvas.SetLeft(bar, i * (barWidth + gap));
                    Canvas.SetTop(bar, centerY - barHeight / 2);
                }
                else
                {
                    bar.Visibility = Visibility.Collapsed;
                }
            }
        }

        private static string FormatTime(int seconds)
        {
            var mins = seconds / 60;
            var secs = seconds % 60;
            return $"{mins}:{secs:D2}";
        }

        private void SwitchToReadyState()
        {
            _currentState = RecordState.Ready;

            StatusTextBlock.Text = "准备录音";
            StatusTextBlock.Foreground = BlackBrush;

            TimeTextBlock.Text = "0:00";

            WaveformPlaceholder.Visibility = Visibility.Visible;
            RecordingWaveformCanvas.Visibility = Visibility.Collapsed;
            CompletedWaveformCanvas.Visibility = Visibility.Collapsed;
            RecordingIndicator.Visibility = Visibility.Collapsed;

            RecordProgressBar.Value = 0;

            PlaybackControl.Visibility = Visibility.Collapsed;

            StartRecordButton.Visibility = Visibility.Visible;
            RecordingButtons.Visibility = Visibility.Collapsed;
            CompletedButtons.Visibility = Visibility.Collapsed;
        }

        private void SwitchToRecordingState()
        {
            _currentState = RecordState.Recording;
            _waveformData.Clear();

            StatusTextBlock.Text = "正在录音...";
            StatusTextBlock.Foreground = RedBrush;

            TimeTextBlock.Text = "0:00";

            WaveformPlaceholder.Visibility = Visibility.Collapsed;
            RecordingWaveformCanvas.Visibility = Visibility.Visible;
            CompletedWaveformCanvas.Visibility = Visibility.Collapsed;
            RecordingIndicator.Visibility = Visibility.Visible;

            RecordProgressBar.Value = 0;

            PlaybackControl.Visibility = Visibility.Collapsed;

            StartRecordButton.Visibility = Visibility.Collapsed;
            RecordingButtons.Visibility = Visibility.Visible;
            CompletedButtons.Visibility = Visibility.Collapsed;
        }

        private void SwitchToCompletedState()
        {
            _currentState = RecordState.Completed;

            StatusTextBlock.Text = "录音完成，可试听或发送";
            StatusTextBlock.Foreground = GreenBrush;

            TimeTextBlock.Text = FormatTime(_recorder.ElapsedSeconds);

            WaveformPlaceholder.Visibility = Visibility.Visible;
            RecordingWaveformCanvas.Visibility = Visibility.Collapsed;
            CompletedWaveformCanvas.Visibility = Visibility.Collapsed;
            RecordingIndicator.Visibility = Visibility.Collapsed;

            RecordProgressBar.Value = _recorder.ElapsedSeconds;

            PlaybackControl.Visibility = Visibility.Visible;

            StartRecordButton.Visibility = Visibility.Collapsed;
            RecordingButtons.Visibility = Visibility.Collapsed;
            CompletedButtons.Visibility = Visibility.Visible;

            // 绘制完成的波形
            DrawCompletedWaveform();
        }

        protected override void OnClosed(EventArgs e)
        {
            StopPlayback();
            _mediaPlayer.Close();
            _recorder.Dispose();
            base.OnClosed(e);
        }
    }
}
