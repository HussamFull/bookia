using Bookia.Api.Extensions;
using Bookia.Api.Logging;
using Bookia.Api.Middleware;
using Bookia.Application;
using Bookia.Infrastructure;
using Bookia.Infrastructure.Persistence.Seed;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, _, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "Bookia.Api")
        .Enrich.With<SensitiveDataRedactingEnricher>()
        .WriteTo.Console();
});

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.Services
    .AddBookiaOptions(builder.Configuration)
    .AddBookiaSecurity(builder.Configuration)
    .AddBookiaHealthChecks()
    .AddBookiaOpenApi();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddControllers();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<BookiaSeeder>().SeedAsync();
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
app.UseCors(SecurityExtensions.CorsPolicyName);
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapBookiaHealthChecks();
app.MapBookiaApiDocs();
app.MapControllers();

app.Run();

/// <summary>
/// Entry-point marker for integration test WebApplicationFactory hosting.
/// </summary>
public partial class Program;
