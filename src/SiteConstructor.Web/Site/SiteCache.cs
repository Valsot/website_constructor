using System.Collections.Concurrent;
using Npgsql;

namespace SiteConstructor.Web.Site;

/// <summary>
/// Кэш опубликованного содержимого в памяти. Любое изменение в админке вызывает <see cref="Invalidate"/>,
/// поэтому посетители видят правки сразу, а база не нагружается на каждый запрос.
/// </summary>
public sealed class SiteCache
{
    private ConcurrentDictionary<string, object?> _items = new();

    public async Task<T> GetAsync<T>(string key, Func<Task<T>> load)
    {
        var items = _items;
        if (items.TryGetValue(key, out var v)) return (T)v!;
        var value = await load();
        items[key] = value;
        return value;
    }

    public void Invalidate() => _items = new();

    /// <summary>Ошибка из-за недоступной базы (а не ошибка в коде) — показываем страницу ожидания, а не 500.</summary>
    public static bool IsDatabaseUnavailable(Exception ex) => ex switch
    {
        NpgsqlException or TimeoutException or System.Net.Sockets.SocketException => true,
        InvalidOperationException { InnerException: { } inner } => IsDatabaseUnavailable(inner),
        _ when ex.InnerException is { } inner => IsDatabaseUnavailable(inner),
        _ => false,
    };
}
