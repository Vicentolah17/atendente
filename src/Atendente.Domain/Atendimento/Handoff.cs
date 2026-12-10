using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Atendimento;

/// <summary>
/// A passagem de uma conversa para a equipe da clínica. Só é criado pela própria
/// <see cref="Conversa"/>, ao transferir: não existe transferência sem handoff.
/// </summary>
public sealed class Handoff : IPertenceAClinica
{
    public const int TamanhoMaximoMotivo = TransicaoConversa.TamanhoMaximoDetalhe;

    public const int TamanhoMaximoResumo = 1_000;

    public Guid Id { get; private set; }

    /// <summary>A mesma clínica da conversa; preenchida na gravação se a conversa ainda for nova.</summary>
    public Guid ClinicaId { get; private set; }

    public Guid ConversaId { get; private set; }

    public Guid PacienteId { get; private set; }

    public OrigemHandoff Origem { get; private set; }

    /// <summary>Por que a conversa foi transferida, como "paciente pediu para falar com uma pessoa".</summary>
    public string Motivo { get; private set; } = string.Empty;

    /// <summary>O que a recepção precisa saber para continuar, escrito pelo agente.</summary>
    public string? Resumo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>Quando a equipe terminou ou o tempo limite devolveu a conversa ao agente. Vazio: aberto.</summary>
    public DateTimeOffset? ResolvidoEm { get; private set; }

    /// <summary>
    /// Quando o paciente, escrevendo de novo durante a espera, recebeu o aviso de que a equipe já foi chamada.
    /// O aviso sai no máximo uma vez por handoff.
    /// </summary>
    public DateTimeOffset? AvisoDeEsperaEnviadoEm { get; private set; }

    public bool Aberto => ResolvidoEm is null;

    // Usado pelo EF Core ao ler do banco.
    private Handoff()
    {
    }

    internal static Handoff Abrir(Conversa conversa, OrigemHandoff origem, string motivo, string? resumo, DateTimeOffset agora)
    {
        if (!Enum.IsDefined(origem))
        {
            throw new ArgumentOutOfRangeException(nameof(origem), origem, "Origem de handoff desconhecida.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var motivoLimpo = motivo.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(motivoLimpo.Length, TamanhoMaximoMotivo, nameof(motivo));

        var resumoLimpo = string.IsNullOrWhiteSpace(resumo) ? null : resumo.Trim();
        if (resumoLimpo is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(resumoLimpo.Length, TamanhoMaximoResumo, nameof(resumo));
        }

        var instante = agora.ToUniversalTime();

        return new Handoff
        {
            Id = Guid.CreateVersion7(instante),
            ClinicaId = conversa.ClinicaId,
            ConversaId = conversa.Id,
            PacienteId = conversa.PacienteId,
            Origem = origem,
            Motivo = motivoLimpo,
            Resumo = resumoLimpo,
            CriadoEm = instante,
        };
    }

    /// <summary>Marca o aviso de espera como enviado.</summary>
    /// <returns>false se o aviso já tinha saído ou o handoff já foi resolvido: não envie de novo.</returns>
    public bool RegistrarAvisoDeEspera(DateTimeOffset agora)
    {
        if (!Aberto || AvisoDeEsperaEnviadoEm is not null)
        {
            return false;
        }

        AvisoDeEsperaEnviadoEm = agora.ToUniversalTime();
        return true;
    }

    /// <summary>Se o paciente ainda deve receber o aviso de espera.</summary>
    public bool DeveAvisarEspera => Aberto && AvisoDeEsperaEnviadoEm is null;
}
