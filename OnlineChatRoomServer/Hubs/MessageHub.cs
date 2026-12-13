using OnlineChatRoomServer.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.SemanticKernel;
using System.Runtime.CompilerServices;
using System.Text;

namespace OnlineChatRoomServer.Hubs;

/// <summary>
/// 聊天室 Hub：客户端连接后注册用户名，消息经服务端补上用户名后广播给所有在线用户。
/// 事件约定（所有平台客户端一致）：
///   ReceiveMessage(userName, message) —— 聊天消息
///   ReceiveImage(userName, imageData, contentType) —— 图片消息
///   ReceiveAudio(userName, audioData, contentType) —— 音频消息
///   UserOnline(userName) / UserOffline(userName) —— 上线/下线通知
/// 方法约定：
///   StreamAnnouncement() —— 服务端→客户端流式播报（仅发给发起调用的连接）
///   AskAI(question) —— AI 问答，LLM 回答以流式推回（仅发给提问的连接，不广播）
///   GetOnlineUsers() —— 返回当前在线用户名列表
/// 未注册的纯观察者连接（如主页看板）同样可调用 GetOnlineUsers
/// 并接收 UserOnline/UserOffline 事件，不参与聊天。
/// </summary>
public class MessageHub : Hub
{
    /// <summary>
    /// 各平台客户端把 AI 回答的署名固定为这个名字，真人占用它会让消息归属和 AI 回答混在一起，
    /// 因此改名时拒绝。
    /// </summary>
    private const string ReservedAiUserName = "AI";

    //以下这些字段，将会通过依赖注入方式，引用到真实的对象
    private readonly UserConnectionManager _connectionManager;
    private readonly LLMHelper _llmHelper;
    private readonly ConversationStore _conversationStore;
    private readonly AnnouncementService _announcementService;
    private readonly ILogger<MessageHub> _logger;

    public MessageHub(
        UserConnectionManager connectionManager,
        LLMHelper llmHelper,
        ConversationStore conversationStore,
        AnnouncementService announcementService,
        ILogger<MessageHub> logger)
    {
        _connectionManager = connectionManager;
        _llmHelper = llmHelper;
        _conversationStore = conversationStore;
        _announcementService = announcementService;
        _logger = logger;
    }

    /// <summary>
    /// 客户端连接后调用，注册用户名并通知其他用户。
    /// 如果用户名已被占用，抛出 HubException 拒绝注册。
    /// </summary>
    public async Task Register(string userName)
    {
        if (_connectionManager.IsNameTaken(userName))
        {
            _logger.LogWarning("注册失败：用户名已存在 - {UserName}", userName);
            throw new HubException("用户名已存在");
        }

        _connectionManager.Add(Context.ConnectionId, userName);
        _logger.LogInformation("用户注册: {UserName} (ConnectionId: {ConnectionId})", userName, Context.ConnectionId);
        await Clients.Others.SendAsync("UserOnline", userName);
    }

    /// <summary>
    /// 接收客户端消息，以注册的用户名广播给所有在线用户（含发送者回显）。
    /// </summary>
    public async Task SendMessage(string message)
    {
        var userName = _connectionManager.GetUserName(Context.ConnectionId);
        if (userName is null)
        {
            _logger.LogWarning("未注册的连接尝试发送消息: ConnectionId={ConnectionId}", Context.ConnectionId);
            return; // 未注册的连接不转发
        }

        await Clients.All.SendAsync("ReceiveMessage", userName, message);
    }

    /// <summary>
    /// 接收客户端发送的图片，转发给其他在线用户。
    /// imageData 为图片的二进制字节数组，contentType 为 MIME 类型（如 image/png）。
    /// 仅当排除发送者后在线用户大于 1 人时才转发。
    /// </summary>
    public async Task SendImage(byte[] imageData, string contentType)
    {
        var userName = _connectionManager.GetUserName(Context.ConnectionId);
        if (userName is null)
        {
            return;
        }

        if (_connectionManager.HasOtherUsers(Context.ConnectionId))
        {
            await Clients.Others.SendAsync("ReceiveImage", userName, imageData, contentType);
        }
    }

    /// <summary>
    /// 接收客户端发送的音频，转发给其他在线用户。
    /// audioData 为音频的二进制字节数组，contentType 为 MIME 类型（如 audio/mp4）。
    /// 仅当排除发送者后在线用户大于 1 人时才转发。
    /// </summary>
    public async Task SendAudio(byte[] audioData, string contentType)
    {
        var userName = _connectionManager.GetUserName(Context.ConnectionId);
        if (userName is null)
        {
            return;
        }

        if (_connectionManager.HasOtherUsers(Context.ConnectionId))
        {
            await Clients.Others.SendAsync("ReceiveAudio", userName, audioData, contentType);
        }
    }

    /// <summary>
    /// 返回当前在线用户名列表（已去重，含调用者自己）。
    /// 各平台客户端通过 connection.InvokeAsync&lt;IReadOnlyList&lt;string&gt;&gt;("GetOnlineUsers") 获取。
    /// </summary>
    public Task<IReadOnlyCollection<string>> GetOnlineUsers()
    {
        return Task.FromResult(_connectionManager.GetOnlineUsers());
    }

    /// <summary>
    /// 改名：把在线用户名 oldName 改为 newName。
    /// oldName 在线且 newName 未被占用时直接改名，并向其他在线用户广播 UserRenamed 通知；
    /// 不在线（用户未连接聊天室、不在用户名清单中）则返回失败；
    /// newName 已被其他用户占用也返回失败；
    /// newName 撞上 AI 回答的保留署名同样返回失败。
    /// 返回 RenameResult，Message 为"改名成功"、"指定的用户名，不在在线用户清单中"、"新用户名已存在"
    /// 或"AI这个名字具有特殊含义，不能起这个名"。
    /// </summary>
    public async Task<RenameResult> Rename(string oldName, string newName)
    {
        if (string.Equals(newName, ReservedAiUserName, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("改名被拒绝：{OldName} 试图使用保留名 {NewName}。", oldName, newName);
            return new RenameResult("AI这个名字具有特殊含义，不能起这个名。");
        }

        if (_connectionManager.IsNameTaken(newName) && newName != oldName)
        {
            return new RenameResult("新用户名已存在");
        }

        if (!_connectionManager.Rename(oldName, newName))
        {
            return new RenameResult("指定的用户名，不在在线用户清单中。");
        }

        // AI 会话按用户名索引，不迁移的话旧用户名条目会变成永远不会回收的内存
        _conversationStore.RenameUser(oldName, newName);

        await Clients.Others.SendAsync("UserRenamed", oldName, newName);
        return new RenameResult("改名成功。");
    }

    /// <summary>
    /// 流式播报（服务端→客户端流式）：随机选取一条服务器公告，逐字延时推送，
    /// 客户端逐块追加渲染即为"打字机"效果。
    /// 各平台客户端通过 connection.StreamAsync&lt;string&gt;("StreamAnnouncement") 消费，
    /// 流仅发送给发起调用的连接；客户端取消订阅会触发 cancellationToken。
    /// </summary>
    public async IAsyncEnumerable<string> StreamAnnouncement(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var text = _announcementService.GetRandomAnnouncement();
        const int chunkSize = 3;
        for (var i = 0; i < text.Length; i += chunkSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(chunkSize, text.Length - i);
            yield return text.Substring(i, length);
            await Task.Delay(50, cancellationToken);
        }
    }

    /// <summary>
    /// AI 问答（服务端→客户端流式）：把问题连同历史对话转交给 LLM，回答逐块流式推回。
    /// 客户端通过 connection.StreamAsync&lt;string&gt;("AskAI", question) 消费，
    /// 流仅发送给发起调用的连接，问题和回答都不广播给其他用户；
    /// 客户端取消订阅（如断开连接）会中止 LLM 生成。
    /// 同一用户的并发请求通过信号量串行化，保证 ChatHistory 读写顺序正确。
    /// </summary>
    public IAsyncEnumerable<string> AskAI(
        string question,
        CancellationToken cancellationToken = default)
    {
        return AskAICoreAsync(question, cancellationToken);
    }

    private async IAsyncEnumerable<string> AskAICoreAsync(
        string question,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var userName = _connectionManager.GetUserName(Context.ConnectionId);
        if (userName is null)
        {
            yield break;
        }

        var semaphore = _conversationStore.GetOrCreateSemaphore(userName);
        await semaphore.WaitAsync(cancellationToken);
        try
        {
            var history = _conversationStore.GetOrCreate(userName);

            // 裁剪历史，防止 token 超限（在添加新消息前执行）
            _conversationStore.Trim(history);

            // 将当前用户消息加入历史
            history.AddUserMessage(question);
            _logger.LogInformation("用户 {UserName} 发起 AI 提问: {Question}。", userName, question);

            // 流式调用 LLM，同时收集完整回复
            var replyBuilder = new StringBuilder();

            await foreach (var chunk in _llmHelper.StreamChatReplyAsync(history, cancellationToken))
            {
                replyBuilder.Append(chunk);
                yield return chunk;
            }

            // 流结束后将完整的 assistant 回复写入历史
            history.AddAssistantMessage(replyBuilder.ToString());
            _logger.LogInformation("用户 {UserName} 的 AI 回答完成，共 {Length} 字符。", userName, replyBuilder.Length);
        }
        finally
        {
            semaphore.Release();
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userName = _connectionManager.Remove(Context.ConnectionId);
        if (userName is not null)
        {
            _logger.LogInformation("用户断开: {UserName} (ConnectionId: {ConnectionId}), 异常: {Exception}。",
                userName, Context.ConnectionId, exception?.Message ?? "无");

            // 名字下最后一个连接离开才广播下线并清理历史，
            // 避免新旧连接重叠窗口把仍存活的同名连接误报下线。
            if (!_connectionManager.GetOnlineUsers().Contains(userName))
            {
                _conversationStore.RemoveUser(userName);
                await Clients.Others.SendAsync("UserOffline", userName);
            }
        }
        else
        {
            _logger.LogDebug("未注册的连接断开: ConnectionId={ConnectionId}。", Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }
}

/// <summary>改名接口的返回体。</summary>
public record RenameResult(string Message);
