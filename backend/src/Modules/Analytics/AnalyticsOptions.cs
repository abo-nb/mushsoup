namespace Analytics;

internal sealed class AnalyticsOptions
{
    public const string SectionName = "Analytics";

    /// <summary>内存缓冲落库间隔，秒。</summary>
    public int FlushSeconds { get; init; } = 30;

    /// <summary>文档保留天数，落库时写进 ExpiresAt 由 TTL 索引清理。</summary>
    public int RetentionDays { get; init; } = 180;
}
