namespace Atendente.Domain.Atendimento;

/// <summary>
/// As transições permitidas entre os estados da conversa (seção 7 da arquitetura), num lugar só.
/// </summary>
/// <remarks>
/// Cada transição vale só com o seu motivo: a ida para EmAtendimento existe a partir de Nova,
/// de AguardandoHumano e de Encerrada, mas a recepção só devolve ao agente uma conversa que estava com ela.
/// AgendamentoSolicitado se comporta como EmAtendimento: o agente continua respondendo e a conversa
/// ainda pode ir para a equipe. Ficar no mesmo estado não é transição e não entra na tabela.
/// </remarks>
public static class MaquinaDeEstadosDaConversa
{
    private static readonly HashSet<(EstadoConversa De, MotivoTransicao Motivo, EstadoConversa Para)> Permitidas =
    [
        (EstadoConversa.Nova, MotivoTransicao.PrimeiraMensagem, EstadoConversa.EmAtendimento),
        (EstadoConversa.EmAtendimento, MotivoTransicao.PedidoDeAgendamento, EstadoConversa.AgendamentoSolicitado),
        (EstadoConversa.EmAtendimento, MotivoTransicao.TransferenciaParaHumano, EstadoConversa.AguardandoHumano),
        (EstadoConversa.AgendamentoSolicitado, MotivoTransicao.TransferenciaParaHumano, EstadoConversa.AguardandoHumano),
        (EstadoConversa.AguardandoHumano, MotivoTransicao.RecepcaoEncerrou, EstadoConversa.EmAtendimento),
        (EstadoConversa.AguardandoHumano, MotivoTransicao.TempoLimiteDoHandoff, EstadoConversa.EmAtendimento),
        (EstadoConversa.Encerrada, MotivoTransicao.PacienteVoltou, EstadoConversa.EmAtendimento),

        // Qualquer estado aberto encerra depois de 24 horas sem mensagem.
        (EstadoConversa.Nova, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
        (EstadoConversa.EmAtendimento, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
        (EstadoConversa.AgendamentoSolicitado, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
        (EstadoConversa.AguardandoHumano, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
    ];

    /// <summary>Se a conversa pode ir de um estado para o outro por esse motivo.</summary>
    public static bool Permite(EstadoConversa de, MotivoTransicao motivo, EstadoConversa para) =>
        Permitidas.Contains((de, motivo, para));

    /// <summary>Se existe algum motivo que leve de um estado para o outro.</summary>
    public static bool Permite(EstadoConversa de, EstadoConversa para) =>
        Permitidas.Any(t => t.De == de && t.Para == para);
}
