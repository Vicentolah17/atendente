namespace Atendente.Domain.Uso;

/// <summary>
/// Os números do mês que saem dos registros de pacientes: leads, agendamentos, handoffs e tempo de
/// resposta. Calculados enquanto os dados existem e guardados no <see cref="FechamentoMensal"/>.
/// </summary>
public sealed record MovimentoDoMes(
    LeadsDoMes Leads,
    AgendamentosDoMes Agendamentos,
    HandoffsDoMes Handoffs,
    TempoDeRespostaDoMes TempoDeResposta);

/// <param name="Novos">Pacientes que escreveram pela primeira vez no mês.</param>
/// <param name="Qualificados">Desses, os que já passaram da etapa Novo no funil.</param>
public sealed record LeadsDoMes(int Novos, int Qualificados);

/// <summary>Pedidos de agendamento feitos no mês, pelo status de quando foram contados.</summary>
public sealed record AgendamentosDoMes(int Solicitados, int Pendentes, int Confirmados, int Cancelados);

/// <param name="PorLimiteDeGasto">A clínica passou do limite de gasto diário e a equipe assumiu.</param>
/// <param name="DevolvidosPorTempoLimite">Ninguém da equipe assumiu a tempo e a conversa voltou ao agente.</param>
public sealed record HandoffsDoMes(int Total, int PeloAgente, int PorFalhaNoAtendimento, int PorLimiteDeGasto, int DevolvidosPorTempoLimite);

/// <param name="Respostas">Quantas respostas entraram na média.</param>
/// <param name="MediaEmSegundos">Vazio quando não houve resposta no mês.</param>
public sealed record TempoDeRespostaDoMes(int Respostas, double? MediaEmSegundos);
