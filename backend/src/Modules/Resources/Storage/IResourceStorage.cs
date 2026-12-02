namespace Resources.Storage;

internal readonly record struct StoredResource(string Key, long SizeBytes);

internal interface IResourceStorage
{
    Task<StoredResource> SaveAsync(
        string fileName,
        string contentType,
        Stream content,
        CancellationToken cancellationToken);

    /// <summary>返回可 Seek 的流（Range 请求需要），文件不存在时返回 null。</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
