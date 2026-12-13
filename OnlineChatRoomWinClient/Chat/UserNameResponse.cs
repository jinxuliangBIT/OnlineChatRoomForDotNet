namespace OnlineChatRoomWinClient.Chat
{
    public record UserNameResponse(string UserName);

    public record UserNameCheckResponse(bool Exist);

    /// <summary>与服务端 MessageHub.RenameResult 同形，Message 为改名结果提示语。</summary>
    public record RenameResult(string Message);
}
