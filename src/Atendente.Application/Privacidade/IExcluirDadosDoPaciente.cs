namespace Atendente.Application.Privacidade;

public interface IExcluirDadosDoPaciente
{
    /// <summary>Apaga de vez o paciente da clínica do escopo e tudo o que é dele.</summary>
    /// <returns>false se o paciente não existe nesta clínica.</returns>
    Task<bool> ExecutarAsync(Guid pacienteId, MotivoDaExclusao motivo, CancellationToken cancellationToken);
}
