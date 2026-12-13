using OnlineChatRoomServer.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OnlineChatRoomServer.Pages
{
    public class IndexModel : PageModel
    {
        private readonly UserConnectionManager _connectionManager;

        public IndexModel(UserConnectionManager connectionManager)
        {
            _connectionManager = connectionManager;
        }

        /// <summary>
        /// 服务启动时间，用于在页面上展示。
        /// </summary>
        public DateTime StartTime { get; private set; }

        /// <summary>
        /// 页面请求时的在线用户名列表，用于首屏渲染；
        /// 之后的增减由页面内 SignalR 连接实时刷新。
        /// </summary>
        public IReadOnlyCollection<string> OnlineUsers { get; private set; } = Array.Empty<string>();

        public void OnGet()
        {
            StartTime = DateTime.Now;
            OnlineUsers = _connectionManager.GetOnlineUsers();
        }
    }
}
