using System.ComponentModel.DataAnnotations;
using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Domain.Entities;
using Bookia.Domain.Enums;
using Bookia.Domain.Exceptions;
using Bookia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin")]
[Produces("application/json")]
[Tags("Admin orders")]
public sealed class AdminOrdersController : AdminAuditControllerBase
{
    private readonly BookiaDbContext _dbContext;

    public AdminOrdersController(BookiaDbContext dbContext) : base(dbContext) =>
        _dbContext = dbContext;

    [HttpGet("orders")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<AdminOrderResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminOrderResponse>>>> GetOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        var orders = _dbContext.Orders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<OrderStatus>(status, true, out var parsedStatus) ||
                !Enum.IsDefined(parsedStatus))
            {
                throw new DomainValidationException("status", "The order status is invalid.", "Orders.StatusInvalid");
            }

            orders = orders.Where(order => order.Status == parsedStatus);
        }

        int total = await orders.CountAsync(cancellationToken);
        var rows = await orders.OrderByDescending(order => order.CreatedAtUtc)
            .ThenByDescending(order => order.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(order => new AdminOrderResponse(
                order.Id,
                order.OrderNumber,
                order.UserId,
                order.Status.ToString(),
                order.CurrencyCode,
                order.GrandTotal,
                order.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return Ok(ApiResponse<PagedResult<AdminOrderResponse>>.Ok(
            PagedResult<AdminOrderResponse>.Create(rows, page, pageSize, total),
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPut("orders/{id:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<AdminOrderResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminOrderResponse>>> UpdateOrderStatus(
        Guid id,
        AdminUpdateOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<OrderStatus>(request.Status, true, out var newStatus) ||
            !Enum.IsDefined(newStatus) ||
            string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length > 1000)
        {
            throw new DomainValidationException(
                "status",
                "A valid status and a reason of at most 1000 characters are required.",
                "Orders.StatusInvalid");
        }

        var order = await _dbContext.Orders.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Order", id);
        if (!CanTransition(order.Status, newStatus))
        {
            throw new ConflictException(
                "Orders.InvalidTransition",
                $"Order status cannot change from '{order.Status}' to '{newStatus}'.");
        }

        Guid actorId = GetActorUserId();
        var before = new { Status = order.Status.ToString() };
        order.Status = newStatus;
        _dbContext.OrderStatusHistories.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            OldStatus = Enum.Parse<OrderStatus>(before.Status),
            NewStatus = newStatus,
            ChangedBy = actorId.ToString(),
            Reason = request.Reason.Trim(),
            ChangedAtUtc = DateTimeOffset.UtcNow
        });
        _dbContext.Notifications.Add(new Notification
        {
            UserId = order.UserId,
            Type = NotificationType.OrderUpdate,
            Title = "Order status updated",
            Message = $"Your order {order.OrderNumber} is now {newStatus}.",
            ReferenceType = "Order",
            ReferenceId = order.Id
        });
        AddAudit(actorId, "Order.StatusChanged", nameof(Order), order.Id.ToString(), before, new { Status = newStatus.ToString(), request.Reason });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ApiResponse<AdminOrderResponse>.Ok(
            new AdminOrderResponse(
                order.Id,
                order.OrderNumber,
                order.UserId,
                order.Status.ToString(),
                order.CurrencyCode,
                order.GrandTotal,
                order.CreatedAtUtc),
            "Order status updated.",
            HttpContext.TraceIdentifier));
    }

    [HttpPost("orders/{id:guid}/shipments")]
    [ProducesResponseType(typeof(ApiResponse<AdminShipmentResponse>), StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<AdminShipmentResponse>>> CreateShipment(
        Guid id,
        AdminCreateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.TrackingNumber) ||
            request.TrackingNumber.Length > 200 ||
            request.Carrier?.Length > 120 ||
            request.TrackingUrl?.Length > 1000)
        {
            throw new DomainValidationException(
                "trackingNumber",
                "A tracking number is required and tracking details must be within the supported lengths.",
                "Shipments.RequestInvalid");
        }

        var order = await _dbContext.Orders.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new NotFoundException("Order", id);
        if (order.Status is not (OrderStatus.Confirmed or OrderStatus.Processing))
        {
            throw new ConflictException("Shipments.OrderNotShippable", "This order cannot be shipped in its current state.");
        }

        if (await _dbContext.Shipments.AnyAsync(item => item.OrderId == order.Id, cancellationToken))
        {
            throw new ConflictException("Shipments.AlreadyCreated", "A shipment already exists for this order.");
        }

        Guid actorId = GetActorUserId();
        var shipment = new Shipment
        {
            OrderId = order.Id,
            Carrier = request.Carrier?.Trim(),
            TrackingNumber = request.TrackingNumber.Trim(),
            TrackingUrl = request.TrackingUrl?.Trim(),
            Status = ShipmentStatus.Shipped,
            ShippedAtUtc = DateTimeOffset.UtcNow,
            ShippingMethodSnapshot = order.ShippingMethodSnapshot ?? "Admin shipment"
        };
        var before = new { Status = order.Status.ToString() };
        order.Status = OrderStatus.Shipped;
        _dbContext.Shipments.Add(shipment);
        _dbContext.OrderStatusHistories.Add(new OrderStatusHistory
        {
            OrderId = order.Id,
            OldStatus = Enum.Parse<OrderStatus>(before.Status),
            NewStatus = OrderStatus.Shipped,
            ChangedBy = actorId.ToString(),
            Reason = "Shipment created.",
            ChangedAtUtc = DateTimeOffset.UtcNow
        });
        _dbContext.Notifications.Add(new Notification
        {
            UserId = order.UserId,
            Type = NotificationType.ShipmentUpdate,
            Title = "Your order has shipped",
            Message = $"Your order {order.OrderNumber} has shipped.",
            ReferenceType = "Shipment",
            ReferenceId = shipment.Id
        });
        AddAudit(actorId, "Shipment.Created", nameof(Shipment), shipment.Id.ToString(), null, new
        {
            shipment.OrderId,
            shipment.Carrier,
            shipment.TrackingNumber,
            Status = shipment.Status.ToString()
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AdminShipmentResponse>.Ok(
                ToShipmentResponse(shipment),
                "Shipment created.",
                HttpContext.TraceIdentifier));
    }

    [HttpPut("shipments/{shipmentId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<AdminShipmentResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<AdminShipmentResponse>>> UpdateShipment(
        Guid shipmentId,
        AdminUpdateShipmentRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ShipmentStatus>(request.Status, true, out var status) ||
            !Enum.IsDefined(status) ||
            request.TrackingNumber?.Length > 200 ||
            request.TrackingUrl?.Length > 1000)
        {
            throw new DomainValidationException("status", "A valid shipment status and tracking details are required.", "Shipments.RequestInvalid");
        }

        var shipment = await _dbContext.Shipments.SingleOrDefaultAsync(
            item => item.Id == shipmentId,
            cancellationToken) ?? throw new NotFoundException("Shipment", shipmentId);
        Guid actorId = GetActorUserId();
        var before = new
        {
            Status = shipment.Status.ToString(),
            shipment.TrackingNumber,
            shipment.TrackingUrl
        };
        if (!CanTransition(shipment.Status, status))
        {
            throw new ConflictException(
                "Shipments.InvalidTransition",
                $"Shipment status cannot change from '{shipment.Status}' to '{status}'.");
        }

        shipment.Status = status;
        if (request.TrackingNumber is not null)
        {
            shipment.TrackingNumber = request.TrackingNumber.Trim();
        }

        if (request.TrackingUrl is not null)
        {
            shipment.TrackingUrl = request.TrackingUrl.Trim();
        }

        if (status == ShipmentStatus.Delivered)
        {
            shipment.DeliveredAtUtc ??= DateTimeOffset.UtcNow;
        }

        if (status is ShipmentStatus.Shipped or ShipmentStatus.InTransit or ShipmentStatus.OutForDelivery)
        {
            shipment.ShippedAtUtc ??= DateTimeOffset.UtcNow;
        }

        var order = await _dbContext.Orders.SingleAsync(item => item.Id == shipment.OrderId, cancellationToken);
        if (status == ShipmentStatus.Delivered)
        {
            OrderStatus previousOrderStatus = order.Status;
            if (previousOrderStatus != OrderStatus.Shipped)
            {
                throw new ConflictException("Shipments.OrderNotShipped", "Only shipped orders can be marked delivered.");
            }

            order.Status = OrderStatus.Delivered;
            _dbContext.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.Id,
                OldStatus = previousOrderStatus,
                NewStatus = OrderStatus.Delivered,
                ChangedBy = actorId.ToString(),
                Reason = "Shipment marked delivered.",
                ChangedAtUtc = DateTimeOffset.UtcNow
            });
        }

        _dbContext.Notifications.Add(new Notification
        {
            UserId = order.UserId,
            Type = NotificationType.ShipmentUpdate,
            Title = "Shipment status updated",
            Message = $"Shipment for order {order.OrderNumber} is now {status}.",
            ReferenceType = "Shipment",
            ReferenceId = shipment.Id
        });
        AddAudit(actorId, "Shipment.Updated", nameof(Shipment), shipment.Id.ToString(), before, new
        {
            Status = shipment.Status.ToString(),
            shipment.TrackingNumber,
            shipment.TrackingUrl
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ApiResponse<AdminShipmentResponse>.Ok(
            ToShipmentResponse(shipment),
            "Shipment updated.",
            HttpContext.TraceIdentifier));
    }

    private static bool CanTransition(OrderStatus current, OrderStatus next) =>
        current switch
        {
            OrderStatus.Pending => next is OrderStatus.Confirmed or OrderStatus.Cancelled or OrderStatus.Failed,
            OrderStatus.Confirmed => next is OrderStatus.Processing or OrderStatus.Cancelled,
            OrderStatus.Processing => next is OrderStatus.Shipped or OrderStatus.Cancelled,
            OrderStatus.Shipped => next == OrderStatus.Delivered,
            OrderStatus.Delivered => next == OrderStatus.ReturnRequested,
            OrderStatus.ReturnRequested => next is OrderStatus.Returned or OrderStatus.Delivered,
            OrderStatus.Returned => next is OrderStatus.Refunded or OrderStatus.PartiallyRefunded,
            _ => false
        };

    private static bool CanTransition(ShipmentStatus current, ShipmentStatus next) =>
        current switch
        {
            ShipmentStatus.Preparing => next == ShipmentStatus.Shipped,
            ShipmentStatus.Shipped => next is ShipmentStatus.InTransit or ShipmentStatus.OutForDelivery or ShipmentStatus.Delivered or ShipmentStatus.FailedDelivery,
            ShipmentStatus.InTransit => next is ShipmentStatus.OutForDelivery or ShipmentStatus.Delivered or ShipmentStatus.FailedDelivery or ShipmentStatus.Returned,
            ShipmentStatus.OutForDelivery => next is ShipmentStatus.Delivered or ShipmentStatus.FailedDelivery,
            ShipmentStatus.FailedDelivery => next is ShipmentStatus.InTransit or ShipmentStatus.Returned,
            _ => false
        };

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new DomainValidationException("page", "Page must be positive and page size must be between 1 and 100.", "Validation.InvalidPagination");
        }
    }

    private static AdminShipmentResponse ToShipmentResponse(Shipment shipment) =>
        new(
            shipment.Id,
            shipment.OrderId,
            shipment.Carrier,
            shipment.TrackingNumber,
            shipment.TrackingUrl,
            shipment.Status.ToString(),
            shipment.ShippedAtUtc,
            shipment.DeliveredAtUtc);
}

public sealed record AdminOrderResponse(
    Guid Id,
    string OrderNumber,
    Guid UserId,
    string Status,
    string CurrencyCode,
    decimal GrandTotal,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminUpdateOrderStatusRequest(
    [Required, MaxLength(40)] string Status,
    [Required, MaxLength(1000)] string Reason);

public sealed record AdminCreateShipmentRequest(
    [MaxLength(100)] string? Carrier,
    [Required, MaxLength(200)] string TrackingNumber,
    [MaxLength(1000)] string? TrackingUrl);

public sealed record AdminUpdateShipmentRequest(
    [Required, MaxLength(40)] string Status,
    [MaxLength(200)] string? TrackingNumber,
    [MaxLength(1000)] string? TrackingUrl);

public sealed record AdminShipmentResponse(
    Guid Id,
    Guid OrderId,
    string? Carrier,
    string? TrackingNumber,
    string? TrackingUrl,
    string Status,
    DateTimeOffset? ShippedAtUtc,
    DateTimeOffset? DeliveredAtUtc);
