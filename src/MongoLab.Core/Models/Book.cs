using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
namespace MongoLab.Core.Models;

public class Book
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string? Id { get; set; }
    [BsonElement("title")]
    public string Title { get; set; } = string.Empty;
    [BsonElement("author")]
    public string Author { get; set; } = string.Empty;
    [BsonElement("year")]
    public int Year { get; set; }
    [BsonElement("price")]
    public double Price { get; set; }
    [BsonElement("genres")]
    public List<string> Genres { get; set; } = new();
    [BsonElement("inStock")]
    public bool InStock { get; set; }
    [BsonElement("addedAt")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    [BsonIgnore]
    public string GenresText => string.Join(", ", Genres);
    [BsonIgnore]
    public string InStockText => InStock ? "да" : "нет";
}
