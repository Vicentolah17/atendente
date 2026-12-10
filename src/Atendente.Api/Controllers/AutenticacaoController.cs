using Atendente.Api.Autenticacao;
using Atendente.Application.Acesso;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Atendente.Api.Controllers;

[ApiController]
[Route("auth")]
public sealed class AutenticacaoController(IEntrar entrar) : ControllerBase
{
    public const string PoliticaDeLogin = "login";

    /// <summary>Troca e-mail e senha por um token de acesso (Bearer).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(PoliticaDeLogin)]
    [ProducesResponseType<RespostaDoLogin>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Entrar(PedidoDeLogin pedido, CancellationToken cancellationToken)
    {
        var token = await entrar.ExecutarAsync(pedido.Email, pedido.Senha, cancellationToken);
        if (token is null)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "E-mail ou senha inválidos.");
        }

        return Ok(new RespostaDoLogin(token.Token, token.ExpiraEm));
    }

    /// <summary>Quem é o usuário do token: id, papel e clínica.</summary>
    [HttpGet("eu")]
    [Authorize]
    [ProducesResponseType<UsuarioAtual>(StatusCodes.Status200OK)]
    public IActionResult Eu() =>
        Ok(new UsuarioAtual(User.LerId(), User.LerPapel()?.ToString(), User.LerClinicaId()));

    public sealed record PedidoDeLogin(string? Email, string? Senha);

    public sealed record RespostaDoLogin(string Token, DateTimeOffset ExpiraEm);

    public sealed record UsuarioAtual(Guid? Id, string? Papel, Guid? ClinicaId);
}
