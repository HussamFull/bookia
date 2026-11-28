namespace Bookia.Api.Extensions;

internal static class RequestLocalizationExtensions
{
    public static string GetRequestLanguageCode(this HttpRequest request)
    {
        return request.Headers.AcceptLanguage
            .SelectMany(value => (value ?? string.Empty).Split(','))
            .Select(value => value.Split(';')[0].Trim())
            .Select(value => value.Split('-')[0])
            .FirstOrDefault(value => value.Equals("ar", StringComparison.OrdinalIgnoreCase) ||
                value.Equals("en", StringComparison.OrdinalIgnoreCase))?
            .ToLowerInvariant() ?? "en";
    }
}
