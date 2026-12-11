using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyApp.BLL.Common;
using MyApp.BLL.DTOs.Catalog;
using MyApp.BLL.Services;
using MyApp.Core.Constants;

namespace MyApp.Api.Controllers;

/// <summary>Admin: the full product list. Creating and editing products uses /api/products.</summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/products")]
[Produces("application/json")]
public class AdminProductsController(IProductService productService) : ControllerBase
{
    /// <summary>Get all products, hidden (inactive) ones included (paged, newest first).</summary>
    /// <remarks>
    /// Unlike the public `GET /api/products`, this also lists products that are switched off, so they can be found
    /// and switched back on. Deleted products are never listed. `unitsSold` counts units in orders that weren't
    /// cancelled.
    /// </remarks>
    /// <response code="200">One page of products.</response>
    /// <response code="400">Invalid paging value.</response>
    /// <response code="401">Not logged in.</response>
    /// <response code="403">Not an admin.</response>
    [HttpGet]
    [ProducesResponseType<PagedResult<AdminProductDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<ActionResult<PagedResult<AdminProductDto>>> GetAll([FromQuery] AdminProductQuery query,
        CancellationToken cancellationToken) =>
        Ok(await productService.GetAdminPagedAsync(query, cancellationToken));
}
