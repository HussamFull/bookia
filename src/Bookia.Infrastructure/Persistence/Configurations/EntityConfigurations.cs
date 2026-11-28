using Bookia.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookia.Infrastructure.Persistence.Configurations;

public abstract class AuditableEntityConfiguration<TEntity> : IEntityTypeConfiguration<TEntity>
    where TEntity : Bookia.Domain.Common.AuditableEntity
{
    public virtual void Configure(EntityTypeBuilder<TEntity> builder)
    {
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.CreatedAtUtc).IsRequired();
        builder.Property(entity => entity.UpdatedAtUtc);
        builder.Property(entity => entity.CreatedBy).HasMaxLength(200);
        builder.Property(entity => entity.UpdatedBy).HasMaxLength(200);
    }

    protected static void Amount(PropertyBuilder<decimal> property) => property.HasPrecision(18, 2);
}

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(user => user.FullName).HasMaxLength(200).IsRequired();
        builder.Property(user => user.ProfileImageKey).HasMaxLength(500);
        builder.Property(user => user.PreferredLanguage).HasMaxLength(10).IsRequired();
        builder.Property(user => user.PreferredCurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(user => user.City).HasMaxLength(120);
        builder.Property(user => user.AddressLine).HasMaxLength(300);
        builder.Property(user => user.CreatedAtUtc).IsRequired();
        builder.Property(user => user.UpdatedAtUtc);
        builder.Property(user => user.LastLoginAtUtc);
        builder.HasOne<Country>().WithMany().HasForeignKey(user => user.CountryId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(user => user.CountryId);
    }
}

public sealed class RefreshTokenConfiguration : AuditableEntityConfiguration<RefreshToken>
{
    public override void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        base.Configure(builder);
        builder.Property(token => token.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(token => token.DeviceMetadata).HasMaxLength(1000);
        builder.Property(token => token.UserAgent).HasMaxLength(1000);
        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.HasIndex(token => new { token.UserId, token.TokenFamilyId });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<RefreshToken>().WithMany().HasForeignKey(token => token.ReplacedByTokenId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PasswordResetOtpConfiguration : AuditableEntityConfiguration<PasswordResetOtp>
{
    public override void Configure(EntityTypeBuilder<PasswordResetOtp> builder)
    {
        base.Configure(builder);
        builder.Property(otp => otp.Email).HasMaxLength(256).IsRequired();
        builder.Property(otp => otp.OtpHash).HasMaxLength(256).IsRequired();
        builder.Property(otp => otp.ResetSessionTokenHash).HasMaxLength(64);
        builder.HasIndex(otp => new { otp.Email, otp.Purpose, otp.ExpiresAtUtc });
        builder.HasIndex(otp => otp.ResetSessionTokenHash)
            .IsUnique()
            .HasFilter("[ResetSessionTokenHash] IS NOT NULL");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(otp => otp.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class UserAddressConfiguration : AuditableEntityConfiguration<UserAddress>
{
    public override void Configure(EntityTypeBuilder<UserAddress> builder)
    {
        base.Configure(builder);
        builder.Property(address => address.RecipientName).HasMaxLength(200).IsRequired();
        builder.Property(address => address.Phone).HasMaxLength(32).IsRequired();
        builder.Property(address => address.City).HasMaxLength(120).IsRequired();
        builder.Property(address => address.PostalCode).HasMaxLength(32);
        builder.Property(address => address.AddressLine1).HasMaxLength(300).IsRequired();
        builder.Property(address => address.AddressLine2).HasMaxLength(300);
        builder.Property(address => address.DeliveryInstructions).HasMaxLength(1000);
        builder.HasIndex(address => address.UserId);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(address => address.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Country>().WithMany().HasForeignKey(address => address.CountryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Region>().WithMany().HasForeignKey(address => address.RegionId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class CountryConfiguration : AuditableEntityConfiguration<Country>
{
    public override void Configure(EntityTypeBuilder<Country> builder)
    {
        base.Configure(builder);
        builder.Property(country => country.IsoAlpha2Code).HasMaxLength(2).IsRequired();
        builder.Property(country => country.IsoAlpha3Code).HasMaxLength(3).IsRequired();
        builder.Property(country => country.Name).HasMaxLength(150).IsRequired();
        builder.Property(country => country.LocalizedNamesJson).HasColumnType("nvarchar(max)");
        builder.Property(country => country.PhonePrefix).HasMaxLength(8);
        builder.Property(country => country.DefaultCurrencyCode).HasMaxLength(3).IsRequired();
        builder.HasIndex(country => country.IsoAlpha2Code).IsUnique();
        builder.HasIndex(country => country.IsoAlpha3Code).IsUnique();
        builder.HasOne<Currency>().WithMany().HasForeignKey(country => country.DefaultCurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class RegionConfiguration : AuditableEntityConfiguration<Region>
{
    public override void Configure(EntityTypeBuilder<Region> builder)
    {
        base.Configure(builder);
        builder.Property(region => region.Code).HasMaxLength(20).IsRequired();
        builder.Property(region => region.Name).HasMaxLength(150).IsRequired();
        builder.Property(region => region.LocalizedNamesJson).HasColumnType("nvarchar(max)");
        builder.HasIndex(region => new { region.CountryId, region.Code }).IsUnique();
        builder.HasOne<Country>().WithMany().HasForeignKey(region => region.CountryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CurrencyConfiguration : IEntityTypeConfiguration<Currency>
{
    public void Configure(EntityTypeBuilder<Currency> builder)
    {
        builder.ToTable("Currencies");
        builder.HasKey(currency => currency.Code);
        builder.Property(currency => currency.Code).HasMaxLength(3).IsUnicode(false).IsRequired();
        builder.Property(currency => currency.DisplayName).HasMaxLength(100).IsRequired();
        builder.Property(currency => currency.Symbol).HasMaxLength(8).IsRequired();
        builder.Property(currency => currency.DecimalDigits).IsRequired();
    }
}

public sealed class ExchangeRateConfiguration : AuditableEntityConfiguration<ExchangeRate>
{
    public override void Configure(EntityTypeBuilder<ExchangeRate> builder)
    {
        base.Configure(builder);
        builder.Property(rate => rate.BaseCurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(rate => rate.QuoteCurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(rate => rate.Rate).HasPrecision(18, 8);
        builder.Property(rate => rate.Provider).HasMaxLength(100).IsRequired();
        builder.HasIndex(rate => new { rate.BaseCurrencyCode, rate.QuoteCurrencyCode, rate.EffectiveAtUtc }).IsUnique();
        builder.HasOne<Currency>().WithMany().HasForeignKey(rate => rate.BaseCurrencyCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(rate => rate.QuoteCurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TaxRuleConfiguration : AuditableEntityConfiguration<TaxRule>
{
    public override void Configure(EntityTypeBuilder<TaxRule> builder)
    {
        base.Configure(builder);
        builder.Property(rule => rule.Value).HasPrecision(18, 4);
        builder.HasIndex(rule => new { rule.CountryId, rule.RegionId, rule.ProductType, rule.IsActive });
        builder.HasOne<Country>().WithMany().HasForeignKey(rule => rule.CountryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Region>().WithMany().HasForeignKey(rule => rule.RegionId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class ShippingZoneConfiguration : AuditableEntityConfiguration<ShippingZone>
{
    public override void Configure(EntityTypeBuilder<ShippingZone> builder)
    {
        base.Configure(builder);
        builder.Property(zone => zone.Name).HasMaxLength(150).IsRequired();
        builder.Property(zone => zone.CountryCodesJson).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(zone => zone.RegionCodesJson).HasColumnType("nvarchar(max)");
        builder.HasIndex(zone => zone.Name).IsUnique();
    }
}

public sealed class ShippingMethodConfiguration : AuditableEntityConfiguration<ShippingMethod>
{
    public override void Configure(EntityTypeBuilder<ShippingMethod> builder)
    {
        base.Configure(builder);
        builder.Property(method => method.Code).HasMaxLength(50).IsRequired();
        builder.Property(method => method.Name).HasMaxLength(150).IsRequired();
        builder.Property(method => method.Description).HasMaxLength(1000);
        builder.HasIndex(method => method.Code).IsUnique();
    }
}

public sealed class ShippingRateConfiguration : AuditableEntityConfiguration<ShippingRate>
{
    public override void Configure(EntityTypeBuilder<ShippingRate> builder)
    {
        base.Configure(builder);
        builder.Property(rate => rate.CurrencyCode).HasMaxLength(3).IsRequired();
        Amount(builder.Property(rate => rate.BaseRate));
        builder.Property(rate => rate.PerKilogramRate).HasPrecision(18, 2);
        builder.Property(rate => rate.FreeShippingMinimumOrder).HasPrecision(18, 2);
        builder.HasIndex(rate => new { rate.ShippingZoneId, rate.ShippingMethodId, rate.CurrencyCode }).IsUnique();
        builder.HasOne<ShippingZone>().WithMany().HasForeignKey(rate => rate.ShippingZoneId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ShippingMethod>().WithMany().HasForeignKey(rate => rate.ShippingMethodId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(rate => rate.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CategoryConfiguration : AuditableEntityConfiguration<Category>
{
    public override void Configure(EntityTypeBuilder<Category> builder)
    {
        base.Configure(builder);
        builder.Property(category => category.Slug).HasMaxLength(180).IsRequired();
        builder.HasIndex(category => category.Slug).IsUnique();
        builder.HasOne<Category>().WithMany().HasForeignKey(category => category.ParentCategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CategoryTranslationConfiguration : AuditableEntityConfiguration<CategoryTranslation>
{
    public override void Configure(EntityTypeBuilder<CategoryTranslation> builder)
    {
        base.Configure(builder);
        builder.Property(translation => translation.LanguageCode).HasMaxLength(10).IsRequired();
        builder.Property(translation => translation.Name).HasMaxLength(200).IsRequired();
        builder.Property(translation => translation.Description).HasMaxLength(2000);
        builder.HasIndex(translation => new { translation.CategoryId, translation.LanguageCode }).IsUnique();
        builder.HasOne<Category>().WithMany().HasForeignKey(translation => translation.CategoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AuthorConfiguration : AuditableEntityConfiguration<Author>
{
    public override void Configure(EntityTypeBuilder<Author> builder)
    {
        base.Configure(builder);
        builder.Property(author => author.Slug).HasMaxLength(180).IsRequired();
        builder.Property(author => author.Name).HasMaxLength(200);
        builder.Property(author => author.Biography).HasMaxLength(4000);
        builder.HasIndex(author => author.Slug).IsUnique();
    }
}

public sealed class PublisherConfiguration : AuditableEntityConfiguration<Publisher>
{
    public override void Configure(EntityTypeBuilder<Publisher> builder)
    {
        base.Configure(builder);
        builder.Property(publisher => publisher.Name).HasMaxLength(200).IsRequired();
        builder.Property(publisher => publisher.Website).HasMaxLength(500);
        builder.HasIndex(publisher => publisher.Name);
        builder.HasOne<Country>().WithMany().HasForeignKey(publisher => publisher.CountryId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class BookConfiguration : AuditableEntityConfiguration<Book>
{
    public override void Configure(EntityTypeBuilder<Book> builder)
    {
        base.Configure(builder);
        builder.Property(book => book.Slug).HasMaxLength(220).IsRequired();
        builder.Property(book => book.Isbn13).HasMaxLength(13).IsUnicode(false);
        builder.Property(book => book.LanguageCode).HasMaxLength(10).IsRequired();
        builder.Property(book => book.WeightGrams).HasPrecision(18, 2);
        builder.Property(book => book.LengthCentimeters).HasPrecision(18, 2);
        builder.Property(book => book.WidthCentimeters).HasPrecision(18, 2);
        builder.Property(book => book.HeightCentimeters).HasPrecision(18, 2);
        builder.Property(book => book.AverageRating).HasPrecision(4, 2);
        builder.HasIndex(book => book.Slug).IsUnique();
        builder.HasIndex(book => book.Isbn13).IsUnique().HasFilter("[Isbn13] IS NOT NULL");
        builder.HasOne<Publisher>().WithMany().HasForeignKey(book => book.PublisherId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Category>().WithMany().HasForeignKey(book => book.CategoryId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class BookTranslationConfiguration : AuditableEntityConfiguration<BookTranslation>
{
    public override void Configure(EntityTypeBuilder<BookTranslation> builder)
    {
        base.Configure(builder);
        builder.Property(translation => translation.LanguageCode).HasMaxLength(10).IsRequired();
        builder.Property(translation => translation.Title).HasMaxLength(300).IsRequired();
        builder.Property(translation => translation.Description).HasMaxLength(6000);
        builder.Property(translation => translation.SeoTitle).HasMaxLength(300);
        builder.Property(translation => translation.SeoDescription).HasMaxLength(1000);
        builder.HasIndex(translation => new { translation.BookId, translation.LanguageCode }).IsUnique();
        builder.HasOne<Book>().WithMany().HasForeignKey(translation => translation.BookId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BookAuthorConfiguration : AuditableEntityConfiguration<BookAuthor>
{
    public override void Configure(EntityTypeBuilder<BookAuthor> builder)
    {
        base.Configure(builder);
        builder.HasIndex(link => new { link.BookId, link.AuthorId }).IsUnique();
        builder.HasOne<Book>().WithMany().HasForeignKey(link => link.BookId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Author>().WithMany().HasForeignKey(link => link.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BookVariantConfiguration : AuditableEntityConfiguration<BookVariant>
{
    public override void Configure(EntityTypeBuilder<BookVariant> builder)
    {
        base.Configure(builder);
        builder.Property(variant => variant.Sku).HasMaxLength(80).IsRequired();
        builder.HasIndex(variant => variant.Sku).IsUnique();
        builder.HasIndex(variant => variant.BookId);
        builder.HasOne<Book>().WithMany().HasForeignKey(variant => variant.BookId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BookVariantPriceConfiguration : AuditableEntityConfiguration<BookVariantPrice>
{
    public override void Configure(EntityTypeBuilder<BookVariantPrice> builder)
    {
        base.Configure(builder);
        builder.Property(price => price.CurrencyCode).HasMaxLength(3).IsRequired();
        Amount(builder.Property(price => price.Amount));
        builder.HasIndex(price => new { price.BookVariantId, price.CurrencyCode }).IsUnique();
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(price => price.BookVariantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Currency>().WithMany().HasForeignKey(price => price.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BookImageConfiguration : AuditableEntityConfiguration<BookImage>
{
    public override void Configure(EntityTypeBuilder<BookImage> builder)
    {
        base.Configure(builder);
        builder.Property(image => image.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(image => image.AltText).HasMaxLength(300);
        builder.HasIndex(image => new { image.BookId, image.DisplayOrder });
        builder.HasOne<Book>().WithMany().HasForeignKey(image => image.BookId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BookDigitalAssetConfiguration : AuditableEntityConfiguration<BookDigitalAsset>
{
    public override void Configure(EntityTypeBuilder<BookDigitalAsset> builder)
    {
        base.Configure(builder);
        builder.Property(asset => asset.PrivateStorageKey).HasMaxLength(500).IsRequired();
        builder.Property(asset => asset.FileFormat).HasMaxLength(20).IsRequired();
        builder.Property(asset => asset.Checksum).HasMaxLength(128).IsRequired();
        builder.HasIndex(asset => new { asset.BookVariantId, asset.Version }).IsUnique();
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(asset => asset.BookVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BannerConfiguration : AuditableEntityConfiguration<Banner>
{
    public override void Configure(EntityTypeBuilder<Banner> builder)
    {
        base.Configure(builder);
        builder.Property(banner => banner.Title).HasMaxLength(200).IsRequired();
        builder.Property(banner => banner.ImageStorageKey).HasMaxLength(500).IsRequired();
        builder.Property(banner => banner.TargetUrl).HasMaxLength(1000);
        builder.HasIndex(banner => new { banner.IsActive, banner.DisplayOrder });
    }
}

public sealed class BannerTranslationConfiguration : AuditableEntityConfiguration<BannerTranslation>
{
    public override void Configure(EntityTypeBuilder<BannerTranslation> builder)
    {
        base.Configure(builder);
        builder.Property(translation => translation.LanguageCode).HasMaxLength(10).IsRequired();
        builder.Property(translation => translation.Title).HasMaxLength(200).IsRequired();
        builder.HasIndex(translation => new { translation.BannerId, translation.LanguageCode }).IsUnique();
        builder.HasOne<Banner>().WithMany().HasForeignKey(translation => translation.BannerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WarehouseConfiguration : AuditableEntityConfiguration<Warehouse>
{
    public override void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        base.Configure(builder);
        builder.Property(warehouse => warehouse.Name).HasMaxLength(150).IsRequired();
        builder.Property(warehouse => warehouse.Address).HasMaxLength(500).IsRequired();
        builder.HasIndex(warehouse => warehouse.Name).IsUnique();
        builder.HasOne<Country>().WithMany().HasForeignKey(warehouse => warehouse.CountryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Region>().WithMany().HasForeignKey(warehouse => warehouse.RegionId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class InventoryConfiguration : AuditableEntityConfiguration<Inventory>
{
    public override void Configure(EntityTypeBuilder<Inventory> builder)
    {
        base.Configure(builder);
        builder.Property(inventory => inventory.RowVersion).IsRowVersion();
        builder.HasIndex(inventory => new { inventory.BookVariantId, inventory.WarehouseId }).IsUnique();
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(inventory => inventory.BookVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(inventory => inventory.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class InventoryTransactionConfiguration : AuditableEntityConfiguration<InventoryTransaction>
{
    public override void Configure(EntityTypeBuilder<InventoryTransaction> builder)
    {
        base.Configure(builder);
        builder.Property(transaction => transaction.ReferenceType).HasMaxLength(100);
        builder.Property(transaction => transaction.Note).HasMaxLength(1000);
        builder.Property(transaction => transaction.ActorId).HasMaxLength(200);
        builder.HasIndex(transaction => new { transaction.BookVariantId, transaction.WarehouseId, transaction.OccurredAtUtc });
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(transaction => transaction.BookVariantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(transaction => transaction.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class WishlistConfiguration : AuditableEntityConfiguration<Wishlist>
{
    public override void Configure(EntityTypeBuilder<Wishlist> builder)
    {
        base.Configure(builder);
        builder.HasIndex(wishlist => wishlist.UserId).IsUnique();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(wishlist => wishlist.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WishlistItemConfiguration : AuditableEntityConfiguration<WishlistItem>
{
    public override void Configure(EntityTypeBuilder<WishlistItem> builder)
    {
        base.Configure(builder);
        builder.ToTable("WishlistItems", table => table.HasCheckConstraint(
            "CK_WishlistItems_ExactlyOneProduct",
            "([BookId] IS NOT NULL AND [BookVariantId] IS NULL) OR ([BookId] IS NULL AND [BookVariantId] IS NOT NULL)"));
        builder.HasIndex(item => new { item.WishlistId, item.BookId }).IsUnique().HasFilter("[BookId] IS NOT NULL");
        builder.HasIndex(item => new { item.WishlistId, item.BookVariantId }).IsUnique().HasFilter("[BookVariantId] IS NOT NULL");
        builder.HasOne<Wishlist>().WithMany().HasForeignKey(item => item.WishlistId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Book>().WithMany().HasForeignKey(item => item.BookId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(item => item.BookVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CartConfiguration : AuditableEntityConfiguration<Cart>
{
    public override void Configure(EntityTypeBuilder<Cart> builder)
    {
        base.Configure(builder);
        builder.Property(cart => cart.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.HasIndex(cart => cart.UserId).IsUnique().HasFilter("[IsActive] = 1");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(cart => cart.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Currency>().WithMany().HasForeignKey(cart => cart.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Coupon>().WithMany().HasForeignKey(cart => cart.CouponId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class CartItemConfiguration : AuditableEntityConfiguration<CartItem>
{
    public override void Configure(EntityTypeBuilder<CartItem> builder)
    {
        base.Configure(builder);
        builder.ToTable("CartItems", table => table.HasCheckConstraint(
            "CK_CartItems_QuantityPositive",
            "[Quantity] > 0"));
        builder.Property(item => item.LastKnownUnitPrice).HasPrecision(18, 2);
        builder.Property(item => item.LastKnownCurrencyCode).HasMaxLength(3);
        builder.HasIndex(item => new { item.CartId, item.BookVariantId }).IsUnique();
        builder.HasOne<Cart>().WithMany().HasForeignKey(item => item.CartId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(item => item.BookVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CouponConfiguration : AuditableEntityConfiguration<Coupon>
{
    public override void Configure(EntityTypeBuilder<Coupon> builder)
    {
        base.Configure(builder);
        builder.Property(coupon => coupon.Code).HasMaxLength(80).IsRequired();
        builder.Property(coupon => coupon.Description).HasMaxLength(1000);
        builder.Property(coupon => coupon.CurrencyCode).HasMaxLength(3);
        builder.Property(coupon => coupon.EligibilityJson).HasColumnType("nvarchar(max)");
        builder.Property(coupon => coupon.Value).HasPrecision(18, 4);
        builder.Property(coupon => coupon.MinimumSubtotal).HasPrecision(18, 2);
        builder.Property(coupon => coupon.MaximumDiscount).HasPrecision(18, 2);
        builder.HasIndex(coupon => coupon.Code).IsUnique();
        builder.HasOne<Currency>().WithMany().HasForeignKey(coupon => coupon.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CouponRedemptionConfiguration : AuditableEntityConfiguration<CouponRedemption>
{
    public override void Configure(EntityTypeBuilder<CouponRedemption> builder)
    {
        base.Configure(builder);
        Amount(builder.Property(redemption => redemption.DiscountAmount));
        builder.HasIndex(redemption => new { redemption.CouponId, redemption.UserId, redemption.OrderId }).IsUnique();
        builder.HasIndex(redemption => new { redemption.CouponId, redemption.UserId });
        builder.HasOne<Coupon>().WithMany().HasForeignKey(redemption => redemption.CouponId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(redemption => redemption.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(redemption => redemption.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OrderConfiguration : AuditableEntityConfiguration<Order>
{
    public override void Configure(EntityTypeBuilder<Order> builder)
    {
        base.Configure(builder);
        builder.Property(order => order.OrderNumber).HasMaxLength(40).IsRequired();
        builder.Property(order => order.IdempotencyKey).HasMaxLength(128);
        builder.Property(order => order.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(order => order.ExchangeRateSnapshot).HasPrecision(18, 8);
        builder.Property(order => order.ExchangeRatesSnapshotJson).HasColumnType("nvarchar(max)");
        Amount(builder.Property(order => order.Subtotal));
        Amount(builder.Property(order => order.DiscountTotal));
        Amount(builder.Property(order => order.ShippingTotal));
        Amount(builder.Property(order => order.TaxTotal));
        Amount(builder.Property(order => order.GrandTotal));
        builder.Property(order => order.BillingAddressSnapshot).HasMaxLength(3000).IsRequired();
        builder.Property(order => order.ShippingAddressSnapshot).HasMaxLength(3000).IsRequired();
        builder.Property(order => order.TaxSnapshotJson).HasColumnType("nvarchar(max)");
        builder.Property(order => order.ShippingMethodSnapshot).HasMaxLength(500);
        builder.Property(order => order.CouponCodeSnapshot).HasMaxLength(80);
        builder.Property(order => order.CustomerNote).HasMaxLength(2000);
        builder.HasIndex(order => order.OrderNumber).IsUnique();
        builder.HasIndex(order => new { order.UserId, order.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");
        builder.HasIndex(order => new { order.UserId, order.CreatedAtUtc });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(order => order.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(order => order.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OrderItemConfiguration : AuditableEntityConfiguration<OrderItem>
{
    public override void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        base.Configure(builder);
        builder.Property(item => item.ProductTitleSnapshot).HasMaxLength(300).IsRequired();
        builder.Property(item => item.SkuSnapshot).HasMaxLength(80).IsRequired();
        builder.Property(item => item.FormatSnapshot).HasMaxLength(50).IsRequired();
        builder.Property(item => item.ProductTypeSnapshot).HasMaxLength(30).IsRequired();
        Amount(builder.Property(item => item.UnitPrice));
        Amount(builder.Property(item => item.DiscountAmount));
        Amount(builder.Property(item => item.TaxAmount));
        Amount(builder.Property(item => item.LineTotal));
        builder.HasIndex(item => item.OrderId);
        builder.HasOne<Order>().WithMany().HasForeignKey(item => item.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(item => item.BookVariantId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class OrderStatusHistoryConfiguration : AuditableEntityConfiguration<OrderStatusHistory>
{
    public override void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        base.Configure(builder);
        builder.Property(history => history.ChangedBy).HasMaxLength(200);
        builder.Property(history => history.Reason).HasMaxLength(1000);
        builder.HasIndex(history => new { history.OrderId, history.ChangedAtUtc });
        builder.HasOne<Order>().WithMany().HasForeignKey(history => history.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ShipmentConfiguration : AuditableEntityConfiguration<Shipment>
{
    public override void Configure(EntityTypeBuilder<Shipment> builder)
    {
        base.Configure(builder);
        builder.Property(shipment => shipment.Carrier).HasMaxLength(100);
        builder.Property(shipment => shipment.TrackingNumber).HasMaxLength(150);
        builder.Property(shipment => shipment.TrackingUrl).HasMaxLength(1000);
        builder.Property(shipment => shipment.ShippingMethodSnapshot).HasMaxLength(250).IsRequired();
        builder.HasIndex(shipment => shipment.TrackingNumber);
        builder.HasOne<Order>().WithMany().HasForeignKey(shipment => shipment.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReturnConfiguration : AuditableEntityConfiguration<@Return>
{
    public override void Configure(EntityTypeBuilder<@Return> builder)
    {
        base.Configure(builder);
        builder.ToTable("Returns");
        builder.Property(returnRequest => returnRequest.Reason).HasMaxLength(2000).IsRequired();
        builder.Property(returnRequest => returnRequest.InspectionOutcome).HasMaxLength(1000);
        builder.HasIndex(returnRequest => new { returnRequest.OrderId, returnRequest.Status });
        builder.HasOne<Order>().WithMany().HasForeignKey(returnRequest => returnRequest.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(returnRequest => returnRequest.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Refund>().WithMany().HasForeignKey(returnRequest => returnRequest.RefundId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class ReturnItemConfiguration : AuditableEntityConfiguration<ReturnItem>
{
    public override void Configure(EntityTypeBuilder<ReturnItem> builder)
    {
        base.Configure(builder);
        builder.HasIndex(item => new { item.ReturnId, item.OrderItemId }).IsUnique();
        builder.HasOne<@Return>().WithMany().HasForeignKey(item => item.ReturnId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<OrderItem>().WithMany().HasForeignKey(item => item.OrderItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PaymentConfiguration : AuditableEntityConfiguration<Payment>
{
    public override void Configure(EntityTypeBuilder<Payment> builder)
    {
        base.Configure(builder);
        builder.Property(payment => payment.Provider).HasMaxLength(80).IsRequired();
        builder.Property(payment => payment.ProviderReferenceId).HasMaxLength(200);
        builder.Property(payment => payment.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(payment => payment.IdempotencyKey).HasMaxLength(128).IsRequired();
        Amount(builder.Property(payment => payment.Amount));
        builder.HasIndex(payment => new { payment.OrderId, payment.IdempotencyKey }).IsUnique();
        builder.HasIndex(payment => payment.ProviderReferenceId);
        builder.HasOne<Order>().WithMany().HasForeignKey(payment => payment.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(payment => payment.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PaymentTransactionConfiguration : AuditableEntityConfiguration<PaymentTransaction>
{
    public override void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        base.Configure(builder);
        builder.Property(transaction => transaction.ProviderEventId).HasMaxLength(200);
        builder.Property(transaction => transaction.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(transaction => transaction.SafeEventReference).HasMaxLength(1000);
        Amount(builder.Property(transaction => transaction.Amount));
        builder.HasIndex(transaction => transaction.ProviderEventId).IsUnique().HasFilter("[ProviderEventId] IS NOT NULL");
        builder.HasIndex(transaction => new { transaction.PaymentId, transaction.OccurredAtUtc });
        builder.HasOne<Payment>().WithMany().HasForeignKey(transaction => transaction.PaymentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Currency>().WithMany().HasForeignKey(transaction => transaction.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class RefundConfiguration : AuditableEntityConfiguration<Refund>
{
    public override void Configure(EntityTypeBuilder<Refund> builder)
    {
        base.Configure(builder);
        builder.Property(refund => refund.CurrencyCode).HasMaxLength(3).IsRequired();
        builder.Property(refund => refund.IdempotencyKey).HasMaxLength(128).IsRequired();
        builder.Property(refund => refund.Reason).HasMaxLength(1000);
        builder.Property(refund => refund.ProviderRefundReference).HasMaxLength(200);
        Amount(builder.Property(refund => refund.Amount));
        builder.HasIndex(refund => refund.ProviderRefundReference);
        builder.HasIndex(refund => new { refund.PaymentId, refund.IdempotencyKey }).IsUnique();
        builder.HasOne<Payment>().WithMany().HasForeignKey(refund => refund.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(refund => refund.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Currency>().WithMany().HasForeignKey(refund => refund.CurrencyCode).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DigitalEntitlementConfiguration : AuditableEntityConfiguration<DigitalEntitlement>
{
    public override void Configure(EntityTypeBuilder<DigitalEntitlement> builder)
    {
        base.Configure(builder);
        builder.HasIndex(entitlement => new { entitlement.UserId, entitlement.OrderItemId, entitlement.BookVariantId }).IsUnique();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(entitlement => entitlement.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderItem>().WithMany().HasForeignKey(entitlement => entitlement.OrderItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BookVariant>().WithMany().HasForeignKey(entitlement => entitlement.BookVariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DigitalDownloadEventConfiguration : AuditableEntityConfiguration<DigitalDownloadEvent>
{
    public override void Configure(EntityTypeBuilder<DigitalDownloadEvent> builder)
    {
        base.Configure(builder);
        builder.Property(downloadEvent => downloadEvent.SecurityMetadata).HasMaxLength(1000);
        builder.HasIndex(downloadEvent => new { downloadEvent.DigitalEntitlementId, downloadEvent.OccurredAtUtc });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(downloadEvent => downloadEvent.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DigitalEntitlement>().WithMany().HasForeignKey(downloadEvent => downloadEvent.DigitalEntitlementId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NotificationConfiguration : AuditableEntityConfiguration<Notification>
{
    public override void Configure(EntityTypeBuilder<Notification> builder)
    {
        base.Configure(builder);
        builder.Property(notification => notification.Title).HasMaxLength(250).IsRequired();
        builder.Property(notification => notification.Message).HasMaxLength(4000).IsRequired();
        builder.Property(notification => notification.ImageKey).HasMaxLength(500);
        builder.Property(notification => notification.ReferenceType).HasMaxLength(100);
        builder.HasIndex(notification => new { notification.UserId, notification.ReadAtUtc, notification.CreatedAtUtc });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NotificationPreferenceConfiguration : AuditableEntityConfiguration<NotificationPreference>
{
    public override void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        base.Configure(builder);
        builder.HasIndex(preference => new { preference.UserId, preference.Channel, preference.Type }).IsUnique();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(preference => preference.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BookReviewConfiguration : AuditableEntityConfiguration<BookReview>
{
    public override void Configure(EntityTypeBuilder<BookReview> builder)
    {
        base.Configure(builder);
        builder.ToTable("BookReviews", table => table.HasCheckConstraint("CK_BookReviews_Rating", "[Rating] >= 1 AND [Rating] <= 5"));
        builder.Property(review => review.Title).HasMaxLength(200);
        builder.Property(review => review.Body).HasMaxLength(4000);
        builder.HasIndex(review => new { review.UserId, review.BookId }).IsUnique();
        builder.HasIndex(review => new { review.BookId, review.Status });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(review => review.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Book>().WithMany().HasForeignKey(review => review.BookId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class FaqConfiguration : AuditableEntityConfiguration<Faq>
{
    public override void Configure(EntityTypeBuilder<Faq> builder)
    {
        base.Configure(builder);
        builder.Property(faq => faq.LanguageCode).HasMaxLength(10).IsRequired();
        builder.Property(faq => faq.Question).HasMaxLength(1000).IsRequired();
        builder.Property(faq => faq.Answer).HasMaxLength(6000).IsRequired();
        builder.HasIndex(faq => new { faq.LanguageCode, faq.IsActive, faq.DisplayOrder });
    }
}

public sealed class ContactMessageConfiguration : AuditableEntityConfiguration<ContactMessage>
{
    public override void Configure(EntityTypeBuilder<ContactMessage> builder)
    {
        base.Configure(builder);
        builder.Property(message => message.Name).HasMaxLength(200).IsRequired();
        builder.Property(message => message.Email).HasMaxLength(256).IsRequired();
        builder.Property(message => message.Subject).HasMaxLength(300).IsRequired();
        builder.Property(message => message.Message).HasMaxLength(6000).IsRequired();
        builder.Property(message => message.AdminResponse).HasMaxLength(6000);
        builder.Property(message => message.RespondedBy).HasMaxLength(200);
        builder.HasIndex(message => new { message.Status, message.CreatedAtUtc });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(message => message.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class ContentPageConfiguration : AuditableEntityConfiguration<ContentPage>
{
    public override void Configure(EntityTypeBuilder<ContentPage> builder)
    {
        base.Configure(builder);
        builder.Property(page => page.Slug).HasMaxLength(180).IsRequired();
        builder.Property(page => page.LanguageCode).HasMaxLength(10).IsRequired();
        builder.Property(page => page.Title).HasMaxLength(300).IsRequired();
        builder.Property(page => page.Body).HasColumnType("nvarchar(max)").IsRequired();
        builder.HasIndex(page => new { page.Slug, page.LanguageCode, page.Version }).IsUnique();
    }
}

public sealed class EmailOutboxMessageConfiguration : AuditableEntityConfiguration<EmailOutboxMessage>
{
    public override void Configure(EntityTypeBuilder<EmailOutboxMessage> builder)
    {
        base.Configure(builder);
        builder.Property(message => message.Recipient).HasMaxLength(256).IsRequired();
        builder.Property(message => message.Subject).HasMaxLength(300).IsRequired();
        builder.Property(message => message.TextBody).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(message => message.LastError).HasMaxLength(1000);
        builder.HasIndex(message => new { message.SentAtUtc, message.NextAttemptAtUtc, message.LeaseExpiresAtUtc });
    }
}

public sealed class AuditLogConfiguration : AuditableEntityConfiguration<AuditLog>
{
    public override void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        base.Configure(builder);
        builder.Property(log => log.ActorId).HasMaxLength(200);
        builder.Property(log => log.Action).HasMaxLength(150).IsRequired();
        builder.Property(log => log.EntityType).HasMaxLength(200).IsRequired();
        builder.Property(log => log.EntityId).HasMaxLength(200).IsRequired();
        builder.Property(log => log.BeforeJson).HasColumnType("nvarchar(max)");
        builder.Property(log => log.AfterJson).HasColumnType("nvarchar(max)");
        builder.Property(log => log.IpAddress).HasMaxLength(45);
        builder.Property(log => log.CorrelationId).HasMaxLength(100);
        builder.Property(log => log.RedactedChangeSummary).HasMaxLength(4000);
        builder.HasIndex(log => new { log.EntityType, log.EntityId, log.OccurredAtUtc });
        builder.HasIndex(log => new { log.ActorId, log.OccurredAtUtc });
        builder.HasIndex(log => new { log.ActorUserId, log.OccurredAtUtc });
    }
}

public sealed class AppSettingConfiguration : AuditableEntityConfiguration<AppSetting>
{
    public override void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        base.Configure(builder);
        builder.Property(setting => setting.Key).HasMaxLength(200).IsRequired();
        builder.Property(setting => setting.Value).HasMaxLength(4000).IsRequired();
        builder.Property(setting => setting.Description).HasMaxLength(1000);
        builder.Property(setting => setting.ValueType).HasMaxLength(50).IsRequired();
        builder.HasIndex(setting => setting.Key).IsUnique();
    }
}
