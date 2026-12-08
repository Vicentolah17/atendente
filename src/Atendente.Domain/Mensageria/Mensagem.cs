using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Mensageria;

/// <summary>
/// Uma mensagem da conversa com o paciente. Por enquanto só as enviadas são registradas,
/// para acompanhar a entrega. A ligação com a conversa e a contagem de tokens chegam nas próximas fases.
/// </summary>
public sealed class Mensagem : IPertenceAClinica
{
    public const int TamanhoMaximoTipo = 30;

    public const int TamanhoMaximoErro = 1000;

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    public DirecaoMensagem Direcao { get; private set; }

    /// <summary>Tipo na Meta: text, image, audio...</summary>
    public string Tipo { get; private set; } = string.Empty;

    public string Conteudo { get; private set; } = string.Empty;

    /// <summary>Id da mensagem na Meta. É por ele que os webhooks de status chegam até aqui.</summary>
    public string Wamid { get; private set; } = string.Empty;

    /// <summary>Só para mensagens de saída: até onde a mensagem chegou.</summary>
    public StatusEntrega? StatusEntrega { get; private set; }

    /// <summary>Motivo informado pela Meta quando a entrega falha.</summary>
    public string? ErroEntrega { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset AtualizadaEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private Mensagem()
    {
    }

    /// <summary>Texto que a Cloud API aceitou enviar, identificado pelo wamid que ela devolveu.</summary>
    public static Mensagem CriarTextoEnviado(string wamid, string texto, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(wamid.Length, MensagemEntrada.TamanhoMaximoWamid, nameof(wamid));
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);

        var agoraUtc = agora.ToUniversalTime();

        return new Mensagem
        {
            Id = Guid.CreateVersion7(agoraUtc),
            Direcao = DirecaoMensagem.Saida,
            Tipo = "text",
            Conteudo = texto,
            Wamid = wamid,
            StatusEntrega = Mensageria.StatusEntrega.Aceita,
            CriadaEm = agoraUtc,
            AtualizadaEm = agoraUtc,
        };
    }

    /// <summary>
    /// Aplica o status avisado pela Meta. Os webhooks podem chegar fora de ordem ("read" antes de
    /// "delivered"), então o status só avança: nunca volta para uma etapa anterior.
    /// </summary>
    /// <returns>true se o status mudou.</returns>
    public bool AtualizarStatusEntrega(StatusEntrega novo, DateTimeOffset agora, string? erro = null)
    {
        if (Direcao != DirecaoMensagem.Saida || StatusEntrega is null)
        {
            throw new InvalidOperationException($"Mensagem {Wamid} não foi enviada por nós e não tem status de entrega.");
        }

        if (!PodeIrPara(StatusEntrega.Value, novo))
        {
            return false;
        }

        StatusEntrega = novo;
        ErroEntrega = novo == Mensageria.StatusEntrega.Falhou && erro is not null
            ? (erro.Length > TamanhoMaximoErro ? erro[..TamanhoMaximoErro] : erro)
            : null;
        AtualizadaEm = agora.ToUniversalTime();
        return true;
    }

    private static bool PodeIrPara(StatusEntrega atual, StatusEntrega novo) => (atual, novo) switch
    {
        // Falha é final, e uma mensagem lida evidentemente foi entregue.
        (Mensageria.StatusEntrega.Falhou, _) => false,
        (Mensageria.StatusEntrega.Lida, Mensageria.StatusEntrega.Falhou) => false,
        (_, Mensageria.StatusEntrega.Falhou) => true,
        _ => novo > atual,
    };
}
