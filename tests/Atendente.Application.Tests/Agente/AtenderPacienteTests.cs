using Atendente.Application.Agente;
using Atendente.Application.Ia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Tests.Agente;

// A regra do texto que vai para o paciente. O atendimento completo tem teste de integração.
public class AtenderPacienteTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static readonly Clinica Clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

    private static readonly string Aviso = PromptBuilder.AvisoDePrivacidade(Clinica);

    [Fact]
    public void TextoParaEnviar_PrimeiroContatoSemAviso_AcrescentaOAviso()
    {
        var texto = AtenderPaciente.TextoParaEnviar(Resposta("Olá! Como posso ajudar?"), Clinica, PacienteNovo());

        Assert.Equal($"Olá! Como posso ajudar?\n\n{Aviso}", texto);
    }

    [Fact]
    public void TextoParaEnviar_IaJaIncluiuOAviso_NaoRepete()
    {
        var resposta = $"Olá! {Aviso} Como posso ajudar?";

        Assert.Equal(resposta, AtenderPaciente.TextoParaEnviar(Resposta(resposta), Clinica, PacienteNovo()));
    }

    [Fact]
    public void TextoParaEnviar_AvisoJaDado_MandaSoAResposta()
    {
        var paciente = PacienteNovo();
        paciente.AceitarAvisoDePrivacidade(Agora);

        Assert.Equal("Temos horário sábado.", AtenderPaciente.TextoParaEnviar(Resposta("  Temos horário sábado.\n"), Clinica, paciente));
    }

    [Fact]
    public void TextoParaEnviar_RespostaLongaDemais_CortaNumEspacoECabeComOAviso()
    {
        var longa = string.Join(' ', Enumerable.Repeat("palavra", 1_000));

        var texto = AtenderPaciente.TextoParaEnviar(Resposta(longa), Clinica, PacienteNovo());

        Assert.True(texto.Length <= IWhatsAppGateway.TamanhoMaximoTexto);
        Assert.EndsWith($"palavra\n\n{Aviso}", texto, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(MotivoParada.LimiteDeTokens)]
    [InlineData(MotivoParada.Recusa)]
    [InlineData(MotivoParada.UsoDeFerramenta)]
    public void TextoParaEnviar_RespostaIncompleta_LancaFalhaDefinitiva(MotivoParada parada)
    {
        var erro = Assert.Throws<FalhaNaIaException>(
            () => AtenderPaciente.TextoParaEnviar(Resposta("Resposta pela metade", parada), Clinica, PacienteNovo()));

        Assert.False(erro.Transitoria);
    }

    [Fact]
    public void TextoParaEnviar_RespostaVazia_LancaFalhaDefinitiva()
    {
        Assert.False(Assert.Throws<FalhaNaIaException>(
            () => AtenderPaciente.TextoParaEnviar(Resposta("   "), Clinica, PacienteNovo())).Transitoria);
    }

    private static RespostaDoAgente Resposta(string texto, MotivoParada parada = MotivoParada.Fim) =>
        new(texto, parada, new UsoDeTokens(100, 10), Rodadas: 1, Modelo: "claude-haiku-5-5");

    private static Paciente PacienteNovo() => Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
}
