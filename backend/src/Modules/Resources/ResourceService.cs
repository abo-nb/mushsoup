using System.Text;
using BuildingBlocks.Contracts;
using BuildingBlocks.Infrastructure;
using Identity.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Resources.Contracts;
using Resources.Storage;

namespace Resources;

file static class ResourceMapper
{
    public static ResourceDto ToDto(
        ResourceDocument resource,
        string? ownerName,
        bool isMine) => new(
        resource.Id,
        resource.OwnerId,
        ownerName,
        resource.Name,
        resource.Description,
        resource.Tags.ToArray(),
        resource.FileName,
        resource.ContentType,
        resource.SizeBytes,
        resource.PreviewKind,
        isMine,
        resource.CreatedAt,
        resource.UpdatedAt);
}

internal sealed class ResourceService(
    MongoDatabaseProvider database,
    IUserDirectory users,
    IResourceStorage storage,
    ResourceCache cache,
    ResourcesOptions options,
    ILogger<ResourceService> logger) : IResourceDirectory
{
    private const int MaxListItems = 500;
    private const int MaxAdminListItems = 1000;
    private const int MaxNameLength = 80;
    private const int MaxDescriptionLength = 500;
    private const int MaxFileNameLength = 200;
    private const int MaxTagCount = 10;
    private const int MaxTagLength = 20;

    private static readonly TimeSpan ListTtl = TimeSpan.FromSeconds(30);

    private IMongoCollection<ResourceDocument> Items =>
        database.Collection<ResourceDocument>("resource_items");

    public async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        await Items.Indexes.CreateOneAsync(
            new CreateIndexModel<ResourceDocument>(
                Builders<ResourceDocument>.IndexKeys
                    .Ascending(x => x.DeletedAt)
                    .Descending(x => x.CreatedAt),
                new CreateIndexOptions { Name = "deletedAt_createdAt" }),
            cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceDto>> ListAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        var key = cache.Key($"list:{userId}");
        if (cache.TryGet<IReadOnlyList<ResourceDto>>(key, out var cached) && cached is not null)
        {
            return cached;
        }

        var items = await Items
            .Find(Builders<ResourceDocument>.Filter.Eq(x => x.DeletedAt, (DateTime?)null))
            .Sort(Builders<ResourceDocument>.Sort.Descending(x => x.CreatedAt))
            .Limit(MaxListItems)
            .ToListAsync(cancellationToken);

        var ownerIds = items
            .Select(item => item.OwnerId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var names = await LoadOwnerNamesAsync(ownerIds, cancellationToken);

        var result = items
            .Select(item => ResourceMapper.ToDto(
                item,
                names.GetValueOrDefault(item.OwnerId),
                item.OwnerId == userId))
            .ToList();

        cache.Set<IReadOnlyList<ResourceDto>>(key, result, ListTtl);
        return result;
    }

    /// <summary>管理员视角：所有未删除资源，按创建时间倒序，补作者名；IsMine 一律 false。</summary>
    public async Task<IReadOnlyList<ResourceDto>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        var items = await Items
            .Find(Builders<ResourceDocument>.Filter.Eq(x => x.DeletedAt, (DateTime?)null))
            .Sort(Builders<ResourceDocument>.Sort.Descending(x => x.CreatedAt))
            .Limit(MaxAdminListItems)
            .ToListAsync(cancellationToken);

        var ownerIds = items
            .Select(item => item.OwnerId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var names = await LoadOwnerNamesAsync(ownerIds, cancellationToken);

        return items
            .Select(item => ResourceMapper.ToDto(item, names.GetValueOrDefault(item.OwnerId), isMine: false))
            .ToList();
    }

    private async Task<Dictionary<string, string>> LoadOwnerNamesAsync(
        IReadOnlyList<string> ownerIds,
        CancellationToken cancellationToken)
    {
        if (ownerIds.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return (await users.GetManyAsync(ownerIds, cancellationToken))
            .ToDictionary(user => user.Id, user => user.DisplayName, StringComparer.Ordinal);
    }

    public async Task<ResourceDto?> GetAsync(
        string resourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        var resource = await GetDocumentAsync(resourceId, cancellationToken);
        if (resource is null)
        {
            return null;
        }

        var owner = await users.GetAsync(resource.OwnerId, cancellationToken);
        return ResourceMapper.ToDto(resource, owner?.DisplayName, resource.OwnerId == userId);
    }

    public async Task<ResourceDocument?> GetDocumentAsync(
        string resourceId,
        CancellationToken cancellationToken)
    {
        var f = Builders<ResourceDocument>.Filter;
        return await Items
            .Find(f.And(
                f.Eq(x => x.Id, resourceId),
                f.Eq(x => x.DeletedAt, (DateTime?)null)))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<Stream?> OpenContentAsync(
        ResourceDocument resource,
        CancellationToken cancellationToken) =>
        storage.OpenAsync(resource.StorageKey, cancellationToken);

    public async Task<ResourceDto> CreateAsync(
        IFormFile file,
        string? name,
        string? description,
        IEnumerable<string?>? tags,
        string userId,
        CancellationToken cancellationToken)
    {
        ValidateFile(file);
        var fileName = NormalizeFileName(file.FileName);
        var contentType = NormalizeContentType(file.ContentType);
        var previewKind = DetectPreviewKind(contentType, fileName);
        var normalizedName = NormalizeName(name);
        var normalizedDescription = NormalizeDescription(description);
        var normalizedTags = NormalizeTags(tags);

        await using var content = file.OpenReadStream();
        var stored = await storage.SaveAsync(fileName, contentType, content, cancellationToken);

        var now = DateTime.UtcNow;
        var resource = new ResourceDocument
        {
            Id = Ids.New(),
            OwnerId = userId,
            Name = normalizedName,
            Description = normalizedDescription,
            Tags = [.. normalizedTags],
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = stored.SizeBytes,
            PreviewKind = previewKind,
            StorageKey = stored.Key,
            CreatedAt = now,
            UpdatedAt = now,
        };

        try
        {
            await Items.InsertOneAsync(resource, cancellationToken: cancellationToken);
        }
        catch
        {
            // 文档没落库就把刚上传的文件清掉，避免留下孤儿文件。
            try
            {
                await storage.DeleteAsync(stored.Key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "资源元数据写入失败后清理存储文件 {Key} 也失败", stored.Key);
            }

            throw;
        }

        cache.Invalidate();

        var owner = await users.GetAsync(userId, cancellationToken);
        return ResourceMapper.ToDto(resource, owner?.DisplayName, isMine: true);
    }

    public async Task DeleteAsync(
        string resourceId,
        string userId,
        CancellationToken cancellationToken)
    {
        var resource = await RequireActiveAsync(resourceId, cancellationToken);

        if (resource.OwnerId != userId)
        {
            throw new ForbiddenException("只有资源上传者可以删除");
        }

        await SoftDeleteAsync(resource, cancellationToken);
    }

    /// <summary>管理员删除不校验上传者；不存在抛 404，存储文件仍然尽力删除。</summary>
    public async Task DeleteAsAdminAsync(string resourceId, CancellationToken cancellationToken = default)
    {
        var resource = await RequireActiveAsync(resourceId, cancellationToken);
        await SoftDeleteAsync(resource, cancellationToken);
    }

    private async Task<ResourceDocument> RequireActiveAsync(
        string resourceId,
        CancellationToken cancellationToken)
    {
        var f = Builders<ResourceDocument>.Filter;
        return await Items
            .Find(f.And(
                f.Eq(x => x.Id, resourceId),
                f.Eq(x => x.DeletedAt, (DateTime?)null)))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("资源不存在");
    }

    private async Task SoftDeleteAsync(ResourceDocument resource, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await Items.UpdateOneAsync(
            Builders<ResourceDocument>.Filter.Eq(x => x.Id, resource.Id),
            Builders<ResourceDocument>.Update
                .Set(x => x.DeletedAt, now)
                .Set(x => x.UpdatedAt, now),
            cancellationToken: cancellationToken);

        cache.Invalidate();

        // 软删除已经生效；存储清理失败只记日志，不让请求变成 500。
        try
        {
            await storage.DeleteAsync(resource.StorageKey, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "资源 {ResourceId} 已软删除，但存储文件 {Key} 删除失败：{Message}",
                resource.Id,
                resource.StorageKey,
                ex.Message);
        }
    }

    private void ValidateFile(IFormFile file)
    {
        if (file.Length <= 0)
        {
            throw new ValidationFailedException("file", "文件内容为空");
        }

        if (file.Length > options.MaxFileBytes)
        {
            throw new ValidationFailedException(
                "file",
                $"文件大小不能超过 {options.MaxFileBytes / 1024 / 1024} MB");
        }
    }

    /// <summary>只保留基础文件名；元数据落库，磁盘 key 由存储层生成，不会出现路径穿越。</summary>
    private static string NormalizeFileName(string? raw)
    {
        var name = raw ?? "";
        var separator = name.LastIndexOfAny(['/', '\\']);
        if (separator >= 0)
        {
            name = name[(separator + 1)..];
        }

        var builder = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            if (!char.IsControl(ch))
            {
                builder.Append(ch);
            }
        }

        var trimmed = builder.ToString().Trim();
        if (trimmed.Length == 0)
        {
            trimmed = "file";
        }

        if (trimmed.Length > MaxFileNameLength)
        {
            throw new ValidationFailedException("file", $"文件名不能超过 {MaxFileNameLength} 个字符");
        }

        return trimmed;
    }

    private static string NormalizeContentType(string? contentType)
    {
        var mime = contentType?.Split(';', 2)[0].Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(mime) ? "application/octet-stream" : mime;
    }

    private static string DetectPreviewKind(string contentType, string fileName)
    {
        var extension = Path.GetExtension(fileName);
        if (contentType == "application/pdf" ||
            string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return "pdf";
        }

        return contentType.StartsWith("image/", StringComparison.Ordinal) ? "image" : "other";
    }

    private static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ValidationFailedException("name", "资源名称不能为空");
        }

        if (trimmed.Length > MaxNameLength)
        {
            throw new ValidationFailedException("name", $"资源名称不能超过 {MaxNameLength} 个字符");
        }

        return trimmed;
    }

    private static string? NormalizeDescription(string? description)
    {
        var trimmed = description?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > MaxDescriptionLength)
        {
            throw new ValidationFailedException("description", $"简介不能超过 {MaxDescriptionLength} 个字符");
        }

        return trimmed;
    }

    private static string[] NormalizeTags(IEnumerable<string?>? tags)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in tags ?? [])
        {
            var tag = raw?.Trim() ?? "";
            if (tag.Length == 0)
            {
                throw new ValidationFailedException("tags", "标签不能为空");
            }

            if (tag.Length > MaxTagLength)
            {
                throw new ValidationFailedException("tags", $"每个标签不能超过 {MaxTagLength} 个字符");
            }

            if (seen.Add(tag))
            {
                result.Add(tag);
            }
        }

        if (result.Count == 0)
        {
            throw new ValidationFailedException("tags", "至少填写一个标签");
        }

        if (result.Count > MaxTagCount)
        {
            throw new ValidationFailedException("tags", $"标签最多 {MaxTagCount} 个");
        }

        return [.. result];
    }
}
