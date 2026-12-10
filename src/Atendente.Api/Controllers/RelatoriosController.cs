using Atendente.Api.Autenticacao;
using Atendente.Api.Filters;
using Atendente.Application.Relatorios;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atendente.Api.Controllers;

/// <summary>O relatório mensal de uma clínica, para o Admin e para a própria clínica.</summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[ErrosDeValidacaoDoDominio]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/relatorios-mensais")]
public sealed class RelatoriosController(IGerarRelatorioMensal gerarRelatorio) : ControllerBase
{
    /// <summary>O mês no fuso da clínica, como /relatorios-mensais/2026/11. O mês corrente traz os números até agora.</summary>
    [HttpGet("{ano:int}/{mes:int}")]
    [ProducesResponseType<RelatorioMensal>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<RelatorioMensal> Obter(int ano, int mes, CancellationToken cancellationToken) =>
        gerarRelatorio.ExecutarAsync(ano, mes, cancellationToken);
}
