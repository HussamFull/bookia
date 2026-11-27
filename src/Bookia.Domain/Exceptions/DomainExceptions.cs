namespace Bookia.Domain.Exceptions;

/// <summary>
/// Base exception for all domain and business rule errors.
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }

    protected DomainException(string errorCode, string message, Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Gets the stable machine-readable error code.
    /// </summary>
    public string ErrorCode { get; }
}

/// <summary>
/// Represents a single validation failure inside the domain layer.
/// </summary>
public sealed record DomainValidationError(string Code, string Field, string Message);

/// <summary>
/// Thrown when domain input or invariant validation fails.
/// </summary>
public sealed class DomainValidationException : DomainException
{
    public DomainValidationException(string field, string message, string errorCode = "Validation.Failed")
        : base(errorCode, message)
    {
        Errors = [new DomainValidationError(errorCode, field, message)];
    }

    public DomainValidationException(IReadOnlyList<DomainValidationError> errors)
        : base("Validation.Failed", "One or more validation errors occurred.")
    {
        Errors = errors;
    }

    public IReadOnlyList<DomainValidationError> Errors { get; }
}

/// <summary>
/// Thrown when a requested entity or resource cannot be found.
/// </summary>
public sealed class NotFoundException : DomainException
{
    public NotFoundException(string resourceName, object key)
        : base("Resource.NotFound", $"{resourceName} with identifier '{key}' was not found.")
    {
    }
}

/// <summary>
/// Thrown when an operation conflicts with existing state or optimistic concurrency rules.
/// </summary>
public sealed class ConflictException : DomainException
{
    public ConflictException(string errorCode, string message)
        : base(errorCode, message)
    {
    }
}

/// <summary>
/// Thrown when a caller is authenticated but lacks permission or ownership for the resource.
/// </summary>
public sealed class ForbiddenException : DomainException
{
    public ForbiddenException(string errorCode = "Auth.Forbidden", string message = "You do not have permission to perform this action.")
        : base(errorCode, message)
    {
    }
}

/// <summary>
/// Thrown when authentication is required or invalid.
/// </summary>
public sealed class UnauthorizedException : DomainException
{
    public UnauthorizedException(string errorCode = "Auth.Unauthorized", string message = "Authentication is required.")
        : base(errorCode, message)
    {
    }
}

/// <summary>
/// Thrown when an invariant or business policy rule is violated.
/// </summary>
public sealed class BusinessRuleViolationException : DomainException
{
    public BusinessRuleViolationException(string errorCode, string message)
        : base(errorCode, message)
    {
    }
}
