using System.Windows;
using System.Windows.Controls;
using OnlineChatRoomWinClient.Chat;

namespace OnlineChatRoomWinClient.Messaging
{
    public class ChatMessageTemplateSelector : DataTemplateSelector
    {
        public DataTemplate? PlainTemplate { get; set; }

        public DataTemplate? MarkdownTemplate { get; set; }

        public override DataTemplate? SelectTemplate(object item, DependencyObject container)
        {
            return item is ChatMessage { Kind: MessageKind.Ai } ? MarkdownTemplate : PlainTemplate;
        }
    }
}
