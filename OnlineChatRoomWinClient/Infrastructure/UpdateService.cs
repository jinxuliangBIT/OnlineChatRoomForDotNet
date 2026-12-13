using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;

namespace OnlineChatRoomWinClient.Infrastructure
{
    public record AppInfoDto(int Id, string AppName, string Version, string DownloadUrl, string? UpdaterUrl, string? ReleaseNotes, DateTime PublishTime);

    public class UpdateService
    {

    private const string ServiceBaseUrl = "https://jinxuliang.com/AppUpdateService";

    private const string UpdaterTempPrefix = "OnlineChatRoomWinClient_";

    public static HttpClient SharedHttpClient { get; } = new()
    {
        BaseAddress = new Uri(ServiceBaseUrl),
        Timeout = TimeSpan.FromSeconds(10),
    };

    public static string AppName => Path.GetFileNameWithoutExtension(Environment.ProcessPath!);

    // 单文件发布时 AppContext.BaseDirectory 指向 %TEMP% 下的运行期提取缓存目录，
    // 只有 Environment.ProcessPath 所在目录才是真正的安装目录
    public static string InstallDir => Path.GetDirectoryName(Environment.ProcessPath!)!;

    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);

    public static async Task<AppInfoDto?> GetLatestAsync(string appName, CancellationToken ct = default)
    {
        using var response = await SharedHttpClient.GetAsync(
            $"{ServiceBaseUrl}/api/appinfos/latest?appName={Uri.EscapeDataString(appName)}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();

        var item = await response.Content.ReadFromJsonAsync<AppInfoItemDto>(ct);
        return item is null
            ? null
            : new AppInfoDto(item.Id, item.AppName, item.Version, item.DownloadUrl,
                item.UpdaterUrl, item.ReleaseNotes, item.PublishTime);
    }

    private record AppInfoItemDto(int Id, string AppName, string Version, string DownloadUrl, string? UpdaterUrl, string? ReleaseNotes, DateTime PublishTime);

    public static async Task<string> DownloadPackageAsync(AppInfoDto info, CancellationToken ct = default)
    {
        var localPath = Path.Combine(Path.GetTempPath(),
            $"{info.AppName}_{info.Version}_{Environment.ProcessId}.zip");
        await DownloadFileAsync(ServiceBaseUrl + info.DownloadUrl, localPath, ct);
        return localPath;
    }

    /// <summary>
    /// 返回可直接运行的 Updater.exe 路径。服务端为该版本指定了 UpdaterUrl 时，下载并解压到 %TEMP%
    /// 下的唯一目录后从那里运行，这样更新包可以替换安装目录里的任何文件（含旧 Updater.exe）；
    /// 未指定时退回使用安装目录里的 Updater.exe。
    /// </summary>
    public static async Task<string> PrepareUpdaterAsync(AppInfoDto info, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.UpdaterUrl))
        {
            var bundled = Path.Combine(InstallDir, "Updater.exe");
            if (!File.Exists(bundled))
                throw new FileNotFoundException($"未找到更新程序：{bundled}", bundled);
            return bundled;
        }

        var zipPath = Path.Combine(Path.GetTempPath(), $"{UpdaterTempPrefix}{Environment.ProcessId}.zip");
        var extractDir = Path.Combine(Path.GetTempPath(), $"{UpdaterTempPrefix}{Guid.NewGuid():N}");
        try
        {
            await DownloadFileAsync(ServiceBaseUrl + info.UpdaterUrl!, zipPath, ct);
            ZipFile.ExtractToDirectory(zipPath, extractDir);

            var updaterPath = Path.Combine(GetPayloadRoot(extractDir), "Updater.exe");
            if (!File.Exists(updaterPath))
                throw new FileNotFoundException(
                    $"更新程序包中没有 Updater.exe：{info.UpdaterUrl}", updaterPath);
            return updaterPath;
        }
        finally
        {
            TryDeleteFile(zipPath);
        }
    }

    public static void StartUpdater(string updaterPath, string packagePath)
    {
        var exeName = Path.GetFileName(Environment.ProcessPath!);
        // 目录以分隔符结尾时（如盘符根目录），直接加引号会被当作转义符，须先去掉
        var targetDir = Path.TrimEndingDirectorySeparator(InstallDir);
        var args = $"--pid {Environment.ProcessId} --package \"{packagePath}\" --target \"{targetDir}\" --exe \"{exeName}\"";

        Process.Start(new ProcessStartInfo
        {
            FileName = updaterPath,
            Arguments = args,
            WorkingDirectory = Path.GetDirectoryName(updaterPath)!,
            UseShellExecute = true,
        });
    }

    /// <summary>
    /// Updater 运行期间无法删除自己所在的临时目录（Windows 锁定正在运行的映像文件），
    /// 残留只能等下次启动主程序时清理。仍在运行中的 Updater 所在目录会被跳过。
    /// </summary>
    public static void CleanupUpdaterTempDirs()
    {
        var tempPath = Path.GetTempPath();
        var inUse = InUseUpdaterDirs();

        foreach (var dir in Directory.GetDirectories(tempPath, $"{UpdaterTempPrefix}*"))
        {
            if (inUse.Any(p => p.StartsWith(dir, StringComparison.OrdinalIgnoreCase)))
                continue;
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (Exception)
            {
                // 文件被占用或无权限，留到下次启动再清理
            }
        }
    }

    private static List<string> InUseUpdaterDirs()
    {
        var dirs = new List<string>();
        foreach (var process in Process.GetProcessesByName("Updater"))
        {
            using (process)
            {
                try
                {
                    var dir = Path.GetDirectoryName(process.MainModule?.FileName);
                    if (dir is not null) dirs.Add(dir);
                }
                catch (Exception)
                {
                    // 无权读取其他用户/提权进程的路径，忽略
                }
            }
        }
        return dirs;
    }

    private static async Task DownloadFileAsync(string url, string localPath, CancellationToken ct)
    {
        var requestUrl = Uri.IsWellFormedUriString(url, UriKind.Absolute)
            ? new Uri(url)
            : new Uri(SharedHttpClient.BaseAddress!, url);

        using var response = await SharedHttpClient.GetAsync(requestUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var target = File.Create(localPath);
        await source.CopyToAsync(target, ct);
    }

    // 压缩包有两种常见打包方式：文件直接在根，或整体包在一个顶层文件夹里。后者需下钻一层。
    private static string GetPayloadRoot(string extractDir)
    {
        if (Directory.GetFiles(extractDir).Length > 0)
            return extractDir;

        var dirs = Directory.GetDirectories(extractDir);
        return dirs.Length == 1 ? dirs[0] : extractDir;
    }

    private static void TryDeleteFile(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            File.Delete(path);
        }
        catch (Exception)
        {
            // 临时文件删不掉不影响更新流程
        }
    }
}}
