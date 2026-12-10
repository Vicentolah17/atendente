using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Uso;

/// <summary>
/// Quanto uma clínica usou num mês: conversas, mensagens por categoria da Meta, tokens da IA e o
/// custo estimado da IA. Base do controle de custo e do relatório mensal.
/// </summary>
/// <remarks>
/// Uma linha por clínica e mês. Os números só crescem, e a soma é feita pelo banco numa operação
/// só (veja o registro de uso na Infrastructure): dois workers somando ao mesmo tempo não perdem
/// nenhuma parcela.
/// </remarks>
public sealed class UsoMensal : IPertenceAClinica
{
    public Guid Id { get; private set; }

    public Guid ClinicaId { get; private set; }

    /// <summary>Primeiro dia do mês, no fuso da clínica.</summary>
    public DateOnly Mes { get; private set; }

    /// <summary>Conversas iniciadas no mês.</summary>
    public int Conversas { get; private set; }

    public int MensagensRecebidas { get; private set; }

    /// <summary>Respostas livres dentro da janela de 24 horas.</summary>
    public int MensagensServico { get; private set; }

    public int MensagensUtilidade { get; private set; }

    public int MensagensMarketing { get; private set; }

    /// <summary>Tokens de entrada lidos sem cache.</summary>
    public long TokensEntrada { get; private set; }

    public long TokensSaida { get; private set; }

    public long TokensCacheLeitura { get; private set; }

    public long TokensCacheEscrita { get; private set; }

    /// <summary>Custo estimado da IA, em dólares, pelos preços configurados na hora de cada chamada.</summary>
    public decimal CustoEstimadoIaUsd { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset AtualizadoEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private UsoMensal()
    {
    }

    /// <summary>O mês de um instante já convertido para o fuso da clínica.</summary>
    public static DateOnly MesDe(DateTimeOffset horarioLocal) => new(horarioLocal.Year, horarioLocal.Month, 1);

    public long TotalDeTokens => TokensEntrada + TokensSaida + TokensCacheLeitura + TokensCacheEscrita;

    public int MensagensEnviadas => MensagensServico + MensagensUtilidade + MensagensMarketing;
}
