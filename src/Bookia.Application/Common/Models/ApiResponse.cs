namespace Bookia.Application.Common.Models;

/// <summary>
/// Standard response envelope returned across all Bookia API endpoints.
/// </summary>
/// <typeparam name="T">Payload data type.</typeparam>
public sealed record ApiResponse<T>(
    bool Success,
    string Message,
    T? Data,
    IReadOnlyList<ErrorDetail>? Errors,
    string? TraceId)
{
    /// <summary>
    /// Creates a successful API response envelope.
    /// </summary>
    public static ApiResponse<T> Ok(T data, string message = "Request completed successfully.", string? traceId = null) =>
        new(true, message, data, null, traceId);

    /// <summary>
    /// Creates a failed API response envelope.
    /// </summary>
    public static ApiResponse<T> Fail(string message, IReadOnlyList<ErrorDetail> errors, string? traceId = null) =>
        new(false, message, default, errors, traceId);
}

/// <summary>
/// Factory helpers for non-data or untyped API responses.
/// </summary>
public static class ApiResponse
{
    /// <summary>
    /// Creates a successful response without payload data.
    /// </summary>
    public static ApiResponse<object?> Ok(string message = "Request completed successfully.", string? traceId = null) =>
        new(true, message, null, null, traceId);

    /// <summary>
    /// Creates a failed response without payload data.
    /// </summary>
    public static ApiResponse<object?> Fail(string message, IReadOnlyList<ErrorDetail> errors, string? traceId = null) =>
        new(false, message, null, errors, traceId);
}
