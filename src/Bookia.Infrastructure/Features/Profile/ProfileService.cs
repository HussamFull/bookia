using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Configuration;
using Bookia.Application.Features.Profile;
using Bookia.Domain.Entities;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Features.Profile;

public sealed class ProfileService(
    UserManager<ApplicationUser> userManager,
    BookiaDbContext dbContext,
    IAvatarStorage avatarStorage,
    IDateTimeProvider dateTimeProvider,
    IOptions<StorageOptions> storageOptions) : IProfileService
{
    private const long MaximumAvatarSize = 5 * 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, byte[]> ImageSignatures =
        new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = [0xFF, 0xD8, 0xFF],
            ["image/png"] = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            ["image/webp"] = [0x52, 0x49, 0x46, 0x46]
        };

    public async Task<UserProfileResponse> GetProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await GetUserAsync(userId);
        return ToProfileResponse(user);
    }

    public async Task<UserProfileResponse> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        ValidateProfileRequest(request);
        var user = await GetUserAsync(userId);
        string preferredCurrency = request.PreferredCurrencyCode.Trim().ToUpperInvariant();
        var currency = await dbContext.Currencies
            .AnyAsync(item => item.Code == preferredCurrency && item.IsEnabled, cancellationToken);
        if (!currency)
        {
            throw new DomainValidationException(
                "preferredCurrencyCode",
                "The selected currency is unavailable.",
                "Profile.CurrencyUnavailable");
        }

        if (request.CountryId is Guid countryId &&
            !await dbContext.Countries.AnyAsync(
                country => country.Id == countryId && country.IsEnabled,
                cancellationToken))
        {
            throw new DomainValidationException(
                "countryId",
                "The selected country is unavailable.",
                "Profile.CountryUnavailable");
        }

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = NullIfWhiteSpace(request.Phone);
        user.CountryId = request.CountryId;
        user.PreferredCurrencyCode = preferredCurrency;
        user.PreferredLanguage = request.PreferredLanguage.ToLowerInvariant();
        user.City = NullIfWhiteSpace(request.City);
        user.AddressLine = NullIfWhiteSpace(request.Address);
        user.UpdatedAtUtc = dateTimeProvider.UtcNow;

        var result = await userManager.UpdateAsync(user);
        EnsureIdentitySucceeded(result, "Profile.UpdateFailed");
        return ToProfileResponse(user);
    }

    public async Task ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
            string.IsNullOrWhiteSpace(request.NewPassword) ||
            string.IsNullOrWhiteSpace(request.CurrentRefreshToken))
        {
            throw new DomainValidationException(
                "currentRefreshToken",
                "Current password, new password, and current refresh token are required.",
                "Profile.PasswordChangeFieldsRequired");
        }

        if (!string.Equals(request.NewPassword, request.ConfirmNewPassword, StringComparison.Ordinal))
        {
            throw new DomainValidationException(
                "confirmNewPassword",
                "The new password confirmation does not match.",
                "Profile.PasswordConfirmationMismatch");
        }

        var user = await GetUserAsync(userId);
        string currentRefreshTokenHash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(request.CurrentRefreshToken)));
        var now = dateTimeProvider.UtcNow;
        bool isCurrentSession = await dbContext.RefreshTokens.AnyAsync(
            token => token.UserId == userId &&
                token.TokenHash == currentRefreshTokenHash &&
                token.RevokedAtUtc == null &&
                token.ExpiresAtUtc > now,
            cancellationToken);
        if (!isCurrentSession)
        {
            throw new UnauthorizedException(
                "Profile.CurrentSessionInvalid",
                "The current refresh-token session is invalid or expired.");
        }

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == "PasswordMismatch"))
            {
                throw new UnauthorizedException(
                    "Profile.CurrentPasswordInvalid",
                    "The current password is incorrect.");
            }

            EnsureIdentitySucceeded(result, "Profile.PasswordChangeFailed");
        }

        await userManager.UpdateSecurityStampAsync(user);
        await dbContext.RefreshTokens
            .Where(token => token.UserId == userId &&
                token.RevokedAtUtc == null &&
                token.TokenHash != currentRefreshTokenHash)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAtUtc, now)
                .SetProperty(token => token.UpdatedAtUtc, now), cancellationToken);
    }

    public async Task<AvatarUploadResponse> UploadAvatarAsync(
        Guid userId,
        Stream content,
        string contentType,
        long length,
        CancellationToken cancellationToken)
    {
        long maximumSize = Math.Min(storageOptions.Value.MaxUploadSizeBytes, MaximumAvatarSize);
        if (length <= 0 || length > maximumSize)
        {
            throw new DomainValidationException(
                "file",
                $"Avatar size must be between 1 byte and {maximumSize} bytes.",
                "Profile.AvatarSizeInvalid");
        }

        if (!ImageSignatures.TryGetValue(contentType, out var signature))
        {
            throw new DomainValidationException(
                "file",
                "Only JPEG, PNG, and WebP avatar images are supported.",
                "Profile.AvatarTypeInvalid");
        }

        await using var buffer = new MemoryStream((int)length);
        await content.CopyToAsync(buffer, cancellationToken);
        byte[] bytes = buffer.ToArray();
        bool hasValidSignature = bytes.Length <= maximumSize && bytes.AsSpan().StartsWith(signature);
        if (contentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase))
        {
            hasValidSignature &= bytes.Length >= 12 &&
                bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8);
        }

        if (!hasValidSignature)
        {
            throw new DomainValidationException(
                "file",
                "The uploaded file content does not match its image type.",
                "Profile.AvatarContentInvalid");
        }

        var user = await GetUserAsync(userId);
        string? previousKey = user.ProfileImageKey;
        buffer.Position = 0;
        string storageKey = await avatarStorage.SaveAsync(buffer, contentType, cancellationToken);
        user.ProfileImageKey = storageKey;
        user.UpdatedAtUtc = dateTimeProvider.UtcNow;
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            await avatarStorage.DeleteAsync(storageKey, cancellationToken);
            EnsureIdentitySucceeded(result, "Profile.AvatarUpdateFailed");
        }

        if (!string.IsNullOrWhiteSpace(previousKey))
        {
            await avatarStorage.DeleteAsync(previousKey, cancellationToken);
        }

        return new AvatarUploadResponse(storageKey);
    }

    public async Task<IReadOnlyList<UserAddressResponse>> GetAddressesAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var addresses = await dbContext.UserAddresses
            .AsNoTracking()
            .Where(address => address.UserId == userId)
            .OrderByDescending(address => address.IsDefault)
            .ThenBy(address => address.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return await MapAddressesAsync(addresses, cancellationToken);
    }

    public async Task<UserAddressResponse> CreateAddressAsync(
        Guid userId,
        UserAddressRequest request,
        CancellationToken cancellationToken)
    {
        await ValidateAddressReferencesAsync(request, cancellationToken);
        var address = new UserAddress
        {
            UserId = userId,
            RecipientName = request.RecipientName.Trim(),
            Phone = request.Phone.Trim(),
            CountryId = request.CountryId,
            RegionId = request.RegionId,
            City = request.City.Trim(),
            PostalCode = NullIfWhiteSpace(request.PostalCode),
            AddressLine1 = request.AddressLine1.Trim(),
            AddressLine2 = NullIfWhiteSpace(request.AddressLine2),
            DeliveryInstructions = NullIfWhiteSpace(request.DeliveryInstructions),
            IsDefault = request.IsDefault
        };
        var strategy = dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            bool hasExistingAddress = await dbContext.UserAddresses.AnyAsync(
                item => item.UserId == userId,
                cancellationToken);
            address.IsDefault |= !hasExistingAddress;
            if (address.IsDefault)
            {
                await ClearDefaultAddressAsync(userId, cancellationToken);
            }

            dbContext.UserAddresses.Add(address);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
        return (await MapAddressesAsync([address], cancellationToken)).Single();
    }

    public async Task<UserAddressResponse> UpdateAddressAsync(
        Guid userId,
        Guid addressId,
        UserAddressRequest request,
        CancellationToken cancellationToken)
    {
        await ValidateAddressReferencesAsync(request, cancellationToken);
        UserAddress? address = null;
        var strategy = dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            address = await FindAddressAsync(userId, addressId, cancellationToken);
            if (request.IsDefault)
            {
                await ClearDefaultAddressAsync(userId, cancellationToken);
                await dbContext.UserAddresses
                    .Where(item => item.Id == addressId && item.UserId == userId)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(item => item.IsDefault, true)
                            .SetProperty(item => item.UpdatedAtUtc, dateTimeProvider.UtcNow),
                        cancellationToken);
            }

            address.RecipientName = request.RecipientName.Trim();
            address.Phone = request.Phone.Trim();
            address.CountryId = request.CountryId;
            address.RegionId = request.RegionId;
            address.City = request.City.Trim();
            address.PostalCode = NullIfWhiteSpace(request.PostalCode);
            address.AddressLine1 = request.AddressLine1.Trim();
            address.AddressLine2 = NullIfWhiteSpace(request.AddressLine2);
            address.DeliveryInstructions = NullIfWhiteSpace(request.DeliveryInstructions);
            address.IsDefault = request.IsDefault || address.IsDefault;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
        return (await MapAddressesAsync([address!], cancellationToken)).Single();
    }

    public async Task DeleteAddressAsync(Guid userId, Guid addressId, CancellationToken cancellationToken)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            var address = await FindAddressAsync(userId, addressId, cancellationToken);
            bool wasDefault = address.IsDefault;
            dbContext.UserAddresses.Remove(address);
            if (wasDefault)
            {
                var replacement = await dbContext.UserAddresses
                    .Where(item => item.UserId == userId && item.Id != addressId)
                    .OrderBy(item => item.CreatedAtUtc)
                    .FirstOrDefaultAsync(cancellationToken);
                if (replacement is not null)
                {
                    replacement.IsDefault = true;
                }
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<UserAddressResponse> SetDefaultAddressAsync(
        Guid userId,
        Guid addressId,
        CancellationToken cancellationToken)
    {
        UserAddress? address = null;
        var strategy = dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            address = await FindAddressAsync(userId, addressId, cancellationToken);
            await ClearDefaultAddressAsync(userId, cancellationToken);
            await dbContext.UserAddresses
                .Where(item => item.Id == addressId && item.UserId == userId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.IsDefault, true),
                    cancellationToken);
            address.IsDefault = true;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
        return (await MapAddressesAsync([address!], cancellationToken)).Single();
    }

    private async Task<ApplicationUser> GetUserAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString())
        ?? throw new NotFoundException("User", userId);

    private async Task<UserAddress> FindAddressAsync(
        Guid userId,
        Guid addressId,
        CancellationToken cancellationToken) =>
        await dbContext.UserAddresses.SingleOrDefaultAsync(
            address => address.Id == addressId && address.UserId == userId,
            cancellationToken)
        ?? throw new NotFoundException("Address", addressId);

    private async Task ValidateAddressReferencesAsync(
        UserAddressRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RecipientName) ||
            string.IsNullOrWhiteSpace(request.Phone) ||
            string.IsNullOrWhiteSpace(request.City) ||
            string.IsNullOrWhiteSpace(request.AddressLine1) ||
            request.CountryId == Guid.Empty)
        {
            throw new DomainValidationException(
                "address",
                "Recipient, phone, country, city, and address line are required.");
        }

        ValidateLength(request.RecipientName, 200, "recipientName");
        ValidateLength(request.Phone, 32, "phone");
        ValidateLength(request.City, 120, "city");
        ValidateLength(request.PostalCode, 32, "postalCode");
        ValidateLength(request.AddressLine1, 300, "addressLine1");
        ValidateLength(request.AddressLine2, 300, "addressLine2");
        ValidateLength(request.DeliveryInstructions, 1000, "deliveryInstructions");
        bool countryExists = await dbContext.Countries.AnyAsync(
            country => country.Id == request.CountryId && country.IsEnabled,
            cancellationToken);
        if (!countryExists)
        {
            throw new DomainValidationException("countryId", "The selected country is unavailable.");
        }

        if (request.RegionId is Guid regionId &&
            !await dbContext.Regions.AnyAsync(
                region => region.Id == regionId &&
                    region.CountryId == request.CountryId &&
                    region.IsEnabled,
                cancellationToken))
        {
            throw new DomainValidationException(
                "regionId",
                "The selected region does not belong to the selected country.");
        }
    }

    private async Task ClearDefaultAddressAsync(Guid userId, CancellationToken cancellationToken)
    {
        await dbContext.UserAddresses
            .Where(address => address.UserId == userId && address.IsDefault)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(address => address.IsDefault, false)
                .SetProperty(address => address.UpdatedAtUtc, dateTimeProvider.UtcNow), cancellationToken);
    }

    private async Task<IReadOnlyList<UserAddressResponse>> MapAddressesAsync(
        IReadOnlyList<UserAddress> addresses,
        CancellationToken cancellationToken)
    {
        if (addresses.Count == 0)
        {
            return [];
        }

        string languageCode = (await GetUserAsync(addresses[0].UserId)).PreferredLanguage;
        var countryIds = addresses.Select(address => address.CountryId).Distinct().ToArray();
        var countries = await dbContext.Countries.AsNoTracking()
            .Where(country => countryIds.Contains(country.Id))
            .ToDictionaryAsync(country => country.Id, cancellationToken);
        var regionIds = addresses.Where(address => address.RegionId.HasValue)
            .Select(address => address.RegionId!.Value)
            .Distinct()
            .ToArray();
        var regions = await dbContext.Regions.AsNoTracking()
            .Where(region => regionIds.Contains(region.Id))
            .ToDictionaryAsync(region => region.Id, cancellationToken);

        return addresses.Select(address =>
        {
            var country = countries[address.CountryId];
            string? regionName = address.RegionId is Guid regionId && regions.TryGetValue(regionId, out var region)
                ? region.Name
                : null;
            return new UserAddressResponse(
                address.Id,
                address.RecipientName,
                address.Phone,
                address.CountryId,
                country.IsoAlpha2Code,
                LocalizedName(country.Name, country.LocalizedNamesJson, languageCode),
                address.RegionId,
                regionName,
                address.City,
                address.PostalCode,
                address.AddressLine1,
                address.AddressLine2,
                address.DeliveryInstructions,
                address.IsDefault);
        }).ToArray();
    }

    private static UserProfileResponse ToProfileResponse(ApplicationUser user) =>
        new(
            user.Id,
            user.FullName,
            user.Email,
            user.PhoneNumber,
            user.CountryId,
            user.PreferredCurrencyCode,
            user.PreferredLanguage,
            user.City,
            user.AddressLine,
            user.ProfileImageKey);

    private static void ValidateProfileRequest(UpdateProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.PreferredCurrencyCode) ||
            string.IsNullOrWhiteSpace(request.PreferredLanguage))
        {
            throw new DomainValidationException(
                "profile",
                "Full name, preferred currency, and preferred language are required.");
        }

        ValidateLength(request.FullName, 200, "fullName");
        ValidateLength(request.Phone, 32, "phone");
        ValidateLength(request.PreferredCurrencyCode, 3, "preferredCurrencyCode");
        ValidateLength(request.PreferredLanguage, 10, "preferredLanguage");
        ValidateLength(request.City, 120, "city");
        ValidateLength(request.Address, 300, "address");
        if (request.PreferredLanguage.Trim().ToLowerInvariant() is not ("ar" or "en"))
        {
            throw new DomainValidationException(
                "preferredLanguage",
                "The preferred language must be 'ar' or 'en'.",
                "Profile.LanguageUnavailable");
        }
    }

    private static string LocalizedName(string fallbackName, string? localizedNamesJson, string languageCode)
    {
        if (string.IsNullOrWhiteSpace(localizedNamesJson))
        {
            return fallbackName;
        }

        try
        {
            var localizedNames = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
                localizedNamesJson);
            return localizedNames is not null &&
                (localizedNames.TryGetValue(languageCode, out var localizedName) ||
                 localizedNames.TryGetValue("en", out localizedName)) &&
                !string.IsNullOrWhiteSpace(localizedName)
                    ? localizedName
                    : fallbackName;
        }
        catch (System.Text.Json.JsonException)
        {
            return fallbackName;
        }
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void ValidateLength(string? value, int maximumLength, string field)
    {
        if (value?.Length > maximumLength)
        {
            throw new DomainValidationException(
                field,
                $"{field} cannot exceed {maximumLength} characters.",
                "Validation.MaximumLength");
        }
    }

    private static void EnsureIdentitySucceeded(IdentityResult result, string errorCode)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = result.Errors
            .Select(error => new DomainValidationError(
                error.Code,
                "password",
                error.Description))
            .ToArray();
        throw new DomainValidationException(errors.Length == 0
            ? [new DomainValidationError(errorCode, "profile", "The profile operation failed.")]
            : errors);
    }
}
