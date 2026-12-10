namespace Atendente.Application.Relatorios;

/// <summary>
/// O mês de uma clínica em números: atendimento, funil, equipe, mensagens e custo da IA.
/// O mês segue o fuso da clínica: <see cref="Inicio"/> e <see cref="Fim"/> são os limites em UTC.
/// </summary>
public sealed record RelatorioMensal(
    Guid ClinicaId,
    string Clinica,
    DateOnly Mes,
    string FusoHorario,
    DateTimeOffset Inicio,
    DateTimeOffset Fim,
    int Conversas,
    LeadsDoMes Leads,
    AgendamentosDoMes Agendamentos,
    HandoffsDoMes Handoffs,
    TempoDeRespostaDoMes TempoDeResposta,
    MensagensDoMes Mensagens,
    IaDoMes Ia);

/// <param name="Novos">Pacientes que escreveram pela primeira vez no mês.</param>
/// <param name="Qualificados">Desses, os que já passaram da etapa Novo no funil.</param>
public sealed record LeadsDoMes(int Novos, int Qualificados);

/// <summary>Pedidos de agendamento feitos no mês, pelo status de hoje.</summary>
public sealed record AgendamentosDoMes(int Solicitados, int Pendentes, int Confirmados, int Cancelados);

/// <param name="DevolvidosPorTempoLimite">Ninguém da equipe assumiu a tempo e a conversa voltou ao agente.</param>
public sealed record HandoffsDoMes(int Total, int PeloAgente, int PorFalhaNoAtendimento, int DevolvidosPorTempoLimite);

/// <param name="Respostas">Quantas respostas entraram na média.</param>
/// <param name="MediaEmSegundos">Vazio quando não houve resposta no mês.</param>
public sealed record TempoDeRespostaDoMes(int Respostas, double? MediaEmSegundos);

/// <summary>Mensagens recebidas e enviadas, as enviadas pela categoria em que a Meta cobra.</summary>
public sealed record MensagensDoMes(int Recebidas, int Servico, int Utilidade, int Marketing, int Enviadas);

/// <param name="CustoEstimadoUsd">Pelos preços por token configurados na hora de cada chamada.</param>
public sealed record IaDoMes(long TokensEntrada, long TokensSaida, long TokensCacheLeitura, long TokensCacheEscrita, decimal CustoEstimadoUsd);
