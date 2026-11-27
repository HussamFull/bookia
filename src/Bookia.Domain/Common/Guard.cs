using Bookia.Domain.Exceptions;

namespace Bookia.Domain.Common;

/// <summary>
/// Domain guard utilities for enforcing invariants without framework dependencies.
/// </summary>
public static class Guard
{
    /// <summary>
    /// Ensures the provided value is not null.
    /// </summary>
    public static T AgainstNull<T>(T? value, string fieldName) where T : class
    {
        if (value is null)
        {
            throw new DomainValidationException(fieldName, $"{fieldName} is required.", $"Validation.{fieldName}Required");
        }

        return value;
    }

    /// <summary>
    /// Ensures the provided string is not null, empty, or whitespace.
    /// </summary>
    public static string AgainstNullOrWhiteSpace(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(fieldName, $"{fieldName} cannot be empty.", $"Validation.{fieldName}Empty");
        }

        return value.Trim();
    }

    /// <summary>
    /// Ensures a string does not exceed the specified maximum length.
    /// </summary>
    public static string AgainstMaxLength(string value, int maxLength, string fieldName)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length > maxLength)
        {
            throw new DomainValidationException(
                fieldName,
                $"{fieldName} cannot exceed {maxLength} characters.",
                $"Validation.{fieldName}TooLong");
        }

        return value;
    }

    /// <summary>
    /// Ensures a decimal amount is non-negative.
    /// </summary>
    public static decimal AgainstNegative(decimal value, string fieldName)
    {
        if (value < 0m)
        {
            throw new DomainValidationException(
                fieldName,
                $"{fieldName} cannot be negative.",
                $"Validation.{fieldName}Negative");
        }

        return value;
    }

    /// <summary>
    /// Ensures an integer quantity is strictly positive.
    /// </summary>
    public static int AgainstNonPositive(int value, string fieldName)
    {
        if (value <= 0)
        {
            throw new DomainValidationException(
                fieldName,
                $"{fieldName} must be greater than zero.",
                $"Validation.{fieldName}Invalid");
        }

        return value;
    }

    /// <summary>
    /// Ensures a currency code conforms to ISO 4217 (3 ASCII letters) and normalizes it to uppercase.
    /// </summary>
    public static string AgainstInvalidCurrencyCode(string? currencyCode, string fieldName = "CurrencyCode")
    {
        var normalized = AgainstNullOrWhiteSpace(currencyCode, fieldName).ToUpperInvariant();
        if (normalized.Length != 3 || !normalized.All(char.IsAsciiLetterUpper))
        {
            throw new DomainValidationException(
                fieldName,
                $"{fieldName} must be a 3-letter ISO 4217 code.",
                "Validation.InvalidCurrencyCode");
        }

        return normalized;
    }
}
