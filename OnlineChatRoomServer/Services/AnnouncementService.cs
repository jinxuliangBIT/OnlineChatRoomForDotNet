using System.Text.Encodings.Web;
using System.Text.Json;

namespace OnlineChatRoomServer.Services;

public class AnnouncementService
{
    private List<string> _announcements;
    private readonly string _filePath;
    private readonly object _lock = new();
    private readonly ILogger<AnnouncementService> _logger;

    public AnnouncementService(IWebHostEnvironment environment, IConfiguration configuration, ILogger<AnnouncementService> logger)
    {
        _logger = logger;

        // 开发环境：使用项目根目录（方便调试）
        // 生产环境：使用配置文件指定的目录（已配置应用程序池权限）
        if (environment.IsDevelopment())
        {
            _filePath = Path.Combine(environment.ContentRootPath, "announcements.json");
        }
        else
        {
            var dataPath = configuration["Announcements:DataPath"] ?? @"D:\WebChatRoomData";
            
            if (!Directory.Exists(dataPath))
            {
                Directory.CreateDirectory(dataPath);
            }
            
            _filePath = Path.Combine(dataPath, "announcements.json");
            
            // 检查数据目录下的文件是否存在或为空
            // 如果不存在或为空，从安装包中复制
            if (!File.Exists(_filePath) || new FileInfo(_filePath).Length == 0)
            {
                var packageFilePath = Path.Combine(environment.ContentRootPath, "announcements.json");
                if (File.Exists(packageFilePath))
                {
                    File.Copy(packageFilePath, _filePath, true);
                }
            }
        }
        
        _announcements = LoadAnnouncements();
    }

    private List<string> LoadAnnouncements()
    {
        if (!File.Exists(_filePath))
        {
            _logger.LogWarning("公告文件不存在: {FilePath}，使用默认公告", _filePath);
            return new List<string> { "欢迎来到聊天室！" };
        }

        try
        {
            var json = File.ReadAllText(_filePath);
            var announcements = JsonSerializer.Deserialize<List<string>>(json);
            if (announcements == null || announcements.Count == 0)
            {
                _logger.LogWarning("公告文件为空或解析后无内容: {FilePath}", _filePath);
                return new List<string> { "欢迎来到聊天室！" };
            }
            return announcements;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "加载公告文件失败: {FilePath}，使用默认公告", _filePath);
            return new List<string> { "欢迎来到聊天室！" };
        }
    }

    private void SaveAnnouncements()
    {
        //原样序列化，避免中文被转义
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        var json = JsonSerializer.Serialize(_announcements, options);
        
        // 原子替换：先写临时文件，再覆盖原文件，防止进程崩溃导致数据损坏
        var tempPath = _filePath + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "保存公告文件失败: {FilePath}", _filePath);
            throw;
        }
    }

    public List<string> GetAll()
    {
        lock (_lock)
        {
            return new List<string>(_announcements);
        }
    }

    public string? GetByIndex(int index)
    {
        lock (_lock)
        {
            if (index < 0 || index >= _announcements.Count)
            {
                return null;
            }
            return _announcements[index];
        }
    }

    public string GetRandomAnnouncement()
    {
        lock (_lock)
        {
            return _announcements[Random.Shared.Next(_announcements.Count)];
        }
    }

    public int Add(string announcement)
    {
        lock (_lock)
        {
            _announcements.Add(announcement);
            SaveAnnouncements();
            return _announcements.Count - 1;
        }
    }

    public bool Update(int index, string announcement)
    {
        lock (_lock)
        {
            if (index < 0 || index >= _announcements.Count)
            {
                return false;
            }
            _announcements[index] = announcement;
            SaveAnnouncements();
            return true;
        }
    }

    public bool Delete(int index)
    {
        lock (_lock)
        {
            if (index < 0 || index >= _announcements.Count)
            {
                return false;
            }
            _announcements.RemoveAt(index);
            SaveAnnouncements();
            return true;
        }
    }
}
