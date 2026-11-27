using Serilog.Context;

namespace Bookia.Api.Middleware;

/// <summary>
/// Propagates or generates a request correlation identifier for tracing across logs and responses.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        string correlationId = ResolveCorrelationId(context.Request.Headers);
        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next(context);
        }
    }

    private static string ResolveCorrelationId(IHeaderDictionary headers)
    {
        if (headers.TryGetValue(HeaderName, out var values))
        {
            string? candidate = values.FirstOrDefault()?.Trim();
            if (!string.IsNullOrEmpty(candidate) &&
                candidate.Length <= 64 &&
                candidate.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            {
                return candidate;
            }
        }

        return Guid.NewGuid().ToString("N");
    }
}
