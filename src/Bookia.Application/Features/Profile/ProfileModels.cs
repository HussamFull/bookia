namespace Bookia.Application.Features.Profile;

public sealed record UserProfileResponse(
    Guid Id,
    string FullName,
    string? Email,
    string? Phone,
    Guid? CountryId,
    string PreferredCurrencyCode,
    string PreferredLanguage,
    string? City,
    string? Address,
    string? AvatarKey);

public sealed record UpdateProfileRequest(
    string FullName,
    string? Phone,
    Guid? CountryId,
    string PreferredCurrencyCode,
    string PreferredLanguage,
    string? City,
    string? Address);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    string ConfirmNewPassword,
    string CurrentRefreshToken);

public sealed record UserAddressRequest(
    string RecipientName,
    string Phone,
    Guid CountryId,
    Guid? RegionId,
    string City,
    string? PostalCode,
    string AddressLine1,
    string? AddressLine2,
    string? DeliveryInstructions,
    bool IsDefault);

public sealed record UserAddressResponse(
    Guid Id,
    string RecipientName,
    string Phone,
    Guid CountryId,
    string CountryCode,
    string CountryName,
    Guid? RegionId,
    string? RegionName,
    string City,
    string? PostalCode,
    string AddressLine1,
    string? AddressLine2,
    string? DeliveryInstructions,
    bool IsDefault);

public sealed record AvatarUploadResponse(string AvatarKey);

public interface IProfileService
{
    Task<UserProfileResponse> GetProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserProfileResponse> UpdateProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken);

    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken);

    Task<AvatarUploadResponse> UploadAvatarAsync(
        Guid userId,
        Stream content,
        string contentType,
        long length,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<UserAddressResponse>> GetAddressesAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserAddressResponse> CreateAddressAsync(
        Guid userId,
        UserAddressRequest request,
        CancellationToken cancellationToken);

    Task<UserAddressResponse> UpdateAddressAsync(
        Guid userId,
        Guid addressId,
        UserAddressRequest request,
        CancellationToken cancellationToken);

    Task DeleteAddressAsync(Guid userId, Guid addressId, CancellationToken cancellationToken);

    Task<UserAddressResponse> SetDefaultAddressAsync(
        Guid userId,
        Guid addressId,
        CancellationToken cancellationToken);
}
