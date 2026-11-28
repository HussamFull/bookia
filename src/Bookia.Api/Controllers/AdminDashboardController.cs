using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Domain.Enums;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin/dashboard")]
[Produces("application/json")]
[Tags("Admin dashboard")]
public sealed class AdminDashboardController(BookiaDbContext dbContext) : ControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApiResponse<AdminDashboardSummary>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminDashboardSummary>>> GetSummary(
        CancellationToken cancellationToken)
    {
        var sales = await dbContext.Orders.AsNoTracking()
            .Where(order => order.Status != OrderStatus.Pending &&
                            order.Status != OrderStatus.Cancelled &&
                            order.Status != OrderStatus.Failed)
            .GroupBy(order => order.CurrencyCode)
            .Select(group => new AdminSalesMetric(
                group.Key,
                group.Sum(order => order.GrandTotal),
                group.Count()))
            .ToListAsync(cancellationToken);

        var orderCounts = await dbContext.Orders.AsNoTracking()
            .GroupBy(order => order.Status)
            .Select(group => new AdminOrderStatusMetric(group.Key.ToString(), group.Count()))
            .ToListAsync(cancellationToken);

        var customerRoleId = await dbContext.Roles.AsNoTracking()
            .Where(role => role.Name == "Customer")
            .Select(role => (Guid?)role.Id)
            .SingleOrDefaultAsync(cancellationToken);
        int customerCount = customerRoleId.HasValue
            ? await dbContext.UserRoles.AsNoTracking()
                .CountAsync(userRole => userRole.RoleId == customerRoleId.Value, cancellationToken)
            : 0;
        var bestSellers = await dbContext.Books.AsNoTracking()
            .Where(book => book.IsActive && book.IsPublished)
            .OrderByDescending(book => book.SalesCount)
            .ThenBy(book => book.Id)
            .Take(10)
            .Select(book => new
            {
                book.Id,
                book.Slug,
                book.SalesCount
            })
            .ToListAsync(cancellationToken);
        var bookIds = bestSellers.Select(book => book.Id).ToArray();
        var titles = await dbContext.BookTranslations.AsNoTracking()
            .Where(translation => bookIds.Contains(translation.BookId))
            .OrderBy(translation => translation.LanguageCode == "en" ? 0 : 1)
            .ThenBy(translation => translation.LanguageCode)
            .Select(translation => new { translation.BookId, translation.Title })
            .ToListAsync(cancellationToken);

        var lowStock = await dbContext.Inventories.AsNoTracking()
            .Where(inventory => inventory.QuantityOnHand - inventory.QuantityReserved <= inventory.ReorderThreshold)
            .OrderBy(inventory => inventory.QuantityOnHand - inventory.QuantityReserved)
            .Take(100)
            .Select(inventory => new AdminLowStockAlert(
                inventory.Id,
                inventory.BookVariantId,
                inventory.WarehouseId,
                inventory.QuantityOnHand,
                inventory.QuantityReserved,
                inventory.ReorderThreshold,
                inventory.RowVersion))
            .ToListAsync(cancellationToken);

        var summary = new AdminDashboardSummary(
            sales,
            orderCounts,
            customerCount,
            bestSellers.Select(book => new AdminBestSeller(
                book.Id,
                book.Slug,
                titles.FirstOrDefault(title => title.BookId == book.Id)?.Title ?? book.Slug,
                book.SalesCount)).ToArray(),
            lowStock);

        return Ok(ApiResponse<AdminDashboardSummary>.Ok(
            summary,
            traceId: HttpContext.TraceIdentifier));
    }
}

public sealed record AdminDashboardSummary(
    IReadOnlyList<AdminSalesMetric> SalesByCurrency,
    IReadOnlyList<AdminOrderStatusMetric> OrdersByStatus,
    int CustomerCount,
    IReadOnlyList<AdminBestSeller> BestSellers,
    IReadOnlyList<AdminLowStockAlert> LowStockAlerts);

public sealed record AdminSalesMetric(string CurrencyCode, decimal TotalSales, int OrderCount);

public sealed record AdminOrderStatusMetric(string Status, int Count);

public sealed record AdminBestSeller(Guid BookId, string Slug, string Title, long UnitsSold);

public sealed record AdminLowStockAlert(
    Guid InventoryId,
    Guid BookVariantId,
    Guid WarehouseId,
    int QuantityOnHand,
    int QuantityReserved,
    int ReorderThreshold,
    byte[] RowVersion);
