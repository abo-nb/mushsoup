using System.Net;
using BuildingBlocks.Contracts;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Upload;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Resources.Storage;

/// <summary>
/// Google Drive 存储。服务账号或 OAuth 已授权用户 JSON 都走 GoogleCredential.FromJson，
/// 服务账号必须能被共享文件夹添加为成员（drive.file 范围看不到共享盘文件）。
/// </summary>
internal sealed class DriveResourceStorage : IResourceStorage
{
    private readonly string folderId;
    private readonly string? credentialsJson;
    private readonly bool configured;
    private readonly Lazy<DriveService> service;

    public DriveResourceStorage(
        ResourcesOptions options,
        IHostEnvironment environment,
        ILogger<DriveResourceStorage> logger)
    {
        folderId = options.Drive.FolderId?.Trim() ?? "";

        var inlineJson = options.Drive.CredentialsJson?.Trim();
        var credentialsFile = options.Drive.CredentialsFile?.Trim();

        if (!string.IsNullOrEmpty(inlineJson))
        {
            credentialsJson = inlineJson;
        }
        else if (!string.IsNullOrEmpty(credentialsFile))
        {
            var path = Path.IsPathRooted(credentialsFile)
                ? credentialsFile
                : Path.GetFullPath(credentialsFile, environment.ContentRootPath);

            if (File.Exists(path))
            {
                credentialsJson = File.ReadAllText(path);
            }
            else
            {
                logger.LogWarning(
                    "Resources:Drive:CredentialsFile 指向的文件不存在：{Path}",
                    path);
            }
        }

        configured = folderId.Length > 0 && !string.IsNullOrWhiteSpace(credentialsJson);
        if (!configured)
        {
            logger.LogWarning(
                "Resources:Storage 为 drive，但 FolderId 或 Google Drive 凭据未配置；上传接口会返回 503");
        }

        service = new Lazy<DriveService>(CreateService);
    }

    public async Task<StoredResource> SaveAsync(
        string fileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken)
    {
        var drive = GetService();

        var metadata = new Google.Apis.Drive.v3.Data.File
        {
            Name = fileName,
            Parents = [folderId],
        };

        try
        {
            var request = drive.Files.Create(metadata, content, contentType);
            request.Fields = "id,size,name";
            request.SupportsAllDrives = true;

            var progress = await request.UploadAsync(cancellationToken);
            if (progress.Status != UploadStatus.Completed)
            {
                throw new AppException(
                    "storage_failed",
                    $"Google Drive 上传失败：{progress.Exception?.Message ?? progress.Status.ToString()}",
                    502);
            }

            var uploaded = request.ResponseBody
                ?? throw new AppException("storage_failed", "Google Drive 上传没有返回文件信息", 502);

            return new StoredResource(uploaded.Id, uploaded.Size ?? 0L);
        }
        catch (GoogleApiException ex)
        {
            throw GoogleFailure("上传", ex);
        }
    }

    public async Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var drive = GetService();
        var directory = Path.Combine(Path.GetTempPath(), "mushroomsoup-resources");
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");

        try
        {
            var request = drive.Files.Get(key);
            request.SupportsAllDrives = true;

            await using (var download = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous))
            {
                await request.DownloadAsync(download, cancellationToken);
            }

            // 关闭即删除：Range 读取期间文件存在，请求结束后自动回收。
            return new FileStream(
                tempPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound)
        {
            TryDeleteTemp(tempPath);
            return null;
        }
        catch (GoogleApiException ex)
        {
            TryDeleteTemp(tempPath);
            throw GoogleFailure("读取", ex);
        }
        catch
        {
            TryDeleteTemp(tempPath);
            throw;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var drive = GetService();

        try
        {
            var request = drive.Files.Delete(key);
            request.SupportsAllDrives = true;
            await request.ExecuteAsync(cancellationToken);
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound)
        {
            // 存储里已经没有这个文件，删除仍然是幂等的。
        }
        catch (GoogleApiException ex)
        {
            throw GoogleFailure("删除", ex);
        }
    }

    private DriveService CreateService()
    {
        var json = credentialsJson
            ?? throw new AppException(
                "storage_unavailable",
                "资源存储还没配置 Google Drive 凭据",
                503);

#pragma warning disable CS0618 // 需求指定统一走 FromJson；Google.Apis.Auth 目前把该方法标记为过时。
        var credential = GoogleCredential
            .FromJson(json)
            .CreateScoped(DriveService.Scope.Drive);
#pragma warning restore CS0618

        return new DriveService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "MushroomSoup",
        });
    }

    private DriveService GetService()
    {
        if (!configured)
        {
            throw new AppException(
                "storage_unavailable",
                "资源存储还没配置 Google Drive 凭据",
                503);
        }

        try
        {
            return service.Value;
        }
        catch (AppException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AppException(
                "storage_unavailable",
                $"Google Drive 存储初始化失败：{ex.Message}",
                503);
        }
    }

    private static AppException GoogleFailure(string action, GoogleApiException exception) =>
        new(
            "storage_failed",
            $"Google Drive {action}失败：{exception.Error?.Message ?? exception.Message}",
            502);

    private static void TryDeleteTemp(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }
}
