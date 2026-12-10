using Atendente.Application.Acesso;
using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Acesso;

/// <summary>
/// Cria o primeiro Admin a partir da configuração, se ainda não houver nenhum. Sem a configuração,
/// não faz nada: a Api sobe mesmo assim, e entra quem já está cadastrado.
/// </summary>
public sealed class GarantirAdminInicial(
    AppDbContext contexto,
    IHashDeSenha hashDeSenha,
    TimeProvider relogio,
    IOptions<AdminInicialOptions> opcoes,
    ILogger<GarantirAdminInicial> logger)
{
    public async Task ExecutarAsync(CancellationToken cancellationToken)
    {
        var configurado = opcoes.Value;
        if (string.IsNullOrWhiteSpace(configurado.Email) && string.IsNullOrWhiteSpace(configurado.Senha))
        {
            return;
        }

        if (Usuario.NormalizarEmail(configurado.Email) is null)
        {
            throw new InvalidOperationException("AdminInicial:Email inválido.");
        }

        if (!Usuario.SenhaAceitavel(configurado.Senha))
        {
            throw new InvalidOperationException(
                $"AdminInicial:Senha precisa ter de {Usuario.TamanhoMinimoSenha} a {Usuario.TamanhoMaximoSenha} caracteres.");
        }

        if (await contexto.Usuarios.AnyAsync(u => u.Papel == Papel.Admin, cancellationToken))
        {
            logger.LogInformation("AdminInicial ignorado: já existe Admin cadastrado. A configuração pode sair");
            return;
        }

        var admin = Usuario.CriarAdmin(configurado.Email!, hashDeSenha.Gerar(configurado.Senha!), relogio.GetUtcNow());
        contexto.Usuarios.Add(admin);
        await contexto.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Admin inicial {UsuarioId} criado", admin.Id);
    }
}
