using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Finora.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Common;

/// <summary>Relay-style page request (SPEC-012 §2/§4).</summary>
public sealed record PageRequest(int? First, string? After, int? Last, string? Before)
{
    public const int DefaultSize = 25;
    public const int MaxSize = 100;

    public bool Backward => Last is not null || Before is not null;

    public int Size
    {
        get
        {
            var n = (Backward ? Last : First) ?? DefaultSize;
            if (n is < 1 or > MaxSize)
            {
                throw new ValidationException(ErrorCodes.PageSizeExceeded, $"O tamanho de página deve estar entre 1 e {MaxSize}.", Backward ? "last" : "first");
            }

            return n;
        }
    }

    public string? Cursor => Backward ? Before : After;
}

public sealed record PageItem<T>(T Node, string Cursor);

public sealed record Page<T>(IReadOnlyList<PageItem<T>> Items, bool HasNextPage, bool HasPreviousPage)
{
    public string? StartCursor => Items.Count > 0 ? Items[0].Cursor : null;

    public string? EndCursor => Items.Count > 0 ? Items[^1].Cursor : null;
}

/// <summary>
/// Keyset pagination over (key, seq) where seq is a database identity (stable under concurrent inserts — AC-009-16).
/// </summary>
public static class Keyset
{
    public static string Encode(string key, long seq) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{key}|{seq.ToString(CultureInfo.InvariantCulture)}"));

    public static (string Key, long Seq) Decode(string cursor)
    {
        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var i = raw.LastIndexOf('|');
            return (raw[..i], long.Parse(raw[(i + 1)..], CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Cursor inválido.", "after");
        }
    }

    public static async Task<Page<T>> PageAsync<T, TKey>(
        IQueryable<T> query,
        Expression<Func<T, TKey>> key,
        Func<TKey, string> formatKey,
        Func<string, TKey> parseKey,
        bool descending,
        PageRequest page,
        CancellationToken ct)
        where T : class
    {
        var size = page.Size;
        var forwardDesc = page.Backward ? !descending : descending;
        var seq = SeqSelector<T>();
        if (page.Cursor is { } c)
        {
            var (k, s) = Decode(c);
            query = query.Where(After(key, seq, parseKey(k), s, forwardDesc));
        }

        var ordered = forwardDesc
            ? query.OrderByDescending(key).ThenByDescending(seq)
            : query.OrderBy(key).ThenBy(seq);
        var keyFn = key.Compile();
        var rows = await ordered.Take(size + 1)
            .Select(x => new { Node = x, Seq = EF.Property<long>(x, "Seq") })
            .ToListAsync(ct);
        var hasMore = rows.Count > size;
        var items = rows.Take(size).Select(r => new PageItem<T>(r.Node, Encode(formatKey(keyFn(r.Node)), r.Seq))).ToList();
        if (page.Backward)
        {
            items.Reverse();
            return new Page<T>(items, page.Cursor is not null, hasMore);
        }

        return new Page<T>(items, hasMore, page.Cursor is not null);
    }

    private static Expression<Func<T, long>> SeqSelector<T>() => x => EF.Property<long>(x!, "Seq");

    private static Expression<Func<T, bool>> After<T, TKey>(Expression<Func<T, TKey>> key, Expression<Func<T, long>> seq, TKey k, long s, bool desc)
    {
        var p = key.Parameters[0];
        var keyBody = key.Body;
        var seqBody = new ReplaceParameter(seq.Parameters[0], p).Visit(seq.Body);

        // Parameterized constants (closures) so EF emits SQL parameters.
        var kExpr = Expression.Property(Expression.Constant(new Box<TKey>(k)), nameof(Box<TKey>.Value));
        var sExpr = Expression.Property(Expression.Constant(new Box<long>(s)), nameof(Box<long>.Value));
        var primary = desc ? Expression.LessThan(keyBody, kExpr) : Expression.GreaterThan(keyBody, kExpr);
        var tie = Expression.AndAlso(Expression.Equal(keyBody, kExpr), desc ? Expression.LessThan(seqBody, sExpr) : Expression.GreaterThan(seqBody, sExpr));
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(primary, tie), p);
    }

    private sealed class Box<TValue>(TValue value)
    {
        public TValue Value { get; } = value;
    }

    private sealed class ReplaceParameter(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}

/// <summary>Offset cursor for small, bounded lists (accounts ≤ 200, statement pages) — documented exception to keyset.</summary>
public static class OffsetCursor
{
    public static string Encode(int index) => Convert.ToBase64String(Encoding.UTF8.GetBytes("o|" + index.ToString(CultureInfo.InvariantCulture)));

    public static int Decode(string? cursor)
    {
        if (cursor is null)
        {
            return -1;
        }

        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return raw.StartsWith("o|", StringComparison.Ordinal) ? int.Parse(raw[2..], CultureInfo.InvariantCulture) : throw new FormatException();
        }
        catch (FormatException)
        {
            throw new ValidationException(ErrorCodes.InvalidValue, "Cursor inválido.", "after");
        }
    }

    public static Page<T> Slice<T>(IReadOnlyList<T> all, PageRequest page)
    {
        var size = page.Size;
        int start, end;
        if (page.Backward)
        {
            end = page.Before is null ? all.Count : Decode(page.Before);
            start = Math.Max(0, end - size);
        }
        else
        {
            start = Decode(page.After) + 1;
            end = Math.Min(all.Count, start + size);
        }

        var items = new List<PageItem<T>>();
        for (var i = start; i < end; i++)
        {
            items.Add(new PageItem<T>(all[i], Encode(i)));
        }

        return new Page<T>(items, end < all.Count, start > 0);
    }
}
