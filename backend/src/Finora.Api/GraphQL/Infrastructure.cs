using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Finora.Application.Common;
using Finora.Domain.Common;
using Finora.Domain.Monetary;
using HotChocolate.Execution;
using HotChocolate.Features;
using HotChocolate.Language;
using HotChocolate.Resolvers;
using HotChocolate.Text.Json;
using HotChocolate.Types.Descriptors;
using RequestContext = Finora.Application.Common.RequestContext;

namespace Finora.Api.GraphQL;

/// <summary>
/// <c>Decimal</c> scalar transported as a string (ADR-0004, SPEC-012 §2). Numbers are rejected (AC-012-05) to avoid
/// binary floating point in any client; parsing is strict canonical format with at most 4 decimal places.
/// </summary>
public sealed class DecimalStringType : ScalarType<decimal, StringValueNode>
{
    public DecimalStringType()
        : base("Decimal", BindingBehavior.Explicit)
    {
        Description = "Valor decimal exato serializado como string (ex.: \"1234.56\"). Nunca enviar como número.";
    }

    protected override decimal OnCoerceInputLiteral(StringValueNode valueLiteral) => Parse(valueLiteral.Value);

    protected override decimal OnCoerceInputValue(JsonElement inputValue, IFeatureProvider context) =>
        inputValue.ValueKind == JsonValueKind.String
            ? Parse(inputValue.GetString()!)
            : throw new LeafCoercionException("Decimal deve ser enviado como string.", this, HotChocolate.Path.Root);

    protected override void OnCoerceOutputValue(decimal runtimeValue, ResultElement resultValue) =>
        resultValue.SetStringValue(Format(runtimeValue));

    protected override StringValueNode OnValueToLiteral(decimal runtimeValue) => new(Format(runtimeValue));

    public static string Format(decimal value) => decimal.Round(value, 4).ToString("0.00##", CultureInfo.InvariantCulture);

    private decimal Parse(string text) =>
        Money.TryParseDecimal(text, out var value)
            ? value
            : throw new LeafCoercionException("Valor decimal inválido: use o formato 1234.56.", this, HotChocolate.Path.Root);
}

/// <summary>Runs a resolver in its own DI scope (own DbContext) with the request identity copied — safe for parallel resolvers.</summary>
public static class ResolverScope
{
    public static async Task<T> RunAsync<T>(this IResolverContext context, Func<IServiceProvider, Task<T>> body, bool requireWorkspace = true)
    {
        var parent = context.RequestServices.GetRequiredService<RequestContext>();
        if (requireWorkspace)
        {
            _ = parent.Workspace; // throws WORKSPACE_REQUIRED / NOT_FOUND (AC-016-07)
        }

        await using var scope = context.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<RequestContext>().CopyFrom(parent);
        return await body(scope.ServiceProvider);
    }

    public static Task<T> RunAsync<TService, T>(this IResolverContext context, Func<TService, Task<T>> body)
        where TService : notnull =>
        context.RunAsync(sp => body(sp.GetRequiredService<TService>()));
}

/// <summary>Adds the domain error types of SPEC-012 §5.1 to a mutation payload.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DomainErrorsAttribute : ObjectFieldDescriptorAttribute
{
    protected override void OnConfigure(IDescriptorContext context, IObjectFieldDescriptor descriptor, MemberInfo? member)
    {
        descriptor.Error<ValidationException>();
        descriptor.Error<NotFoundException>();
        descriptor.Error<BusinessRuleException>();
        descriptor.Error<ConcurrencyConflictException>();
        descriptor.Error<IdempotencyKeyReusedException>();
    }
}

/// <summary>Maps exceptions to stable error codes (SPEC-012 §5.2); never leaks stack traces (AC-012-06).</summary>
public sealed class FinoraErrorFilter : IErrorFilter
{
    /// <summary>Set at startup: HC schema services are isolated from application services.</summary>
    public static ILogger Logger { get; set; } = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    /// <summary>
    /// Errors raised during execution carry <c>extensions.traceId</c> (NFR-OBS-03). Hot Chocolate 16 does not route
    /// document validation errors through error filters; those rely on the <c>Finora-Trace-Id</c> response header.
    /// </summary>
    public IError OnError(IError error)
    {
        var mapped = Map(error);
        var traceId = System.Diagnostics.Activity.Current?.TraceId.ToString();
        return traceId is null ? mapped : ErrorBuilder.FromError(mapped).SetExtension("traceId", traceId).Build();
    }

    private static IError Map(IError error)
    {
        switch (error.Exception)
        {
            case NotAuthenticatedException:
                return Coded(error, "AUTH_NOT_AUTHENTICATED", "Autenticação necessária.");
            case ForbiddenException e:
                return Coded(error, "FORBIDDEN", e.Message);
            case WorkspaceRequiredException e:
                return Coded(error, "WORKSPACE_REQUIRED", e.Message);
            case DomainException e:
                var b = ErrorBuilder.FromError(error).SetMessage(e.Message).SetCode(e.Code).ClearExceptionAndStack();
                if (e.Field is not null)
                {
                    b.SetExtension("field", e.Field);
                }

                return b.Build();
            case null:
                return MapServerCode(error);
            default:
                Logger.LogError(error.Exception, "Unhandled GraphQL resolver error at {Path}", error.Path?.ToString());
                return Coded(error, "INTERNAL_ERROR", "Erro interno. Tente novamente; se persistir, informe o identificador do rastreamento.");
        }
    }

    private static IError MapServerCode(IError error) => error.Code switch
    {
        "HC0039" => ErrorBuilder.FromError(error).SetCode("MAX_DEPTH").Build(),
        "HC0047" or "HC0046" => ErrorBuilder.FromError(error).SetCode("COST_EXCEEDED").Build(),
        "HC0051" or "HC0052" or "HC0053" => ErrorBuilder.FromError(error).SetCode("PAGE_SIZE_EXCEEDED").Build(),
        "AUTH_NOT_AUTHENTICATED" or "AUTH_NOT_AUTHORIZED" => ErrorBuilder.FromError(error).SetCode("AUTH_NOT_AUTHENTICATED").SetMessage("Autenticação necessária.").Build(),
        _ => error,
    };

    private static IError Coded(IError error, string code, string message) =>
        ErrorBuilder.FromError(error).SetCode(code).SetMessage(message).ClearExceptionAndStack().Build();
}

internal static class ErrorBuilderExtensions
{
    public static ErrorBuilder ClearExceptionAndStack(this ErrorBuilder b) => b.SetException(null).RemoveExtension("stackTrace");
}

/// <summary>Common shape of domain errors in payloads (SPEC-012 §5.1).</summary>
[GraphQLName("Error")]
public interface IFinoraError
{
    string Message { get; }

    string Code { get; }
}
