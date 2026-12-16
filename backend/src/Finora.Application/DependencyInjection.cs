using Finora.Application.Accounts;
using Finora.Application.Categories;
using Finora.Application.Common;
using Finora.Application.Ledger;
using Finora.Application.Recurrence;
using Finora.Application.Transactions;
using Finora.Application.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        services.AddScoped<Ledger.BalanceReader>();
        services.AddScoped<Accounts.AccountQueries>();
        services.AddScoped<Transactions.TransactionQueries>();
        services.AddScoped<Reports.ReportService>();
        services.TryAddSingleton(new Exports.ExportLimits());
        services.AddScoped<Exports.CsvExporter>();
        services.AddScoped<Jobs.JobQueue>();
        services.AddSingleton<Jobs.JobProcessor>();
        services.AddScoped<Imports.ImportService>();
        services.TryAddScoped<Imports.IImportConfirmHook, Imports.NoopImportConfirmHook>();
        foreach (var kind in new[] { Imports.ImportService.ParseJob, Imports.ImportService.ValidateJob, Imports.ImportService.ConfirmJob })
        {
            services.AddScoped<Jobs.IJobHandler>(sp => new Imports.ImportJobHandler(kind, sp.GetRequiredService<Imports.ImportService>()));
        }

        services.AddScoped<Jobs.IJobHandler, Jobs.MaintenanceJobHandler>();
        return services;
    }
}
