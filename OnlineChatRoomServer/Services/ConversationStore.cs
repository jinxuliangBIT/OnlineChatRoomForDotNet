using System.Collections.Concurrent;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace OnlineChatRoomServer.Services
{
    /// <summary>
    /// 按用户维护 AI 对话历史的内存存储。
    /// 注册为单例，跨所有 Hub 实例共享。
    /// 每个用户有一把独立的 SemaphoreSlim，用于串行化同一用户的并发 AskAI 请求。
    /// </summary>
    public class ConversationStore
    {
        /// <summary>每个用户最多保留的对话轮数（一问一答算一轮）。</summary>
        private const int MaxRounds = 20;

        private readonly ConcurrentDictionary<string, ChatHistory> _histories = new();
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _userLocks = new();

        /// <summary>获取或创建指定用户的对话历史。</summary>
        public ChatHistory GetOrCreate(string userName)
        {
            return _histories.GetOrAdd(userName, _ =>
            {
                var history = new ChatHistory();
                history.AddSystemMessage("你是一个有用的AI助手，请用中文回答问题。");
                return history;
            });
        }

        /// <summary>
        /// 用户下线时移除其全部会话状态（历史 + 并发锁），避免字典随用户名轮换无限增长。
        /// 锁不 Dispose：断线瞬间可能仍有 AskAI 在 finally 中 Release，Dispose 会抛 ObjectDisposedException；
        /// SemaphoreSlim 无非托管资源，摘掉引用交给 GC 回收即可。
        /// </summary>
        public void RemoveUser(string userName)
        {
            _histories.TryRemove(userName, out _);
            _userLocks.TryRemove(userName, out _);
        }

        /// <summary>改名时把会话状态迁移到新用户名，防止旧用户名的条目成为孤儿。</summary>
        public void RenameUser(string oldName, string newName)
        {
            if (oldName == newName)
            {
                return;
            }

            if (_histories.TryRemove(oldName, out var history))
            {
                _histories[newName] = history;
            }

            if (_userLocks.TryRemove(oldName, out var semaphore))
            {
                _userLocks[newName] = semaphore;
            }
        }

        /// <summary>获取或创建指定用户的信号量锁，用于串行化该用户的并发 AskAI 请求。</summary>
        public SemaphoreSlim GetOrCreateSemaphore(string userName)
        {
            return _userLocks.GetOrAdd(userName, _ => new SemaphoreSlim(1, 1));
        }

        /// <summary>裁剪历史，保留系统消息 + 最近 MaxRounds 轮对话。</summary>
        public void Trim(ChatHistory history)
        {
            // 系统消息始终保留在 index 0，其余按轮数裁剪
            // 每轮 = 1 条 user + 1 条 assistant = 2 条消息
            const int systemCount = 1;
            var nonSystemCount = history.Count - systemCount;
            var maxMessages = MaxRounds * 2;

            if (nonSystemCount > maxMessages)
            {
                var removeCount = nonSystemCount - maxMessages;
                // 跳过系统消息，从最早的对话消息开始移除
                for (var i = 0; i < removeCount; i++)
                {
                    history.RemoveAt(systemCount);
                }
            }
        }
    }
}
