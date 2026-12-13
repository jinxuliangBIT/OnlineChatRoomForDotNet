using System.Diagnostics;
using System.IO;
using System.Windows;

namespace OnlineChatRoomWinClient.Dialogs
{
    public partial class SaveImageConfirmDialog : Window
    {
        public bool OpenInExplorer { get; private set; }

        public SaveImageConfirmDialog(string message)
        {
            InitializeComponent();
            MessageText.Text = message;
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            OpenInExplorer = OpenFolderCheckBox.IsChecked == true;
            DialogResult = true;
        }
    }
}
