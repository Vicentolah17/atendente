using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Mensageria;

/// <summary>
/// Uma mensagem da conversa com o paciente, recebida ou enviada.
/// </summary>
public sealed class Mensagem : IPertenceAClinica
{
    public const int TamanhoMaximoTipo = 30;

    public const int TamanhoMaximoErro = 1000;

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    /// <summary>
    /// A conversa da mensagem. Fica vazia só quando não há conversa a que ligar: a mensagem fixa de
    /// falha enviada antes de a conversa ser gravada, ou respostas antigas do agente eco.
    /// </summary>
    public Guid? ConversaId { get; private set; }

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

    /// <summary>Tokens que a IA leu para gerar esta resposta. Só em mensagens escritas pelo agente.</summary>
    public int? TokensEntrada { get; private set; }

    /// <summary>Tokens que a IA escreveu nesta resposta. Só em mensagens escritas pelo agente.</summary>
    public int? TokensSaida { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset AtualizadaEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private Mensagem()
    {
    }

    /// <summary>
    /// Mensagem que o paciente mandou. Herda a clínica da conversa, como a conversa herda a do paciente.
    /// </summary>
    /// <param name="tipo">Tipo na Meta: text, image, audio...</param>
    /// <param name="conteudo">O texto, ou uma descrição curta quando não é texto.</param>
    public static Mensagem CriarRecebida(Conversa conversa, string wamid, string tipo, string conteudo, DateTimeOffset enviadaEm)
    {
        ArgumentNullException.ThrowIfNull(conversa);
        ArgumentException.ThrowIfNullOrWhiteSpace(tipo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tipo.Length, TamanhoMaximoTipo, nameof(tipo));
        ArgumentNullException.ThrowIfNull(conteudo);

        var instante = enviadaEm.ToUniversalTime();

        return new Mensagem
        {
            Id = Guid.CreateVersion7(instante),
            ClinicaId = conversa.ClinicaId,
            ConversaId = conversa.Id,
            Direcao = DirecaoMensagem.Entrada,
            Tipo = tipo,
            Conteudo = conteudo,
            Wamid = ValidarWamid(wamid),
            CriadaEm = instante,
            AtualizadaEm = instante,
        };
    }

    /// <summary>Texto que a Cloud API aceitou enviar, identificado pelo wamid que ela devolveu.</summary>
    public static Mensagem CriarTextoEnviado(string wamid, string texto, DateTimeOffset agora, Conversa? conversa = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);

        var agoraUtc = agora.ToUniversalTime();

        return new Mensagem
        {
            Id = Guid.CreateVersion7(agoraUtc),
            ClinicaId = conversa?.ClinicaId ?? Guid.Empty,
            ConversaId = conversa?.Id,
            Direcao = DirecaoMensagem.Saida,
            Tipo = "text",
            Conteudo = texto,
            Wamid = ValidarWamid(wamid),
            StatusEntrega = Mensageria.StatusEntrega.Aceita,
            CriadaEm = agoraUtc,
            AtualizadaEm = agoraUtc,
        };
    }

    /// <summary>Guarda o consumo da IA para gerar esta resposta. É a base do custo por clínica.</summary>
    public void RegistrarTokens(int entrada, int saida)
    {
        if (Direcao != DirecaoMensagem.Saida)
        {
            throw new InvalidOperationException($"Mensagem {Wamid} veio do paciente: não consome tokens da IA.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(entrada);
        ArgumentOutOfRangeException.ThrowIfNegative(saida);

        TokensEntrada = entrada;
        TokensSaida = saida;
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

    private static string ValidarWamid(string wamid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(wamid.Length, MensagemEntrada.TamanhoMaximoWamid, nameof(wamid));

        return wamid;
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
