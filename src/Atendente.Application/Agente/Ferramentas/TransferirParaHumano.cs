using System.Text.Json;
using Atendente.Application.Ia;
using Atendente.Domain.Atendimento;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// Passa a conversa para a equipe da clínica: abre o handoff e o agente fica em silêncio até a
/// conversa voltar para ele. Como as outras ferramentas, a gravação acontece junto com a resposta.
/// </summary>
public sealed class TransferirParaHumano : IFerramentaDoAgente
{
    public const string Nome = "transferir_para_humano";

    public const string ProximoPasso =
        "Avise o paciente, na resposta, que a equipe da clínica vai entrar em contato em breve. " +
        "Depois desta resposta você não fala mais nesta conversa até a equipe devolvê-la.";

    /// <summary>
    /// Com o telefone principal cadastrado, o paciente fica sabendo de qual número a equipe vai chamar
    /// e não estranha uma mensagem de outro número.
    /// </summary>
    public static string ProximoPassoComTelefone(string telefone) =>
        $"Avise o paciente, na resposta, que a equipe da clínica vai entrar em contato em breve pelo número {telefone}, " +
        "o WhatsApp principal da clínica, para ele não estranhar a mensagem de outro número. " +
        "Depois desta resposta você não fala mais nesta conversa até a equipe devolvê-la.";

    public FerramentaLlm Definicao { get; } = new(
        Nome,
        "Transfere a conversa para a equipe da clínica. Use quando o paciente pedir para falar com uma pessoa, " +
        "quando faltar um dado que só a equipe tem e o paciente aceitar, em reclamação, emergência, queixa depois de " +
        "procedimento, remarcação ou cancelamento de consulta já marcada, ou assunto que você não pode resolver. " +
        "Depois de transferir, você só manda a resposta desta vez avisando que a equipe vai entrar em contato.",
        JsonDasFerramentas.Esquema(new
        {
            type = "object",
            properties = new
            {
                motivo = new
                {
                    type = "string",
                    description = "Por que transferir, em poucas palavras, como \"paciente pergunta sobre estacionamento\".",
                },
                resumo = new
                {
                    type = "string",
                    description = "Para a recepção: quem é o paciente, o que ele quer e o que já foi conversado, em até 3 frases. " +
                        "Sem diagnóstico e sem dados de saúde além do necessário para entender o pedido.",
                },
            },
            required = new[] { "motivo", "resumo" },
        }));

    public Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        var motivo = JsonDasFerramentas.TextoOpcional(entrada, "motivo")
            ?? throw new EntradaInvalidaException("Informe o motivo da transferência.");
        var resumo = JsonDasFerramentas.TextoOpcional(entrada, "resumo")
            ?? throw new EntradaInvalidaException("Escreva o resumo da conversa para a recepção.");

        if (motivo.Length > Handoff.TamanhoMaximoMotivo || resumo.Length > Handoff.TamanhoMaximoResumo)
        {
            throw new EntradaInvalidaException(
                $"Texto longo demais: motivo até {Handoff.TamanhoMaximoMotivo} caracteres e resumo até {Handoff.TamanhoMaximoResumo}.");
        }

        var proximoPasso = contexto.Clinica.TelefonePrincipal is { } telefone
            ? ProximoPassoComTelefone(JsonDasFerramentas.Telefone(telefone))
            : ProximoPasso;

        var conversa = contexto.Conversa;
        if (conversa.Estado == EstadoConversa.AguardandoHumano)
        {
            // Já está com a equipe (a IA pediu duas vezes no mesmo atendimento): nada a fazer.
            return Task.FromResult(JsonDasFerramentas.Escrever(new { Situacao = "ja_estava_com_a_equipe", ProximoPasso = proximoPasso }));
        }

        conversa.TransferirParaHumano(motivo, contexto.Agora, resumo, OrigemHandoff.Agente);

        return Task.FromResult(JsonDasFerramentas.Escrever(new { Situacao = "transferida", ProximoPasso = proximoPasso }));
    }
}
