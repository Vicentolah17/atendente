using Atendente.Application.Persistencia;
using Atendente.Domain.Acesso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Acesso;

public sealed class Entrar(
    IAppDbContext banco,
    IHashDeSenha hashDeSenha,
    IEmissorDeToken emissor,
    ILogger<Entrar> logger) : IEntrar
{
    // Conferido quando o e-mail não existe, para a resposta demorar o mesmo que uma senha errada:
    // o tempo não pode revelar quais e-mails têm conta.
    private readonly Lazy<string> _hashDeReferencia = new(() => hashDeSenha.Gerar("senha-de-referencia-sem-uso"));

    public async Task<TokenDeAcesso?> ExecutarAsync(string? email, string? senha, CancellationToken cancellationToken)
    {
        var emailNormalizado = Usuario.NormalizarEmail(email);
        if (emailNormalizado is null || string.IsNullOrEmpty(senha) || senha.Length > Usuario.TamanhoMaximoSenha)
        {
            logger.LogWarning("Login recusado: e-mail ou senha em formato inválido");
            return null;
        }

        var usuario = await banco.Usuarios.SingleOrDefaultAsync(u => u.Email == emailNormalizado, cancellationToken);
        if (usuario is null)
        {
            hashDeSenha.Conferir(_hashDeReferencia.Value, senha);
            logger.LogWarning("Login recusado: e-mail ou senha não conferem");
            return null;
        }

        var conferencia = hashDeSenha.Conferir(usuario.SenhaHash, senha);
        if (conferencia == ConferenciaDaSenha.Errada)
        {
            logger.LogWarning("Login recusado para o usuário {UsuarioId}: e-mail ou senha não conferem", usuario.Id);
            return null;
        }

        if (conferencia == ConferenciaDaSenha.CertaComHashAntigo)
        {
            usuario.AtualizarSenhaHash(hashDeSenha.Gerar(senha));
            await banco.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("Usuário {UsuarioId} entrou com o papel {Papel}", usuario.Id, usuario.Papel);
        return emissor.Emitir(usuario);
    }
}
