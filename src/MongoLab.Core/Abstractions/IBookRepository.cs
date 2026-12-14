using MongoLab.Core.Models;
namespace MongoLab.Core.Abstractions;

public interface IBookRepository
{
    Task<IReadOnlyList<Book>> GetPageAsync(BookQuery query, CancellationToken ct = default);
    Task<long> CountAsync(BookQuery query, CancellationToken ct = default);
    Task<Book?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<string> CreateAsync(Book book, CancellationToken ct = default);
    Task<bool> UpdateAsync(Book book, CancellationToken ct = default);
    Task<Book?> SetInStockAsync(string id, bool inStock, CancellationToken ct = default);
    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
    Task EnsureIndexesAsync(CancellationToken ct = default);
    Task<int> SeedIfEmptyAsync(CancellationToken ct = default);
}
