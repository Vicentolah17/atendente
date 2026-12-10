using Atendente.Api.Autenticacao;
using Atendente.Api.Filters;
using Atendente.Application.Acesso;
using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>Os usuários do papel Clinica de uma clínica (Admin). A senha só entra; nunca volta.</summary>
[ApiController]
[Authorize(Roles = nameof(Papel.Admin))]
[ClinicaDaRota]
[ErrosDeValidacaoDoDominio]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/usuarios")]
public sealed class UsuariosDaClinicaController(
    AppDbContext contexto,
    ITenantContext tenant,
    IHashDeSenha hashDeSenha,
    TimeProvider relogio) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UsuarioDaClinica>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Listar(CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        if (!await contexto.Clinicas.AnyAsync(c => c.Id == clinicaId, cancellationToken))
        {
            return NotFound();
        }

        var usuarios = await contexto.Usuarios
            .AsNoTracking()
            .Where(u => u.ClinicaId == clinicaId)
            .OrderBy(u => u.Email)
            .Select(u => new UsuarioDaClinica(u.Id, u.Email, u.CriadoEm))
            .ToListAsync(cancellationToken);

        return Ok(usuarios);
    }

    [HttpPost]
    [ProducesResponseType<UsuarioDaClinica>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Criar(NovoUsuarioDaClinica novo, CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        if (!await contexto.Clinicas.AnyAsync(c => c.Id == clinicaId, cancellationToken))
        {
            return NotFound();
        }

        if (Usuario.NormalizarEmail(novo.Email) is not { } email)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]> { ["email"] = ["E-mail inválido."] }));
        }

        if (!Usuario.SenhaAceitavel(novo.Senha))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["senha"] = [$"A senha precisa ter de {Usuario.TamanhoMinimoSenha} a {Usuario.TamanhoMaximoSenha} caracteres."],
            }));
        }

        if (await contexto.Usuarios.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Já existe um usuário com este e-mail.");
        }

        var usuario = Usuario.CriarDaClinica(clinicaId, email, hashDeSenha.Gerar(novo.Senha), relogio.GetUtcNow());
        contexto.Usuarios.Add(usuario);
        await contexto.SaveChangesAsync(cancellationToken);

        return Created($"/clinicas/{clinicaId}/usuarios", new UsuarioDaClinica(usuario.Id, usuario.Email, usuario.CriadoEm));
    }
}
