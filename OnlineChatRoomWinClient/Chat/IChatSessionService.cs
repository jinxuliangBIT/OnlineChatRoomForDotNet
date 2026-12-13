namespace OnlineChatRoomWinClient.Chat
{
    public interface IChatSessionService : IDisposable
    {
        bool IsConnected { get; }
        string? UserName { get; }

        event Action<string, string>? MessageReceived;
        event Action<string, byte[], string>? ImageReceived;
        event Action<string, byte[], string>? AudioReceived;
        event Action<string>? UserOnline;
        event Action<string>? UserOffline;
        event Action<string, string>? UserRenamed;
        event Action<Exception?>? ConnectionClosed;
        event Action<IReadOnlyList<string>>? OnlineUsersUpdated;

        Task InitializeAsync();
        Task ConnectAsync();
        Task DisconnectAsync();
        Task<(bool Success, string Message)> RenameAsync(string oldName, string newName);
        Task<IReadOnlyList<string>> GetOnlineUsersAsync();
        IAsyncEnumerable<string> StreamAnnouncementAsync();
        IAsyncEnumerable<string> AskAIAsync(string question);
        
        // Send operations
        Task SendTextAsync(string message);
        Task SendImageAsync(byte[] imageData, string contentType);
        Task SendAudioAsync(byte[] audioData, string contentType);
    }
}
