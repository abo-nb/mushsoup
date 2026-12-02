using MongoDB.Bson.Serialization.Attributes;

namespace Resources;

[BsonIgnoreExtraElements]
internal sealed class ResourceDocument
{
    [BsonId]
    [BsonElement("_id")]
    public string Id { get; set; } = "";

    [BsonElement("ownerId")]
    public string OwnerId { get; set; } = "";

    [BsonElement("name")]
    public string Name { get; set; } = "";

    [BsonElement("description")]
    public string? Description { get; set; }

    [BsonElement("tags")]
    public List<string> Tags { get; set; } = [];

    [BsonElement("fileName")]
    public string FileName { get; set; } = "";

    [BsonElement("contentType")]
    public string ContentType { get; set; } = "application/octet-stream";

    [BsonElement("sizeBytes")]
    public long SizeBytes { get; set; }

    [BsonElement("previewKind")]
    public string PreviewKind { get; set; } = "other";

    [BsonElement("storageKey")]
    public string StorageKey { get; set; } = "";

    [BsonElement("createdAt")]
    public DateTime CreatedAt { get; set; }

    [BsonElement("updatedAt")]
    public DateTime UpdatedAt { get; set; }

    [BsonElement("deletedAt")]
    public DateTime? DeletedAt { get; set; }
}
