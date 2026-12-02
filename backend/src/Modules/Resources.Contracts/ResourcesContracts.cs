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
