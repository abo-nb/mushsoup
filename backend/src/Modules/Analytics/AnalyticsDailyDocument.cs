using MongoDB.Bson.Serialization.Attributes;

namespace Analytics;

/// <summary>
/// analytics_daily 的两种文档共用一张结构：
/// 总计 _id = "t:yyyy-MM-dd"，路径 _id = "p:yyyy-MM-dd:{path}"。
/// </summary>
[BsonIgnoreExtraElements]
internal sealed class AnalyticsDailyDocument
{
    [BsonId]
    [BsonElement("_id")]
    public string Id { get; set; } = "";

    [BsonElement("kind")]
    public string Kind { get; set; } = "";

    [BsonElement("day")]
    public string Day { get; set; } = "";

    [BsonElement("path")]
    public string? Path { get; set; }

    [BsonElement("views")]
    public long Views { get; set; }

    [BsonElement("visitors")]
    public List<string> Visitors { get; set; } = [];

    [BsonElement("expiresAt")]
    public DateTime ExpiresAt { get; set; }
}
