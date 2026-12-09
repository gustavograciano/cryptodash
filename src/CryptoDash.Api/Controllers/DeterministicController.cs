using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

[ApiController,Authorize,Route("api/v1/trading/deterministic")]
public sealed class DeterministicController(DailyDigestOptions digest) : ControllerBase
{
    [HttpGet] public IActionResult Status() => Ok(DeterministicGovernance.Status);
    [HttpPost("activate")] public IActionResult Activate() => UnprocessableEntity(new { error="Candidata não liberada: holdout fechado; depois exigirá protocolo de paper prospectivo e aprovação separada. Dinheiro real bloqueado." });
    [HttpGet("digest")] public async Task<IActionResult> Digest(CancellationToken ct) {
        if(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!="1")return Forbid();
        var path=Path.Combine(digest.Directory,DateTimeOffset.UtcNow.ToString("yyyy-MM-dd")+".json");
        if(!System.IO.File.Exists(path))return Ok(new{state="DisabledOrNotGenerated",actualUsd=0,phaseBudgetUsd=.01m,globalBudgetUsd=10,ordersAuthorized=false});
        return Content(await System.IO.File.ReadAllTextAsync(path,ct),"application/json");
    }
}
