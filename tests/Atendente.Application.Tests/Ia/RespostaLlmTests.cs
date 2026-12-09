using System.Text.Json;
using Atendente.Application.Ia;

namespace Atendente.Application.Tests.Ia;

public class RespostaLlmTests
{
    [Fact]
    public void Texto_VariosBlocosDeTexto_JuntaNaOrdemComLinhaEmBranco()
    {
        var resposta = Resposta(new PensamentoLlm("", "assinatura"), new TextoLlm("Olá!"), new TextoLlm("Como posso ajudar?"));

        Assert.Equal("Olá!\n\nComo posso ajudar?", resposta.Texto);
    }

    [Fact]
    public void Texto_SoPedidoDeFerramenta_FicaVazio()
    {
        var resposta = Resposta(new UsoDeFerramentaLlm("toolu_1", "consultar_horarios", JsonSerializer.SerializeToElement(new { })));

        Assert.Equal(string.Empty, resposta.Texto);
    }

    [Fact]
    public void UsosDeFerramenta_BlocosMisturados_DevolveSoOsPedidosNaOrdem()
    {
        var entrada = JsonSerializer.SerializeToElement(new { });
        var resposta = Resposta(
            new UsoDeFerramentaLlm("toolu_1", "consultar_horarios", entrada),
            new TextoLlm("Um momento."),
            new UsoDeFerramentaLlm("toolu_2", "consultar_informacoes_clinica", entrada));

        Assert.Equal(["toolu_1", "toolu_2"], resposta.UsosDeFerramenta.Select(u => u.Id));
    }

    [Fact]
    public void TotalEntrada_ComCache_SomaLidoGravadoESemCache()
    {
        Assert.Equal(3500, new UsoDeTokens(1200, 85, CacheLeitura: 2000, CacheEscrita: 300).TotalEntrada);
    }

    [Fact]
    public void DoUsuario_Texto_CriaMensagemDoUsuarioComUmBlocoDeTexto()
    {
        var mensagem = MensagemLlm.DoUsuario("Oi");

        Assert.Equal(PapelLlm.Usuario, mensagem.Papel);
        Assert.Equal("Oi", Assert.IsType<TextoLlm>(Assert.Single(mensagem.Conteudo)).Texto);
    }

    private static RespostaLlm Resposta(params BlocoLlm[] conteudo) =>
        new("msg_1", "claude-haiku-5-5", conteudo, MotivoParada.Fim, new UsoDeTokens(10, 5));
}
