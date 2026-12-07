using System.Security.Claims;
using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController, Authorize, Route("api/v1/trading/office/agents")]
public sealed class OfficeAgentsController(OfficeAgentService agents) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] Guid? walletId, CancellationToken ct)
    {
        try { return Ok(await agents.GetAsync(UserId, walletId, ct)); }
        catch (KeyNotFoundException) { return NotFound(new { error = "Carteira não encontrada na sua sessão." }); }
    }
    public record MeetingRequest(Guid WalletId);
    [HttpPost("meetings")]
    public async Task<IActionResult> Meeting(MeetingRequest request, CancellationToken ct)
    {
        try { return Accepted(await agents.RequestAsync(UserId, request.WalletId, ct)); }
        catch (KeyNotFoundException) { return NotFound(new { error = "Carteira não encontrada na sua sessão." }); }
        catch (TradingValidationException error) { return UnprocessableEntity(new { error = error.Message }); }
    }
}
