namespace Atendente.Domain.Mensageria;

/// <summary>Uma mensagem reduzida ao que importa para medir o tempo de resposta.</summary>
public readonly record struct MensagemNoTempo(Guid ConversaId, DirecaoMensagem Direcao, DateTimeOffset CriadaEm);

/// <summary>
/// Quanto o paciente espera por uma resposta: o tempo entre a última mensagem dele e a mensagem
/// enviada logo em seguida, na mesma conversa.
/// </summary>
/// <remarks>
/// Conta a partir da última mensagem do paciente, e não da primeira de uma sequência. Mensagens
/// que ficaram sem resposta, como as escritas enquanto a conversa estava com a equipe, não entram:
/// se entrassem, umas poucas horas de espera pela equipe distorceriam a média do agente.
/// </remarks>
public sealed record TempoDeResposta(int Respostas, TimeSpan? Media)
{
    /// <param name="mensagens">As mensagens das conversas, em qualquer ordem.</param>
    /// <param name="inicio">Conta as respostas enviadas a partir daqui.</param>
    /// <param name="fim">Conta as respostas enviadas antes daqui.</param>
    public static TempoDeResposta Calcular(IEnumerable<MensagemNoTempo> mensagens, DateTimeOffset inicio, DateTimeOffset fim)
    {
        ArgumentNullException.ThrowIfNull(mensagens);

        var esperas = mensagens
            .GroupBy(m => m.ConversaId)
            .SelectMany(conversa =>
            {
                var emOrdem = conversa.OrderBy(m => m.CriadaEm).ToList();
                return emOrdem.Zip(emOrdem.Skip(1));
            })
            .Where(par => par.First.Direcao == DirecaoMensagem.Entrada
                && par.Second.Direcao == DirecaoMensagem.Saida
                && par.Second.CriadaEm >= inicio
                && par.Second.CriadaEm < fim)
            .Select(par => par.Second.CriadaEm - par.First.CriadaEm)
            .ToList();

        return esperas.Count == 0
            ? new TempoDeResposta(0, null)
            : new TempoDeResposta(esperas.Count, TimeSpan.FromTicks((long)esperas.Average(e => e.Ticks)));
    }
}
