namespace Atendente.Application.Relatorios;

public interface IGerarRelatorioMensal
{
    /// <summary>O relatório de um mês da clínica do escopo. O mês corrente vem com os números até agora.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Ano ou mês fora do calendário.</exception>
    Task<RelatorioMensal> ExecutarAsync(int ano, int mes, CancellationToken cancellationToken);
}
