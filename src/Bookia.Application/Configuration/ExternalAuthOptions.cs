namespace Bookia.Application.Configuration;

public sealed class ExternalAuthOptions
{
    public const string SectionName = "Authentication";

    public GoogleIdentityOptions Google { get; init; } = new();

    public AppleIdentityOptions Apple { get; init; } = new();
}

public sealed class GoogleIdentityOptions
{
    public string ClientId { get; init; } = string.Empty;
}

public sealed class AppleIdentityOptions
{
    public string ClientId { get; init; } = string.Empty;
}
