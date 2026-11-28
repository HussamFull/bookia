using Bookia.Application.Abstractions.Time;
using Bookia.Application.Abstractions.Email;
using Bookia.Application.Abstractions.Identity;
using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Abstractions.Pricing;
using Bookia.Application.Abstractions.Payments;
using Bookia.Domain.Entities;
using Bookia.Application.Features.Catalog;
using Bookia.Application.Features.Profile;
using Bookia.Application.Features.Shopping;
using Bookia.Application.Features.Checkout;
using Bookia.Application.Features.Payments;
using Bookia.Application.Features.DigitalLibrary;
using Bookia.Application.Features.Notifications;
using Bookia.Application.Features.Reviews;
using Bookia.Application.Features.Support;
using Bookia.Application.Features.Content;
using Bookia.Application.Features.Returns;
using Bookia.Application.Configuration;
using Bookia.Infrastructure.Features.Catalog;
using Bookia.Infrastructure.Features.Profile;
using Bookia.Infrastructure.Features.Pricing;
using Bookia.Infrastructure.Features.Shopping;
using Bookia.Infrastructure.Features.Checkout;
using Bookia.Infrastructure.Features.Payments;
using Bookia.Infrastructure.Features.DigitalLibrary;
using Bookia.Infrastructure.Features.Notifications;
using Bookia.Infrastructure.Features.Reviews;
using Bookia.Infrastructure.Features.Support;
using Bookia.Infrastructure.Features.Content;
using Bookia.Infrastructure.Features.Returns;
using Bookia.Infrastructure.BackgroundJobs;
using Bookia.Infrastructure.Email;
using Bookia.Infrastructure.Identity;
using Bookia.Infrastructure.Persistence;
using Bookia.Infrastructure.Persistence.Interceptors;
using Bookia.Infrastructure.Persistence.Seed;
using Bookia.Infrastructure.Time;
using Bookia.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Hangfire;
using Hangfire.SqlServer;

namespace Bookia.Infrastructure;

/// <summary>
/// Registers Infrastructure layer services.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddHttpContextAccessor();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<AuditableEntityInterceptor>();

        var connectionString = configuration.GetConnectionString("BookiaDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'BookiaDatabase' is not configured.");
        }

        services.AddDbContext<BookiaDbContext>((serviceProvider, options) =>
            options
                .UseSqlServer(connectionString, sqlServer => sqlServer.EnableRetryOnFailure())
                .AddInterceptors(serviceProvider.GetRequiredService<AuditableEntityInterceptor>()));

        services.AddOptions<ReturnsOptions>()
            .Bind(configuration.GetSection("Returns"))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHangfire(hangfire => hangfire
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(connectionString, new SqlServerStorageOptions
            {
                CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
                SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
                QueuePollInterval = TimeSpan.FromSeconds(15),
                UseRecommendedIsolationLevel = true,
                DisableGlobalLocks = true
            }));
        if (configuration.GetValue("BackgroundJobs:Enabled", true))
        {
            services.AddHangfireServer();
        }

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddEntityFrameworkStores<BookiaDbContext>();
        services.AddScoped<BookiaSeeder>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IPriceConversionService, PriceConversionService>();
        services.AddScoped<IWishlistService, WishlistService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<CheckoutService>();
        services.AddScoped<ICheckoutService>(provider => provider.GetRequiredService<CheckoutService>());
        services.AddScoped<IOrderService, OrderService>();
        services.AddSingleton<IAvatarStorage, LocalAvatarStorage>();
        services.AddSingleton<IBookImageStorage, LocalBookImageStorage>();
        services.AddSingleton<IPrivateBookStorage, LocalPrivateBookStorage>();
        services.AddScoped<IPaymentGatewayAdapter, CashOnDeliveryGatewayAdapter>();
        services.AddScoped<IPaymentGatewayAdapter, BankTransferGatewayAdapter>();
        services.AddScoped<IPaymentGatewayAdapter, DevelopmentPaymentGatewayAdapter>();
        services.AddScoped<IPaymentOrchestratorService, PaymentOrchestratorService>();
        services.AddScoped<IDigitalLibraryService, DigitalLibraryService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<ISupportService, SupportService>();
        services.AddScoped<IContentService, ContentService>();
        services.AddScoped<IReturnService, ReturnService>();
        services.AddScoped<ExpiredInventoryReservationsCleanupJob>();
        services.AddScoped<OutboxEmailDispatcherJob>();
        services.AddSingleton<IExternalIdentityTokenValidator, OpenIdExternalIdentityTokenValidator>();

        var emailProvider = configuration["Email:Provider"] ?? "Smtp";
        if (string.Equals(emailProvider, "Outbox", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<DevelopmentEmailOutbox>();
            services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<DevelopmentEmailOutbox>());
            services.AddSingleton<IEmailTransport>(provider => provider.GetRequiredService<DevelopmentEmailOutbox>());
            services.AddSingleton<IDevelopmentEmailOutbox>(provider => provider.GetRequiredService<DevelopmentEmailOutbox>());
        }
        else if (string.Equals(emailProvider, "DatabaseOutbox", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<SmtpEmailSender>();
            services.AddScoped<IEmailTransport>(provider => provider.GetRequiredService<SmtpEmailSender>());
            services.AddScoped<IEmailSender, DatabaseOutboxEmailSender>();
        }
        else if (string.Equals(emailProvider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<SmtpEmailSender>();
            services.AddScoped<IEmailTransport>(provider => provider.GetRequiredService<SmtpEmailSender>());
            services.AddScoped<IEmailSender>(provider => provider.GetRequiredService<SmtpEmailSender>());
        }
        else
        {
            throw new InvalidOperationException($"Unsupported email provider '{emailProvider}'.");
        }

        return services;
    }
}
