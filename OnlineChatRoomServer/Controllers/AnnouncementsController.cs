using OnlineChatRoomServer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace OnlineChatRoomServer.Controllers;

/// <summary>
/// 公告管理 API：提供公告的增删改查功能。
/// 数据保存在 announcements.json 文件中，修改后自动同步到 MessageHub。
/// 查询接口匿名可用；增删改需要 Basic 鉴权（账号密码见配置 Announcements 节）。
/// </summary>
[ApiController]
[Route("api/announcements")]
public class AnnouncementsController : ControllerBase
{
    private readonly AnnouncementService _announcementService;

    public AnnouncementsController(AnnouncementService announcementService)
    {
        _announcementService = announcementService;
    }

    /// <summary>
    /// 获取所有公告列表。
    /// 返回示例：[ "公告1", "公告2", ... ]
    /// </summary>
    [HttpGet]
    public ActionResult<List<string>> GetAll()
    {
        return Ok(_announcementService.GetAll());
    }

    /// <summary>
    /// 获取指定索引的公告。
    /// 返回示例：{ "index": 0, "content": "公告内容" }
    /// </summary>
    [HttpGet("{index}")]
    public ActionResult GetByIndex(int index)
    {
        var content = _announcementService.GetByIndex(index);
        if (content == null)
        {
            return NotFound(new { Message = "公告不存在" });
        }
        return Ok(new { Index = index, Content = content });
    }

    /// <summary>
    /// 新增公告。
    /// 请求体：{ "content": "新公告内容" }
    /// 返回示例：{ "index": 4, "content": "新公告内容" }
    /// </summary>
    [Authorize]
    [HttpPost]
    public ActionResult Add([FromBody] AnnouncementRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Content))
        {
            return BadRequest(new { Message = "公告内容不能为空" });
        }

        var index = _announcementService.Add(request.Content);
        
        return CreatedAtAction(
            nameof(GetByIndex), 
            new { index }, 
            new { Index = index, Content = request.Content });
    }

    /// <summary>
    /// 更新指定索引的公告。
    /// 请求体：{ "content": "更新后的公告内容" }
    /// 返回示例：{ "message": "更新成功", "index": 0, "content": "更新后的公告内容" }
    /// </summary>
    [Authorize]
    [HttpPut("{index}")]
    public ActionResult Update(int index, [FromBody] AnnouncementRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Content))
        {
            return BadRequest(new { Message = "公告内容不能为空" });
        }

        if (!_announcementService.Update(index, request.Content))
        {
            return NotFound(new { Message = "公告不存在" });
        }

        return Ok(new { Message = "更新成功", Index = index, Content = request.Content });
    }

    /// <summary>
    /// 删除指定索引的公告。
    /// 返回示例：{ "message": "删除成功" }
    /// </summary>
    [Authorize]
    [HttpDelete("{index}")]
    public ActionResult Delete(int index)
    {
        if (!_announcementService.Delete(index))
        {
            return NotFound(new { Message = "公告不存在" });
        }

        return Ok(new { Message = "删除成功" });
    }
}

/// <summary>公告请求体。</summary>
public record AnnouncementRequest(string Content);
