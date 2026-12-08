namespace Analytics.Contracts;

/// <summary>页面访问上报；path 是浏览器地址栏里的路径，可带查询串和 hash。</summary>
public sealed record TrackPageViewRequest(string? Path);

/// <summary>Date 为 yyyy-MM-dd。</summary>
public sealed record AnalyticsDayDto(string Date, long Views, int Visitors);

public sealed record AnalyticsPathDto(string Path, long Views);

public sealed record AnalyticsSummaryDto(
    int Days,
    long Views,
    int Visitors,
    IReadOnlyList<AnalyticsDayDto> Trend,
    IReadOnlyList<AnalyticsPathDto> TopPaths);
