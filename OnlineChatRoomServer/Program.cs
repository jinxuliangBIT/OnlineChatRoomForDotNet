using OnlineChatRoomServer.Auth;
using OnlineChatRoomServer.Hubs;
using OnlineChatRoomServer.Services;

namespace OnlineChatRoomServer
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers();
            builder.Services.AddRazorPages();
            builder.Services.AddSignalR(options =>
            {
                options.MaximumReceiveMessageSize = 20 * 1024 * 1024; // 20MB
                options.KeepAliveInterval = TimeSpan.FromSeconds(
                    builder.Configuration.GetValue("SignalR:KeepAliveIntervalSeconds", 15));
                options.ClientTimeoutInterval = TimeSpan.FromSeconds(
                    builder.Configuration.GetValue("SignalR:ClientTimeoutIntervalSeconds", 30));
            }).AddMessagePackProtocol();

            builder.Services.AddSingleton<UserConnectionManager>();
            builder.Services.AddSingleton<UserNameGenerator>();
            builder.Services.AddSingleton<LLMHelper>();
            builder.Services.AddSingleton<ConversationStore>();
            builder.Services.AddSingleton<AnnouncementService>();

            // 公告管理鉴权：HTTP Basic，账号密码来自项目配置文件中的 Announcements 节。
            // 密码可被环境变量 ChatRoomManagerPassword 覆盖（部署时不必把口令写进 appsettings.json），
            // 空白值视为未设置，仍回落到配置文件；用户名不受影响。
            var envManagerPassword = builder.Configuration["ChatRoomManagerPassword"];
            var useEnvManagerPassword = !string.IsNullOrWhiteSpace(envManagerPassword);
            builder.Services.AddAuthentication(BasicAuthDefaults.Scheme)
                .AddScheme<BasicAuthOptions, BasicAuthHandler>(BasicAuthDefaults.Scheme, options =>
                {
                    options.ManagerName = builder.Configuration["Announcements:ManagerName"] ?? "";
                    options.ManagerPassword = useEnvManagerPassword
                        ? envManagerPassword!
                        : builder.Configuration["Announcements:ManagerPassword"] ?? "";
                });
            builder.Services.AddAuthorization();

            var app = builder.Build();

            // 只记录口令来源，不输出口令本身
            app.Logger.LogInformation("公告管理密码来源: {Source}",
                useEnvManagerPassword ? "环境变量 ChatRoomManagerPassword" : "appsettings.json Announcements:ManagerPassword");

            // Configure the HTTP request pipeline.

            app.UseHttpsRedirection();
            app.UseStaticFiles();

            app.UseAuthentication();
            app.UseAuthorization();


            app.MapControllers();
            app.MapRazorPages();
            app.MapHub<MessageHub>("/messageHub");

       

            app.Run();
        }
    }
}
