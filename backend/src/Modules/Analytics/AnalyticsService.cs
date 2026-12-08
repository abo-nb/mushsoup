using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Analytics.Contracts;
using BuildingBlocks.Contracts;
using BuildingBlocks.Infrastructure;
using Classes.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace Analytics;

/// <summary>路径文档只读 Path 和 Views，TopPaths 用不到访客集合。</summary>
internal sealed class PathViews
{
    public string? Path { get; set; }

    public long Views { get; set; }
}

internal sealed class AnalyticsService(
    MongoDatabaseProvider database,
    IClassDirectory classes,
    ILogger<AnalyticsService> logger)
{
    private const string CollectionName = "analytics_daily";
    private const string TotalKind = "total";
    private const string PathKind = "path";
    private const int MaxPathLength = 200;
    private const int MaxTopPaths = 10;
    private const int MaxDays = 90;
    private const int DefaultDays = 7;

    private IMongoCollection<AnalyticsDailyDocument> Entries =>
        database.Collection<AnalyticsDailyDocument>(CollectionName);

    public async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        await Entries.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<AnalyticsDailyDocument>(
                Builders<AnalyticsDailyDocument>.IndexKeys
                    .Ascending(x => x.Kind)
                    .Ascending(x => x.Day),
                new CreateIndexOptions { Name = "kind_day" }),
            new CreateIndexModel<AnalyticsDailyDocument>(
                Builders<AnalyticsDailyDocument>.IndexKeys.Ascending(x => x.ExpiresAt),
                new CreateIndexOptions
                {
                    Name = "expiresAt_ttl",
                    ExpireAfter = TimeSpan.Zero,
                }),
        ], cancellationToken);
    }

    /// <summary>
    /// 去掉查询串和 hash，再把纯 id 段折成 :id。
    /// 题库、题目、会话、资源的 id 都是 24 位 hex，长度阈值取 16 避免误伤普通单词。
    /// </summary>
    public static string NormalizePath(string? raw)
    {
        var path = raw?.Trim() ?? "";
        var cutoff = path.IndexOfAny(['?', '#']);
        if (cutoff >= 0)
        {
            path = path[..cutoff];
        }

        if (path.Length == 0)
        {
            throw new ValidationFailedException("path", "path 不能为空");
        }

        if (!path.StartsWith('/'))
        {
            throw new ValidationFailedException("path", "path 必须以 / 开头");
        }

        if (path.Length > MaxPathLength)
        {
            throw new ValidationFailedException("path", $"path 不能超过 {MaxPathLength} 个字符");
        }

        var segments = path.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            if (IsIdSegment(segments[i]))
            {
                segments[i] = ":id";
            }
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// 已登录用用户 id；匿名用 IP + UA 加盐后的前 16 位 hex，不落原始 IP。
    /// 不加日期，保证同一访客跨天也能去重；代价是校园网同 IP 同 UA 的人会被合并。
    /// </summary>
    public static string VisitorId(string? userId, string? ip, string? userAgent)
    {
        if (!string.IsNullOrEmpty(userId))
        {
            return $"u:{userId}";
        }

        var raw = $"{ip}|{userAgent}|mushroomsoup";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        return $"a:{hash[..16].ToLowerInvariant()}";
    }

    /// <summary>Render 在前面挡了一层代理，直连对端是内网地址；这里优先取代理转发的原始 IP。</summary>
    public static string? ClientIp(HttpContext httpContext)
    {
        var forwarded = httpContext.Request.Headers["X-Forwarded-For"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',', 2)[0].Trim();
            if (first.Length > 0)
            {
                return first;
            }
        }

        return httpContext.Connection.RemoteIpAddress?.ToString();
    }

    public async Task<IReadOnlyList<AnalyticsEntry>> WriteAsync(
        IReadOnlyList<AnalyticsEntry> entries,
        int retentionDays,
        CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return [];
        }

        var failed = new List<AnalyticsEntry>();
        foreach (var entry in entries)
        {
            try
            {
                await WriteEntryAsync(entry, retentionDays, cancellationToken);
            }
            catch (OperationCanceledException ex)
            {
                logger.LogWarning(ex, "访问分析落库在停机时被取消：{Day} {Path}", entry.Day, entry.Path);
                failed.Add(entry);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "访问分析落库失败：{Day} {Path} views={Views}", entry.Day, entry.Path, entry.Views);
                failed.Add(entry);
            }
        }

        return failed;
    }

    public async Task<AnalyticsSummaryDto> GetSummaryAsync(
        int? requestedDays,
        string? classId,
        string userId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(classId)
            || !await classes.IsAdminAsync(classId, userId, cancellationToken))
        {
            throw new ForbiddenException("只有班级管理员可以查看访问分析");
        }

        var days = Math.Clamp(requestedDays ?? DefaultDays, 1, MaxDays);
        var end = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = end.AddDays(-(days - 1));
        var startKey = DayKey(start);
        var endKey = DayKey(end);

        var f = Builders<AnalyticsDailyDocument>.Filter;
        var window = f.And(f.Gte(x => x.Day, startKey), f.Lte(x => x.Day, endKey));

        var totals = await Entries
            .Find(f.And(f.Eq(x => x.Kind, TotalKind), window))
            .ToListAsync(cancellationToken);

        var paths = await Entries
            .Find(f.And(f.Eq(x => x.Kind, PathKind), window))
            .Project(x => new PathViews { Path = x.Path, Views = x.Views })
            .ToListAsync(cancellationToken);

        var totalsByDay = new Dictionary<string, AnalyticsDailyDocument>(StringComparer.Ordinal);
        foreach (var document in totals)
        {
            totalsByDay[document.Day] = document;
        }

        var visitors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var document in totals)
        {
            visitors.UnionWith(document.Visitors ?? []);
        }

        var trend = new List<AnalyticsDayDto>(days);
        for (var cursor = start; cursor <= end; cursor = cursor.AddDays(1))
        {
            var key = DayKey(cursor);
            if (totalsByDay.TryGetValue(key, out var document))
            {
                var dayVisitors = new HashSet<string>(document.Visitors ?? [], StringComparer.Ordinal);
                trend.Add(new AnalyticsDayDto(key, document.Views, dayVisitors.Count));
            }
            else
            {
                trend.Add(new AnalyticsDayDto(key, 0, 0));
            }
        }

        var topPaths = paths
            .Where(item => !string.IsNullOrEmpty(item.Path))
            .GroupBy(item => item.Path!, StringComparer.Ordinal)
            .Select(group => new AnalyticsPathDto(group.Key, group.Sum(item => item.Views)))
            .OrderByDescending(item => item.Views)
            .ThenBy(item => item.Path, StringComparer.Ordinal)
            .Take(MaxTopPaths)
            .ToList();

        return new AnalyticsSummaryDto(
            days,
            totals.Sum(item => item.Views),
            visitors.Count,
            trend,
            topPaths);
    }

    internal static string DayKey(DateOnly day) =>
        day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool IsIdSegment(string segment)
    {
        if (segment.Length < 16)
        {
            return false;
        }

        foreach (var c in segment)
        {
            if (!(char.IsAsciiHexDigit(c) || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    private Task WriteEntryAsync(
        AnalyticsEntry entry,
        int retentionDays,
        CancellationToken cancellationToken)
    {
        var day = DayKey(entry.Day);
        var isTotal = entry.Path is null;
        var id = isTotal ? $"t:{day}" : $"p:{day}:{entry.Path}";

        var update = Builders<AnalyticsDailyDocument>.Update
            .SetOnInsert(x => x.Kind, isTotal ? TotalKind : PathKind)
            .SetOnInsert(x => x.Day, day)
            .Set(x => x.ExpiresAt, entry.Day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                .AddDays(Math.Clamp(retentionDays, 1, 3650)))
            .Inc(x => x.Views, entry.Views);

        if (!isTotal)
        {
            update = update.SetOnInsert(x => x.Path, entry.Path);
        }

        if (entry.Visitors.Count > 0)
        {
            update = update.AddToSetEach(x => x.Visitors, entry.Visitors);
        }

        return Entries.UpdateOneAsync(
            x => x.Id == id,
            update,
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
    }
}
