namespace Atendente.Domain.Acesso;

/// <summary>
/// Quem entra na API administrativa. O papel Clinica fica preso a uma clínica; o Admin não
/// pertence a nenhuma.
/// </summary>
/// <remarks>
/// De propósito, não implementa IPertenceAClinica: o login procura o usuário pelo e-mail antes
/// de se saber a clínica, e o Admin não tem clínica.
/// </remarks>
public sealed class Usuario
{
    public const int TamanhoMaximoEmail = 254;

    public const int TamanhoMaximoHash = 500;

    public const int TamanhoMinimoSenha = 12;

    public const int TamanhoMaximoSenha = 128;

    public Guid Id { get; private set; }

    /// <summary>Sempre em minúsculas e sem espaços nas pontas: é por ele que o login procura.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>O hash da senha, com sal e algoritmo no próprio texto. A senha nunca é guardada.</summary>
    public string SenhaHash { get; private set; } = string.Empty;

    public Papel Papel { get; private set; }

    /// <summary>A clínica do usuário do papel Clinica. Vazia para o Admin.</summary>
    public Guid? ClinicaId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private Usuario()
    {
    }

    public static Usuario CriarAdmin(string email, string senhaHash, DateTimeOffset agora) =>
        Criar(email, senhaHash, Papel.Admin, clinicaId: null, agora);

    public static Usuario CriarDaClinica(Guid clinicaId, string email, string senhaHash, DateTimeOffset agora)
    {
        if (clinicaId == Guid.Empty)
        {
            throw new ArgumentException("O usuário da clínica precisa de uma clínica.", nameof(clinicaId));
        }

        return Criar(email, senhaHash, Papel.Clinica, clinicaId, agora);
    }

    /// <summary>Troca o hash, como quando o algoritmo de hash fica mais forte e a senha é refeita no login.</summary>
    public void AtualizarSenhaHash(string senhaHash) => SenhaHash = ValidarHash(senhaHash);

    /// <summary>
    /// O e-mail como fica guardado: sem espaços nas pontas e em minúsculas.
    /// Devolve null se não parece um e-mail.
    /// </summary>
    public static string? NormalizarEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var limpo = email.Trim().ToLowerInvariant();
        var arroba = limpo.IndexOf('@', StringComparison.Ordinal);
        var valido = limpo.Length <= TamanhoMaximoEmail
            && arroba > 0
            && arroba == limpo.LastIndexOf('@')
            && arroba < limpo.Length - 1
            && !limpo.Any(char.IsWhiteSpace);

        return valido ? limpo : null;
    }

    /// <summary>Se a senha serve para cadastro: entre 12 e 128 caracteres.</summary>
    public static bool SenhaAceitavel(string? senha) =>
        senha is { Length: >= TamanhoMinimoSenha and <= TamanhoMaximoSenha } && !string.IsNullOrWhiteSpace(senha);

    private static Usuario Criar(string email, string senhaHash, Papel papel, Guid? clinicaId, DateTimeOffset agora)
    {
        var emailNormalizado = NormalizarEmail(email)
            ?? throw new ArgumentException("E-mail inválido.", nameof(email));

        var instante = agora.ToUniversalTime();

        return new Usuario
        {
            Id = Guid.CreateVersion7(instante),
            Email = emailNormalizado,
            SenhaHash = ValidarHash(senhaHash),
            Papel = papel,
            ClinicaId = clinicaId,
            CriadoEm = instante,
        };
    }

    private static string ValidarHash(string senhaHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(senhaHash);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(senhaHash.Length, TamanhoMaximoHash, nameof(senhaHash));
        return senhaHash;
    }
}
