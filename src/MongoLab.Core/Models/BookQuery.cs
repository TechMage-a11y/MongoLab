namespace MongoLab.Core.Models;

public enum BookSort { TitleAsc, YearDesc, PriceDesc, AddedDesc }
public sealed class BookQuery
{
    public string? Search { get; init; }
    public string? Genre { get; init; }
    public int? YearFrom { get; init; }
    public int? YearTo { get; init; }
    public bool? OnlyInStock { get; init; }
    public BookSort Sort { get; init; } = BookSort.TitleAsc;
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
}
