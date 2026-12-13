using System.Collections.Concurrent;

namespace OnlineChatRoomServer.Services
{
    /// <summary>
    /// 生成聊天室用户名（形如"用户1234"），保证不会与当前在线用户重名。
    /// 生成后短期内（<see cref="ReservationLifetime"/>）不会被再次发放，
    /// 用于覆盖"客户端取到用户名 → 连接 SignalR 注册"之间的空档。
    /// 注册为单例，线程安全。
    /// </summary>
    public class UserNameGenerator
    {
        /// <summary>已发放用户名的保留时长，到期后允许复用。</summary>
        private static readonly TimeSpan ReservationLifetime = TimeSpan.FromMinutes(30);

        private readonly UserConnectionManager _connectionManager;

        /// <summary>近期已发放的用户名 → 发放时刻。</summary>
        private readonly ConcurrentDictionary<string, DateTime> _recentlyIssued = new();

        public UserNameGenerator(UserConnectionManager connectionManager)
        {
            _connectionManager = connectionManager;
        }

        /// <summary>
        /// 获取一个唯一的用户名：随机取前缀 + 4 位数字，跳过在线用户与近期已发放的名字。
        /// </summary>
        /// <param name="clientType">客户端类型标识，"PC" → "PC用户XXXX"，"Android" → "Android用户XXXX"，"Web" → "Web用户XXXX"，其他 → "用户XXXX"。</param>
        public string Generate(string? clientType = null)
        {
            PruneExpired();

            var prefix = string.Equals(clientType, "PC", StringComparison.OrdinalIgnoreCase) ? "PC用户"
                       : string.Equals(clientType, "Android", StringComparison.OrdinalIgnoreCase) ? "Android用户"
                       : string.Equals(clientType, "Web", StringComparison.OrdinalIgnoreCase) ? "Web用户"
                       : "用户";

            var onlineUsers = _connectionManager.GetOnlineUsers().ToHashSet();

            // 4 位数字共有 9000 个候选；只有同时挤满 9000 个在线/保留名字才会取不到，
            // 对该演示场景而言不可能发生，故此处不设重试上限。
            while (true)
            {
                var candidate = $"{prefix}{Random.Shared.Next(1000, 10000)}";
                if (!onlineUsers.Contains(candidate) &&
                    _recentlyIssued.TryAdd(candidate, DateTime.UtcNow))
                {
                    return candidate;
                }
            }
        }

        /// <summary>
        /// 检查指定用户名是否已被占用：当前有在线用户在使用，或近期已发放尚未过期。
        /// </summary>
        public bool IsTaken(string userName)
        {
            PruneExpired();
            return _connectionManager.GetOnlineUsers().Contains(userName) ||
                   _recentlyIssued.ContainsKey(userName);
        }

        private void PruneExpired()
        {
            var now = DateTime.UtcNow;
            foreach (var (userName, issuedAt) in _recentlyIssued)
            {
                if (now - issuedAt > ReservationLifetime)
                {
                    _recentlyIssued.TryRemove(userName, out _);
                }
            }
        }
    }
}
