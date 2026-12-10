namespace Atendente.Application.WhatsApp;

/// <summary>
/// Uma mensagem de template aprovado na Meta: o nome, o idioma em que foi aprovado e os valores
/// das variáveis do corpo, na ordem ({{1}}, {{2}}...).
/// </summary>
public sealed record TemplateWhatsApp(string Nome, string Idioma, IReadOnlyList<string> ParametrosDoCorpo);
