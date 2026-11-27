using Bookia.Application.Abstractions.Time;
using Bookia.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Infrastructure;

/// <summary>
/// Registers Infrastructure layer services. Database persistence and identity are added in subsequent phases.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        return services;
    }
}
