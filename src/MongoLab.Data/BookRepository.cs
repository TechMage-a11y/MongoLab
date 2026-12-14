using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoLab.Core.Abstractions;
using MongoLab.Core.Models;

namespace MongoLab.Data;

public sealed class BookRepository : IBookRepository
{
    private readonly IMongoCollection<Book> _books;
    private readonly ILogger<BookRepository> _log;

    public BookRepository(MongoContext context, ILogger<BookRepository> log)
    {
        _books = context.Books;
        _log = log;
        _log.LogDebug("BookRepository инициализирован для {Namespace}", _books.CollectionNamespace);
    }

    public async Task<string> CreateAsync(Book book, CancellationToken ct = default)
    {
        try
        {
            book.AddedAt = DateTime.UtcNow;
            await _books.InsertOneAsync(book, cancellationToken: ct);
            _log.LogInformation("CREATE «{Title}» / {Author} -> id={Id}", book.Title, book.Author, book.Id);
            return book.Id!;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            _log.LogWarning("CREATE конфликт уникального индекса: «{Title}»", book.Title);
            throw new BookAlreadyExistsException(book.Title);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "CREATE не удалось вставить «{Title}»", book.Title);
            throw;
        }
    }

    public async Task<int> SeedIfEmptyAsync(CancellationToken ct = default)
    {
        var existing = await _books.EstimatedDocumentCountAsync(cancellationToken: ct);
        if (existing > 0)
        {
            _log.LogInformation("SEED пропущен: в коллекции уже {Count} документов", existing);
            return 0;
        }

        var seed = new List<Book>
        {
            new() { Title = "Мастер и Маргарита", Author = "Булгаков М.А.", Year = 1967,
                    Price = 890, Genres = new() { "роман", "мистика" }, InStock = true },
            new() { Title = "Преступление и наказание", Author = "Достоевский Ф.М.", Year = 1866,
                    Price = 740, Genres = new() { "роман", "классика" }, InStock = true },
            new() { Title = "Война и мир", Author = "Толстой Л.Н.", Year = 1869,
                    Price = 1290, Genres = new() { "роман-эпопея", "классика" }, InStock = false },
            new() { Title = "Солярис", Author = "Лем С.", Year = 1961,
                    Price = 620, Genres = new() { "фантастика", "философия" }, InStock = true },
            new() { Title = "Пикник на обочине", Author = "Стругацкий А.Н., Стругацкий Б.Н.", Year = 1972,
                    Price = 550, Genres = new() { "фантастика" }, InStock = true },
            new() { Title = "Гарри Поттер и философский камень", Author = "Роулинг Дж.К.", Year = 1997,
                    Price = 1050, Genres = new() { "фэнтези", "детская" }, InStock = true }
        };

        await _books.InsertManyAsync(seed, cancellationToken: ct);
        _log.LogInformation("SEED вставлено {Count} документов", seed.Count);
        return seed.Count;
    }

    public async Task<IReadOnlyList<Book>> GetPageAsync(BookQuery query, CancellationToken ct = default)
    {
        var filter = BuildFilter(query);
        var sort = BuildSort(query.Sort);
        var sw = Stopwatch.StartNew();

        var items = await _books
            .Find(filter)
            .Sort(sort)
            .Skip((query.Page - 1) * query.PageSize)
            .Limit(query.PageSize)
            .ToListAsync(ct);

        sw.Stop();
        _log.LogDebug("GET page={Page} size={Size} filter={Filter} sort={Sort} -> {Count} шт. за {Elapsed} мс",
            query.Page, query.PageSize, Render(filter), Render(sort), items.Count, sw.ElapsedMilliseconds);
        return items;
    }

    public async Task<long> CountAsync(BookQuery query, CancellationToken ct = default)
    {
        var filter = BuildFilter(query);
        var total = await _books.CountDocumentsAsync(filter, cancellationToken: ct);
        _log.LogDebug("COUNT filter={Filter} -> {Total}", Render(filter), total);
        return total;
    }

    public async Task<Book?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            _log.LogWarning("GETBYID некорректный ObjectId «{Id}»", id);
            return null;
        }

        var book = await _books.Find(b => b.Id == id).FirstOrDefaultAsync(ct);
        _log.LogDebug("GETBYID id={Id} found={Found}", id, book is not null);
        return book;
    }

    private static FilterDefinition<Book> BuildFilter(BookQuery q)
    {
        var fb = Builders<Book>.Filter;
        var filter = fb.Empty;

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var rx = new BsonRegularExpression(Regex.Escape(q.Search.Trim()), "i");
            filter &= fb.Or(
                fb.Regex(b => b.Title, rx),
                fb.Regex(b => b.Author, rx));
        }

        if (q.Genre is { Length: > 0 })
            filter &= fb.AnyEq(b => b.Genres, q.Genre);

        if (q.YearFrom is int from) filter &= fb.Gte(b => b.Year, from);
        if (q.YearTo is int to) filter &= fb.Lte(b => b.Year, to);
        if (q.OnlyInStock is true) filter &= fb.Eq(b => b.InStock, true);

        return filter;
    }

    private static SortDefinition<Book> BuildSort(BookSort sort) => sort switch
    {
        BookSort.YearDesc => Builders<Book>.Sort.Descending(b => b.Year).Ascending(b => b.Title),
        BookSort.PriceDesc => Builders<Book>.Sort.Descending(b => b.Price).Ascending(b => b.Title),
        BookSort.AddedDesc => Builders<Book>.Sort.Descending(b => b.AddedAt),
        _ => Builders<Book>.Sort.Ascending(b => b.Title)
    };

    private RenderArgs<Book> GetRenderArgs() =>
        new(_books.DocumentSerializer, _books.Settings.SerializerRegistry);

    private BsonDocument Render(FilterDefinition<Book> definition) => definition.Render(GetRenderArgs());
    private BsonDocument Render(SortDefinition<Book> definition) => definition.Render(GetRenderArgs());

    public async Task<bool> UpdateAsync(Book book, CancellationToken ct = default)
    {
        var result = await _books.ReplaceOneAsync(b => b.Id == book.Id, book, cancellationToken: ct);
        _log.LogInformation("UPDATE id={Id} matched={Matched} modified={Modified}",
            book.Id, result.MatchedCount, result.ModifiedCount);

        if (result.MatchedCount == 0)
            _log.LogWarning("UPDATE id={Id}: документ не найден (удалён другим пользователем?)", book.Id);

        return result.MatchedCount > 0;
    }

    public async Task<Book?> SetInStockAsync(string id, bool inStock, CancellationToken ct = default)
    {
        var update = Builders<Book>.Update.Set(b => b.InStock, inStock);
        var updated = await _books.FindOneAndUpdateAsync(
            b => b.Id == id,
            update,
            new FindOneAndUpdateOptions<Book> { ReturnDocument = ReturnDocument.After },
            ct);

        _log.LogInformation("UPDATE inStock id={Id} -> {Value} found={Found}", id, inStock, updated is not null);
        return updated;
    }

    public async Task DemoUpdatesAsync(CancellationToken ct = default)
    {
        var classic = Builders<Book>.Filter.AnyEq(b => b.Genres, "классика");
        var res1 = await _books.UpdateManyAsync(classic,
            Builders<Book>.Update.Mul(b => b.Price, 1.1), cancellationToken: ct);
        _log.LogInformation("DEMO UpdateMany: matched={Matched} modified={Modified}",
            res1.MatchedCount, res1.ModifiedCount);

        var combo = Builders<Book>.Update
            .Set(b => b.Price, 1350)
            .Set(b => b.InStock, true)
            .Push(b => b.Genres, "бестселлер")
            .CurrentDate(b => b.AddedAt);

        await _books.UpdateOneAsync(b => b.Title == "Война и мир", combo, cancellationToken: ct);

        var upsert = Builders<Book>.Update
            .Set(b => b.Author, "Мартин Р.")
            .Set(b => b.Year, 2008)
            .Set(b => b.Price, 1490)
            .Set(b => b.InStock, true);

        var res3 = await _books.UpdateOneAsync(
            b => b.Title == "Чистый код",
            upsert,
            new UpdateOptions { IsUpsert = true },
            ct);

        _log.LogInformation("DEMO upsert: matched={Matched} upsertedId={Id}",
            res3.MatchedCount, res3.UpsertedId);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        if (!ObjectId.TryParse(id, out _))
        {
            _log.LogWarning("DELETE некорректный ObjectId «{Id}»", id);
            return false;
        }

        var result = await _books.DeleteOneAsync(b => b.Id == id, ct);

        if (result.DeletedCount > 0)
            _log.LogInformation("DELETE id={Id} -> удалён", id);
        else
            _log.LogWarning("DELETE id={Id} -> документ не найден", id);

        return result.DeletedCount > 0;
    }

    public async Task<Book?> TakeAndDeleteAsync(string id, CancellationToken ct = default)
    {
        var removed = await _books.FindOneAndDeleteAsync(b => b.Id == id, cancellationToken: ct);
        _log.LogInformation("TAKE&DELETE id={Id} found={Found}", id, removed is not null);
        return removed;
    }

    public async Task<long> SafeDeleteManyAsync(FilterDefinition<Book> filter, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        if (filter == FilterDefinition<Book>.Empty || Render(filter).ElementCount == 0)
        {
            _log.LogWarning("SAFE DELETE отклонена попытка массового удаления с пустым фильтром");
            throw new ArgumentException("Фильтр для массового удаления не может быть пустым.", nameof(filter));
        }

        var result = await _books.DeleteManyAsync(filter, ct);
        _log.LogInformation("SAFE DELETE удалено {Count} документов", result.DeletedCount);
        return result.DeletedCount;
    }

    public async Task EnsureIndexesAsync(CancellationToken ct = default)
    {
        var models = new[]
        {
            new CreateIndexModel<Book>(
                Builders<Book>.IndexKeys.Ascending(b => b.Title),
                new CreateIndexOptions { Unique = true, Name = "uniq_title" }),
            new CreateIndexModel<Book>(
                Builders<Book>.IndexKeys.Ascending(b => b.Author).Descending(b => b.Year),
                new CreateIndexOptions { Name = "author_year" }),
            new CreateIndexModel<Book>(
                Builders<Book>.IndexKeys.Descending(b => b.Price),
                new CreateIndexOptions { Name = "price_desc" }),

            new CreateIndexModel<Book>(
                Builders<Book>.IndexKeys.Ascending(b => b.Genres),
                new CreateIndexOptions { Name = "genres_asc" })
        };

        try
        {
            await _books.Indexes.CreateManyAsync(models, ct);
            _log.LogInformation("INDEX проверено/создано {Count} индексов", models.Length);
        }
        catch (MongoCommandException ex)
        {
            _log.LogError(ex, "INDEX ошибка создания (вероятно, есть дубликаты title)");
            throw;
        }
    }


}
