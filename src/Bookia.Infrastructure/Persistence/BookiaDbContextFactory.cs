using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Bookia.Infrastructure.Persistence;

public sealed class BookiaDbContextFactory : IDesignTimeDbContextFactory<BookiaDbContext>
{
    public BookiaDbContext CreateDbContext(string[] args)
    {
        var currentDirectory = Directory.GetCurrentDirectory();
        var apiDirectory = File.Exists(Path.Combine(currentDirectory, "Bookia.Api.csproj"))
            ? currentDirectory
            : Path.Combine(currentDirectory, "src", "Bookia.Api");
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
        var configuration = new ConfigurationBuilder()
            .SetBasePath(apiDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{environment}.json", optional: true)
            .AddEnvironmentVariables()
            .Build();
        var connectionString = configuration.GetConnectionString("BookiaDatabase")
            ?? throw new InvalidOperationException("Connection string 'BookiaDatabase' is not configured.");

        var options = new DbContextOptionsBuilder<BookiaDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.EnableRetryOnFailure())
            .Options;

        return new BookiaDbContext(options);
    }
}
