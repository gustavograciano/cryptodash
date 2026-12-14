using CryptoDash.Application.Trading.B3;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoDash.Api.Controllers;

/// Andar B3 (WIN/WDO): somente leitura. Não existe rota que crie ordem ou conecte a uma corretora.
[ApiController, Authorize, Route("api/v1/trading/floors/b3")]
public sealed class B3FloorController(B3FloorService floor) : ControllerBase
{
    [HttpGet] public async Task<ActionResult<B3FloorReport>> Get(CancellationToken ct) => Ok(await floor.GetAsync(ct));
}
