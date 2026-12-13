using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;
using NAudio.MediaFoundation;
using NAudio.Wave;
using OnlineChatRoomWinClient.Infrastructure;

namespace OnlineChatRoomWinClient.Audio
{
    public class AudioRecorder : IDisposable
    {
        private WaveInEvent? _waveIn;
        private MemoryStream? _recordStream;
        private WaveFileWriter? _waveWriter;
        private DispatcherTimer? _timer;
        private DateTime _recordStartTime;
        private TaskCompletionSource? _stopTcs;
        private bool _disposed;

        public event Action<int>? SecondChanged;
        public event Action<List<float>>? WaveformDataAvailable;

        public int ElapsedSeconds { get; private set; }
        public bool IsRecording { get; private set; }

        public void StartRecording()
        {
            if (IsRecording) return;

            _recordStream = new MemoryStream();
            _waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(44100, 16, 1)
            };

            _waveWriter = new WaveFileWriter(_recordStream, _waveIn.WaveFormat);

            _waveIn.DataAvailable += OnDataAvailable;
            _waveIn.RecordingStopped += OnRecordingStopped;

            _waveIn.StartRecording();
            IsRecording = true;
            ElapsedSeconds = 0;
            _recordStartTime = DateTime.Now;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += OnTimerTick;
            _timer.Start();
        }

        public async Task StopRecordingAsync()
        {
            if (!IsRecording) return;

            _stopTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waveIn?.StopRecording();
            await _stopTcs.Task;
        }

        public void CancelRecording()
        {
            if (!IsRecording) return;

            _waveIn?.StopRecording();
            _waveWriter?.Dispose();
            _waveWriter = null;
            _recordStream?.Dispose();
            _recordStream = null;
            IsRecording = false;
            ElapsedSeconds = 0;
            _timer?.Stop();
            _stopTcs?.TrySetResult();
        }

        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (_waveWriter == null) return;

            _waveWriter.Write(e.Buffer, 0, e.BytesRecorded);

            // 计算波形数据（取每批数据的峰值）
            var waveformData = new List<float>();
            var samples = e.BytesRecorded / 2; // 16-bit = 2 bytes per sample
            for (int i = 0; i < samples; i += 100) // 每100个采样点取一个值
            {
                var sample = BitConverter.ToInt16(e.Buffer, i * 2);
                waveformData.Add(sample / 32768f); // 归一化到 -1.0 ~ 1.0
            }

            WaveformDataAvailable?.Invoke(waveformData);
        }

        private void OnRecordingStopped(object? sender, StoppedEventArgs e)
        {
            _waveWriter?.Flush();
            _timer?.Stop();
            IsRecording = false;
            _stopTcs?.TrySetResult();
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            ElapsedSeconds = (int)(DateTime.Now - _recordStartTime).TotalSeconds;
            SecondChanged?.Invoke(ElapsedSeconds);
        }

        public byte[]? GetRecordedAudioWav()
        {
            if (_recordStream == null) return null;
            return _recordStream.ToArray();
        }

        public byte[]? GetRecordedAudioM4a()
        {
            if (_recordStream == null) return null;

            try
            {
                MediaFoundationApi.Startup();

                _recordStream.Position = 0;
                using var reader = new WaveFileReader(_recordStream);
                using var output = new MemoryStream();

                MediaFoundationEncoder.EncodeToAac(reader, output, 128000);

                return output.ToArray();
            }
            catch (Exception ex)
            {
                FileLogger.Error("AAC编码失败，将降级为WAV格式。", ex);
                return null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;

            _timer?.Stop();
            _waveIn?.StopRecording();
            _waveIn?.Dispose();
            _waveWriter?.Dispose();
            _recordStream?.Dispose();

            _disposed = true;
        }
    }
}
