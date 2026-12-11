using Atendente.Application;
using Atendente.Application.Agente;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Integration.Tests.Mensageria;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Agente;

// O agente com as peças de verdade (banco, prompt, histórico, ferramentas, contagem de uso);
// só a IA e o WhatsApp são falsos.
[Collection(ApiCollection.Nome)]
public class AtenderPacienteTests(ApiComPostgresFactory postgres)
{
    private const string Telefone = "5563900000001";

    private readonly IaFalsa _ia = new();

    private readonly WhatsAppFalso _whatsApp = new();

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExecutarAsync_PrimeiraMensagem_CriaPacienteEConversaEGravaAsDuasMensagens()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi, quanto custa a limpeza de pele?"));

        var (paciente, conversa, mensagens) = await Atendimento(fila);
        Assert.Equal(Telefone, paciente.Telefone);
        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        Assert.Equal(FilaDeTeste.Inicio + Conversa.DuracaoDaJanela, conversa.JanelaAbertaAte);
        Assert.Collection(
            mensagens,
            recebida =>
            {
                Assert.Equal(DirecaoMensagem.Entrada, recebida.Direcao);
                Assert.Equal("Oi, quanto custa a limpeza de pele?", recebida.Conteudo);
            },
            resposta =>
            {
                Assert.Equal(DirecaoMensagem.Saida, resposta.Direcao);
                Assert.Equal(Assert.Single(_whatsApp.Enviadas).Wamid, resposta.Wamid);
                Assert.Equal(1_200, resposta.TokensEntrada);
                Assert.Equal(80, resposta.TokensSaida);
            });
    }

    [Fact]
    public async Task ExecutarAsync_PrimeiraMensagem_RespondePeloNumeroDaClinicaComOAvisoDePrivacidade()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi"));

        var enviada = Assert.Single(_whatsApp.Enviadas);
        Assert.Equal(WebhookDeTeste.PhoneNumberId, enviada.PhoneNumberId);
        Assert.Equal(Telefone, enviada.Destinatario);
        Assert.StartsWith(IaFalsa.Saudacao, enviada.Texto, StringComparison.Ordinal);
        Assert.Contains("conforme a LGPD", enviada.Texto, StringComparison.Ordinal);
        Assert.True((await Atendimento(fila)).Paciente.AceitouAvisoDePrivacidade);
    }

    [Fact]
    public async Task ExecutarAsync_SegundaMensagem_MandaOHistoricoENaoRepeteOAviso()
    {
        var fila = await CriarFila();
        await Executar(fila, Texto("Oi", "wamid.agente-0001"));
        fila.Relogio.Avancar(TimeSpan.FromMinutes(2));

        await Executar(fila, Texto("Vocês abrem sábado?", "wamid.agente-0002"));

        var pedido = _ia.Pedidos.Last();
        Assert.Equal([PapelLlm.Usuario, PapelLlm.Assistente, PapelLlm.Usuario], pedido.Mensagens.Select(m => m.Papel));
        Assert.Equal("Vocês abrem sábado?", Assert.IsType<TextoLlm>(Assert.Single(pedido.Mensagens[^1].Conteudo)).Texto);
        Assert.Contains("já foi dado", pedido.Sistema, StringComparison.Ordinal);
        Assert.Equal(IaFalsa.Saudacao, _whatsApp.Enviadas[^1].Texto);
    }

    [Fact]
    public async Task ExecutarAsync_Prompt_LevaAClinicaEAsFerramentas()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi"));

        var pedido = Assert.Single(_ia.Pedidos);
        Assert.Contains("<clinica>", pedido.Sistema, StringComparison.Ordinal);
        Assert.Contains("Clínica Fictícia", pedido.Sistema, StringComparison.Ordinal);
        Assert.Contains(pedido.Ferramentas, f => f.Nome == BuscarProcedimentos.Nome);
    }

    [Fact]
    public async Task ExecutarAsync_GrupoDeMensagens_UmaChamadaUmaResposta()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi", "wamid.agente-0001"), Midia("audio", "wamid.agente-0002"), Texto("quanto custa?", "wamid.agente-0003"));

        var turno = Assert.Single(Assert.Single(_ia.Pedidos).Mensagens);
        Assert.Equal(3, turno.Conteudo.Count);
        Assert.Contains("áudio", Assert.IsType<TextoLlm>(turno.Conteudo[1]).Texto, StringComparison.Ordinal);
        Assert.Single(_whatsApp.Enviadas);
        Assert.Equal(4, (await Atendimento(fila)).Mensagens.Count);
    }

    [Fact]
    public async Task ExecutarAsync_IaUsaFerramenta_DadosDoPacienteGravadosComAResposta()
    {
        var fila = await CriarFila();
        _ia.Responder(
            IaFalsa.Ferramenta(AtualizarDadosPaciente.Nome, new { nome = "Maria Fictícia", interesse = "limpeza de pele" }),
            IaFalsa.Texto("Prazer, Maria! A limpeza de pele custa R$ 150,00."));

        await Executar(fila, Texto("Sou a Maria e quero fazer limpeza de pele"));

        var (paciente, _, _) = await Atendimento(fila);
        Assert.Equal("Maria Fictícia", paciente.Nome);
        Assert.Equal("limpeza de pele", paciente.Interesse);
        Assert.Equal(2, _ia.Pedidos.Count);
    }

    [Fact]
    public async Task ExecutarAsync_IaRegistraPedidoDeAgendamento_GravadoComARespostaEConversaMuda()
    {
        var fila = await CriarFila();
        _ia.Responder(
            IaFalsa.Ferramenta(SolicitarAgendamento.Nome, new { procedimento = "Limpeza de pele", periodo = "tarde" }),
            IaFalsa.Texto("Pedido registrado! A equipe vai confirmar o horário com você."));

        await Executar(fila, Texto("Quero agendar uma limpeza de pele à tarde"));

        var (paciente, conversa, _) = await Atendimento(fila);
        Assert.Equal(EstadoConversa.AgendamentoSolicitado, conversa.Estado);
        Assert.Equal(EtapaFunil.AgendamentoSolicitado, paciente.EtapaNoFunil);
        await using var escopo = fila.CriarEscopoDaClinica();
        var solicitacao = Assert.Single(await escopo.ServiceProvider.GetRequiredService<IAppDbContext>()
            .SolicitacoesAgendamento.AsNoTracking().ToListAsync(Cancelamento));
        Assert.Equal(conversa.Id, solicitacao.ConversaId);
        Assert.Equal(Domain.Agendamento.PeriodoDoDia.Tarde, solicitacao.Periodo);
    }

    [Fact]
    public async Task ExecutarAsync_EnvioFalhaDepoisDoPedido_PedidoNaoFicaGravado()
    {
        var fila = await CriarFila();
        _ia.Responder(
            IaFalsa.Ferramenta(SolicitarAgendamento.Nome, new { procedimento = "Limpeza de pele" }),
            IaFalsa.Texto("Pedido registrado!"));
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu.");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Executar(fila, Texto("Quero agendar")));

        // Na nova tentativa a IA pede de novo; gravado pela metade, o paciente teria um pedido sem resposta.
        await using var escopo = fila.CriarEscopoDaClinica();
        Assert.Empty(await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().SolicitacoesAgendamento.ToListAsync(Cancelamento));
        Assert.Equal(EstadoConversa.EmAtendimento, (await Atendimento(fila)).Conversa.Estado);
    }

    [Fact]
    public async Task ExecutarAsync_Atendimento_ContaMensagensConversaETokensNoMes()
    {
        var fila = await CriarFila();
        _ia.Responder(
            IaFalsa.Ferramenta(BuscarProcedimentos.Nome, new { termo = "limpeza" }),
            IaFalsa.Texto("Temos limpeza de pele.", uso: new UsoDeTokens(2_000, 100)));

        await Executar(fila, Texto("Oi"));

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal((1, 1, 1), (uso.Conversas, uso.MensagensRecebidas, uso.MensagensServico));
        Assert.Equal(3_000, uso.TokensEntrada);
        Assert.Equal(140, uso.TokensSaida);
    }

    [Fact]
    public async Task ExecutarAsync_EnvioFalhaENovaTentativa_NaoGravaNemContaDuasVezes()
    {
        var fila = await CriarFila();
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu.");
        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Executar(fila, Texto("Oi")));

        _whatsApp.FalharCom = null;
        await Executar(fila, Texto("Oi"));

        var (_, _, mensagens) = await Atendimento(fila);
        Assert.Single(mensagens, m => m.Direcao == DirecaoMensagem.Entrada);
        Assert.Single(mensagens, m => m.Direcao == DirecaoMensagem.Saida);
        var uso = Assert.Single(await Usos(fila));
        Assert.Equal((1, 1, 1), (uso.Conversas, uso.MensagensRecebidas, uso.MensagensServico));

        // A IA foi chamada duas vezes, e as duas foram pagas.
        Assert.Equal(2_400, uso.TokensEntrada);
    }

    [Theory]
    [InlineData(MotivoParada.LimiteDeTokens)]
    [InlineData(MotivoParada.Recusa)]
    public async Task ExecutarAsync_RespostaIncompleta_FalhaDefinitivaSemEnviar(MotivoParada parada)
    {
        var fila = await CriarFila();
        _ia.Responder(IaFalsa.Texto("Resposta cortada no", parada));

        var erro = await Assert.ThrowsAsync<FalhaNaIaException>(() => Executar(fila, Texto("Oi")));

        Assert.False(erro.Transitoria);
        Assert.Empty(_whatsApp.Enviadas);
        Assert.Single((await Atendimento(fila)).Mensagens);
    }

    [Fact]
    public async Task ExecutarAsync_ConversaComAEquipe_AvisaUmaVezESemIA()
    {
        var fila = await CriarFila();
        await Executar(fila, Texto("Oi", "wamid.agente-0001"));
        await Alterar(fila, conversa => conversa.TransferirParaHumano("Paciente pediu para falar com a recepção.", FilaDeTeste.Inicio));
        fila.Relogio.Avancar(TimeSpan.FromMinutes(1));

        await Executar(fila, Texto("Alguém aí?", "wamid.agente-0002"));
        await Executar(fila, Texto("Oi??", "wamid.agente-0003"));

        Assert.Single(_ia.Pedidos);
        Assert.Equal(AtenderPaciente.AvisoDeEspera, _whatsApp.Enviadas[^1].Texto);
        Assert.Equal(2, _whatsApp.Enviadas.Count);
        var (_, _, mensagens) = await Atendimento(fila);
        Assert.Equal(["Oi", IaFalsa.Saudacao, "Alguém aí?", AtenderPaciente.AvisoDeEspera, "Oi??"], mensagens.Select(m => m.Conteudo.Split("\n")[0]));
        Assert.NotNull(Assert.Single(await Handoffs(fila)).AvisoDeEsperaEnviadoEm);
        Assert.Equal(2, Assert.Single(await Usos(fila)).MensagensServico);
    }

    [Fact]
    public async Task ExecutarAsync_AvisoDeEsperaNaoSai_NovaTentativaAvisa()
    {
        var fila = await CriarFila();
        await Executar(fila, Texto("Oi", "wamid.agente-0001"));
        await Alterar(fila, conversa => conversa.TransferirParaHumano("Reclamação.", FilaDeTeste.Inicio));
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu.");
        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Executar(fila, Texto("Alguém aí?", "wamid.agente-0002")));

        _whatsApp.FalharCom = null;
        await Executar(fila, Texto("Alguém aí?", "wamid.agente-0002"));

        Assert.Equal(AtenderPaciente.AvisoDeEspera, _whatsApp.Enviadas[^1].Texto);
        Assert.NotNull(Assert.Single(await Handoffs(fila)).AvisoDeEsperaEnviadoEm);
    }

    [Fact]
    public async Task ExecutarAsync_IaTransfere_HandoffGravadoComARespostaEAgenteSeCala()
    {
        var fila = await CriarFila();
        _ia.Responder(
            IaFalsa.Ferramenta(TransferirParaHumano.Nome, new { motivo = "paciente quer reclamar", resumo = "Paciente insatisfeito com o atendimento de ontem." }),
            IaFalsa.Texto("Entendi. A equipe da clínica vai entrar em contato com você em breve."));

        await Executar(fila, Texto("Quero fazer uma reclamação", "wamid.agente-0001"));
        await Executar(fila, Texto("Vão me responder?", "wamid.agente-0002"));

        var handoff = Assert.Single(await Handoffs(fila));
        var (paciente, conversa, _) = await Atendimento(fila);
        Assert.Equal(EstadoConversa.AguardandoHumano, conversa.Estado);
        Assert.Equal(conversa.Id, handoff.ConversaId);
        Assert.Equal(paciente.Id, handoff.PacienteId);
        Assert.Equal(OrigemHandoff.Agente, handoff.Origem);
        Assert.Equal("paciente quer reclamar", handoff.Motivo);
        Assert.Equal("Paciente insatisfeito com o atendimento de ontem.", handoff.Resumo);
        Assert.True(handoff.Aberto);
        Assert.Equal(2, _ia.Pedidos.Count);
        Assert.StartsWith("Entendi.", _whatsApp.Enviadas[0].Texto, StringComparison.Ordinal);
        Assert.Equal(AtenderPaciente.AvisoDeEspera, _whatsApp.Enviadas[1].Texto);
    }

    [Fact]
    public async Task ExecutarAsync_NumeroDeOutraClinica_NaoGravaNemEnvia()
    {
        var fila = await CriarFila();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Executar(fila, new MensagemRecebida("wamid.agente-0001", ClinicasDeTeste.NovoPhoneNumberId(), Telefone, "text", "Oi")));

        Assert.Empty(_whatsApp.Enviadas);
        Assert.Empty(_ia.Pedidos);
    }

    [Fact]
    public async Task AvisarFalha_PacienteComConversa_EnviaAMensagemFixaEGravaNaConversa()
    {
        var fila = await CriarFila();
        await Executar(fila, Texto("Oi", "wamid.agente-0001"));
        fila.Relogio.Avancar(TimeSpan.FromMinutes(3));

        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            await escopo.ServiceProvider.GetRequiredService<IAvisarFalhaNoAtendimento>()
                .ExecutarAsync([Texto("Oi de novo", "wamid.agente-0002")], Cancelamento);
        }

        Assert.Equal(AvisarFalhaNoAtendimento.Texto, _whatsApp.Enviadas[^1].Texto);
        var (_, _, mensagens) = await Atendimento(fila);
        Assert.Equal(AvisarFalhaNoAtendimento.Texto, mensagens[^1].Conteudo);
        Assert.Equal(2, Assert.Single(await Usos(fila)).MensagensServico);

        // A falha abre o handoff: a equipe assume a conversa.
        var handoff = Assert.Single(await Handoffs(fila));
        Assert.Equal(OrigemHandoff.FalhaNoAtendimento, handoff.Origem);
        Assert.Equal(AvisarFalhaNoAtendimento.MotivoDoHandoff, handoff.Motivo);
        Assert.Equal(EstadoConversa.AguardandoHumano, (await Atendimento(fila)).Conversa.Estado);
    }

    [Fact]
    public async Task AvisarFalha_ConversaJaComAEquipe_SoEnviaAMensagemFixa()
    {
        var fila = await CriarFila();
        await Executar(fila, Texto("Oi", "wamid.agente-0001"));
        await Alterar(fila, conversa => conversa.TransferirParaHumano("Reclamação.", FilaDeTeste.Inicio));

        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            await escopo.ServiceProvider.GetRequiredService<IAvisarFalhaNoAtendimento>()
                .ExecutarAsync([Texto("Oi de novo", "wamid.agente-0002")], Cancelamento);
        }

        Assert.Equal(AvisarFalhaNoAtendimento.Texto, _whatsApp.Enviadas[^1].Texto);
        Assert.Equal(OrigemHandoff.Agente, Assert.Single(await Handoffs(fila)).Origem);
    }

    [Fact]
    public async Task AvisarFalha_PacienteSemCadastro_EnviaAMensagemFixaComOAvisoDePrivacidade()
    {
        var fila = await CriarFila();

        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            await escopo.ServiceProvider.GetRequiredService<IAvisarFalhaNoAtendimento>()
                .ExecutarAsync([Texto("Oi", "wamid.agente-0001")], Cancelamento);
        }

        // Primeira mensagem que o paciente recebe: o aviso vai junto, mesmo sem a IA.
        var enviada = Assert.Single(_whatsApp.Enviadas).Texto;
        Assert.StartsWith(AvisarFalhaNoAtendimento.Texto, enviada, StringComparison.Ordinal);
        Assert.Contains("conforme a LGPD", enviada, StringComparison.Ordinal);
        Assert.Empty(await Handoffs(fila));
    }

    [Fact]
    public async Task AvisarFalha_PacienteGravadoSemAviso_EnviaOAvisoERegistraQueRecebeu()
    {
        var fila = await CriarFila();
        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var banco = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
            var paciente = Paciente.Registrar(Telefone, OrigemContato.WhatsApp, FilaDeTeste.Inicio);
            var conversa = Conversa.Iniciar(paciente, FilaDeTeste.Inicio);
            conversa.RegistrarMensagemDoPaciente(FilaDeTeste.Inicio);
            banco.Pacientes.Add(paciente);
            banco.Conversas.Add(conversa);
            await banco.SaveChangesAsync(Cancelamento);
        }

        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            await escopo.ServiceProvider.GetRequiredService<IAvisarFalhaNoAtendimento>()
                .ExecutarAsync([Texto("Oi", "wamid.agente-0001")], Cancelamento);
        }

        Assert.Contains("conforme a LGPD", Assert.Single(_whatsApp.Enviadas).Texto, StringComparison.Ordinal);
        var (atendido, _, mensagens) = await Atendimento(fila);
        Assert.True(atendido.AceitouAvisoDePrivacidade);
        Assert.Contains("conforme a LGPD", mensagens[^1].Conteudo, StringComparison.Ordinal);
    }

    private Task<FilaDeTeste> CriarFila() =>
        FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            services.AddApplication();
            services.AddSingleton<IWhatsAppGateway>(_whatsApp);
            services.AddSingleton<ILlmClient>(_ia);
        });

    private static MensagemRecebida Texto(string texto, string wamid = "wamid.agente-0001") =>
        new(wamid, WebhookDeTeste.PhoneNumberId, Telefone, "text", texto, FilaDeTeste.Inicio);

    private static MensagemRecebida Midia(string tipo, string wamid) =>
        new(wamid, WebhookDeTeste.PhoneNumberId, Telefone, tipo, Texto: null, FilaDeTeste.Inicio);

    private static async Task Executar(FilaDeTeste fila, params MensagemRecebida[] mensagens)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        await escopo.ServiceProvider.GetRequiredService<IProcessarMensagemRecebida>().ExecutarAsync(mensagens, Cancelamento);
    }

    private static async Task Alterar(FilaDeTeste fila, Action<Conversa> alterar)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var banco = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        alterar(await banco.Conversas.SingleAsync(Cancelamento));
        await banco.SaveChangesAsync(Cancelamento);
    }

    private static async Task<(Paciente Paciente, Conversa Conversa, List<Mensagem> Mensagens)> Atendimento(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var banco = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        var paciente = await banco.Pacientes.AsNoTracking().SingleAsync(Cancelamento);
        var conversa = await banco.Conversas.AsNoTracking().SingleAsync(Cancelamento);
        var mensagens = await banco.Mensagens.AsNoTracking()
            .Where(m => m.ConversaId == conversa.Id)
            .OrderBy(m => m.CriadaEm)
            .ToListAsync(Cancelamento);

        return (paciente, conversa, mensagens);
    }

    private static async Task<List<Handoff>> Handoffs(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Handoffs.AsNoTracking().ToListAsync(Cancelamento);
    }

    private static async Task<List<Domain.Uso.UsoMensal>> Usos(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().UsosMensais.AsNoTracking().ToListAsync(Cancelamento);
    }
}
