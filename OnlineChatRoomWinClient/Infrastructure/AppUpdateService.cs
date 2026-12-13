namespace OnlineChatRoomWinClient.Infrastructure
{
    public interface IAppUpdateService
    {
        Task<AppInfoDto?> CheckForUpdatesAsync(string appName);
        Task<string> DownloadPackageAsync(AppInfoDto appInfo);
        Task<string> PrepareUpdaterAsync(AppInfoDto appInfo);
        void StartUpdater(string updaterPath, string packagePath);
    }

    public class AppUpdateService : IAppUpdateService
    {
        public async Task<AppInfoDto?> CheckForUpdatesAsync(string appName)
        {
            return await UpdateService.GetLatestAsync(appName);
        }

        public async Task<string> DownloadPackageAsync(AppInfoDto appInfo)
        {
            return await UpdateService.DownloadPackageAsync(appInfo);
        }

        public async Task<string> PrepareUpdaterAsync(AppInfoDto appInfo)
        {
            return await UpdateService.PrepareUpdaterAsync(appInfo);
        }

        public void StartUpdater(string updaterPath, string packagePath)
        {
            UpdateService.StartUpdater(updaterPath, packagePath);
        }
    }
}
