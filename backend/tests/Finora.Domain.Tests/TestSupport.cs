using Finora.Domain.Categories;
using Finora.Domain.Monetary;
using Finora.Domain.Transactions;
using FsCheck;
using FsCheck.Fluent;

namespace Finora.Domain.Tests;

internal static class Props
{
    /// <summary>Runs a property with FsCheck; failures throw with the shrunk counterexample.</summary>
    public static void ForAll<T>(Gen<T> gen, Action<T> body, int maxTest = 300) =>
        Check.One(Config.QuickThrowOnFailure.WithMaxTest(maxTest), Prop.ForAll(Arb.From(gen), body));
}

internal static class T
{
    public static readonly Currency Brl = Currency.BRL;
    public static readonly Guid Ws = Guid.CreateVersion7();
    public static readonly DateOnly Today = new(2026, 12, 15);
    public static readonly OperationContext Ctx = new(Guid.CreateVersion7(), Today, new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero));

    public static Money M(decimal v) => new(v, Brl);

    public static AccountRef Account(bool active = true) => new(Guid.CreateVersion7(), Guid.CreateVersion7(), active, "BRL");

    public static CategoryRef Category(CategoryKind kind, bool active = true) => new(Guid.CreateVersion7(), Guid.CreateVersion7(), kind, active);
}
