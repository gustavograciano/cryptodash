using System.Security.Claims;
using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController, Authorize, Route("api/v1/trading")]
public sealed class TradingResearchController(IResearchStudy study, TradingOfficeService office) : ControllerBase
{
    [HttpGet("research")]
    public IActionResult Research() => Ok(study.Report);
    [HttpGet("office")]
    public async Task<IActionResult> Office([FromQuery] Guid? walletId, CancellationToken ct)
    {
        try { return Ok(await office.GetAsync(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), walletId, ct)); }
        catch (KeyNotFoundException) { return NotFound(new { error = "Carteira não encontrada na sua sessão." }); }
    }
}
