using Atendente.Api.Autenticacao;
using Atendente.Api.Filters;
using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>
/// Cadastro de clínicas. Criar, editar, configurar o agente e suspender é do Admin; o usuário da
/// clínica só consulta a dele.
/// </summary>
[ApiController]
[Authorize]
[ErrosDeValidacaoDoDominio]
[Route("clinicas")]
public sealed class ClinicasController(AppDbContext contexto, ITenantContext tenant, TimeProvider relogio) : ControllerBase
{
    private const string RotaDaClinica = "{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}";

    [HttpGet]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ProducesResponseType<IReadOnlyList<ResumoDaClinica>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ResumoDaClinica>> Listar(CancellationToken cancellationToken) =>
        await contexto.Clinicas
            .AsNoTracking()
            .OrderBy(c => c.Nome)
            .Select(c => new ResumoDaClinica(c.Id, c.Nome, c.Nicho, c.Status, c.CriadaEm))
            .ToListAsync(cancellationToken);

    [HttpPost]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Criar(CadastroDaClinica cadastro, CancellationToken cancellationToken)
    {
        var clinica = Clinica.Criar(
            cadastro.Nome, cadastro.Nicho, relogio.GetUtcNow(), FusoOuPadrao(cadastro.FusoHorario), cadastro.Endereco);
        clinica.InformarConvenios(cadastro.Convenios);
        clinica.InformarFormasDePagamento(cadastro.FormasDePagamento);
        clinica.InformarTelefoneDaRecepcao(cadastro.TelefoneDaRecepcao);
        clinica.InformarTelefonePrincipal(cadastro.TelefonePrincipal);

        contexto.Clinicas.Add(clinica);
        await contexto.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(Obter), new { clinicaId = clinica.Id }, DetalhesDaClinica.De(clinica));
    }

    [HttpGet(RotaDaClinica)]
    [ClinicaDaRota]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obter(CancellationToken cancellationToken)
    {
        var clinica = await CarregarAsync(rastrear: false, cancellationToken);
        return clinica is null ? NotFound() : Ok(DetalhesDaClinica.De(clinica));
    }

    [HttpPut(RotaDaClinica)]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ClinicaDaRota]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Editar(CadastroDaClinica cadastro, CancellationToken cancellationToken) =>
        AlterarAsync(clinica =>
        {
            clinica.AtualizarCadastro(cadastro.Nome, cadastro.Nicho, FusoOuPadrao(cadastro.FusoHorario), cadastro.Endereco);
            clinica.InformarConvenios(cadastro.Convenios);
            clinica.InformarFormasDePagamento(cadastro.FormasDePagamento);
            clinica.InformarTelefoneDaRecepcao(cadastro.TelefoneDaRecepcao);
            clinica.InformarTelefonePrincipal(cadastro.TelefonePrincipal);
        }, cancellationToken);

    [HttpPut(RotaDaClinica + "/agente")]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ClinicaDaRota]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> ConfigurarAgente(AgenteDaClinica agente, CancellationToken cancellationToken) =>
        AlterarAsync(clinica => clinica.ConfigurarAgente(agente.ParaConfiguracao()), cancellationToken);

    /// <summary>A clínica deixa de ser atendida: o webhook ignora as mensagens dela até ser reativada.</summary>
    [HttpPost(RotaDaClinica + "/suspender")]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ClinicaDaRota]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Suspender(CancellationToken cancellationToken) =>
        AlterarAsync(clinica => clinica.Suspender(), cancellationToken);

    /// <summary>Prazo de retenção (LGPD): passado esse tempo da última mensagem, a rotina apaga o paciente.</summary>
    [HttpPut(RotaDaClinica + "/retencao")]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ClinicaDaRota]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> DefinirRetencao(RetencaoDaClinica retencao, CancellationToken cancellationToken) =>
        AlterarAsync(clinica => clinica.DefinirRetencao(retencao.Meses!.Value), cancellationToken);

    [HttpPost(RotaDaClinica + "/reativar")]
    [Authorize(Roles = nameof(Papel.Admin))]
    [ClinicaDaRota]
    [ProducesResponseType<DetalhesDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Reativar(CancellationToken cancellationToken) =>
        AlterarAsync(clinica => clinica.Reativar(), cancellationToken);

    private async Task<IActionResult> AlterarAsync(Action<Clinica> alterar, CancellationToken cancellationToken)
    {
        var clinica = await CarregarAsync(rastrear: true, cancellationToken);
        if (clinica is null)
        {
            return NotFound();
        }

        alterar(clinica);
        await contexto.SaveChangesAsync(cancellationToken);

        return Ok(DetalhesDaClinica.De(clinica));
    }

    // A clínica da rota, que o filtro já pôs como tenant da requisição.
    private Task<Clinica?> CarregarAsync(bool rastrear, CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        var clinicas = rastrear ? contexto.Clinicas : contexto.Clinicas.AsNoTracking();
        return clinicas.Include(c => c.NumerosWhatsApp).SingleOrDefaultAsync(c => c.Id == clinicaId, cancellationToken);
    }

    private static string FusoOuPadrao(string? fusoHorario) =>
        string.IsNullOrWhiteSpace(fusoHorario) ? Clinica.FusoHorarioPadrao : fusoHorario;
}
