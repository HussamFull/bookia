using System.ComponentModel.DataAnnotations;

namespace Bookia.Application.Configuration;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    [Range(1, 60)]
    public int OtpLifetimeMinutes { get; init; } = 5;

    [Range(1, 10)]
    public int OtpMaximumAttempts { get; init; } = 5;

    [Range(15, 3600)]
    public int OtpResendCooldownSeconds { get; init; } = 60;

    [Range(1, 60)]
    public int ResetSessionMinutes { get; init; } = 10;
}
