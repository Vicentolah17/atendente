namespace Atendente.Infrastructure.Operacao;

/// <summary>Por onde o texto do alerta chega ao operador.</summary>
public interface ICanalDeAlertas
{
    Task EnviarAsync(string texto, CancellationToken cancellationToken);
}
