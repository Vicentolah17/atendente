using Atendente.Application.Recepcao;
using Atendente.Domain.Atendimento;

namespace Atendente.Application.Tests.Recepcao;

// As quatro variáveis do template de aviso: sempre preenchidas, numa linha só e com o resumo no limite.
public class TemplateDoAvisoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Template_PacienteCompleto_NomeTelefoneInteresseEResumoNaOrdem()
    {
        var paciente = NovoPaciente();
        paciente.InformarNome("Maria Fictícia");
        paciente.RegistrarInteresse("limpeza de pele");

        var template = AvisarRecepcao.Template(paciente, NovoHandoff(paciente, "Reclamação.", "Paciente quer reclamar do atendimento."));

        Assert.Equal(AvisarRecepcao.NomeDoTemplate, template.Nome);
        Assert.Equal(AvisarRecepcao.IdiomaDoTemplate, template.Idioma);
        Assert.Equal(["Maria Fictícia", "+5563900000001", "limpeza de pele", "Paciente quer reclamar do atendimento."], template.ParametrosDoCorpo);
    }

    [Fact]
    public void Template_SemNomeInteresseNemResumo_PreencheComNaoInformadoEUsaOMotivo()
    {
        var paciente = NovoPaciente();

        var template = AvisarRecepcao.Template(paciente, NovoHandoff(paciente, "O agente não conseguiu responder.", resumo: null));

        Assert.Equal(
            [AvisarRecepcao.NaoInformado, "+5563900000001", AvisarRecepcao.NaoInformado, "O agente não conseguiu responder."],
            template.ParametrosDoCorpo);
    }

    [Fact]
    public void Template_ResumoComQuebrasDeLinha_FicaNumaLinhaSo()
    {
        var paciente = NovoPaciente();

        var template = AvisarRecepcao.Template(paciente, NovoHandoff(paciente, "Reclamação.", "Quer reclamar.\n\n\tE pediu   retorno hoje."));

        Assert.Equal("Quer reclamar. E pediu retorno hoje.", template.ParametrosDoCorpo[3]);
    }

    [Fact]
    public void Template_ResumoLongo_CortaNoLimiteComReticencias()
    {
        var paciente = NovoPaciente();

        var template = AvisarRecepcao.Template(paciente, NovoHandoff(paciente, "Reclamação.", new string('a', 900)));

        var resumo = template.ParametrosDoCorpo[3];
        Assert.Equal(AvisarRecepcao.TamanhoMaximoResumoNoAviso, resumo.Length);
        Assert.EndsWith("…", resumo);
    }

    private static Paciente NovoPaciente() => Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);

    private static Handoff NovoHandoff(Paciente paciente, string motivo, string? resumo)
    {
        var conversa = Conversa.Iniciar(paciente, Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        return conversa.TransferirParaHumano(motivo, Agora, resumo);
    }
}
