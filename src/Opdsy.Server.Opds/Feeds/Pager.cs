using System.Globalization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Opdsy.Server.Opds.Feeds;

internal sealed record PageRequest(int Page, int? After, int? Before)
{
    public static readonly PageRequest FirstPage = new(1, null, null);

    public static string? TryParse(IQueryCollection query, out PageRequest request)
    {
        request = FirstPage;
        if (!TryReadPositive(query, "page", out var page) || !TryReadPositive(query, "after", out var after) || !TryReadPositive(query, "before", out var before))
        {
            return "The page, after and before parameters must be positive integers.";
        }

        if (after is not null && before is not null)
        {
            return "The after and before parameters cannot be combined.";
        }

        request = new PageRequest(page ?? 1, after, before);
        return null;
    }

    private static bool TryReadPositive(IQueryCollection query, string name, out int? value)
    {
        value = null;
        if (!query.TryGetValue(name, out var raw))
        {
            return true;
        }

        if (raw.Count == 1 && int.TryParse(raw[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
        {
            value = parsed;
            return true;
        }

        return false;
    }
}

internal sealed record PageResult(IReadOnlyList<int> Ids, int Total, int Page, int LastPage, int PageSize);

internal interface IPageSource
{
    Task<int> CountAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<int>> OffsetAsync(int skip, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<int>> TailAsync(int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<int>?> AfterAsync(int anchorId, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<int>?> BeforeAsync(int anchorId, int take, CancellationToken cancellationToken);
}

internal static class Pager
{
    public static async Task<PageResult?> ReadAsync(IPageSource source, PageRequest request, int pageSize, CancellationToken cancellationToken)
    {
        var total = await source.CountAsync(cancellationToken);
        var lastPage = Math.Max(1, (total + pageSize - 1) / pageSize);
        if (request.Page > lastPage)
        {
            return null;
        }

        var ids = await ReadIdsAsync(source, request, pageSize, total, lastPage, cancellationToken);
        return new PageResult(ids, total, request.Page, lastPage, pageSize);
    }

    private static async Task<IReadOnlyList<int>> ReadIdsAsync(IPageSource source, PageRequest request, int pageSize, int total, int lastPage, CancellationToken cancellationToken)
    {
        IReadOnlyList<int>? anchored = null;
        if (request.After is { } after)
        {
            anchored = await source.AfterAsync(after, pageSize, cancellationToken);
        }
        else if (request.Before is { } before)
        {
            anchored = await source.BeforeAsync(before, pageSize, cancellationToken);
        }

        if (anchored is not null)
        {
            return anchored;
        }

        if (request.Page > 1 && request.Page == lastPage)
        {
            return await source.TailAsync(total - ((lastPage - 1) * pageSize), cancellationToken);
        }

        return await source.OffsetAsync((request.Page - 1) * pageSize, pageSize, cancellationToken);
    }
}

internal sealed class KeyedRow
{
    public int Id { get; init; }
    public string Key { get; init; } = string.Empty;
}

internal sealed class KeyedQuerySource(IQueryable<KeyedRow> rows, bool descending = false) : IPageSource
{
    public Task<int> CountAsync(CancellationToken cancellationToken) => rows.CountAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> OrderedIdsAsync(CancellationToken cancellationToken) =>
        await Forward(rows).Select(r => r.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> OffsetAsync(int skip, int take, CancellationToken cancellationToken) =>
        await Forward(rows).Skip(skip).Take(take).Select(r => r.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> TailAsync(int take, CancellationToken cancellationToken)
    {
        var ids = await Backward(rows).Take(take).Select(r => r.Id).ToListAsync(cancellationToken);
        ids.Reverse();
        return ids;
    }

    public async Task<IReadOnlyList<int>?> AfterAsync(int anchorId, int take, CancellationToken cancellationToken)
    {
        var key = await AnchorKeyAsync(anchorId, cancellationToken);
        if (key is null)
        {
            return null;
        }

        return await Forward(rows.Where(Beyond(key, anchorId, descending)))
            .Take(take).Select(r => r.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>?> BeforeAsync(int anchorId, int take, CancellationToken cancellationToken)
    {
        var key = await AnchorKeyAsync(anchorId, cancellationToken);
        if (key is null)
        {
            return null;
        }

        var ids = await Backward(rows.Where(Beyond(key, anchorId, !descending)))
            .Take(take).Select(r => r.Id).ToListAsync(cancellationToken);
        ids.Reverse();
        return ids;
    }

    private Task<string?> AnchorKeyAsync(int anchorId, CancellationToken cancellationToken) =>
        rows.Where(r => r.Id == anchorId).Select(r => r.Key).FirstOrDefaultAsync(cancellationToken);

    private IQueryable<KeyedRow> Forward(IQueryable<KeyedRow> query) => descending ? Descending(query) : Ascending(query);

    private IQueryable<KeyedRow> Backward(IQueryable<KeyedRow> query) => descending ? Ascending(query) : Descending(query);

    private static Expression<Func<KeyedRow, bool>> Beyond(string key, int anchorId, bool downwards) =>
        downwards
            ? r => r.Key.CompareTo(key) < 0 || (r.Key == key && r.Id < anchorId)
            : r => r.Key.CompareTo(key) > 0 || (r.Key == key && r.Id > anchorId);

    private static IQueryable<KeyedRow> Ascending(IQueryable<KeyedRow> query) => query.OrderBy(r => r.Key).ThenBy(r => r.Id);

    private static IQueryable<KeyedRow> Descending(IQueryable<KeyedRow> query) => query.OrderByDescending(r => r.Key).ThenByDescending(r => r.Id);
}

internal sealed class OrderedListSource(IReadOnlyList<int> ordered) : IPageSource
{
    public Task<int> CountAsync(CancellationToken cancellationToken) => Task.FromResult(ordered.Count);

    public Task<IReadOnlyList<int>> OffsetAsync(int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<int>>([.. ordered.Skip(skip).Take(take)]);

    public Task<IReadOnlyList<int>> TailAsync(int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<int>>([.. ordered.Skip(Math.Max(0, ordered.Count - take))]);

    public Task<IReadOnlyList<int>?> AfterAsync(int anchorId, int take, CancellationToken cancellationToken)
    {
        var index = IndexOf(anchorId);
        return Task.FromResult<IReadOnlyList<int>?>(index < 0 ? null : [.. ordered.Skip(index + 1).Take(take)]);
    }

    public Task<IReadOnlyList<int>?> BeforeAsync(int anchorId, int take, CancellationToken cancellationToken)
    {
        var index = IndexOf(anchorId);
        return Task.FromResult<IReadOnlyList<int>?>(index < 0 ? null : [.. ordered.Skip(Math.Max(0, index - take)).Take(Math.Min(take, index))]);
    }

    private int IndexOf(int id)
    {
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i] == id)
            {
                return i;
            }
        }

        return -1;
    }
}
