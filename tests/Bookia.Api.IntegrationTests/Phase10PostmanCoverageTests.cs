using System.Text.Json;

namespace Bookia.Api.IntegrationTests;

public sealed class Phase10PostmanCoverageTests
{
    [Fact]
    public void PostmanCollectionCoversEveryOpenApiOperationAndHasLocalEnvironmentTokens()
    {
        string root = FindRepositoryRoot();
        using var openApi = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "docs", "api", "openapi", "bookia-v1.openapi.json")));
        using var collection = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "docs", "api", "postman", "Bookia-API.postman_collection.json")));
        using var localEnvironment = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "docs", "api", "postman", "Bookia-Local.postman_environment.json")));

        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in openApi.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!IsHttpMethod(operation.Name))
                {
                    continue;
                }

                expected.Add($"{operation.Name.ToUpperInvariant()} {NormalizeRoute(path.Name)}");
            }
        }

        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectRequests(collection.RootElement.GetProperty("item"), covered);
        var missing = expected.Except(covered).OrderBy(item => item).ToArray();
        Assert.True(missing.Length == 0, $"Postman is missing OpenAPI operations: {string.Join(", ", missing)}");

        var environmentKeys = localEnvironment.RootElement.GetProperty("values")
            .EnumerateArray()
            .Select(item => item.GetProperty("key").GetString())
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("accessToken", environmentKeys);
        Assert.Contains("refreshToken", environmentKeys);
        Assert.Contains("adminAccessToken", environmentKeys);
        Assert.Contains("bookId", environmentKeys);
        Assert.Contains("orderId", environmentKeys);
    }

    private static void CollectRequests(JsonElement items, ISet<string> routes)
    {
        foreach (var item in items.EnumerateArray())
        {
            if (item.TryGetProperty("request", out var request))
            {
                string method = request.GetProperty("method").GetString()!;
                var url = request.GetProperty("url");
                string raw = url.ValueKind == JsonValueKind.String
                    ? url.GetString()!
                    : url.GetProperty("raw").GetString()!;
                raw = raw.Replace("{{baseUrl}}", string.Empty, StringComparison.OrdinalIgnoreCase);
                raw = raw.Split('?', 2)[0];
                routes.Add($"{method.ToUpperInvariant()} {NormalizeRoute(raw)}");
            }

            if (item.TryGetProperty("item", out var children))
            {
                CollectRequests(children, routes);
            }
        }
    }

    private static string NormalizeRoute(string route)
    {
        route = System.Text.RegularExpressions.Regex.Replace(route, @"\{\{[^}]+\}\}", "{}");
        route = System.Text.RegularExpressions.Regex.Replace(route, @"\{[^}]+\}", "{}");
        return route.TrimEnd('/');
    }

    private static bool IsHttpMethod(string name) =>
        name is "get" or "post" or "put" or "patch" or "delete" or "options" or "head";

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Bookia.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException(
            "Could not locate Bookia.sln from the integration-test output directory.");
    }
}
