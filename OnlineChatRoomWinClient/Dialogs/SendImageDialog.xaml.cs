using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OnlineChatRoomWinClient.Dialogs
{
    public partial class SendImageDialog : Window
    {
    public string? SelectedFilePath { get; private set; }

    public SendImageDialog()
    {
        InitializeComponent();
        PreviewImage.Source = CreatePlaceholderImage();
    }

    private void OpenFileButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择图片文件",
            Filter = "图片文件|*.bmp;*.dib;*.jpg;*.jpeg;*.jpe;*.jfif;*.gif;*.png;*.tif;*.tiff;*.ico;*.webp;*.heic;*.heif|所有文件|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            SelectedFilePath = dialog.FileName;
            FilePathTextBox.Text = SelectedFilePath;
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(dialog.FileName);
                bitmap.EndInit();
                PreviewImage.Source = bitmap;
            }
            catch
            {
                // 没装对应 WIC 解码器时（webp、heic 常见）预览会抛，保持占位图即可；
                // 能否发送由发送前的 ImageCompressor.PrepareForSend 判定，这里不拦
                PreviewImage.Source = CreatePlaceholderImage();
            }
            SendButton.IsEnabled = true;
        }
    }

    private void SendButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private static DrawingImage CreatePlaceholderImage()
    {
        var group = new DrawingGroup();
        using var context = group.Open();

        context.DrawRectangle(
            new SolidColorBrush(Color.FromRgb(0xEC, 0xEC, 0xEC)),
            null,
            new Rect(0, 0, 400, 300));

        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xBB, 0xBB, 0xBB)), 2);
        pen.DashStyle = DashStyles.Dash;
        context.DrawRectangle(null, pen, new Rect(60, 40, 280, 200));

        var text = new FormattedText(
            "请选择图片文件",
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei"),
            18,
            new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xAA)),
            1.0);
        context.DrawText(text, new Point(200 - text.Width / 2, 140 - text.Height / 2));

        return new DrawingImage(group);
    }
    }
}
