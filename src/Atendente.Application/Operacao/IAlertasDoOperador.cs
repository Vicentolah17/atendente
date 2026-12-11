namespace Atendente.Application.Operacao;

/// <summary>Avisa o operador da plataforma de um problema que precisa de gente olhando.</summary>
public interface IAlertasDoOperador
{
    /// <summary>
    /// Entrega o alerta para envio e volta na hora: nunca espera o envio nem lança por causa dele,
    /// para um problema no canal de alertas não piorar o atendimento.
    /// </summary>
    void Alertar(Alerta alerta);
}
