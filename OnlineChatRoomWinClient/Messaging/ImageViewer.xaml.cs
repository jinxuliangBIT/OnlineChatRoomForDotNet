using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OnlineChatRoomWinClient.Messaging
{
    public partial class ImageViewer : Window
    {
        private BitmapSource _originalBitmap;
        private int _currentAngle;
        private Point _lastMousePosition;

        public ImageViewer(ImageSource imageSource)
        {
            InitializeComponent();
            _originalBitmap = (BitmapSource)imageSource;
            _currentAngle = 0;
            DataContext = _originalBitmap;
        }

        #region Zoom

        private void ZoomBorder_MouseMove(object sender, MouseEventArgs e)
        {
            _lastMousePosition = e.GetPosition(ZoomBorder);
        }

        private void ZoomInButton_Click(object sender, RoutedEventArgs e)
        {
            ZoomBorder.ZoomDeltaTo(120, _lastMousePosition.X, _lastMousePosition.Y);
        }

        private void ZoomOutButton_Click(object sender, RoutedEventArgs e)
        {
            ZoomBorder.ZoomDeltaTo(-120, _lastMousePosition.X, _lastMousePosition.Y);
        }

        #endregion

        #region Rotate / Copy / Save

        private void RotateButton_Click(object sender, RoutedEventArgs e)
        {
            _currentAngle = (_currentAngle + 90) % 360;
            DataContext = _currentAngle == 0
                ? _originalBitmap
                : new TransformedBitmap(_originalBitmap, new RotateTransform(_currentAngle));
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ImageSource imageSource)
            {
                Clipboard.SetImage((BitmapSource)imageSource);
                MessageBox.Show("图片已经复制到剪贴板", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ImageSource imageSource)
            {
                var defaultFileName = DateTime.Now.ToString("yyyyMMddHHmmss");
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "保存图片",
                    Filter = "PNG 图片|*.png|JPEG 图片|*.jpg|BMP 图片|*.bmp|所有文件|*.*",
                    DefaultExt = ".png",
                    FileName = defaultFileName
                };

                if (dialog.ShowDialog() == true)
                {
                    var bitmapSource = (BitmapSource)imageSource;
                    var encoder = GetEncoder(dialog.FilterIndex);
                    encoder.Frames.Add(BitmapFrame.Create(bitmapSource));

                    using var stream = new FileStream(dialog.FileName, FileMode.Create);
                    encoder.Save(stream);

                    var message = $"图片保存为\"{Path.GetFileName(dialog.FileName)}\"";
                    var confirmDialog = new Dialogs.SaveImageConfirmDialog(message) { Owner = this };
                    if (confirmDialog.ShowDialog() == true && confirmDialog.OpenInExplorer)
                    {
                        var folderPath = Path.GetDirectoryName(dialog.FileName);
                        if (!string.IsNullOrEmpty(folderPath))
                        {
                            System.Diagnostics.Process.Start("explorer.exe", folderPath);
                        }
                    }
                }
            }
        }

        private static BitmapEncoder GetEncoder(int filterIndex)
        {
            return filterIndex switch
            {
                1 => new PngBitmapEncoder(),
                2 => new JpegBitmapEncoder(),
                3 => new BmpBitmapEncoder(),
                _ => new PngBitmapEncoder()
            };
        }

        #endregion
    }
}
