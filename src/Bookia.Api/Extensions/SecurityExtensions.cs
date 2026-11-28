using System.Threading.RateLimiting;
using Bookia.Application.Common.Models;
using Bookia.Application.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Extensions;

/// <summary>
/// Configures CORS allow-lists and API rate-limiting policies.
/// </summary>
public static class SecurityExtensions
{
    public const string CorsPolicyName = "BookiaCorsPolicy";
    public const string AdminPolicyName = "AdminAccess";
    public const string SuperAdminPolicyName = "SuperAdminOnly";
    public const string GlobalRateLimitPolicy = "global";
    public const string AuthRateLimitPolicy = "auth";
    public const string AuthOtpRateLimitPolicy = "auth-otp";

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

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, configuredJwtOptions) =>
            {
                var jwtOptions = configuredJwtOptions.Value;
                var signingKeys = new[] { jwtOptions.SigningKey }
                    .Concat(jwtOptions.PreviousSigningKeys)
                    .Where(key => !string.IsNullOrWhiteSpace(key))
                    .Select(key => new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)))
                    .ToArray();

                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKeys = signingKeys,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = "name",
                    RoleClaimType = "role"
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        if (context.Principal?.FindFirstValue("token_type") != "access")
                        {
                            context.Fail("The supplied JWT is not an access token.");
                            return;
                        }

                        string? subject = context.Principal.FindFirstValue("sub");
                        if (!Guid.TryParse(subject, out Guid userId))
                        {
                            context.Fail("The supplied JWT has no valid user identifier.");
                            return;
                        }

                        var dbContext = context.HttpContext.RequestServices.GetRequiredService<BookiaDbContext>();
                        bool active = await dbContext.Users.AsNoTracking()
                            .AnyAsync(user => user.Id == userId && user.IsActive, context.HttpContext.RequestAborted);
                        if (!active)
                        {
                            context.Fail("The user account is inactive.");
                        }
                    }
                };
            });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(AdminPolicyName, policy =>
                policy.RequireAuthenticatedUser().RequireRole("Admin", "SuperAdmin"));
            options.AddPolicy(SuperAdminPolicyName, policy =>
                policy.RequireAuthenticatedUser().RequireRole("SuperAdmin"));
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

            options.AddPolicy(AuthRateLimitPolicy, httpContext =>
                CreateAuthLimiter(httpContext, rateOptions.AuthPermitLimit, rateOptions.AuthWindowSeconds));
            options.AddPolicy(AuthOtpRateLimitPolicy, httpContext =>
                CreateAuthLimiter(httpContext, rateOptions.AuthOtpPermitLimit, rateOptions.AuthOtpWindowSeconds));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateAuthLimiter(
        HttpContext httpContext,
        int permitLimit,
        int windowSeconds)
    {
        string key = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, permitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, windowSeconds)),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }
}
