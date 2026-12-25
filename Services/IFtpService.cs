namespace ProductionPlanningSystem.Services
{
    public interface IFtpService
    {

        Task UploadFileAsync(IFormFile file, string fileName);

        Task UploadLocalFileAsync(string localFilePath, string remoteFileName);
        Task DownloadFileAsync(string remoteFileName, string localSavePath);
    }
}
