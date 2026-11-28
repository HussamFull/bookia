using System.Data;
using System.Text.Json;
using Bookia.Application.Abstractions.Storage;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Configuration;
using Bookia.Application.Features.DigitalLibrary;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bookia.Infrastructure.Features.DigitalLibrary;

public sealed class DigitalLibraryService(
    BookiaDbContext dbContext,
    IPrivateBookStorage privateBookStorage,
    IOptions<DigitalLibraryOptions> options,
    IDateTimeProvider dateTimeProvider) : IDigitalLibraryService
{
    public async Task<IReadOnlyList<DigitalLibraryItemResponse>> GetLibraryAsync(
        Guid userId,
        string? languageCode,
        CancellationToken cancellationToken)
    {
        string language = NormalizeLanguage(languageCode);
        var entries = await (
            from entitlement in dbContext.DigitalEntitlements.AsNoTracking()
            join orderItem in dbContext.OrderItems.AsNoTracking()
                on entitlement.OrderItemId equals orderItem.Id
            join variant in dbContext.BookVariants.AsNoTracking()
                on entitlement.BookVariantId equals variant.Id
            where entitlement.UserId == userId &&
                entitlement.Status == EntitlementStatus.Active &&
                entitlement.RevokedAtUtc == null
            select new
            {
                entitlement.Id,
                entitlement.BookVariantId,
                entitlement.GrantedAtUtc,
                orderItem.ProductTitleSnapshot,
                Format = variant.Format.ToString().ToUpperInvariant(),
                variant.BookId
            })
            .OrderByDescending(item => item.GrantedAtUtc)
            .ToListAsync(cancellationToken);

        if (entries.Count == 0)
        {
            return [];
        }

        Guid[] bookIds = entries.Select(item => item.BookId).Distinct().ToArray();
        Guid[] entitlementIds = entries.Select(item => item.Id).ToArray();
        var titles = await dbContext.BookTranslations.AsNoTracking()
            .Where(item => bookIds.Contains(item.BookId) && item.LanguageCode == language)
            .ToDictionaryAsync(item => item.BookId, item => item.Title, cancellationToken);
        var downloadCounts = await dbContext.DigitalDownloadEvents.AsNoTracking()
            .Where(item => entitlementIds.Contains(item.DigitalEntitlementId) && item.Succeeded)
            .GroupBy(item => item.DigitalEntitlementId)
            .Select(group => new { EntitlementId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.EntitlementId, item => item.Count, cancellationToken);

        return entries.Select(item => new DigitalLibraryItemResponse(
            item.Id,
            item.BookVariantId,
            titles.TryGetValue(item.BookId, out string? title) ? title : item.ProductTitleSnapshot,
            item.Format,
            item.GrantedAtUtc,
            downloadCounts.GetValueOrDefault(item.Id),
            options.Value.MaximumDownloadsPerEntitlement))
            .ToArray();
    }

    public async Task<DigitalDownloadFile> DownloadAsync(
        Guid userId,
        Guid entitlementId,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        if (entitlementId == Guid.Empty)
        {
            throw new NotFoundException("Digital entitlement", entitlementId);
        }

        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var entitlement = await dbContext.DigitalEntitlements.SingleOrDefaultAsync(
                item => item.Id == entitlementId &&
                    item.UserId == userId &&
                    item.Status == EntitlementStatus.Active &&
                    item.RevokedAtUtc == null,
                cancellationToken)
                ?? throw new NotFoundException("Digital entitlement", entitlementId);

            var asset = await dbContext.BookDigitalAssets.AsNoTracking()
                .Where(item => item.BookVariantId == entitlement.BookVariantId && item.IsActive)
                .OrderByDescending(item => item.Version)
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Digital asset", entitlement.BookVariantId);
            (string extension, string contentType) = asset.FileFormat.ToUpperInvariant() switch
            {
                "PDF" => (".pdf", "application/pdf"),
                "EPUB" => (".epub", "application/epub+zip"),
                _ => throw new BusinessRuleViolationException(
                    "DigitalLibrary.UnsupportedFormat",
                    "This digital book format is not supported for download.")
            };
            string fileName = $"book-{entitlement.BookVariantId:N}{extension}";

            int currentDownloadCount = await dbContext.DigitalDownloadEvents.CountAsync(
                item => item.DigitalEntitlementId == entitlement.Id && item.Succeeded,
                cancellationToken);
            int? maximumDownloads = options.Value.MaximumDownloadsPerEntitlement;
            if (maximumDownloads.HasValue && currentDownloadCount >= maximumDownloads.Value)
            {
                throw new BusinessRuleViolationException(
                    "DigitalLibrary.DownloadLimitReached",
                    "The maximum number of downloads for this book has been reached.");
            }

            Stream? content = null;
            bool transferStreamOwnership = false;
            try
            {
                content = await privateBookStorage.OpenReadAsync(
                    asset.PrivateStorageKey,
                    cancellationToken);
                var securityMetadata = JsonSerializer.Serialize(new
                {
                    ipAddress = ipAddress is { Length: > 45 } ? ipAddress[..45] : ipAddress,
                    userAgent = userAgent is { Length: > 512 } ? userAgent[..512] : userAgent
                });
                dbContext.DigitalDownloadEvents.Add(new DigitalDownloadEvent
                {
                    UserId = userId,
                    DigitalEntitlementId = entitlement.Id,
                    OccurredAtUtc = dateTimeProvider.UtcNow,
                    Succeeded = true,
                    SecurityMetadata = securityMetadata,
                    DownloadCount = currentDownloadCount + 1
                });
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                transferStreamOwnership = true;
                return new DigitalDownloadFile(content, contentType, fileName);
            }
            finally
            {
                if (!transferStreamOwnership && content is not null)
                {
                    await content.DisposeAsync();
                }
            }
        });
    }

    private static string NormalizeLanguage(string? languageCode) =>
        string.Equals(languageCode, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
}
