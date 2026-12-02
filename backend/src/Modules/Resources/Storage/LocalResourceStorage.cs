using BuildingBlocks.Contracts;
using Microsoft.Extensions.Hosting;

namespace Resources.Storage;

/// <summary>开发/本地部署：文件直接落在 ContentRoot 下的 Resources:LocalDirectory。</summary>
internal sealed class LocalResourceStorage : IResourceStorage
{
    private readonly string baseDirectory;

    public LocalResourceStorage(ResourcesOptions options, IHostEnvironment environment)
    {
        baseDirectory = Path.GetFullPath(options.LocalDirectory, environment.ContentRootPath);
        Directory.CreateDirectory(baseDirectory);
    }

    public async Task<StoredResource> SaveAsync(
        string fileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(baseDirectory);
        var key = Guid.NewGuid().ToString("N");
        var path = ResolvePath(key);

        await using (var target = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous))
        {
            await content.CopyToAsync(target, cancellationToken);
            return new StoredResource(key, target.Length);
        }
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken)
    {
        var path = ResolvePath(key);
        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        var path = ResolvePath(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>key 由本模块生成，这里仍挡住路径分隔符，避免任何越界写入。</summary>
    private string ResolvePath(string key)
    {
        if (string.IsNullOrEmpty(key) ||
            !string.Equals(Path.GetFileName(key), key, StringComparison.Ordinal))
        {
            throw new AppException("invalid_storage_key", "资源存储键不合法", 500);
        }

        return Path.Combine(baseDirectory, key);
    }
}
