using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Atendimento;

/// <summary>
/// Registro de uma mudança de estado da conversa: de onde, para onde, por quê e quando.
/// Só é criado pela própria <see cref="Conversa"/>, e nunca muda depois de gravado.
/// </summary>
public sealed class TransicaoConversa : IPertenceAClinica
{
    public const int TamanhoMaximoDetalhe = 500;

    public Guid Id { get; private set; }

    /// <summary>A mesma clínica da conversa; preenchida na gravação se a conversa ainda for nova.</summary>
    public Guid ClinicaId { get; private set; }

    public Guid ConversaId { get; private set; }

    public EstadoConversa De { get; private set; }

    public EstadoConversa Para { get; private set; }

    public MotivoTransicao Motivo { get; private set; }

    /// <summary>Explicação livre, como o motivo do handoff dado pelo agente.</summary>
    public string? Detalhe { get; private set; }

    public DateTimeOffset OcorreuEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private TransicaoConversa()
    {
    }

    internal static TransicaoConversa Criar(
        Conversa conversa,
        EstadoConversa para,
        MotivoTransicao motivo,
        string? detalhe,
        DateTimeOffset ocorreuEm)
    {
        var detalheLimpo = string.IsNullOrWhiteSpace(detalhe) ? null : detalhe.Trim();
        if (detalheLimpo is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(detalheLimpo.Length, TamanhoMaximoDetalhe, nameof(detalhe));
        }

        var instante = ocorreuEm.ToUniversalTime();

        return new TransicaoConversa
        {
            Id = Guid.CreateVersion7(instante),
            ClinicaId = conversa.ClinicaId,
            ConversaId = conversa.Id,
            De = conversa.Estado,
            Para = para,
            Motivo = motivo,
            Detalhe = detalheLimpo,
            OcorreuEm = instante,
        };
    }
}
