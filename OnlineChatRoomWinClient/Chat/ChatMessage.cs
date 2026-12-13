using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace OnlineChatRoomWinClient.Chat
{
    public enum MessageKind
    {
        Human,
        Ai,
        Announcement,
        Notice
    }

    public class ChatMessage : INotifyPropertyChanged
    {
        private const byte Alpha = 150;

        private static readonly Brush AiBrush = new SolidColorBrush(Color.FromArgb(Alpha, 0xE4, 0xF6, 0xEA));
        private static readonly Brush AnnouncementBrush = new SolidColorBrush(Color.FromArgb(Alpha, 0xFF, 0xF4, 0xDE));
        private static readonly Brush TransparentBrush = Brushes.Transparent;

        private static readonly Brush[] UserBrushes =
        {
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xF4, 0xC2, 0xC2)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xF4, 0xE8, 0xC2)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xDB, 0xF4, 0xC2)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xC2, 0xF4, 0xCF)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xC2, 0xF4, 0xF4)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xC2, 0xCF, 0xF4)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xDB, 0xC2, 0xF4)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xF4, 0xC2, 0xE8)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xF3, 0x9B, 0x9B)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xF3, 0xDD, 0x9B)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xC7, 0xF3, 0x9B)), CreateFrozenBrush(Color.FromArgb(Alpha, 0x9B, 0xF3, 0xB1)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0x9B, 0xF3, 0xF3)), CreateFrozenBrush(Color.FromArgb(Alpha, 0x9B, 0xB1, 0xF3)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xC7, 0x9B, 0xF3)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xF3, 0x9B, 0xDD)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xF4, 0x71, 0x71)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xF4, 0xD3, 0x71)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xB3, 0xF4, 0x71)), CreateFrozenBrush(Color.FromArgb(Alpha, 0x71, 0xF4, 0x92)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0x71, 0xF4, 0xF4)), CreateFrozenBrush(Color.FromArgb(Alpha, 0x71, 0x92, 0xF4)),
            CreateFrozenBrush(Color.FromArgb(Alpha, 0xB2, 0x71, 0xF4)), CreateFrozenBrush(Color.FromArgb(Alpha, 0xF4, 0x71, 0xD3)),
        };

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private string _text = string.Empty;
        private bool _isLoading;
        private ImageSource? _imageSource;
        private byte[]? _audioData;
        private bool _isProgressVisible;
        private double _audioProgress;

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (_isLoading == value) return;
                _isLoading = value;
                OnPropertyChanged();
            }
        }

        public string Text
        {
            get => _text;
            set
            {
                _text = value;
                OnPropertyChanged();
            }
        }

        public MessageKind Kind { get; init; }

        public ImageSource? ImageSource
        {
            get => _imageSource;
            set
            {
                if (_imageSource == value) return;
                _imageSource = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasImage));
            }
        }

        public bool HasImage => _imageSource is not null;

        public bool AlignRight { get; init; }

    public string? Sender { get; init; }

        public Brush Background { get; init; } = TransparentBrush;

        public byte[]? AudioData
        {
            get => _audioData;
            set
            {
                if (_audioData == value) return;
                _audioData = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasAudio));
            }
        }

        public bool HasAudio => _audioData is not null;

        public bool IsProgressVisible
        {
            get => _isProgressVisible;
            set
            {
                if (_isProgressVisible == value) return;
                _isProgressVisible = value;
                OnPropertyChanged();
            }
        }

        public double AudioProgress
        {
            get => _audioProgress;
            set
            {
                if (Math.Abs(_audioProgress - value) < 0.01) return;
                _audioProgress = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public static Brush UserBrush(string userName)
        {
            uint hash = 2166136261;
            foreach (var ch in userName)
            {
                hash = (hash ^ ch) * 16777619;
            }
            return UserBrushes[hash % (uint)UserBrushes.Length];
        }

        public static Brush KindBrush(MessageKind kind) => kind switch
        {
            MessageKind.Ai => AiBrush,
            MessageKind.Announcement => AnnouncementBrush,
            _ => TransparentBrush,
        };

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
