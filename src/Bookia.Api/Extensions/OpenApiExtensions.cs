using Microsoft.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Scalar.AspNetCore;

namespace Bookia.Api.Extensions;

/// <summary>
/// Configures OpenAPI v1 specification generation and Scalar API explorer UI.
/// </summary>
public static class OpenApiExtensions
{
    public const string DocumentName = "v1";

    public static IServiceCollection AddBookiaOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(DocumentName, options =>
        {
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
                {
                    operation.Security = [];
                }

                return Task.CompletedTask;
            });

            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "Bookia International Bookstore API",
                    Version = "v1",
                    Description = "Production REST API for the Bookia international physical and digital bookstore. Designed for Flutter mobile clients, web clients, and administrative workflows."
                };

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Name = "Authorization",
                    Description = "Enter a valid JWT access token. Example: Bearer {token}"
                };

                document.Security ??= [];
                document.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                });

                return Task.CompletedTask;
            });
        });

        return services;
    }

    public static WebApplication MapBookiaApiDocs(this WebApplication app)
    {
        bool openApiEnabled = app.Environment.IsDevelopment() ||
                              app.Configuration.GetValue<bool>("OpenApi:Enabled");

        if (!openApiEnabled)
        {
            return app;
        }

        app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymous();
        app.MapScalarApiReference("/scalar", options =>
        {
            options.WithTitle("Bookia API Explorer (v1)")
                .WithOpenApiRoutePattern("/openapi/{documentName}.json")
                .WithDefaultHttpClient(ScalarTarget.Dart, ScalarClient.Http);
        }).AllowAnonymous();

        return app;
    }
}
