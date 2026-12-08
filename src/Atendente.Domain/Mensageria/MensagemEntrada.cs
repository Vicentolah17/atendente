namespace Atendente.Domain.Mensageria;

/// <summary>
/// Mensagem recebida pelo webhook do WhatsApp e guardada para o worker processar depois.
/// O webhook só grava e responde: o trabalho pesado (IA, envio) acontece fora da requisição.
/// </summary>
public sealed class MensagemEntrada
{
    public const int TamanhoMaximoWamid = 256;

    public Guid Id { get; private set; }

    /// <summary>Id da mensagem na Meta. Único: a Meta reenvia o mesmo webhook se não recebe 200 a tempo.</summary>
    public string Wamid { get; private set; } = string.Empty;

    /// <summary>JSON da mensagem como a Meta mandou, sem interpretação. Serve para reprocessar e investigar.</summary>
    public string PayloadBruto { get; private set; } = string.Empty;

    public StatusMensagemEntrada Status { get; private set; }

    public int Tentativas { get; private set; }

    /// <summary>A partir de quando o worker pode pegar a mensagem. Avança a cada nova tentativa.</summary>
    public DateTimeOffset ProximoProcessamentoEm { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset AtualizadaEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private MensagemEntrada()
    {
    }

    public static MensagemEntrada Criar(string wamid, string payloadBruto, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadBruto);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(wamid.Length, TamanhoMaximoWamid, nameof(wamid));

        // O Postgres guarda timestamptz em UTC; o Npgsql recusa offsets diferentes de zero.
        var agoraUtc = agora.ToUniversalTime();

        return new MensagemEntrada
        {
            Id = Guid.CreateVersion7(agoraUtc),
            Wamid = wamid,
            PayloadBruto = payloadBruto,
            Status = StatusMensagemEntrada.Pendente,
            Tentativas = 0,
            ProximoProcessamentoEm = agoraUtc,
            CriadaEm = agoraUtc,
            AtualizadaEm = agoraUtc,
        };
    }
}
