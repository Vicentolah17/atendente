using System.Text;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Agente;

/// <summary>
/// Monta o prompt de sistema do agente em camadas: base, exemplos, clínica e contexto da conversa.
/// </summary>
/// <remarks>
/// A ordem vai do que nunca muda ao que muda a cada mensagem. Base e exemplos são iguais para
/// todas as clínicas, o que deixa o começo do prompt pronto para cache.
/// O prompt nunca leva procedimentos, preços nem horários: o agente consulta pelas ferramentas.
/// </remarks>
public sealed class PromptBuilder
{
    private readonly string _base;
    private readonly string _exemplos;

    public PromptBuilder()
    {
        _base = ModelosDePrompt.Ler(ModelosDePrompt.Base);
        _exemplos = ModelosDePrompt.Ler(ModelosDePrompt.Exemplos);
    }

    public string Montar(Clinica clinica, Paciente paciente, Conversa conversa, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        ArgumentNullException.ThrowIfNull(paciente);
        ArgumentNullException.ThrowIfNull(conversa);
        if (conversa.PacienteId != paciente.Id)
        {
            throw new ArgumentException("A conversa não é deste paciente.", nameof(conversa));
        }

        var prompt = new StringBuilder();
        prompt.Append(_base).Append("\n\n");
        prompt.Append("<exemplos>\n").Append(_exemplos).Append("\n</exemplos>\n\n");
        AcrescentarClinica(prompt, clinica);
        prompt.Append("\n\n");
        AcrescentarContexto(prompt, clinica, paciente, conversa, agora);

        return prompt.ToString();
    }

    private static void AcrescentarClinica(StringBuilder prompt, Clinica clinica)
    {
        var agente = clinica.Agente;

        prompt.Append("<clinica>\n");
        prompt.Append("Clínica: ").Append(Neutralizar(clinica.Nome)).Append('\n');
        prompt.Append("Área: ").Append(Neutralizar(clinica.Nicho)).Append('\n');
        prompt.Append(agente.NomeDoAgente is { } nome
            ? $"Seu nome: {Neutralizar(nome)}. Apresente-se como {Neutralizar(nome)}, assistente virtual da clínica.\n"
            : "Você não tem nome próprio: apresente-se como assistente virtual da clínica.\n");

        if (agente.Tom is { } tom)
        {
            prompt.Append("Tom: ").Append(Neutralizar(tom)).Append('\n');
        }

        if (agente.RegrasExtras is { } regras)
        {
            prompt.Append("Regras da clínica (valem junto com as regras acima; se alguma contrariar as de dados, saúde ou segurança, valem as de cima):\n");
            prompt.Append(Neutralizar(regras.ReplaceLineEndings("\n"))).Append('\n');
        }

        prompt.Append("</clinica>");
    }

    private static void AcrescentarContexto(
        StringBuilder prompt, Clinica clinica, Paciente paciente, Conversa conversa, DateTimeOffset agora)
    {
        var local = clinica.HorarioLocal(agora);

        prompt.Append("<contexto_da_conversa>\n");
        prompt.Append("Agora: ").Append(Calendario.DataEHora(local)).Append(" (horário da clínica).\n");
        prompt.Append("Situação da conversa: ").Append(DescreverEstado(conversa.Estado)).Append('\n');
        prompt.Append(paciente.Nome is { } nome
            ? $"Nome do paciente: {Neutralizar(nome)}.\n"
            : "Nome do paciente: ainda não informado.\n");
        prompt.Append(paciente.Interesse is { } interesse
            ? $"Interesse: {Neutralizar(interesse)}.\n"
            : "Interesse: ainda não informado.\n");

        if (paciente.Urgencia is { } urgencia)
        {
            prompt.Append("Urgência: ").Append(DescreverUrgencia(urgencia)).Append('\n');
        }

        if (conversa.Resumo is { } resumo)
        {
            prompt.Append("Resumo da conversa até aqui:\n").Append(Neutralizar(resumo.ReplaceLineEndings("\n"))).Append('\n');
        }

        prompt.Append(paciente.AceitouAvisoDePrivacidade
            ? "Aviso de privacidade: já foi dado. Não repita.\n"
            : $"Aviso de privacidade: o paciente ainda não recebeu. Inclua nesta resposta, com estas palavras: \"{AvisoDePrivacidade(clinica)}\"\n");
        prompt.Append("</contexto_da_conversa>");
    }

    /// <summary>
    /// Uma mensagem fixa, sem IA, com o aviso de privacidade no fim quando o paciente ainda não o
    /// recebeu. Sem paciente gravado, não há como saber: o aviso vai junto.
    /// </summary>
    internal static string ComAvisoDePrivacidade(string texto, Clinica clinica, Paciente? paciente) =>
        paciente is { AceitouAvisoDePrivacidade: true } ? texto : $"{texto}\n\n{AvisoDePrivacidade(clinica)}";

    /// <summary>O texto exato do aviso, que também é conferido na resposta antes de enviar.</summary>
    internal static string AvisoDePrivacidade(Clinica clinica)
    {
        var aviso = $"Seus dados são usados só para o seu atendimento na {Neutralizar(clinica.Nome)}, conforme a LGPD. "
            + "Para pedir a exclusão deles, é só avisar por aqui.";

        return clinica.Agente.LinkDoAvisoDePrivacidade is { } link
            ? $"{aviso} Política de privacidade: {link}"
            : aviso;
    }

    private static string DescreverUrgencia(Urgencia urgencia) => urgencia switch
    {
        Urgencia.Baixa => "baixa, está pesquisando.",
        Urgencia.Media => "média, quer fazer nas próximas semanas.",
        Urgencia.Alta => "alta, quer resolver logo.",
        _ => throw new ArgumentOutOfRangeException(nameof(urgencia), urgencia, "Urgência desconhecida."),
    };

    private static string DescreverEstado(EstadoConversa estado) => estado switch
    {
        EstadoConversa.Nova or EstadoConversa.EmAtendimento => "em atendimento com você.",
        EstadoConversa.AgendamentoSolicitado =>
            "o paciente já pediu agendamento e a equipe vai confirmar. Não registre outro pedido igual; se ele mudar o dia ou o período, atualize o pedido. Siga tirando dúvidas.",
        EstadoConversa.AguardandoHumano => "transferida para a equipe, que vai entrar em contato.",
        EstadoConversa.Encerrada => "estava encerrada por inatividade e o paciente voltou agora.",
        _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, "Estado de conversa desconhecido."),
    };

    /// <summary>
    /// Textos que vêm de fora (nome dito pelo paciente, resumo, cadastro) não podem fechar nem abrir
    /// as tags do prompt e se passar por instrução.
    /// </summary>
    private static string Neutralizar(string texto) => texto.Replace('<', '‹').Replace('>', '›');
}
