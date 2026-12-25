using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace ProductionPlanningSystem.Services
{
    public class FtpService : IFtpService
    {
        private readonly string _server;
        private readonly string _basePath;
        private readonly string _username;
        private readonly string _password;
        private readonly ILogger<FtpService> _logger;

        public FtpService(IConfiguration configuration, ILogger<FtpService> logger)
        {
            var ftpSettings = configuration.GetSection("FtpSettings");
            _server = ftpSettings["Server"] ?? throw new ArgumentNullException("FTP Server is null.");
            _basePath = ftpSettings["BasePath"] ?? "/";
            _username = ftpSettings["Username"] ?? "anonymous";
            _password = ftpSettings["Password"] ?? "";
            _logger = logger;
        }

        public async Task UploadFileAsync(IFormFile file, string fileName)
        {

            string fullFileUri = $"{_server.TrimEnd('/')}/{_basePath.TrimStart('/')}{fileName}";
            var uri = new Uri(fullFileUri);

            _logger.LogInformation("Mencoba upload FTP ke: {Uri}", fullFileUri);

            try
            {
                var request = (FtpWebRequest)WebRequest.Create(uri);
                request.Method = WebRequestMethods.Ftp.UploadFile;

                request.Credentials = new NetworkCredential(_username, _password);

                request.UseBinary = true;
                request.UsePassive = true;

                using (var requestStream = await request.GetRequestStreamAsync())
                {
                    using (var fileStream = file.OpenReadStream())
                    {
                        await fileStream.CopyToAsync(requestStream);
                    }
                }

                _logger.LogInformation("FTP Upload sukses: {FileName}", fileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "FTP Upload GAGAL untuk {FullFileUri}", fullFileUri);

                throw new ApplicationException($"Gagal mengunggah file ke FTP: {ex.Message}", ex);
            }
        }

        public async Task UploadLocalFileAsync(string localFilePath, string remoteFileName)
        {

            if (!File.Exists(localFilePath))
            {
                _logger.LogError("FTP Upload GAGAL: File lokal tidak ditemukan di {LocalPath}", localFilePath);
                throw new FileNotFoundException($"File lokal tidak ditemukan: {localFilePath}");
            }

            string fullFileUri = $"{_server.TrimEnd('/')}/{_basePath.TrimStart('/')}{remoteFileName}";
            var uri = new Uri(fullFileUri);

            try
            {
                var request = (FtpWebRequest)WebRequest.Create(uri);
                request.Method = WebRequestMethods.Ftp.UploadFile;
                request.Credentials = new NetworkCredential(_username, _password);
                request.UseBinary = true;
                request.UsePassive = true;

                using (var requestStream = await request.GetRequestStreamAsync())
                {
                    using (var fileStream = new FileStream(localFilePath, FileMode.Open, FileAccess.Read))
                    {
                        await fileStream.CopyToAsync(requestStream);
                    }
                }

                _logger.LogInformation("FTP Upload sukses (Local File): {FileName}", remoteFileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "FTP Upload GAGAL untuk {FullFileUri}", fullFileUri);
                throw;
            }
        }

        public async Task DownloadFileAsync(string remoteFileName, string localSavePath)
        {

            string fullFileUri = $"{_server.TrimEnd('/')}/{_basePath.TrimStart('/')}{remoteFileName}";
            var uri = new Uri(fullFileUri);

            try
            {
                var request = (FtpWebRequest)WebRequest.Create(uri);
                request.Method = WebRequestMethods.Ftp.DownloadFile;
                request.Credentials = new NetworkCredential(_username, _password);
                request.UseBinary = true;
                request.UsePassive = true;

                using (var response = (FtpWebResponse)await request.GetResponseAsync())
                using (var responseStream = response.GetResponseStream())
                using (var fileStream = new FileStream(localSavePath, FileMode.Create))
                {
                    await responseStream.CopyToAsync(fileStream);
                }

                _logger.LogInformation("FTP Download sukses: {FileName} ke {LocalPath}", remoteFileName, localSavePath);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "FTP Download GAGAL dari {FullFileUri}", fullFileUri);
                throw;
            }
        }
    }
}
