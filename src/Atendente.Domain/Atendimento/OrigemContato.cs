namespace Atendente.Domain.Atendimento;

/// <summary>Por onde o paciente chegou até a clínica. Entra nas métricas de leads.</summary>
public enum OrigemContato
{
    /// <summary>Escreveu direto para o número da clínica.</summary>
    WhatsApp,

    /// <summary>Veio de um anúncio que abre a conversa no WhatsApp.</summary>
    Anuncio,
}
