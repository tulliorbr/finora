using System.Globalization;
using Finora.Application.Abstractions;
using Finora.Application.Common;
using Finora.Domain.Common;
using Finora.Domain.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Finora.Application.Transactions;

public enum TransactionDateField
{
    Competence,
    Due,
    Settlement,

    /// <summary>coalesce(settlement, due): the date the list shows and sorts by, so planned items are included.</summary>
    Date,
}

/// <summary>Allowed orderings (SPEC-009 §7). DATE = coalesce(settlement, due).</summary>
public enum TransactionOrderField
{
    Date,
    CompetenceDate,
    Amount,
    CreatedAt,
}

public sealed record TransactionFilter(
    IReadOnlyList<TransactionType>? Types = null,
    IReadOnlyList<TransactionStatus>? Statuses = null,
    IReadOnlyList<Guid>? AccountIds = null,
    IReadOnlyList<Guid>? CategoryIds = null,
    TransactionDateField DateField = TransactionDateField.Settlement,
    DateOnly? From = null,
    DateOnly? To = null,
    bool? Overdue = null,
    Guid? SeriesId = null,
    string? Search = null,
    decimal? AmountMin = null,
    decimal? AmountMax = null);

public sealed record TransactionOrder(TransactionOrderField Field = TransactionOrderField.Date, bool Descending = true);

public sealed class TransactionQueries(IFinoraDb db, RequestContext ctx, WorkspaceClock clock)
{
    public async Task<Page<Transaction>> SearchAsync(TransactionFilter filter, TransactionOrder order, PageRequest page, CancellationToken ct)
    {
        var q = await FilterAsync(filter, ct);
        return order.Field switch
        {
            TransactionOrderField.CompetenceDate => await Keyset.PageAsync(q, t => t.CompetenceDate, FormatDate, ParseDate, order.Descending, page, ct),
            TransactionOrderField.Amount => await Keyset.PageAsync(q, t => t.Amount, d => d.ToString(CultureInfo.InvariantCulture), s => decimal.Parse(s, CultureInfo.InvariantCulture), order.Descending, page, ct),
            TransactionOrderField.CreatedAt => await Keyset.PageAsync(q, t => t.CreatedAt, d => d.UtcTicks.ToString(CultureInfo.InvariantCulture), s => new DateTimeOffset(long.Parse(s, CultureInfo.InvariantCulture), TimeSpan.Zero), order.Descending, page, ct),
            _ => await Keyset.PageAsync(q, t => t.SettlementDate ?? t.DueDate, d => FormatDate(d!.Value), s => ParseDate(s), order.Descending, page, ct),
        };
    }

    /// <summary>Filtered query (also used by CSV export).</summary>
    public async Task<IQueryable<Transaction>> FilterAsync(TransactionFilter f, CancellationToken ct)
    {
        IQueryable<Transaction> q = db.Transactions.AsNoTracking();
        if (f.Types is { Count: > 0 } types)
        {
            q = q.Where(t => types.Contains(t.Type));
        }

        var statuses = f.Statuses is { Count: > 0 } s ? s : [TransactionStatus.Planned, TransactionStatus.Settled, TransactionStatus.PartiallyReversed, TransactionStatus.Reversed];
        q = q.Where(t => statuses.Contains(t.Status));

        if (f.AccountIds is { Count: > 0 } accounts)
        {
            q = q.Where(t => accounts.Contains(t.AccountId) || (t.DestinationAccountId != null && accounts.Contains(t.DestinationAccountId.Value)));
        }

        if (f.CategoryIds is { Count: > 0 } cats)
        {
            var expanded = await ExpandCategoriesAsync(cats, ct);
            q = q.Where(t => t.CategoryId != null && expanded.Contains(t.CategoryId.Value));
        }

        if (f.From is { } from)
        {
            q = f.DateField switch
            {
                TransactionDateField.Competence => q.Where(t => t.CompetenceDate >= from),
                TransactionDateField.Due => q.Where(t => t.DueDate >= from),
                TransactionDateField.Date => q.Where(t => (t.SettlementDate ?? t.DueDate) >= from),
                _ => q.Where(t => t.SettlementDate >= from),
            };
        }

        if (f.To is { } to)
        {
            q = f.DateField switch
            {
                TransactionDateField.Competence => q.Where(t => t.CompetenceDate <= to),
                TransactionDateField.Due => q.Where(t => t.DueDate <= to),
                TransactionDateField.Date => q.Where(t => (t.SettlementDate ?? t.DueDate) <= to),
                _ => q.Where(t => t.SettlementDate <= to),
            };
        }

        if (f.From is { } a && f.To is { } b && a > b)
        {
            throw new ValidationException(ErrorCodes.InvalidPeriod, "Data inicial posterior à final.", "from");
        }

        if (f.Overdue is { } overdue)
        {
            var today = clock.Today(ctx.Workspace.TimeZone);
            q = overdue
                ? q.Where(t => t.Status == TransactionStatus.Planned && t.DueDate < today)
                : q.Where(t => !(t.Status == TransactionStatus.Planned && t.DueDate < today));
        }

        if (f.SeriesId is { } series)
        {
            q = q.Where(t => t.SeriesId == series);
        }

        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var term = f.Search.Trim();
            if (term.Length is < 2 or > 100)
            {
                throw new ValidationException(ErrorCodes.InvalidLength, "A busca deve ter entre 2 e 100 caracteres.", "search");
            }

            var pattern = "%" + term.ToLowerInvariant().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            q = q.Where(t => EF.Functions.Like(t.Description.ToLower(), pattern));
        }

        if (f.AmountMin is { } min)
        {
            q = q.Where(t => t.Amount >= min);
        }

        if (f.AmountMax is { } max)
        {
            q = q.Where(t => t.Amount <= max);
        }

        return q;
    }

    public async Task<IReadOnlyList<Guid>> ExpandCategoriesAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var children = await db.Categories.Where(c => c.ParentId != null && ids.Contains(c.ParentId.Value)).Select(c => c.Id).ToListAsync(ct);
        return ids.Concat(children).Distinct().ToList();
    }

    private static string FormatDate(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateOnly ParseDate(string s) => DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
