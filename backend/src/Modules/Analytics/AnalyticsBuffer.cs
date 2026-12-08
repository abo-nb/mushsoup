namespace Analytics;

/// <summary>一次 flush 的写入单元；Path 为 null 表示当天总计桶。</summary>
internal sealed record AnalyticsEntry(
    DateOnly Day,
    string? Path,
    long Views,
    IReadOnlyList<string> Visitors);

/// <summary>
/// 进程内的访问聚合。按 (日期, 归一化路径) 累加 Views 和访客集合，另有每天的总计桶。
/// 请求只写内存，由 <see cref="AnalyticsFlushService"/> 定时落库，避免每条访问都打一次数据库写入额度。
/// </summary>
internal sealed class AnalyticsBuffer
{
    private readonly object gate = new();
    private readonly Dictionary<DateOnly, DayBucket> days = [];

    public void Record(DateOnly day, string path, string visitorId)
    {
        lock (gate)
        {
            var bucket = ResolveDay(day);
            bucket.Add(null, 1, visitorId);
            bucket.Add(path, 1, visitorId);
        }
    }

    /// <summary>取走当前全部聚合并清空缓冲。返回的条目可以在写入失败时交回 <see cref="Restore"/>。</summary>
    public List<AnalyticsEntry> Drain()
    {
        lock (gate)
        {
            var entries = new List<AnalyticsEntry>();
            foreach (var (day, bucket) in days)
            {
                entries.Add(new AnalyticsEntry(day, null, bucket.Total.Views, [.. bucket.Total.Visitors]));
                foreach (var (path, pathBucket) in bucket.Paths)
                {
                    entries.Add(new AnalyticsEntry(day, path, pathBucket.Views, [.. pathBucket.Visitors]));
                }
            }

            days.Clear();
            return entries;
        }
    }

    /// <summary>把没写成功的计数并回缓冲；期间新到的访问不会被覆盖。</summary>
    public void Restore(IEnumerable<AnalyticsEntry> entries)
    {
        lock (gate)
        {
            foreach (var entry in entries)
            {
                var bucket = ResolveDay(entry.Day);
                foreach (var visitor in entry.Visitors)
                {
                    bucket.Add(entry.Path, 0, visitor);
                }

                bucket.Add(entry.Path, entry.Views, (string?)null);
            }
        }
    }

    private DayBucket ResolveDay(DateOnly day)
    {
        if (!days.TryGetValue(day, out var bucket))
        {
            bucket = new DayBucket();
            days[day] = bucket;
        }

        return bucket;
    }

    private sealed class DayBucket
    {
        public Counter Total { get; } = new();

        public Dictionary<string, Counter> Paths { get; } = new(StringComparer.Ordinal);

        public void Add(string? path, long views, string? visitor)
        {
            var counter = path is null ? Total : Resolve(path);
            counter.Views += views;
            if (visitor is not null)
            {
                counter.Visitors.Add(visitor);
            }
        }

        private Counter Resolve(string path)
        {
            if (!Paths.TryGetValue(path, out var counter))
            {
                counter = new Counter();
                Paths[path] = counter;
            }

            return counter;
        }
    }

    private sealed class Counter
    {
        public long Views { get; set; }

        public HashSet<string> Visitors { get; } = new(StringComparer.Ordinal);
    }
}
