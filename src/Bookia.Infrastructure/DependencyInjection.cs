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
using Bookia.Infrastructure.Features.Catalog;
using Bookia.Infrastructure.Features.Profile;
using Bookia.Infrastructure.Features.Pricing;
using Bookia.Infrastructure.Features.Shopping;
using Bookia.Infrastructure.Features.Checkout;
using Bookia.Infrastructure.Features.Payments;
using Bookia.Infrastructure.Features.DigitalLibrary;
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

namespace Bookia.Infrastructure;

/// <summary>
/// Registers Infrastructure layer services.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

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
        services.AddSingleton<IPrivateBookStorage, LocalPrivateBookStorage>();
        services.AddScoped<IPaymentGatewayAdapter, CashOnDeliveryGatewayAdapter>();
        services.AddScoped<IPaymentGatewayAdapter, BankTransferGatewayAdapter>();
        services.AddScoped<IPaymentGatewayAdapter, DevelopmentPaymentGatewayAdapter>();
        services.AddScoped<IPaymentOrchestratorService, PaymentOrchestratorService>();
        services.AddScoped<IDigitalLibraryService, DigitalLibraryService>();
        services.AddSingleton<IExternalIdentityTokenValidator, OpenIdExternalIdentityTokenValidator>();

        var emailProvider = configuration["Email:Provider"] ?? "Smtp";
        if (string.Equals(emailProvider, "Outbox", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<DevelopmentEmailOutbox>();
            services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<DevelopmentEmailOutbox>());
            services.AddSingleton<IDevelopmentEmailOutbox>(provider => provider.GetRequiredService<DevelopmentEmailOutbox>());
        }
        else if (string.Equals(emailProvider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            throw new InvalidOperationException($"Unsupported email provider '{emailProvider}'.");
        }

        return services;
    }
}
