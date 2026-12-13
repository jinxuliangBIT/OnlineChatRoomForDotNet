using System.Collections.Concurrent;

namespace OnlineChatRoomServer.Services
{
    /// <summary>
    /// 在线连接管理：维护 SignalR 连接 ID 与用户名的映射。
    /// 注册为单例，跨所有 Hub 实例共享。
    /// </summary>
    public class UserConnectionManager
    {
        private readonly ConcurrentDictionary<string, string> _connections = new();

        /// <summary>记录或更新连接对应的用户名。</summary>
        public void Add(string connectionId, string userName)
        {
            _connections[connectionId] = userName;
        }

        /// <summary>移除连接，返回其用户名；连接未注册过则返回 null。</summary>
        public string? Remove(string connectionId)
        {
            return _connections.TryRemove(connectionId, out var userName) ? userName : null;
        }

        /// <summary>查询连接对应的用户名；未注册返回 null。</summary>
        public string? GetUserName(string connectionId)
        {
            return _connections.TryGetValue(connectionId, out var userName) ? userName : null;
        }

        /// <summary>检查用户名是否已被其他连接占用。</summary>
        public bool IsNameTaken(string userName)
        {
            return _connections.Values.Contains(userName);
        }

        /// <summary>当前在线用户名（已去重）。</summary>
        public IReadOnlyCollection<string> GetOnlineUsers()
        {
            return _connections.Values.Distinct().ToList();
        }

        /// <summary>当前在线用户数量（已去重）。</summary>
        public int OnlineUserCount()
        {
            return _connections.Values.Distinct().Count();
        }

        /// <summary>检查是否有其他在线用户（排除指定连接 ID）。</summary>
        public bool HasOtherUsers(string connectionId)
        {
            var userName = GetUserName(connectionId);
            if (userName is null)
            {
                return OnlineUserCount() > 0;
            }

            // 统计使用不同用户名的连接数，排除当前连接
            var otherNames = _connections
                .Where(kvp => kvp.Key != connectionId)
                .Select(kvp => kvp.Value)
                .Distinct()
                .Count();

            return otherNames > 0;
        }

        /// <summary>
        /// 把所有使用 oldName 的连接改名为 newName。
        /// 返回是否有连接被改名（即 oldName 原本是否在线）；不在线则不做任何处理并返回 false。
        /// </summary>
        public bool Rename(string oldName, string newName)
        {
            var renamed = false;
            foreach (var kvp in _connections)
            {
                if (kvp.Value == oldName)
                {
                    _connections[kvp.Key] = newName;
                    renamed = true;
                }
            }
            return renamed;
        }
    }
}
