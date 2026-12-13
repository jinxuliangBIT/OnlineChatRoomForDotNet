using System.Windows;

namespace OnlineChatRoomWinClient.Dialogs
{
    public partial class RenameDialog : Window
    {
        private readonly string _currentUserName;
        private readonly Func<string, Task<bool>> _isNameTakenAsync;

        public string NewUserName { get; private set; } = string.Empty;

        public RenameDialog(string currentUserName, Func<string, Task<bool>> isNameTakenAsync)
        {
            InitializeComponent();
            _currentUserName = currentUserName;
            _isNameTakenAsync = isNameTakenAsync;
            UserNameTextBox.Text = currentUserName;
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            UserNameTextBox.Focus();
            UserNameTextBox.SelectAll();
        }

        private async void OkButton_Click(object sender, RoutedEventArgs e)
        {
            var newName = UserNameTextBox.Text.Trim();
            if (newName.Length == 0)
            {
                MessageBox.Show(this, "用户名不能为空。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                ReselectName();
                return;
            }

            // 未改动：无需改名，按取消处理
            if (newName == _currentUserName)
            {
                DialogResult = false;
                return;
            }

            OkButton.IsEnabled = false;
            try
            {
                if (await _isNameTakenAsync(newName))
                {
                    MessageBox.Show(this, $"用户名“{newName}”已被占用，请换一个。", "提示",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    ReselectName();
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"检查用户名失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                ReselectName();
                return;
            }
            finally
            {
                OkButton.IsEnabled = true;
            }

            NewUserName = newName;
            DialogResult = true;
        }

        private void ReselectName()
        {
            UserNameTextBox.Focus();
            UserNameTextBox.SelectAll();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
