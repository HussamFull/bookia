using Bookia.Api.Extensions;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Payments;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize(Policy = SecurityExtensions.AdminPolicyName)]
[Route("api/v1/admin/payments")]
[Produces("application/json")]
[Tags("Admin finance")]
public sealed class AdminFinanceController(IPaymentOrchestratorService paymentService) : ControllerBase
{
    [HttpPost("{paymentId:guid}/refund")]
    [ProducesResponseType(typeof(ApiResponse<RefundResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<RefundResponse>>> Refund(
        Guid paymentId,
        CreateRefundRequest request,
        CancellationToken cancellationToken)
    {
        string? subject = User.FindFirst("sub")?.Value;
        if (!Guid.TryParse(subject, out Guid administratorId))
        {
            throw new UnauthorizedException("Auth.InvalidAccessToken");
        }

        var result = await paymentService.CreateRefundAsync(
            administratorId,
            paymentId,
            request,
            Request.Headers["Idempotency-Key"].FirstOrDefault(),
            cancellationToken);
        var response = ApiResponse<RefundResponse>.Ok(
            result.Refund,
            result.WasCreated ? "Refund request recorded." : "This refund request was already recorded.",
            HttpContext.TraceIdentifier);
        return result.WasCreated
            ? StatusCode(StatusCodes.Status201Created, response)
            : Ok(response);
    }
}
