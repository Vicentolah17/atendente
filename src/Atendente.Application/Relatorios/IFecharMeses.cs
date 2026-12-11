namespace Atendente.Application.Relatorios;

public interface IFecharMeses
{
    /// <summary>
    /// Grava o fechamento de cada mês já terminado da clínica do escopo que ainda não tem um.
    /// Chamado antes de apagar dados de pacientes. Devolve quantos meses foram fechados agora.
    /// </summary>
    Task<int> FecharPendentesAsync(CancellationToken cancellationToken);
}
