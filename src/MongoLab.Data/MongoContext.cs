using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoLab.Core.Models;

namespace MongoLab.Data;

public sealed class MongoContext
{
    private readonly IMongoDatabase _database;
    private readonly ILogger<MongoContext> _log;

    public MongoContext(IOptions<MongoOptions> options, ILogger<MongoContext> log)
    {
        _log = log;
        var o = options.Value;

        var settings = MongoClientSettings.FromConnectionString(o.ConnectionString);
        settings.ApplicationName = "MongoLab";
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(o.ServerSelectionTimeoutSeconds);

        var client = new MongoClient(settings);
        _database = client.GetDatabase(o.DatabaseName);

        _log.LogInformation("MongoContext создан: db={Database}, timeout={Timeout}s",
            o.DatabaseName, o.ServerSelectionTimeoutSeconds);
    }

    public IMongoCollection<Book> Books => _database.GetCollection<Book>("books");

    public async Task<bool> PingAsync(CancellationToken ct = default)
    {
        try
        {
            var reply = await _database.RunCommandAsync<BsonDocument>(
                new BsonDocument("ping", 1), cancellationToken: ct);
            _log.LogInformation("PING ok={Ok}", reply.GetValue("ok", false));
            return true;
        }
        catch (MongoAuthenticationException ex)
        {
            _log.LogError(ex, "PING failed: проверьте логин, пароль и authSource");
            return false;
        }
        catch (MongoConnectionException ex)
        {
            _log.LogError(ex, "PING failed: сервер недоступен по строке соединения");
            return false;
        }
    }
}

