namespace Atendente.Domain.Uso;

/// <summary>
/// Categoria em que a Meta cobra uma mensagem enviada. Resposta livre dentro da janela de 24 horas
/// é serviço; fora dela, só template aprovado, que é de utilidade ou de marketing.
/// </summary>
/// <remarks>A categoria de autenticação (códigos de acesso) não é usada por uma clínica.</remarks>
public enum CategoriaMeta
{
    Servico,

    Utilidade,

    Marketing,
}
