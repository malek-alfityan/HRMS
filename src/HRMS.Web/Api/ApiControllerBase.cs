using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Api;

/// <summary>
/// Base class for the REST API (docs/decisions/0004). It uses the same use cases and permissions as the pages.
/// Errors are not handled here: ErrorController answers every failed request under /api with Problem Details.
/// </summary>
[ApiController]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public abstract class ApiControllerBase : ControllerBase;
