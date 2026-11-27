namespace Bookia.Application.Common.Models;

/// <summary>
/// Represents a structured error item returned by the API.
/// </summary>
/// <param name="Code">Stable machine-readable error code (e.g. Validation.InvalidEmail).</param>
/// <param name="Field">Optional field or parameter name associated with the error.</param>
/// <param name="Message">Human-readable error description safe for clients.</param>
public sealed record ErrorDetail(string Code, string? Field, string Message);
