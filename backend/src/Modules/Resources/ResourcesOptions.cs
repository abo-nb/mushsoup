namespace Resources;

internal sealed class ResourcesOptions
{
    public const string SectionName = "Resources";

    public string Storage { get; init; } = "local";

    public long MaxFileBytes { get; init; } = 50 * 1024 * 1024;

    public string LocalDirectory { get; init; } = "data/resources";

    public DriveResourceOptions Drive { get; init; } = new();
}

internal sealed class DriveResourceOptions
{
    public string FolderId { get; init; } = "";

    public string CredentialsJson { get; init; } = "";

    public string CredentialsFile { get; init; } = "";
}
