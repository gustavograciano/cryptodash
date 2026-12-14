using CryptoDash.Application.Trading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

/// Mesa multiestratégia: somente leitura. Não existe rota que crie ordem, ative Testnet ou dinheiro real.
[ApiController, Authorize, Route("api/v1/trading/agents")]
public sealed class StrategyDeskController(StrategyDeskService desk) : ControllerBase
{
    [HttpGet] public async Task<ActionResult<DeskReport>> Get(CancellationToken ct) => Ok(await desk.GetAsync(ct));
}
