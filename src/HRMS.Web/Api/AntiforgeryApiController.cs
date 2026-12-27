using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Web.Api;

/// <param name="Token">Send it in the RequestVerificationToken header.</param>
public sealed record AntiforgeryTokenResponse(string Token);

/// <summary>
/// The browser sends the login cookie by itself, even when another site starts the request. The token proves that the request
/// is ours, because another site cannot read this answer.
/// </summary>
[Route("api/v1/antiforgery-token")]
[Tags("Security")]
public class AntiforgeryApiController(IAntiforgery antiforgery) : ApiControllerBase
{
    [HttpGet]
    [EndpointSummary("The token that every request that changes data needs")]
    [EndpointDescription("Send it in the RequestVerificationToken header. It belongs to the signed-in user.")]
    [ProducesResponseType<AntiforgeryTokenResponse>(StatusCodes.Status200OK, "application/json")]
    public AntiforgeryTokenResponse Get() => new(antiforgery.GetAndStoreTokens(HttpContext).RequestToken!);
}
