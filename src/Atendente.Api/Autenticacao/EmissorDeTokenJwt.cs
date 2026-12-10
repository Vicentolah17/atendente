using System.Security.Claims;
using System.Text;
using Atendente.Application.Acesso;
using Atendente.Domain.Acesso;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Atendente.Api.Autenticacao;

/// <summary>
/// Emite o JWT da API administrativa, assinado com HMAC-SHA256. O token leva o id do usuário,
/// o papel e, no papel Clinica, a clínica: é dela que sai o tenant das requisições.
/// </summary>
internal sealed class EmissorDeTokenJwt(IOptions<AutenticacaoOptions> opcoes, TimeProvider relogio) : IEmissorDeToken
{
    private readonly JsonWebTokenHandler _handler = new();

    public TokenDeAcesso Emitir(Usuario usuario)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        var configuracao = opcoes.Value;
        var agora = relogio.GetUtcNow();
        var expiraEm = agora + configuracao.DuracaoDoToken;

        var claims = new List<Claim>
        {
            new(ClaimsDoUsuario.Id, usuario.Id.ToString()),
            new(ClaimsDoUsuario.Papel, usuario.Papel.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (usuario.ClinicaId is { } clinicaId)
        {
            claims.Add(new(ClaimsDoUsuario.ClinicaId, clinicaId.ToString()));
        }

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = configuracao.Emissor,
            Audience = configuracao.Audiencia,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = expiraEm.UtcDateTime,
            SigningCredentials = new SigningCredentials(ChaveDeAssinatura(configuracao), SecurityAlgorithms.HmacSha256),
        });

        return new TokenDeAcesso(token, expiraEm);
    }

    public static SymmetricSecurityKey ChaveDeAssinatura(AutenticacaoOptions configuracao) =>
        new(Encoding.UTF8.GetBytes(configuracao.ChaveDeAssinatura));
}
