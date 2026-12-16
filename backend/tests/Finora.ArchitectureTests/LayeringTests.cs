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
    [Trait("AC", "AC-011-18")]
    public void No_floating_point_money_in_domain()
    {
        // ADR-0004: money is decimal. Fails if any domain property is float/double.
        var offenders = Domain.GetTypes()
            .SelectMany(t => t.GetProperties())
            .Where(p => IsFloating(p.PropertyType))
            .Select(p => $"{p.DeclaringType?.Name}.{p.Name}")
            .ToList();
        Assert.Empty(offenders);
    }

    /// <summary>
    /// AC-011-18: no float/double in domain or application members whose name is monetary (properties, fields,
    /// parameters, return values of monetary methods), and no <c>Money</c> built from a binary floating point value.
    /// Non-monetary doubles (e.g. job duration in ms for metrics) are allowed by the spec's wording.
    /// </summary>
    [Fact]
    [Trait("AC", "AC-011-18")]
    public void No_floating_point_in_monetary_members_of_domain_or_application()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        var offenders = new List<string>();
        foreach (var t in Domain.GetTypes().Concat(Application.GetTypes()))
        {
            offenders.AddRange(t.GetProperties(all).Where(p => IsFloating(p.PropertyType) && IsMonetary(p.Name)).Select(p => $"{t.Name}.{p.Name}"));
            offenders.AddRange(t.GetFields(all).Where(f => IsFloating(f.FieldType) && IsMonetary(f.Name)).Select(f => $"{t.Name}.{f.Name}"));
            foreach (var m in t.GetMethods(all).Cast<System.Reflection.MethodBase>().Concat(t.GetConstructors(all)))
            {
                offenders.AddRange(m.GetParameters().Where(p => IsFloating(p.ParameterType) && IsMonetary(p.Name ?? string.Empty)).Select(p => $"{t.Name}.{m.Name}({p.Name})"));
                if (m is System.Reflection.MethodInfo mi && IsFloating(mi.ReturnType) && IsMonetary(mi.Name))
                {
                    offenders.Add($"{t.Name}.{mi.Name}()");
                }
            }
        }

        var money = typeof(Finora.Domain.Monetary.Money);
        offenders.AddRange(money.GetConstructors(all).Cast<System.Reflection.MethodBase>().Concat(money.GetMethods(all).Where(m => m.IsStatic && m.ReturnType == money))
            .Where(m => m.GetParameters().Any(p => IsFloating(p.ParameterType)))
            .Select(m => $"Money.{m.Name} accepts floating point"));
        Assert.Empty(offenders);
    }

    private static bool IsFloating(Type t) => (Nullable.GetUnderlyingType(t) ?? t) is var u && (u == typeof(double) || u == typeof(float));

    private static bool IsMonetary(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, "amount|balance|total|price|money|income|expense|inflow|outflow|delta|value|valor|saldo", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}
