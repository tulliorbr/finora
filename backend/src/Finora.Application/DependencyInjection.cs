using Finora.Application.Accounts;
using Finora.Application.Categories;
using Finora.Application.Common;
using Finora.Application.Ledger;
using Finora.Application.Recurrence;
using Finora.Application.Transactions;
using Finora.Application.Workspaces;
using Microsoft.Extensions.DependencyInjection;

namespace Finora.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddFinoraApplication(this IServiceCollection services)
    {
        services.AddScoped<RequestContext>();
        services.AddScoped<ITenantProvider>(sp => sp.GetRequiredService<RequestContext>());
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<WorkspaceClock>();
        services.AddScoped<CommandRunner>();
        services.AddScoped<LedgerPoster>();
        services.AddScoped<Reconciler>();
        services.AddScoped<WorkspaceService>();
        services.AddScoped<AccountService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<TransactionService>();
        services.AddScoped<RecurrenceService>();
        services.AddScoped<Accounts.AccountQueries>();
        services.AddScoped<Transactions.TransactionQueries>();
        services.AddScoped<Reports.ReportService>();
        services.AddScoped<Exports.CsvExporter>();
        return services;
    }
}
