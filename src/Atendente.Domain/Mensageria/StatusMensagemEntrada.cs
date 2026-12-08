namespace Atendente.Domain.Mensageria;

/// <summary>
/// Etapas de uma mensagem na fila de entrada.
/// </summary>
public enum StatusMensagemEntrada
{
    /// <summary>Gravada pelo webhook, esperando o worker.</summary>
    Pendente,

    /// <summary>Um worker pegou a mensagem e está cuidando dela.</summary>
    Processando,

    /// <summary>Respondida com sucesso.</summary>
    Processada,

    /// <summary>Esgotou as tentativas sem sucesso.</summary>
    Falhou,
}
