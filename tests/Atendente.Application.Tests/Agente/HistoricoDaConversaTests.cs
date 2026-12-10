using Atendente.Application.Agente;
using Atendente.Application.Ia;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;

namespace Atendente.Application.Tests.Agente;

// As regras puras do histórico. A leitura do banco e o resumo têm teste de integração.
public class HistoricoDaConversaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static readonly Conversa Conversa =
        Conversa.Iniciar(Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora), Agora);

    private int _sequencia;

    [Fact]
    public void ParaTurnos_PacienteEAtendenteAlternados_ViramTurnosNaOrdem()
    {
        var turnos = HistoricoDaConversa.ParaTurnos([DoPaciente("Oi"), DoAtendente("Olá! Como posso ajudar?"), DoPaciente("Quanto custa a limpeza?")]);

        Assert.Equal([PapelLlm.Usuario, PapelLlm.Assistente, PapelLlm.Usuario], turnos.Select(t => t.Papel));
        Assert.Equal("Olá! Como posso ajudar?", Assert.IsType<TextoLlm>(Assert.Single(turnos[1].Conteudo)).Texto);
    }

    [Fact]
    public void ParaTurnos_MensagensSeguidasDoPaciente_FicamNumTurnoComUmBlocoCada()
    {
        var turnos = HistoricoDaConversa.ParaTurnos([DoPaciente("Oi"), DoPaciente("tudo bem?"), DoPaciente("quanto custa a limpeza de pele?")]);

        var turno = Assert.Single(turnos);
        Assert.Equal(["Oi", "tudo bem?", "quanto custa a limpeza de pele?"], turno.Conteudo.Cast<TextoLlm>().Select(t => t.Texto));
    }

    [Fact]
    public void ParaTurnos_ComecaPeloAtendente_DescartaAteAPrimeiraDoPaciente()
    {
        var turnos = HistoricoDaConversa.ParaTurnos([DoAtendente("Resposta antiga"), DoPaciente("Oi de novo")]);

        Assert.Equal("Oi de novo", Assert.IsType<TextoLlm>(Assert.Single(Assert.Single(turnos).Conteudo)).Texto);
    }

    [Fact]
    public void ParaTurnos_TerminaNoAtendente_LancaInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => HistoricoDaConversa.ParaTurnos([DoPaciente("Oi"), DoAtendente("Olá!")]));
    }

    [Fact]
    public void ParaTurnos_SemMensagens_LancaInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => HistoricoDaConversa.ParaTurnos([]));
    }

    [Theory]
    [InlineData("audio", "", "[O paciente mandou um áudio, que o atendimento não consegue abrir.]")]
    [InlineData("image", "foto da mancha", "[O paciente mandou uma imagem, que o atendimento não consegue abrir.] foto da mancha")]
    [InlineData("reaction", "", "[O paciente mandou uma mensagem do tipo reaction, que o atendimento não consegue abrir.]")]
    [InlineData("text", "Oi", "Oi")]
    public void Texto_TipoDaMensagem_DescreveMidiaEMantemTexto(string tipo, string conteudo, string esperado)
    {
        var mensagem = Mensagem.CriarRecebida(Conversa, $"wamid.historico-{tipo}", tipo, conteudo, Agora);

        Assert.Equal(esperado, HistoricoDaConversa.Texto(mensagem));
    }

    [Fact]
    public void PontoDeCorte_AteOLimite_NaoResume()
    {
        Assert.Equal(0, HistoricoDaConversa.PontoDeCorte(Alternadas(HistoricoDaConversa.LimiteSemResumo)));
    }

    [Fact]
    public void PontoDeCorte_AcimaDoLimite_DeixaAsMaisRecentesComecandoPeloPaciente()
    {
        var mensagens = Alternadas(HistoricoDaConversa.LimiteSemResumo + 1);

        var corte = HistoricoDaConversa.PontoDeCorte(mensagens);

        // 31 mensagens: cortar em 11 deixaria 20, mas a 11ª é do atendente; o corte anda para a 12ª.
        Assert.Equal(12, corte);
        Assert.Equal(DirecaoMensagem.Entrada, mensagens[corte].Direcao);
        Assert.True(mensagens.Count - corte <= HistoricoDaConversa.MensagensNoHistorico);
    }

    [Fact]
    public void PontoDeCorte_MensagensDoMesmoInstante_NaoSaoSeparadas()
    {
        var mensagens = Alternadas(HistoricoDaConversa.LimiteSemResumo + 1);
        var corteSemEmpate = HistoricoDaConversa.PontoDeCorte(mensagens);

        // A mensagem do paciente no corte chega no mesmo instante da anterior.
        mensagens[corteSemEmpate] = Mensagem.CriarRecebida(Conversa, "wamid.empate", "text", "junto", mensagens[corteSemEmpate - 1].CriadaEm);

        var corte = HistoricoDaConversa.PontoDeCorte(mensagens);

        Assert.True(corte > corteSemEmpate);
        Assert.NotEqual(mensagens[corte - 1].CriadaEm, mensagens[corte].CriadaEm);
    }

    // Paciente, atendente, paciente...: a última é sempre do paciente quando a quantidade é ímpar.
    private List<Mensagem> Alternadas(int quantidade) =>
        [.. Enumerable.Range(0, quantidade).Select(i => i % 2 == 0 ? DoPaciente($"pergunta {i}") : DoAtendente($"resposta {i}"))];

    private Mensagem DoPaciente(string texto) =>
        Mensagem.CriarRecebida(Conversa, $"wamid.historico-{++_sequencia}", "text", texto, Agora.AddSeconds(_sequencia));

    private Mensagem DoAtendente(string texto) =>
        Mensagem.CriarTextoEnviado($"wamid.historico-{++_sequencia}", texto, Agora.AddSeconds(_sequencia), Conversa);
}
