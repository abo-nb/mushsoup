namespace Resources.Contracts;

/// <summary>PreviewKind: pdf | image | other。</summary>
public sealed record ResourceDto(
    string Id,
    string OwnerId,
    string? OwnerName,
    string Name,
    string? Description,
    string[] Tags,
    string FileName,
    string ContentType,
    long SizeBytes,
    string PreviewKind,
    bool IsMine,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>管理员视角的资源读写入口，不校验上传者。</summary>
public interface IResourceDirectory
{
    Task<IReadOnlyList<ResourceDto>> ListAllAsync(CancellationToken cancellationToken = default);

    Task DeleteAsAdminAsync(string resourceId, CancellationToken cancellationToken = default);
}
