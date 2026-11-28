using Bookia.Application.Common.Models;
using Bookia.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;

namespace Bookia.Api.Middleware;

/// <summary>
/// Converts unhandled domain, validation, and infrastructure exceptions into a consistent <see cref="ApiResponse{T}"/> contract.
/// </summary>
public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        string traceId = httpContext.TraceIdentifier;

        var (statusCode, message, errors) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled server error. TraceId: {TraceId}", traceId);
        }
        else
        {
            logger.LogWarning("Handled application exception ({StatusCode}): {ErrorMessage}. TraceId: {TraceId}",
                statusCode, exception.Message, traceId);
        }

        httpContext.Response.StatusCode = statusCode;
        httpContext.Response.ContentType = "application/json; charset=utf-8";

        var response = ApiResponse.Fail(message, errors, traceId);
        await httpContext.Response.WriteAsJsonAsync(response, cancellationToken);

        return true;
    }

    private (int StatusCode, string Message, IReadOnlyList<ErrorDetail> Errors) MapException(Exception exception)
    {
        return exception switch
        {
            DomainValidationException domainValidation => (
                StatusCodes.Status400BadRequest,
                "Validation failed.",
                domainValidation.Errors
                    .Select(e => new ErrorDetail(e.Code, e.Field, e.Message))
                    .ToList()),

            ValidationException fluentValidation => (
                StatusCodes.Status400BadRequest,
                "Validation failed.",
                fluentValidation.Errors
                    .Select(e => new ErrorDetail(
                        string.IsNullOrWhiteSpace(e.ErrorCode) ? "Validation.Failed" : e.ErrorCode,
                        ToCamelCase(e.PropertyName),
                        e.ErrorMessage))
                    .ToList()),

            BadHttpRequestException badRequest => (
                badRequest.StatusCode is >= StatusCodes.Status400BadRequest and < StatusCodes.Status500InternalServerError
                    ? badRequest.StatusCode
                    : StatusCodes.Status400BadRequest,
                "Malformed request payload.",
                [new ErrorDetail("Request.InvalidPayload", null, badRequest.Message)]),

            UnauthorizedException unauthorized => (
                StatusCodes.Status401Unauthorized,
                unauthorized.Message,
                [new ErrorDetail(unauthorized.ErrorCode, null, unauthorized.Message)]),

            ForbiddenException forbidden => (
                StatusCodes.Status403Forbidden,
                forbidden.Message,
                [new ErrorDetail(forbidden.ErrorCode, null, forbidden.Message)]),

            NotFoundException notFound => (
                StatusCodes.Status404NotFound,
                notFound.Message,
                [new ErrorDetail(notFound.ErrorCode, null, notFound.Message)]),

            ConflictException conflict => (
                StatusCodes.Status409Conflict,
                conflict.Message,
                [new ErrorDetail(conflict.ErrorCode, null, conflict.Message)]),

            BusinessRuleViolationException businessRule => (
                StatusCodes.Status422UnprocessableEntity,
                businessRule.Message,
                [new ErrorDetail(businessRule.ErrorCode, null, businessRule.Message)]),

            _ => (
                StatusCodes.Status500InternalServerError,
                environment.IsDevelopment()
                    ? $"An unexpected error occurred: {exception.Message}"
                    : "An unexpected internal error occurred.",
                [new ErrorDetail("Server.UnexpectedError", null, "Please contact support with the traceId if the issue persists.")])
        };
    }

    private static string? ToCamelCase(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return char.ToLowerInvariant(value[0]) + value[1..];
    }
}
