namespace Admin.Contracts;

/// <summary>管理后台概览；Public 开头的字段是对应总数里公开的部分。</summary>
public sealed record AdminOverviewDto(
    int Members,
    int Admins,
    int Banks,
    int PublicBanks,
    int Notes,
    int PublicNotes,
    int Resources,
    long ResourceBytes,
    int Questions);

/// <summary>管理员看到的班级成员；只读，不提供改角色/移除。</summary>
public sealed record AdminMemberDto(
    string Id,
    string DisplayName,
    string? AvatarUrl,
    bool IsAdmin);
