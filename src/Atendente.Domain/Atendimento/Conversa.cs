using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Atendimento;

/// <summary>
/// O atendimento de um paciente pela clínica. Cada paciente tem uma conversa: quando ela é encerrada
/// e o paciente volta a escrever, a mesma conversa reabre, com o resumo do que já foi falado.
/// </summary>
public sealed class Conversa : IPertenceAClinica
{
    public const int TamanhoMaximoResumo = 4000;

    /// <summary>
    /// Regra da Meta: a clínica pode responder livremente por 24 horas depois da última mensagem do
    /// paciente. Fora dessa janela, só com template aprovado.
    /// </summary>
    public static readonly TimeSpan DuracaoDaJanela = TimeSpan.FromHours(24);

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    public Guid PacienteId { get; private set; }

    public EstadoConversa Estado { get; private set; }

    /// <summary>Até quando a janela de 24 horas da Meta está aberta. Vazio antes da primeira mensagem do paciente.</summary>
    public DateTimeOffset? JanelaAbertaAte { get; private set; }

    /// <summary>Resumo do que já foi conversado, para o agente não depender do histórico inteiro.</summary>
    public string? Resumo { get; private set; }

    public DateTimeOffset? TransferidaParaHumanoEm { get; private set; }

    public DateTimeOffset IniciadaEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private Conversa()
    {
    }

    /// <summary>
    /// Abre a conversa de um paciente. Ela herda a clínica dele: se o paciente já foi gravado,
    /// a conversa não pode ser gravada em outra clínica.
    /// </summary>
    public static Conversa Iniciar(Paciente paciente, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(paciente);

        var agoraUtc = agora.ToUniversalTime();

        return new Conversa
        {
            Id = Guid.CreateVersion7(agoraUtc),
            ClinicaId = paciente.ClinicaId,
            PacienteId = paciente.Id,
            Estado = EstadoConversa.Nova,
            IniciadaEm = agoraUtc,
        };
    }

    /// <summary>
    /// Toda mensagem do paciente reabre a janela de 24 horas, contada a partir do momento em que ele escreveu.
    /// Mensagens processadas fora de ordem não encurtam a janela.
    /// </summary>
    public void RegistrarMensagemDoPaciente(DateTimeOffset enviadaEm)
    {
        var fim = enviadaEm.ToUniversalTime() + DuracaoDaJanela;

        if (JanelaAbertaAte is null || fim > JanelaAbertaAte)
        {
            JanelaAbertaAte = fim;
        }
    }

    public bool JanelaAberta(DateTimeOffset agora) => JanelaAbertaAte > agora;

    public void AtualizarResumo(string resumo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumo);
        var limpo = resumo.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, TamanhoMaximoResumo, nameof(resumo));

        Resumo = limpo;
    }
}
