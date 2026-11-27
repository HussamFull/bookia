using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Bookia.Application;

/// <summary>
/// Registers Application layer services and validators.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        return services;
    }
}
