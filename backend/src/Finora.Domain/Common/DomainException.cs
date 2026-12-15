namespace Finora.Domain.Common;

/// <summary>Base of every expected (business) error. <see cref="Code"/> is the stable code defined in the specs.</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string code, string message, string? field = null)
        : base(message)
    {
        Code = code;
        Field = field;
    }

    public string Code { get; }

    public string? Field { get; }
}

/// <summary>Invalid input (scale, range, dates, sizes). SPEC-012 §5.1 ValidationError.</summary>
public sealed class ValidationException(string code, string message, string? field = null)
    : DomainException(code, message, field);

/// <summary>Resource missing or belonging to another workspace (BR-016-22).</summary>
public sealed class NotFoundException(string entity, string? field = null)
    : DomainException(ErrorCodes.NotFound, $"{entity} não encontrado(a).", field);

/// <summary>Business rule violated (state, archived resource, precondition).</summary>
public sealed class BusinessRuleException(string code, string message, string? field = null)
    : DomainException(code, message, field);

/// <summary>Optimistic concurrency failure (BR-011-60).</summary>
public sealed class ConcurrencyConflictException(int currentVersion)
    : DomainException(ErrorCodes.ConcurrencyConflict, "O registro foi alterado por outra operação. Recarregue e tente novamente.")
{
    public int CurrentVersion { get; } = currentVersion;
}

/// <summary>Same idempotency key used with a different input (BR-011-52).</summary>
public sealed class IdempotencyKeyReusedException()
    : DomainException(ErrorCodes.IdempotencyKeyReused, "A chave de idempotência já foi usada com outros dados.");

/// <summary>Caller lacks the role for the operation (SPEC-016). Not a payload error: surfaces as FORBIDDEN.</summary>
public sealed class ForbiddenException()
    : Exception("Permissão insuficiente para esta operação.");
