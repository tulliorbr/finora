using NetArchTest.Rules;

namespace Finora.ArchitectureTests;

/// <summary>Clean architecture boundaries (ADR-0002, SPEC-004).</summary>
public class LayeringTests
{
    private static readonly System.Reflection.Assembly Domain = typeof(Finora.Domain.Monetary.Money).Assembly;
    private static readonly System.Reflection.Assembly Application = typeof(Finora.Application.Common.CommandRunner).Assembly;
    private static readonly System.Reflection.Assembly Infrastructure = typeof(Finora.Infrastructure.Persistence.FinoraDbContext).Assembly;

    [Fact]
    public void Domain_has_no_framework_or_outer_layer_dependencies()
    {
        var r = Types.InAssembly(Domain).ShouldNot()
            .HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql", "HotChocolate", "Finora.Application", "Finora.Infrastructure", "Finora.Api")
            .GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? []));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_api_or_web()
    {
        var r = Types.InAssembly(Application).ShouldNot()
            .HaveDependencyOnAny("Finora.Infrastructure", "Finora.Api", "Npgsql", "HotChocolate", "Microsoft.AspNetCore")
            .GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? []));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_api()
    {
        var r = Types.InAssembly(Infrastructure).ShouldNot().HaveDependencyOn("Finora.Api").GetResult();
        Assert.True(r.IsSuccessful, string.Join(", ", r.FailingTypeNames ?? []));
    }

    [Fact]
    public void No_floating_point_money_in_domain()
    {
        // ADR-0004: money is decimal. Fails if any domain property is float/double.
        var offenders = Domain.GetTypes()
            .SelectMany(t => t.GetProperties())
            .Where(p => p.PropertyType == typeof(double) || p.PropertyType == typeof(float) || p.PropertyType == typeof(double?) || p.PropertyType == typeof(float?))
            .Select(p => $"{p.DeclaringType?.Name}.{p.Name}")
            .ToList();
        Assert.Empty(offenders);
    }
}
