using OnlineChatRoomServer.Services;
using Microsoft.AspNetCore.Mvc;

namespace OnlineChatRoomServer.Controllers;

/// <summary>
/// 用户名发放接口：客户端启动时先调用本接口获取唯一用户名，
/// 再用该用户名连接 SignalR 并调用 Register。
/// </summary>
[ApiController]
[Route("api/username")]
public class UserNameController : ControllerBase
{
    private readonly UserNameGenerator _userNameGenerator;

    public UserNameController(UserNameGenerator userNameGenerator)
    {
        _userNameGenerator = userNameGenerator;
    }

    /// <summary>
    /// 获取一个当前未被使用、且近期不会重复发放的用户名。
    /// 可选参数 clientType 指定客户端类型："PC" → "PC用户XXXX"，"Android" → "Android用户XXXX"，"Web" → "Web用户XXXX"，未指定 → "用户XXXX"。
    /// 返回示例：{ "userName": "用户1234" }
    /// </summary>
    [HttpGet]
    public ActionResult<UserNameResponse> Get([FromQuery] string? clientType = null)
    {
        return new UserNameResponse(_userNameGenerator.Generate(clientType));
    }

    /// <summary>
    /// 检查指定用户名是否已被其他用户占用。
    /// 返回示例：{ "exist": true }（已占用） / { "exist": false }（可用）。
    /// </summary>
    [HttpGet("check")]
    public ActionResult Check([FromQuery] string userName)
    {
        bool result = _userNameGenerator.IsTaken(userName);
        return Ok(new { Exist = result });
    }
}


/// <summary>用户名发放接口的响应体。</summary>
public record UserNameResponse(string UserName);
