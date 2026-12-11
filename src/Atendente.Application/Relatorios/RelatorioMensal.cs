using Atendente.Domain.Uso;

namespace Atendente.Application.Relatorios;

/// <summary>
/// O mês de uma clínica em números: atendimento, funil, equipe, mensagens e custo da IA.
/// O mês segue o fuso da clínica: <see cref="Inicio"/> e <see cref="Fim"/> são os limites em UTC.
/// </summary>
/// <param name="FechadoEm">
/// Quando o mês foi fechado. Mês fechado traz leads, agendamentos, handoffs e tempo de resposta
/// como estavam nesse momento; vazio, os números são calculados agora.
/// </param>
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
    IaDoMes Ia,
    DateTimeOffset? FechadoEm);

/// <summary>Mensagens recebidas e enviadas, as enviadas pela categoria em que a Meta cobra.</summary>
public sealed record MensagensDoMes(int Recebidas, int Servico, int Utilidade, int Marketing, int Enviadas);

/// <param name="CustoEstimadoUsd">Pelos preços por token configurados na hora de cada chamada.</param>
public sealed record IaDoMes(long TokensEntrada, long TokensSaida, long TokensCacheLeitura, long TokensCacheEscrita, decimal CustoEstimadoUsd);
