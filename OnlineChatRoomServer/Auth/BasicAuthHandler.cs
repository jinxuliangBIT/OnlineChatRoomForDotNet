using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace OnlineChatRoomServer.Auth;

/// <summary>Basic 认证方案的默认常量。</summary>
public static class BasicAuthDefaults
{
    public const string Scheme = "Basic";
}

/// <summary>
/// Basic 认证方案的配置：用户名来自 appsettings.json 的 Announcements:ManagerName；
/// 密码优先取环境变量 ChatRoomManagerPassword，未设置（或为空白）时回落到 Announcements:ManagerPassword。
/// </summary>
public class BasicAuthOptions : AuthenticationSchemeOptions
{
    public string ManagerName { get; set; } = "";
    public string ManagerPassword { get; set; } = "";
}

/// <summary>
/// HTTP Basic 认证处理器：解析 Authorization: Basic base64(用户名:密码) 头，
/// 与配置中的管理员账号比对（固定时间比较，防时序攻击）。
/// 认证失败时返回 401 并携带 WWW-Authenticate 头，触发浏览器内置登录框。
/// </summary>
public class BasicAuthHandler : AuthenticationHandler<BasicAuthOptions>
{
    public BasicAuthHandler(
        IOptionsMonitor<BasicAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var header))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var value = header.ToString();
        if (!value.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(value["Basic ".Length..].Trim()));
        }
        catch (FormatException)
        {
            return Task.FromResult(AuthenticateResult.Fail("Authorization 头不是合法的 Base64"));
        }

        var sep = decoded.IndexOf(':');
        if (sep < 0)
        {
            return Task.FromResult(AuthenticateResult.Fail("Authorization 头缺少 用户名:密码 分隔符"));
        }

        var name = decoded[..sep];
        var password = decoded[(sep + 1)..];

        if (!FixedTimeEquals(name, Options.ManagerName) ||
            !FixedTimeEquals(password, Options.ManagerPassword))
        {
            return Task.FromResult(AuthenticateResult.Fail("用户名或密码错误"));
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, name)], Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        // HTTP 头只允许 ASCII，realm 不能用中文
        Response.Headers.WWWAuthenticate = "Basic realm=\"Announcements\", charset=\"UTF-8\"";
        return base.HandleChallengeAsync(properties);
    }

    private static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
