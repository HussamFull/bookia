using System.Threading.RateLimiting;
using Bookia.Application.Common.Models;
using Bookia.Application.Configuration;
using Microsoft.AspNetCore.RateLimiting;

namespace Bookia.Api.Extensions;

/// <summary>
/// Configures CORS allow-lists and API rate-limiting policies.
/// </summary>
public static class SecurityExtensions
{
    public const string CorsPolicyName = "BookiaCorsPolicy";
    public const string GlobalRateLimitPolicy = "global";
    public const string AuthRateLimitPolicy = "auth";

    public static IServiceCollection AddBookiaSecurity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var corsOptions = configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();
        services.AddCors(options =>
        {
            options.AddPolicy(CorsPolicyName, policy =>
            {
                if (corsOptions.AllowedOrigins.Length > 0)
                {
                    policy.WithOrigins(corsOptions.AllowedOrigins)
                        .AllowAnyHeader()
                        .AllowAnyMethod();
                }
            });
        });

        var rateOptions = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>()
            ?? new RateLimitingOptions();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                string traceId = context.HttpContext.TraceIdentifier;
                context.HttpContext.Response.ContentType = "application/json; charset=utf-8";

                var response = ApiResponse.Fail(
                    "Rate limit exceeded. Please try again later.",
                    [new ErrorDetail("RateLimit.Exceeded", null, "Too many requests sent in a short window.")],
                    traceId);

                await context.HttpContext.Response.WriteAsJsonAsync(response, cancellationToken);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            {
                string key = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter(
                    key,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Max(1, rateOptions.PermitLimit),
                        Window = TimeSpan.FromSeconds(Math.Max(1, rateOptions.WindowSeconds)),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });

            options.AddFixedWindowLimiter(AuthRateLimitPolicy, limiterOptions =>
            {
                limiterOptions.PermitLimit = Math.Max(1, rateOptions.AuthPermitLimit);
                limiterOptions.Window = TimeSpan.FromSeconds(Math.Max(1, rateOptions.AuthWindowSeconds));
                limiterOptions.QueueLimit = 0;
                limiterOptions.AutoReplenishment = true;
            });
        });

        return services;
    }
}
