using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Payments;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/payments")]
[Produces("application/json")]
[Tags("Payments")]
public sealed class PaymentsController(IPaymentOrchestratorService paymentService) : ControllerBase
{
    private const int MaximumWebhookBytes = 65_536;

    [HttpPost("initiate")]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<PaymentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<PaymentResponse>>> Initiate(
        InitiatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await paymentService.InitiateAsync(
            GetUserId(),
            request,
            Request.Headers["Idempotency-Key"].FirstOrDefault(),
            cancellationToken);
        var response = ApiResponse<PaymentResponse>.Ok(
            result.Payment,
            result.WasCreated ? "Payment initiated." : "This payment initiation was already processed.",
            HttpContext.TraceIdentifier);
        if (!result.WasCreated)
        {
            return Ok(response);
        }

        return CreatedAtAction(
            nameof(GetForOrder),
            new { orderId = result.Payment.OrderId },
            response);
    }

    [HttpGet("orders/{orderId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PaymentDetailsResponse>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PaymentDetailsResponse>>>> GetForOrder(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var payments = await paymentService.GetOrderPaymentsAsync(
            GetUserId(),
            orderId,
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PaymentDetailsResponse>>.Ok(
            payments,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("webhooks/{provider}")]
    [AllowAnonymous]
    [Consumes("application/json")]
    [RequestSizeLimit(MaximumWebhookBytes)]
    [ProducesResponseType(typeof(ApiResponse<PaymentWebhookResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<PaymentWebhookResponse>>> Webhook(
        string provider,
        CancellationToken cancellationToken)
    {
        byte[] body = await ReadWebhookBodyAsync(cancellationToken);
        var result = await paymentService.ProcessWebhookAsync(
            provider,
            body,
            Request.Headers["X-Bookia-Signature"].FirstOrDefault(),
            cancellationToken);
        return Ok(ApiResponse<PaymentWebhookResponse>.Ok(
            result,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost("{paymentId:guid}/refund")]
    [Authorize(Roles = "Admin,SuperAdmin")]
    [ProducesResponseType(typeof(ApiResponse<RefundResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<RefundResponse>>> Refund(
        Guid paymentId,
        CreateRefundRequest request,
        CancellationToken cancellationToken)
    {
        var result = await paymentService.CreateRefundAsync(
            GetUserId(),
            paymentId,
            request,
            Request.Headers["Idempotency-Key"].FirstOrDefault(),
            cancellationToken);
        var response = ApiResponse<RefundResponse>.Ok(
            result.Refund,
            result.WasCreated ? "Refund request recorded." : "This refund request was already recorded.",
            HttpContext.TraceIdentifier);
        if (!result.WasCreated)
        {
            return Ok(response);
        }

        return CreatedAtAction(
            nameof(GetForOrder),
            new { orderId = result.Refund.OrderId },
            response);
    }

    private async Task<byte[]> ReadWebhookBodyAsync(CancellationToken cancellationToken)
    {
        if (Request.ContentLength > MaximumWebhookBytes)
        {
            throw new BadHttpRequestException(
                "The provider webhook payload is too large.",
                StatusCodes.Status413PayloadTooLarge);
        }

        using var buffer = new MemoryStream();
        byte[] chunk = new byte[8192];
        int total = 0;
        int bytesRead;
        while ((bytesRead = await Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += bytesRead;
            if (total > MaximumWebhookBytes)
            {
                throw new BadHttpRequestException(
                    "The provider webhook payload is too large.",
                    StatusCodes.Status413PayloadTooLarge);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, bytesRead), cancellationToken);
        }

        return buffer.ToArray();
    }

    private Guid GetUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(subject, out var userId)
            ? userId
            : throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}
