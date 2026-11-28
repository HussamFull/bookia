using System.Security.Claims;
using Bookia.Application.Common.Models;
using Bookia.Application.Features.Profile;
using Bookia.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookia.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/addresses")]
[Produces("application/json")]
[Tags("Addresses")]
public sealed class AddressesController(IProfileService profileService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<UserAddressResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<UserAddressResponse>>>> Get(
        CancellationToken cancellationToken)
    {
        var addresses = await profileService.GetAddressesAsync(
            GetAuthenticatedUserId(),
            cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<UserAddressResponse>>.Ok(
            addresses,
            traceId: HttpContext.TraceIdentifier));
    }

    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<UserAddressResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UserAddressResponse>>> Create(
        UserAddressRequest request,
        CancellationToken cancellationToken)
    {
        var address = await profileService.CreateAddressAsync(
            GetAuthenticatedUserId(),
            request,
            cancellationToken);
        return CreatedAtAction(
            nameof(Get),
            ApiResponse<UserAddressResponse>.Ok(address, "Address created.", HttpContext.TraceIdentifier));
    }

    [HttpPut("{addressId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<UserAddressResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UserAddressResponse>>> Update(
        Guid addressId,
        UserAddressRequest request,
        CancellationToken cancellationToken)
    {
        var address = await profileService.UpdateAddressAsync(
            GetAuthenticatedUserId(),
            addressId,
            request,
            cancellationToken);
        return Ok(ApiResponse<UserAddressResponse>.Ok(address, "Address updated.", HttpContext.TraceIdentifier));
    }

    [HttpDelete("{addressId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<object?>>> Delete(
        Guid addressId,
        CancellationToken cancellationToken)
    {
        await profileService.DeleteAddressAsync(GetAuthenticatedUserId(), addressId, cancellationToken);
        return Ok(ApiResponse.Ok("Address deleted.", HttpContext.TraceIdentifier));
    }

    [HttpPut("{addressId:guid}/default")]
    [ProducesResponseType(typeof(ApiResponse<UserAddressResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object?>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ApiResponse<UserAddressResponse>>> SetDefault(
        Guid addressId,
        CancellationToken cancellationToken)
    {
        var address = await profileService.SetDefaultAddressAsync(
            GetAuthenticatedUserId(),
            addressId,
            cancellationToken);
        return Ok(ApiResponse<UserAddressResponse>.Ok(
            address,
            "Default address updated.",
            HttpContext.TraceIdentifier));
    }

    private Guid GetAuthenticatedUserId()
    {
        var subject = User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(subject, out var userId))
        {
            return userId;
        }

        throw new UnauthorizedException("Auth.InvalidAccessToken");
    }
}
