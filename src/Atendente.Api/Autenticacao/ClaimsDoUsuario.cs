using System.Security.Claims;
using Atendente.Domain.Acesso;

namespace Atendente.Api.Autenticacao;

/// <summary>Os nomes das claims do token e a leitura delas, num lugar só.</summary>
public static class ClaimsDoUsuario
{
    public const string Id = "sub";

    public const string Papel = "role";

    public const string ClinicaId = "clinica_id";

    public static Guid? LerId(this ClaimsPrincipal usuario) =>
        Guid.TryParse(usuario.FindFirstValue(Id), out var id) ? id : null;

    public static Papel? LerPapel(this ClaimsPrincipal usuario) =>
        Enum.TryParse<Papel>(usuario.FindFirstValue(Papel), out var papel) && Enum.IsDefined(papel) ? papel : null;

    public static Guid? LerClinicaId(this ClaimsPrincipal usuario) =>
        Guid.TryParse(usuario.FindFirstValue(ClinicaId), out var clinicaId) ? clinicaId : null;
}
