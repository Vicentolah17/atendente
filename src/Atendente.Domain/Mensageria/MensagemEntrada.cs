namespace Atendente.Domain.Mensageria;

/// <summary>
/// Mensagem recebida pelo webhook do WhatsApp e guardada para o worker processar depois.
/// O webhook só grava e responde: o trabalho pesado (IA, envio) acontece fora da requisição.
/// </summary>
/// <remarks>
/// Tem ClinicaId, mas não implementa IPertenceAClinica: o worker lê a fila de todas as clínicas
/// e só define a clínica depois de reservar a mensagem, a partir desta ClinicaId.
/// </remarks>
public sealed class MensagemEntrada
{
    public const int TamanhoMaximoWamid = 256;

    public const int TamanhoMaximoRemetente = 20;

    public const int TamanhoMaximoErro = 2000;

    public Guid Id { get; private set; }

    /// <summary>Clínica dona do número que recebeu a mensagem, descoberta pelo phone_number_id.</summary>
    public Guid ClinicaId { get; private set; }

    /// <summary>Id da mensagem na Meta. Único: a Meta reenvia o mesmo webhook se não recebe 200 a tempo.</summary>
    public string Wamid { get; private set; } = string.Empty;

    /// <summary>
    /// O wa_id de quem mandou. Mensagens seguidas do mesmo remetente na mesma clínica são
    /// respondidas juntas (veja o agrupamento na fila).
    /// </summary>
    public string Remetente { get; private set; } = string.Empty;

    /// <summary>JSON da mensagem como a Meta mandou, sem interpretação. Serve para reprocessar e investigar.</summary>
    public string PayloadBruto { get; private set; } = string.Empty;

    public StatusMensagemEntrada Status { get; private set; }

    public int Tentativas { get; private set; }

    /// <summary>A partir de quando o worker pode pegar a mensagem. Avança a cada nova tentativa.</summary>
    public DateTimeOffset ProximoProcessamentoEm { get; private set; }

    /// <summary>Motivo da última falha, para investigar mensagens que não foram respondidas.</summary>
    public string? UltimoErro { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset AtualizadaEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private MensagemEntrada()
    {
    }

    /// <param name="esperaParaAgrupar">
    /// Quanto esperar antes de a mensagem poder ser processada, para juntar as que o paciente mandar em seguida.
    /// </param>
    public static MensagemEntrada Criar(
        Guid clinicaId,
        string wamid,
        string remetente,
        string payloadBruto,
        DateTimeOffset agora,
        TimeSpan esperaParaAgrupar = default)
    {
        if (clinicaId == Guid.Empty)
        {
            throw new ArgumentException("A mensagem precisa de uma clínica.", nameof(clinicaId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadBruto);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(wamid.Length, TamanhoMaximoWamid, nameof(wamid));
        ArgumentException.ThrowIfNullOrWhiteSpace(remetente);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(remetente.Length, TamanhoMaximoRemetente, nameof(remetente));
        ArgumentOutOfRangeException.ThrowIfLessThan(esperaParaAgrupar, TimeSpan.Zero, nameof(esperaParaAgrupar));

        // O Postgres guarda timestamptz em UTC; o Npgsql recusa offsets diferentes de zero.
        var agoraUtc = agora.ToUniversalTime();

        return new MensagemEntrada
        {
            Id = Guid.CreateVersion7(agoraUtc),
            ClinicaId = clinicaId,
            Wamid = wamid,
            Remetente = remetente,
            PayloadBruto = payloadBruto,
            Status = StatusMensagemEntrada.Pendente,
            Tentativas = 0,
            ProximoProcessamentoEm = agoraUtc + esperaParaAgrupar,
            CriadaEm = agoraUtc,
            AtualizadaEm = agoraUtc,
        };
    }

    /// <summary>
    /// O worker reservou a mensagem. Enquanto o tempo limite não vence, nenhum outro worker a pega.
    /// Se o processo cair no meio, o tempo vence e a mensagem volta a ser elegível, contando como tentativa.
    /// </summary>
    public void IniciarProcessamento(DateTimeOffset agora, TimeSpan tempoLimite)
    {
        if (Status is not (StatusMensagemEntrada.Pendente or StatusMensagemEntrada.Processando))
        {
            throw new InvalidOperationException($"Mensagem {Wamid} está {Status} e não pode ser processada de novo.");
        }

        var agoraUtc = agora.ToUniversalTime();
        Status = StatusMensagemEntrada.Processando;
        Tentativas++;
        ProximoProcessamentoEm = agoraUtc + tempoLimite;
        AtualizadaEm = agoraUtc;
    }

    public void ConcluirProcessamento(DateTimeOffset agora)
    {
        GarantirProcessando();

        Status = StatusMensagemEntrada.Processada;
        UltimoErro = null;
        AtualizadaEm = agora.ToUniversalTime();
    }

    /// <summary>
    /// Volta para a fila com espera maior a cada tentativa, ou desiste quando as tentativas acabam.
    /// </summary>
    /// <param name="definitiva">A falha não muda tentando de novo (a IA recusou, por exemplo): desiste já.</param>
    public void RegistrarFalha(DateTimeOffset agora, string erro, PoliticaDeTentativas politica, bool definitiva = false)
    {
        GarantirProcessando();

        var agoraUtc = agora.ToUniversalTime();
        UltimoErro = erro.Length > TamanhoMaximoErro ? erro[..TamanhoMaximoErro] : erro;
        AtualizadaEm = agoraUtc;

        if (definitiva || Tentativas >= politica.MaximoDeTentativas)
        {
            Status = StatusMensagemEntrada.Falhou;
            return;
        }

        Status = StatusMensagemEntrada.Pendente;
        ProximoProcessamentoEm = agoraUtc + politica.EsperaAposTentativa(Tentativas);
    }

    private void GarantirProcessando()
    {
        if (Status != StatusMensagemEntrada.Processando)
        {
            throw new InvalidOperationException($"Mensagem {Wamid} está {Status}, e não em processamento.");
        }
    }
}
