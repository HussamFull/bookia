using System.Data;
using System.Text.Json;
using Bookia.Application.Abstractions.Pricing;
using Bookia.Application.Abstractions.Time;
using Bookia.Application.Features.Checkout;
using Bookia.Application.Features.Shopping;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Infrastructure.Features.Checkout;

public sealed class CheckoutService(
    BookiaDbContext dbContext,
    ICartService cartService,
    IPriceConversionService priceConversionService,
    IDateTimeProvider dateTimeProvider) : ICheckoutService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CheckoutPreviewResponse> PreviewAsync(
        Guid userId,
        CheckoutRequest request,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var calculation = await CalculateAsync(
            userId,
            request,
            currencyCode,
            languageCode,
            cancellationToken);
        return calculation.Preview;
    }

    public async Task<PlaceOrderResponse> PlaceOrderAsync(
        Guid userId,
        CheckoutRequest request,
        string idempotencyKey,
        string? currencyCode,
        string languageCode,
        CancellationToken cancellationToken)
    {
        string key = ValidateIdempotencyKey(idempotencyKey);
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var existing = await dbContext.Orders
                .SingleOrDefaultAsync(
                    order => order.UserId == userId && order.IdempotencyKey == key,
                    cancellationToken);
            if (existing is not null)
            {
                var existingResponse = await GetDetailsAsync(existing, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new PlaceOrderResponse(existingResponse, WasCreated: false);
            }

            var calculation = await CalculateAsync(
                userId,
                request,
                currencyCode,
                languageCode,
                cancellationToken);
            if (calculation.Preview.Warnings.Contains("PriceChanged", StringComparer.Ordinal))
            {
                throw new DomainValidationException(
                    "cart",
                    "One or more prices changed. Review the checkout preview before placing the order.",
                    "Checkout.PriceChanged");
            }

            var order = CreateOrder(userId, key, request, calculation);
            dbContext.Orders.Add(order);
            AddOrderItems(order, calculation);
            await ReserveInventoryAsync(order, calculation.Lines, cancellationToken);
            await AddCouponRedemptionAsync(order, calculation, userId, cancellationToken);
            await ClearCartAsync(calculation.CartId, cancellationToken);
            dbContext.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                OldStatus = null,
                NewStatus = OrderStatus.Pending,
                ChangedBy = userId.ToString(),
                Reason = "Order placed.",
                ChangedAtUtc = dateTimeProvider.UtcNow
            });
            dbContext.Notifications.Add(new Notification
            {
                UserId = userId,
                Type = NotificationType.OrderUpdate,
                Title = "Order placed",
                Message = $"Your order {order.OrderNumber} has been placed.",
                ReferenceType = "Order",
                ReferenceId = order.Id
            });

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException(
                    "Checkout.InventoryConcurrencyConflict",
                    "Inventory changed while placing the order. Review availability and try again.");
            }

            var response = await GetDetailsAsync(order, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new PlaceOrderResponse(response, WasCreated: true);
        });
    }

    public async Task<OrderDetailsResponse> GetDetailsAsync(Order order, CancellationToken cancellationToken)
    {
        var items = await dbContext.OrderItems.AsNoTracking()
            .Where(item => item.OrderId == order.Id)
            .OrderBy(item => item.CreatedAtUtc)
            .Select(item => new OrderItemResponse(
                item.Id,
                item.BookVariantId,
                item.ProductTitleSnapshot,
                item.SkuSnapshot,
                item.FormatSnapshot,
                item.ProductTypeSnapshot,
                item.Quantity,
                item.UnitPrice,
                item.DiscountAmount,
                item.TaxAmount,
                item.LineTotal))
            .ToListAsync(cancellationToken);
        var payments = await dbContext.Payments.AsNoTracking()
            .Where(payment => payment.OrderId == order.Id)
            .OrderBy(payment => payment.CreatedAtUtc)
            .Select(payment => new OrderPaymentResponse(
                payment.Id,
                payment.Provider,
                payment.MethodType.ToString(),
                payment.Status.ToString(),
                payment.Amount,
                payment.CurrencyCode))
            .ToListAsync(cancellationToken);
        var history = await dbContext.OrderStatusHistories.AsNoTracking()
            .Where(item => item.OrderId == order.Id)
            .OrderBy(item => item.ChangedAtUtc)
            .Select(item => new OrderStatusHistoryResponse(
                item.OldStatus.HasValue ? item.OldStatus.Value.ToString() : null,
                item.NewStatus.ToString(),
                item.ChangedBy,
                item.Reason,
                item.ChangedAtUtc))
            .ToListAsync(cancellationToken);
        var shipments = await dbContext.Shipments.AsNoTracking()
            .Where(item => item.OrderId == order.Id)
            .OrderBy(item => item.CreatedAtUtc)
            .Select(item => new OrderShipmentResponse(
                item.Id,
                item.Carrier,
                item.TrackingNumber,
                item.TrackingUrl,
                item.Status.ToString(),
                item.ShippingMethodSnapshot,
                item.ShippedAtUtc,
                item.DeliveredAtUtc))
            .ToListAsync(cancellationToken);

        var billingAddress = JsonSerializer.Deserialize<OrderAddressResponse>(
            order.BillingAddressSnapshot,
            JsonOptions) ?? throw new InvalidOperationException("The billing address snapshot is invalid.");
        var shippingAddress = JsonSerializer.Deserialize<OrderAddressResponse>(
            order.ShippingAddressSnapshot,
            JsonOptions) ?? throw new InvalidOperationException("The shipping address snapshot is invalid.");
        string? shippingMethod = null;
        if (!string.IsNullOrWhiteSpace(order.ShippingMethodSnapshot))
        {
            var method = JsonSerializer.Deserialize<ShippingMethodSnapshot>(
                order.ShippingMethodSnapshot,
                JsonOptions);
            shippingMethod = method?.Name;
        }

        return new OrderDetailsResponse(
            order.Id,
            order.OrderNumber,
            order.Status.ToString(),
            order.CurrencyCode,
            order.ExchangeRateSnapshot,
            order.ExchangeRatesSnapshotJson,
            order.Subtotal,
            order.DiscountTotal,
            order.ShippingTotal,
            order.TaxTotal,
            order.GrandTotal,
            order.CouponCodeSnapshot,
            shippingMethod,
            order.ShippingMethodSnapshot,
            order.TaxSnapshotJson,
            billingAddress,
            shippingAddress,
            order.CustomerNote,
            items,
            payments,
            history,
            shipments,
            order.CreatedAtUtc);
    }

    private async Task<CheckoutCalculation> CalculateAsync(
        Guid userId,
        CheckoutRequest request,
        string? requestedCurrency,
        string languageCode,
        CancellationToken cancellationToken)
    {
        var cart = await cartService.GetAsync(
            userId,
            requestedCurrency,
            languageCode,
            cancellationToken);
        if (cart.Items.Count == 0)
        {
            throw new DomainValidationException("cart", "The cart is empty.", "Checkout.CartEmpty");
        }

        if (!cart.Subtotal.HasValue || !cart.DiscountAmount.HasValue ||
            cart.Warnings.Contains("PriceUnavailable", StringComparer.Ordinal) ||
            cart.Warnings.Contains("CouponPriceUnavailable", StringComparer.Ordinal))
        {
            throw new DomainValidationException(
                "cart",
                "Checkout totals cannot be calculated because a current price is unavailable.",
                "Checkout.PriceUnavailable");
        }

        if (cart.Warnings.Contains("CouponNoLongerValid", StringComparer.Ordinal))
        {
            throw new DomainValidationException(
                "coupon",
                "The applied coupon is no longer valid. Remove it or apply another coupon.",
                "Checkout.CouponInvalid");
        }

        if (cart.Items.Any(item => !item.InStock ||
                (item.AvailableQuantity.HasValue && item.AvailableQuantity.Value < item.Quantity)))
        {
            throw new BusinessRuleViolationException(
                "Checkout.InsufficientStock",
                "One or more cart items are no longer available in the requested quantity.");
        }

        var address = await ResolveAddressAsync(userId, request, cart.Items, cancellationToken);
        var variantIds = cart.Items.Select(item => item.BookVariantId).ToArray();
        var variantRows = await (
            from variant in dbContext.BookVariants.AsNoTracking()
            join book in dbContext.Books.AsNoTracking() on variant.BookId equals book.Id
            where variantIds.Contains(variant.Id) && variant.IsActive && book.IsActive && book.IsPublished
            select new CheckoutVariant(
                variant.Id,
                variant.Sku,
                variant.Format,
                variant.ProductType,
                book.WeightGrams)).ToListAsync(cancellationToken);
        if (variantRows.Count != variantIds.Length)
        {
            throw new BusinessRuleViolationException(
                "Checkout.ProductUnavailable",
                "One or more cart products are no longer available for purchase.");
        }

        var variants = variantRows.ToDictionary(item => item.Id);
        var activeTaxRules = await dbContext.TaxRules.AsNoTracking()
            .Where(rule => rule.CountryId == address.Shipping.CountryId &&
                rule.IsActive &&
                (!rule.RegionId.HasValue || rule.RegionId == address.Shipping.RegionId))
            .ToListAsync(cancellationToken);
        bool anyApplicableTaxRule = false;
        int decimalDigits = await GetCurrencyDecimalDigitsAsync(cart.CurrencyCode, cancellationToken);
        decimal subtotal = cart.Subtotal.Value;
        decimal discount = cart.DiscountAmount.Value;
        decimal undistributedDiscount = discount;
        decimal distributedSubtotal = 0m;
        decimal taxTotal = 0m;
        decimal exclusiveTaxTotal = 0m;
        var calculatedLines = new List<CalculatedOrderLine>(cart.Items.Count);
        var taxLineSnapshots = new List<TaxLineSnapshot>(cart.Items.Count);
        var warnings = new HashSet<string>(cart.Warnings, StringComparer.Ordinal);

        for (int index = 0; index < cart.Items.Count; index++)
        {
            var cartItem = cart.Items[index];
            var variant = variants[cartItem.BookVariantId];
            decimal lineSubtotal = cartItem.LineTotal
                ?? throw new DomainValidationException("cart", "A cart item price is unavailable.", "Checkout.PriceUnavailable");
            decimal lineDiscount;
            if (index == cart.Items.Count - 1)
            {
                lineDiscount = undistributedDiscount;
            }
            else
            {
                lineDiscount = subtotal == 0m
                    ? 0m
                    : decimal.Round(discount * lineSubtotal / subtotal, decimalDigits, MidpointRounding.AwayFromZero);
                lineDiscount = Math.Min(lineDiscount, undistributedDiscount);
            }

            distributedSubtotal += lineSubtotal;
            undistributedDiscount -= lineDiscount;
            var rule = activeTaxRules
                .Where(item => !item.ProductType.HasValue || item.ProductType == variant.ProductType)
                .OrderByDescending(item => item.RegionId.HasValue)
                .ThenByDescending(item => item.ProductType.HasValue)
                .FirstOrDefault();
            if (rule is null)
            {
                warnings.Add("TaxNotConfigured");
            }
            else
            {
                anyApplicableTaxRule = true;
                ValidateTaxRule(rule);
            }

            var tax = CheckoutTaxCalculator.Calculate(
                lineSubtotal - lineDiscount,
                cartItem.Quantity,
                rule,
                decimalDigits);
            taxLineSnapshots.Add(new TaxLineSnapshot(
                cartItem.BookVariantId,
                variant.ProductType.ToString(),
                rule?.Id,
                rule?.CalculationType.ToString(),
                rule?.Value,
                rule?.IsInclusive ?? false,
                tax.Amount));
            taxTotal += tax.Amount;
            if (!tax.IsIncludedInPrice)
            {
                exclusiveTaxTotal += tax.Amount;
            }

            calculatedLines.Add(new CalculatedOrderLine(
                cartItem,
                variant,
                lineSubtotal,
                lineDiscount,
                tax.Amount,
                lineSubtotal - lineDiscount + (tax.IsIncludedInPrice ? 0m : tax.Amount)));
        }

        if (distributedSubtotal != subtotal)
        {
            throw new InvalidOperationException("Cart line totals do not match the cart subtotal.");
        }

        if (!anyApplicableTaxRule)
        {
            warnings.Add("TaxNotConfigured");
        }

        var rateSnapshots = await GetPriceExchangeRatesAsync(
            variantIds,
            cart.CurrencyCode,
            cancellationToken);
        if (cart.CouponCode is not null)
        {
            var couponCurrency = await dbContext.Carts.AsNoTracking()
                .Where(item => item.Id == cart.CartId)
                .Join(dbContext.Coupons.AsNoTracking(),
                    item => item.CouponId,
                    coupon => (Guid?)coupon.Id,
                    (_, coupon) => coupon.CurrencyCode)
                .SingleOrDefaultAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(couponCurrency) &&
                !string.Equals(couponCurrency, cart.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            {
                await CaptureExchangeRateAsync(
                    couponCurrency,
                    cart.CurrencyCode,
                    rateSnapshots,
                    cancellationToken);
            }
        }

        var shipping = await CalculateShippingAsync(
            request,
            address.Shipping,
            address.RegionCode,
            calculatedLines,
            subtotal - discount,
            cart.CurrencyCode,
            decimalDigits,
            rateSnapshots,
            cancellationToken);
        var grandTotal = decimal.Round(
            subtotal - discount + shipping.Fee + exclusiveTaxTotal,
            decimalDigits,
            MidpointRounding.AwayFromZero);

        var billingAddress = await BuildBillingAddressAsync(
            userId,
            address.Shipping,
            cancellationToken);
        var preview = new CheckoutPreviewResponse(
            cart.CartId,
            cart.CurrencyCode,
            subtotal,
            discount,
            shipping.Fee,
            decimal.Round(taxTotal, decimalDigits, MidpointRounding.AwayFromZero),
            grandTotal,
            cart.CouponCode,
            shipping.Method?.Name,
            warnings.OrderBy(item => item, StringComparer.Ordinal).ToArray());
        return new CheckoutCalculation(
            cart.CartId,
            cart.CurrencyCode,
            cart.CouponCode,
            cart.CouponCode is null ? null : await GetCartCouponIdAsync(cart.CartId, cancellationToken),
            subtotal,
            discount,
            shipping.Fee,
            decimal.Round(taxTotal, decimalDigits, MidpointRounding.AwayFromZero),
            grandTotal,
            shipping.MethodSnapshot,
            address.Shipping,
            billingAddress,
            calculatedLines,
            rateSnapshots,
            JsonSerializer.Serialize(
                new TaxSnapshot(cart.CurrencyCode, dateTimeProvider.UtcNow, taxLineSnapshots),
                JsonOptions),
            preview);
    }

    private async Task<ResolvedAddress> ResolveAddressAsync(
        Guid userId,
        CheckoutRequest request,
        IReadOnlyList<CartLineResponse> cartItems,
        CancellationToken cancellationToken)
    {
        bool hasPhysicalItems = await dbContext.CartItems.AsNoTracking()
            .Where(item => cartItems.Select(line => line.ItemId).Contains(item.Id))
            .Join(dbContext.BookVariants.AsNoTracking(),
                item => item.BookVariantId,
                variant => variant.Id,
                (item, variant) => variant.ProductType)
            .AnyAsync(type => type != ProductType.Digital, cancellationToken);
        var user = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new
            {
                item.CountryId,
                item.FullName,
                item.PhoneNumber,
                item.Email,
                item.City,
                item.AddressLine
            })
            .SingleAsync(cancellationToken);

        UserAddress? savedAddress = null;
        if (request.AddressId.HasValue)
        {
            savedAddress = await dbContext.UserAddresses.AsNoTracking()
                .SingleOrDefaultAsync(
                    address => address.Id == request.AddressId.Value && address.UserId == userId,
                    cancellationToken)
                ?? throw new NotFoundException("Address", request.AddressId.Value);
            if ((request.CountryId.HasValue && request.CountryId != savedAddress.CountryId) ||
                (request.RegionId.HasValue && request.RegionId != savedAddress.RegionId))
            {
                throw new DomainValidationException(
                    "addressId",
                    "The submitted country or region does not match the saved address.",
                    "Checkout.AddressLocationMismatch");
            }
        }

        Guid? countryId = savedAddress?.CountryId ?? request.CountryId ?? user.CountryId;
        if (!countryId.HasValue)
        {
            throw new DomainValidationException(
                "countryId",
                "Select a country or a saved address before checkout.",
                "Checkout.CountryRequired");
        }

        var country = await dbContext.Countries.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == countryId.Value && item.IsEnabled, cancellationToken)
            ?? throw new DomainValidationException(
                "countryId",
                "The selected country is not available.",
                "Checkout.CountryUnavailable");
        Guid? regionId = savedAddress?.RegionId ?? request.RegionId;
        Region? region = null;
        if (regionId.HasValue)
        {
            region = await dbContext.Regions.AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.Id == regionId.Value && item.CountryId == country.Id && item.IsEnabled,
                    cancellationToken)
                ?? throw new DomainValidationException(
                    "regionId",
                    "The selected region is not available for this country.",
                    "Checkout.RegionUnavailable");
        }

        string recipient = savedAddress?.RecipientName ?? request.RecipientName ?? user.FullName;
        string? phone = savedAddress?.Phone ?? request.Phone ?? user.PhoneNumber;
        string? city = savedAddress?.City ?? request.City ?? user.City;
        string? line1 = savedAddress?.AddressLine1 ?? request.AddressLine1 ?? user.AddressLine;
        string? line2 = savedAddress?.AddressLine2 ?? request.AddressLine2;
        string? deliveryInstructions = savedAddress?.DeliveryInstructions ?? request.DeliveryInstructions;
        string? postalCode = savedAddress?.PostalCode ?? request.PostalCode;
        if (hasPhysicalItems &&
            (string.IsNullOrWhiteSpace(recipient) ||
             string.IsNullOrWhiteSpace(phone) ||
             string.IsNullOrWhiteSpace(city) ||
             string.IsNullOrWhiteSpace(line1)))
        {
            throw new DomainValidationException(
                "address",
                "Recipient, phone, city, and street address are required for physical items.",
                "Checkout.ShippingAddressRequired");
        }

        return new ResolvedAddress(
            new OrderAddressResponse(
                recipient,
                phone,
                country.Id,
                country.IsoAlpha2Code,
                country.Name,
                region?.Id,
                region?.Name,
                city,
                postalCode,
                line1,
                line2,
                deliveryInstructions,
                user.Email),
            region?.Code);
    }

    private async Task<OrderAddressResponse> BuildBillingAddressAsync(
        Guid userId,
        OrderAddressResponse shippingAddress,
        CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new
            {
                item.FullName,
                item.PhoneNumber,
                item.Email,
                item.CountryId,
                item.City,
                item.AddressLine
            })
            .SingleAsync(cancellationToken);
        var countryId = user.CountryId ?? shippingAddress.CountryId;
        var country = await dbContext.Countries.AsNoTracking()
            .Where(item => item.Id == countryId)
            .Select(item => new { item.Id, item.IsoAlpha2Code, item.Name })
            .SingleAsync(cancellationToken);
        return new OrderAddressResponse(
            user.FullName,
            user.PhoneNumber,
            country.Id,
            country.IsoAlpha2Code,
            country.Name,
            null,
            null,
            user.City,
            null,
            user.AddressLine,
            null,
            null,
            user.Email);
    }

    private async Task<ShippingCalculation> CalculateShippingAsync(
        CheckoutRequest request,
        OrderAddressResponse address,
        string? regionCode,
        IReadOnlyList<CalculatedOrderLine> lines,
        decimal discountedSubtotal,
        string currencyCode,
        int decimalDigits,
        Dictionary<string, decimal> rateSnapshots,
        CancellationToken cancellationToken)
    {
        var physicalLines = lines
            .Where(line => line.Variant.ProductType != ProductType.Digital)
            .ToArray();
        if (physicalLines.Length == 0)
        {
            return new ShippingCalculation(0m, null, null);
        }

        if (!request.ShippingMethodId.HasValue)
        {
            throw new DomainValidationException(
                "shippingMethodId",
                "Select a shipping method for physical items.",
                "Checkout.ShippingMethodRequired");
        }

        var method = await dbContext.ShippingMethods.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.Id == request.ShippingMethodId.Value && item.IsActive,
                cancellationToken)
            ?? throw new DomainValidationException(
                "shippingMethodId",
                "The selected shipping method is not available.",
                "Checkout.ShippingMethodUnavailable");
        var zones = await dbContext.ShippingZones.AsNoTracking()
            .Where(item => item.IsActive)
            .ToListAsync(cancellationToken);
        var zone = zones
            .Select(item => new
            {
                Zone = item,
                Countries = JsonSerializer.Deserialize<string[]>(item.CountryCodesJson, JsonOptions) ?? [],
                Regions = string.IsNullOrWhiteSpace(item.RegionCodesJson)
                    ? null
                    : JsonSerializer.Deserialize<string[]>(item.RegionCodesJson, JsonOptions)
            })
            .Where(item =>
                item.Countries.Contains(address.CountryCode, StringComparer.OrdinalIgnoreCase) &&
                (item.Regions is null || item.Regions.Length == 0 ||
                 (regionCode is not null &&
                  item.Regions.Contains(regionCode, StringComparer.OrdinalIgnoreCase))))
            .OrderByDescending(item => item.Regions is { Length: > 0 })
            .ThenBy(item => item.Zone.Name, StringComparer.Ordinal)
            .Select(item => item.Zone)
            .FirstOrDefault();
        if (zone is null)
        {
            throw new DomainValidationException(
                "shippingAddress",
                "No shipping zone is configured for the selected destination.",
                "Checkout.ShippingZoneUnavailable");
        }

        var rates = await dbContext.ShippingRates.AsNoTracking()
            .Where(item => item.ShippingZoneId == zone.Id && item.ShippingMethodId == method.Id)
            .OrderBy(item => item.CurrencyCode)
            .ToListAsync(cancellationToken);
        var rate = rates.FirstOrDefault(item => item.CurrencyCode == currencyCode);
        if (rate is null)
        {
            foreach (var candidate in rates)
            {
                bool canConvert = string.Equals(
                    candidate.CurrencyCode,
                    currencyCode,
                    StringComparison.OrdinalIgnoreCase) ||
                    await dbContext.ExchangeRates.AsNoTracking().AnyAsync(item =>
                        item.BaseCurrencyCode == candidate.CurrencyCode &&
                        item.QuoteCurrencyCode == currencyCode &&
                        item.IsActive &&
                        item.EffectiveAtUtc <= dateTimeProvider.UtcNow,
                        cancellationToken);
                if (canConvert)
                {
                    rate = candidate;
                    break;
                }
            }
        }

        if (rate is null)
        {
            throw new DomainValidationException(
                "shippingMethodId",
                "No shipping rate is configured for the selected method and destination.",
                "Checkout.ShippingRateUnavailable");
        }

        decimal baseRate = await ConvertAmountAsync(
            rate.BaseRate,
            rate.CurrencyCode,
            currencyCode,
            rateSnapshots,
            cancellationToken);
        decimal perKilogramRate = rate.PerKilogramRate.HasValue
            ? await ConvertAmountAsync(
                rate.PerKilogramRate.Value,
                rate.CurrencyCode,
                currencyCode,
                rateSnapshots,
                cancellationToken)
            : 0m;
        if (rate.FreeShippingMinimumOrder.HasValue)
        {
            decimal minimum = await ConvertAmountAsync(
                rate.FreeShippingMinimumOrder.Value,
                rate.CurrencyCode,
                currencyCode,
                rateSnapshots,
                cancellationToken);
            if (discountedSubtotal >= minimum)
            {
                return new ShippingCalculation(
                    0m,
                    method,
                    CreateShippingSnapshot(method, zone, rate, 0m));
            }
        }

        decimal kilograms = physicalLines.Sum(line =>
            (line.Variant.WeightGrams ?? 0m) * line.CartItem.Quantity / 1000m);
        decimal shippingFee = decimal.Round(
            baseRate + perKilogramRate * kilograms,
            decimalDigits,
            MidpointRounding.AwayFromZero);
        return new ShippingCalculation(
            shippingFee,
            method,
            CreateShippingSnapshot(method, zone, rate, shippingFee));
    }

    private static ShippingMethodSnapshot CreateShippingSnapshot(
        ShippingMethod method,
        ShippingZone zone,
        ShippingRate rate,
        decimal calculatedFee) =>
        new(
            method.Id,
            method.Code,
            method.Name,
            zone.Name,
            rate.CurrencyCode,
            rate.BaseRate,
            rate.PerKilogramRate,
            rate.FreeShippingMinimumOrder,
            calculatedFee);

    private async Task<decimal> ConvertAmountAsync(
        decimal amount,
        string sourceCurrency,
        string targetCurrency,
        Dictionary<string, decimal> rateSnapshots,
        CancellationToken cancellationToken)
    {
        var converted = await priceConversionService.ConvertAsync(
            amount,
            sourceCurrency,
            targetCurrency,
            cancellationToken);
        if (!converted.HasValue)
        {
            throw new DomainValidationException(
                "currencyCode",
                $"An active exchange rate from {sourceCurrency} to {targetCurrency} is not available.",
                "Checkout.ExchangeRateUnavailable");
        }

        if (!string.Equals(sourceCurrency, targetCurrency, StringComparison.OrdinalIgnoreCase))
        {
            await CaptureExchangeRateAsync(
                sourceCurrency,
                targetCurrency,
                rateSnapshots,
                cancellationToken);
        }

        return converted.Value;
    }

    private async Task CaptureExchangeRateAsync(
        string sourceCurrency,
        string targetCurrency,
        Dictionary<string, decimal> rateSnapshots,
        CancellationToken cancellationToken)
    {
        decimal? rate = await dbContext.ExchangeRates.AsNoTracking()
            .Where(item => item.BaseCurrencyCode == sourceCurrency &&
                item.QuoteCurrencyCode == targetCurrency &&
                item.IsActive &&
                item.EffectiveAtUtc <= dateTimeProvider.UtcNow)
            .OrderByDescending(item => item.EffectiveAtUtc)
            .Select(item => (decimal?)item.Rate)
            .FirstOrDefaultAsync(cancellationToken);
        if (rate.HasValue)
        {
            rateSnapshots[sourceCurrency] = rate.Value;
        }
    }

    private async Task<Dictionary<string, decimal>> GetPriceExchangeRatesAsync(
        IReadOnlyCollection<Guid> variantIds,
        string currencyCode,
        CancellationToken cancellationToken)
    {
        var priceRows = await dbContext.BookVariantPrices.AsNoTracking()
            .Where(item => variantIds.Contains(item.BookVariantId))
            .OrderBy(item => item.CurrencyCode)
            .ToListAsync(cancellationToken);
        var rates = await dbContext.ExchangeRates.AsNoTracking()
            .Where(item => item.QuoteCurrencyCode == currencyCode &&
                item.IsActive &&
                item.EffectiveAtUtc <= dateTimeProvider.UtcNow)
            .OrderByDescending(item => item.EffectiveAtUtc)
            .ToListAsync(cancellationToken);
        var rateBySource = rates.GroupBy(item => item.BaseCurrencyCode)
            .ToDictionary(group => group.Key, group => group.First().Rate, StringComparer.Ordinal);
        var used = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var group in priceRows.GroupBy(item => item.BookVariantId))
        {
            if (group.Any(item => item.CurrencyCode == currencyCode))
            {
                continue;
            }

            var source = group.FirstOrDefault(item => rateBySource.ContainsKey(item.CurrencyCode));
            if (source is not null)
            {
                used[source.CurrencyCode] = rateBySource[source.CurrencyCode];
            }
        }

        return used;
    }

    private async Task<int> GetCurrencyDecimalDigitsAsync(
        string currencyCode,
        CancellationToken cancellationToken) =>
        await dbContext.Currencies.AsNoTracking()
            .Where(item => item.Code == currencyCode && item.IsEnabled)
            .Select(item => (int?)item.DecimalDigits)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new DomainValidationException(
            "currencyCode",
            $"Currency '{currencyCode}' is not available.",
            "Localization.CurrencyUnavailable");

    private async Task<Guid?> GetCartCouponIdAsync(Guid cartId, CancellationToken cancellationToken) =>
        await dbContext.Carts.AsNoTracking()
            .Where(cart => cart.Id == cartId)
            .Select(cart => cart.CouponId)
            .SingleAsync(cancellationToken);

    private async Task ReserveInventoryAsync(
        Order order,
        IReadOnlyList<CalculatedOrderLine> lines,
        CancellationToken cancellationToken)
    {
        var physicalLines = lines.Where(line => line.Variant.ProductType != ProductType.Digital).ToArray();
        var variantIds = physicalLines.Select(line => line.Variant.Id).Distinct().ToArray();
        var inventoryRows = await dbContext.Inventories
            .Where(inventory => variantIds.Contains(inventory.BookVariantId) &&
                dbContext.Warehouses.Any(warehouse =>
                    warehouse.Id == inventory.WarehouseId && warehouse.IsActive))
            .OrderBy(inventory => inventory.WarehouseId)
            .ToListAsync(cancellationToken);

        foreach (var line in physicalLines)
        {
            int remaining = line.CartItem.Quantity;
            var candidates = inventoryRows
                .Where(item => item.BookVariantId == line.Variant.Id)
                .OrderBy(item => item.WarehouseId);
            foreach (var inventory in candidates)
            {
                int available = inventory.QuantityOnHand - inventory.QuantityReserved;
                int reserve = Math.Min(Math.Max(available, 0), remaining);
                if (reserve == 0)
                {
                    continue;
                }

                inventory.QuantityReserved += reserve;
                remaining -= reserve;
                dbContext.InventoryTransactions.Add(new InventoryTransaction
                {
                    BookVariantId = line.Variant.Id,
                    WarehouseId = inventory.WarehouseId,
                    Type = InventoryTransactionType.Reservation,
                    QuantityDelta = -reserve,
                    ReferenceType = "Order",
                    ReferenceId = order.Id,
                    Note = $"Reservation for {order.OrderNumber}.",
                    ActorId = order.UserId.ToString(),
                    OccurredAtUtc = dateTimeProvider.UtcNow
                });
            }

            if (remaining > 0)
            {
                throw new BusinessRuleViolationException(
                    "Checkout.InsufficientStock",
                    $"Insufficient stock remains for '{line.CartItem.Title}'.");
            }
        }
    }

    private async Task AddCouponRedemptionAsync(
        Order order,
        CheckoutCalculation calculation,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!calculation.CouponId.HasValue || calculation.Discount == 0m)
        {
            return;
        }

        var coupon = await dbContext.Coupons.SingleOrDefaultAsync(
            item => item.Id == calculation.CouponId.Value && item.IsActive,
            cancellationToken)
            ?? throw new DomainValidationException(
                "coupon",
                "The applied coupon is no longer active.",
                "Checkout.CouponInvalid");
        var now = dateTimeProvider.UtcNow;
        if (coupon.StartsAtUtc > now || coupon.EndsAtUtc < now ||
            (coupon.TotalUsageLimit.HasValue && coupon.UsageCount >= coupon.TotalUsageLimit.Value))
        {
            throw new DomainValidationException(
                "coupon",
                "The applied coupon is no longer valid.",
                "Checkout.CouponInvalid");
        }

        if (coupon.PerUserUsageLimit.HasValue &&
            await dbContext.CouponRedemptions.CountAsync(
                item => item.CouponId == coupon.Id && item.UserId == userId,
                cancellationToken) >= coupon.PerUserUsageLimit.Value)
        {
            throw new DomainValidationException(
                "coupon",
                "The coupon usage limit for this customer has been reached.",
                "Checkout.CouponUsageLimitReached");
        }

        coupon.UsageCount++;
        dbContext.CouponRedemptions.Add(new CouponRedemption
        {
            CouponId = coupon.Id,
            UserId = userId,
            OrderId = order.Id,
            DiscountAmount = calculation.Discount,
            RedeemedAtUtc = now
        });
    }

    private async Task ClearCartAsync(Guid cartId, CancellationToken cancellationToken)
    {
        var cart = await dbContext.Carts.SingleAsync(item => item.Id == cartId, cancellationToken);
        var items = await dbContext.CartItems.Where(item => item.CartId == cartId).ToListAsync(cancellationToken);
        dbContext.CartItems.RemoveRange(items);
        cart.CouponId = null;
    }

    private Order CreateOrder(
        Guid userId,
        string idempotencyKey,
        CheckoutRequest request,
        CheckoutCalculation calculation)
    {
        var order = new Order
        {
            OrderNumber = $"BK-{Guid.NewGuid():N}",
            IdempotencyKey = idempotencyKey,
            UserId = userId,
            Status = OrderStatus.Pending,
            CurrencyCode = calculation.CurrencyCode,
            ExchangeRatesSnapshotJson = calculation.ExchangeRates.Count == 0
                ? null
                : JsonSerializer.Serialize(calculation.ExchangeRates, JsonOptions),
            ExchangeRateSnapshot = calculation.ExchangeRates.Count == 1
                ? calculation.ExchangeRates.Values.Single()
                : null,
            Subtotal = calculation.Subtotal,
            DiscountTotal = calculation.Discount,
            ShippingTotal = calculation.ShippingFee,
            TaxTotal = calculation.TaxAmount,
            GrandTotal = calculation.GrandTotal,
            BillingAddressSnapshot = JsonSerializer.Serialize(calculation.BillingAddress, JsonOptions),
            ShippingAddressSnapshot = JsonSerializer.Serialize(calculation.ShippingAddress, JsonOptions),
            TaxSnapshotJson = calculation.TaxSnapshotJson,
            ShippingMethodSnapshot = calculation.ShippingMethodSnapshot is null
                ? null
                : JsonSerializer.Serialize(calculation.ShippingMethodSnapshot, JsonOptions),
            CouponCodeSnapshot = calculation.CouponCode,
            CustomerNote = request.CustomerNote?.Trim()
        };
        return order;
    }

    private void AddOrderItems(Order order, CheckoutCalculation calculation)
    {
        foreach (var line in calculation.Lines)
        {
            dbContext.OrderItems.Add(new OrderItem
            {
                OrderId = order.Id,
                BookVariantId = line.Variant.Id,
                ProductTitleSnapshot = line.CartItem.Title,
                SkuSnapshot = line.Variant.Sku,
                FormatSnapshot = line.Variant.Format.ToString(),
                ProductTypeSnapshot = line.Variant.ProductType.ToString(),
                Quantity = line.CartItem.Quantity,
                UnitPrice = line.CartItem.UnitPrice!.Value,
                DiscountAmount = line.Discount,
                TaxAmount = line.Tax,
                LineTotal = line.LineTotal
            });
        }
    }

    private static string ValidateIdempotencyKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length is < 8 or > 128 ||
            value.Any(char.IsControl))
        {
            throw new DomainValidationException(
                "Idempotency-Key",
                "Provide an Idempotency-Key header between 8 and 128 printable characters.",
                "Checkout.IdempotencyKeyInvalid");
        }

        return value.Trim();
    }

    private static void ValidateTaxRule(TaxRule rule)
    {
        if (!Enum.IsDefined(rule.CalculationType) ||
            rule.Value < 0m ||
            (rule.CalculationType == TaxCalculationType.Percentage &&
             (rule.Value > 100m || (rule.IsInclusive && rule.Value == 100m))))
        {
            throw new BusinessRuleViolationException(
                "Checkout.TaxRuleInvalid",
                "An active tax rule has an invalid calculation value.");
        }
    }

    private sealed record CheckoutVariant(
        Guid Id,
        string Sku,
        BookFormat Format,
        ProductType ProductType,
        decimal? WeightGrams);

    private sealed record ResolvedAddress(OrderAddressResponse Shipping, string? RegionCode);

    private sealed record ShippingMethodSnapshot(
        Guid Id,
        string Code,
        string Name,
        string ZoneName,
        string RateCurrencyCode,
        decimal BaseRate,
        decimal? PerKilogramRate,
        decimal? FreeShippingMinimumOrder,
        decimal CalculatedFee);

    private sealed record TaxLineSnapshot(
        Guid BookVariantId,
        string ProductType,
        Guid? TaxRuleId,
        string? CalculationType,
        decimal? RuleValue,
        bool IsInclusive,
        decimal TaxAmount);

    private sealed record TaxSnapshot(
        string CurrencyCode,
        DateTimeOffset CalculatedAtUtc,
        IReadOnlyList<TaxLineSnapshot> Lines);

    private sealed record ShippingCalculation(
        decimal Fee,
        ShippingMethod? Method,
        ShippingMethodSnapshot? MethodSnapshot);

    private sealed record CalculatedOrderLine(
        CartLineResponse CartItem,
        CheckoutVariant Variant,
        decimal Subtotal,
        decimal Discount,
        decimal Tax,
        decimal LineTotal);

    private sealed record CheckoutCalculation(
        Guid CartId,
        string CurrencyCode,
        string? CouponCode,
        Guid? CouponId,
        decimal Subtotal,
        decimal Discount,
        decimal ShippingFee,
        decimal TaxAmount,
        decimal GrandTotal,
        ShippingMethodSnapshot? ShippingMethodSnapshot,
        OrderAddressResponse ShippingAddress,
        OrderAddressResponse BillingAddress,
        IReadOnlyList<CalculatedOrderLine> Lines,
        Dictionary<string, decimal> ExchangeRates,
        string TaxSnapshotJson,
        CheckoutPreviewResponse Preview);
}
