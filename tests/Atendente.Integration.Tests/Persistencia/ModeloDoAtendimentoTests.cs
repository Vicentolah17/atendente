using Atendente.Application.Tenancy;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Persistencia;

// Postgres de verdade: confere o mapeamento (value object, TimeOnly, enums) e as restrições do banco.
[Collection(ApiCollection.Nome)]
public class ModeloDoAtendimentoTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset Agora = FilaDeTeste.Inicio;

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Procedimento_CadaTipoDePreco_VoltaIgualDoBanco()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await Gravar(fila, fila.ClinicaId, contexto => contexto.Procedimentos.AddRange(
            Procedimento.Criar("Limpeza de pele", "Sessão com extração.", Preco.Fixo(150m), 60),
            Procedimento.Criar("Peeling químico", null, Preco.APartirDe(249.90m), 45),
            Procedimento.Criar("Harmonização facial", null, Preco.SobAvaliacao(), null)));

        var procedimentos = await Ler(fila, fila.ClinicaId, contexto => contexto.Procedimentos.OrderBy(p => p.Nome).ToListAsync(Cancelamento));

        Assert.Collection(
            procedimentos,
            harmonizacao =>
            {
                Assert.Equal(Preco.SobAvaliacao(), harmonizacao.Preco);
                Assert.Null(harmonizacao.DuracaoEmMinutos);
            },
            limpeza =>
            {
                Assert.Equal(Preco.Fixo(150m), limpeza.Preco);
                Assert.Equal("Sessão com extração.", limpeza.Descricao);
                Assert.Equal(60, limpeza.DuracaoEmMinutos);
                Assert.True(limpeza.Ativo);
            },
            peeling => Assert.Equal(Preco.APartirDe(249.90m), peeling.Preco));
    }

    [Fact]
    public async Task HorarioFuncionamento_Gravado_VoltaComDiaEHoras()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await Gravar(fila, fila.ClinicaId, contexto => contexto.HorariosFuncionamento.AddRange(
            HorarioFuncionamento.Criar(DayOfWeek.Saturday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
            HorarioFuncionamento.Criar(DayOfWeek.Monday, new TimeOnly(13, 30), new TimeOnly(18, 0))));

        var horarios = await Ler(fila, fila.ClinicaId, contexto => contexto.HorariosFuncionamento.OrderBy(h => h.Abertura).ToListAsync(Cancelamento));

        Assert.Collection(
            horarios,
            sabado =>
            {
                Assert.Equal(DayOfWeek.Saturday, sabado.DiaDaSemana);
                Assert.Equal(new TimeOnly(8, 0), sabado.Abertura);
                Assert.Equal(new TimeOnly(12, 0), sabado.Fechamento);
            },
            segunda =>
            {
                Assert.Equal(DayOfWeek.Monday, segunda.DiaDaSemana);
                Assert.Equal(new TimeOnly(13, 30), segunda.Abertura);
            });
    }

    [Fact]
    public async Task Atendimento_PacienteConversaEMensagens_VoltamLigadosEntreSi()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var paciente = Paciente.Registrar("5563999990001", OrigemContato.Anuncio, Agora);
        paciente.InformarNome("Maria Fictícia");
        paciente.AceitarAvisoDePrivacidade(Agora);
        paciente.AvancarNoFunil(EtapaFunil.Qualificado);
        var conversa = Conversa.Iniciar(paciente, Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        conversa.AtualizarResumo("Quer saber o valor da limpeza de pele.", Agora);
        var recebida = Mensagem.CriarRecebida(conversa, "wamid.recebida-0001", "text", "Quanto custa a limpeza de pele?", Agora);
        var enviada = Mensagem.CriarTextoEnviado("wamid.enviada-0001", "A limpeza de pele custa *R$ 150,00*.", Agora.AddSeconds(5), conversa);
        enviada.RegistrarTokens(1200, 85);

        await Gravar(fila, fila.ClinicaId, contexto =>
        {
            contexto.Pacientes.Add(paciente);
            contexto.Conversas.Add(conversa);
            contexto.Mensagens.AddRange(recebida, enviada);
        });

        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        var pacienteLido = await contexto.Pacientes.SingleAsync(Cancelamento);
        Assert.Equal(fila.ClinicaId, pacienteLido.ClinicaId);
        Assert.Equal("Maria Fictícia", pacienteLido.Nome);
        Assert.Equal(OrigemContato.Anuncio, pacienteLido.Origem);
        Assert.Equal(EtapaFunil.Qualificado, pacienteLido.EtapaNoFunil);
        Assert.Equal(Agora, pacienteLido.AvisoDePrivacidadeAceitoEm);

        var conversaLida = await contexto.Conversas.SingleAsync(c => c.PacienteId == pacienteLido.Id, Cancelamento);
        Assert.Equal(fila.ClinicaId, conversaLida.ClinicaId);
        Assert.Equal(EstadoConversa.EmAtendimento, conversaLida.Estado);
        Assert.Equal(Agora.AddHours(24), conversaLida.JanelaAbertaAte);
        Assert.Equal("Quer saber o valor da limpeza de pele.", conversaLida.Resumo);

        var mensagens = await contexto.Mensagens
            .Where(m => m.ConversaId == conversaLida.Id)
            .OrderBy(m => m.CriadaEm)
            .ToListAsync(Cancelamento);
        Assert.Collection(
            mensagens,
            entrada =>
            {
                Assert.Equal(DirecaoMensagem.Entrada, entrada.Direcao);
                Assert.Null(entrada.TokensEntrada);
            },
            saida =>
            {
                Assert.Equal(DirecaoMensagem.Saida, saida.Direcao);
                Assert.Equal(1200, saida.TokensEntrada);
                Assert.Equal(85, saida.TokensSaida);
            });
    }

    [Fact]
    public async Task Paciente_MesmoTelefoneDuasVezesNaClinica_BancoRecusa()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await Gravar(fila, fila.ClinicaId, contexto => contexto.Pacientes.Add(NovoPaciente()));

        await Assert.ThrowsAsync<DbUpdateException>(
            () => Gravar(fila, fila.ClinicaId, contexto => contexto.Pacientes.Add(NovoPaciente())));
    }

    [Fact]
    public async Task Paciente_MesmoTelefoneEmOutraClinica_CadaClinicaTemOSeu()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var outraClinica = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());

        await Gravar(fila, fila.ClinicaId, contexto => contexto.Pacientes.Add(NovoPaciente()));
        await Gravar(fila, outraClinica, contexto => contexto.Pacientes.Add(NovoPaciente()));

        var daClinica = await Ler(fila, fila.ClinicaId, contexto => contexto.Pacientes.SingleAsync(Cancelamento));
        var daOutra = await Ler(fila, outraClinica, contexto => contexto.Pacientes.SingleAsync(Cancelamento));
        Assert.NotEqual(daClinica.Id, daOutra.Id);
        Assert.Equal(daClinica.Telefone, daOutra.Telefone);
    }

    [Fact]
    public async Task Conversa_SegundaDoMesmoPaciente_BancoRecusa()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var paciente = NovoPaciente();
        await Gravar(fila, fila.ClinicaId, contexto =>
        {
            contexto.Pacientes.Add(paciente);
            contexto.Conversas.Add(Conversa.Iniciar(paciente, Agora));
        });

        await Assert.ThrowsAsync<DbUpdateException>(
            () => Gravar(fila, fila.ClinicaId, contexto => contexto.Conversas.Add(Conversa.Iniciar(paciente, Agora))));
    }

    [Fact]
    public async Task Conversa_ComPacienteDeOutraClinica_LancaAcessoAOutraClinicaException()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var outraClinica = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());
        await Gravar(fila, outraClinica, contexto => contexto.Pacientes.Add(NovoPaciente()));
        var pacienteDaOutra = await Ler(fila, outraClinica, contexto => contexto.Pacientes.SingleAsync(Cancelamento));

        // A conversa herda a clínica do paciente, e o interceptor não deixa gravá-la no escopo errado.
        await Assert.ThrowsAsync<AcessoAOutraClinicaException>(
            () => Gravar(fila, fila.ClinicaId, contexto => contexto.Conversas.Add(Conversa.Iniciar(pacienteDaOutra, Agora))));
    }

    [Fact]
    public async Task Consulta_ProcedimentosEHorariosDeOutraClinica_NaoAparecem()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var outraClinica = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());
        await Gravar(fila, outraClinica, contexto =>
        {
            contexto.Procedimentos.Add(Procedimento.Criar("Pilates", null, Preco.Fixo(90m), 50));
            contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(DayOfWeek.Monday, new TimeOnly(7, 0), new TimeOnly(19, 0)));
        });

        Assert.Empty(await Ler(fila, fila.ClinicaId, contexto => contexto.Procedimentos.ToListAsync(Cancelamento)));
        Assert.Empty(await Ler(fila, fila.ClinicaId, contexto => contexto.HorariosFuncionamento.ToListAsync(Cancelamento)));
    }

    [Fact]
    public async Task Conversa_TransicoesDeUmaConversaLidaDoBanco_SaoGravadasEmOrdem()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var paciente = NovoPaciente();
        var conversa = Conversa.Iniciar(paciente, Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        await Gravar(fila, fila.ClinicaId, contexto =>
        {
            contexto.Pacientes.Add(paciente);
            contexto.Conversas.Add(conversa);
        });

        // Como o worker fará: lê a conversa sem o histórico, muda o estado e grava.
        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var lida = await contexto.Conversas.SingleAsync(Cancelamento);
            lida.TransferirParaHumano("Paciente pediu para falar com uma pessoa.", Agora.AddMinutes(3));
            await contexto.SaveChangesAsync(Cancelamento);
        }

        var comHistorico = await Ler(fila, fila.ClinicaId, contexto =>
            contexto.Conversas.Include(c => c.Transicoes.OrderBy(t => t.OcorreuEm)).SingleAsync(Cancelamento));

        Assert.Equal(EstadoConversa.AguardandoHumano, comHistorico.Estado);
        Assert.Equal(Agora.AddMinutes(3), comHistorico.TransferidaParaHumanoEm);
        Assert.Collection(
            comHistorico.Transicoes,
            primeira =>
            {
                Assert.Equal(fila.ClinicaId, primeira.ClinicaId);
                Assert.Equal(MotivoTransicao.PrimeiraMensagem, primeira.Motivo);
            },
            segunda =>
            {
                Assert.Equal(EstadoConversa.EmAtendimento, segunda.De);
                Assert.Equal(EstadoConversa.AguardandoHumano, segunda.Para);
                Assert.Equal(MotivoTransicao.TransferenciaParaHumano, segunda.Motivo);
                Assert.Equal("Paciente pediu para falar com uma pessoa.", segunda.Detalhe);
                Assert.Equal(Agora.AddMinutes(3), segunda.OcorreuEm);
            });
    }

    [Fact]
    public async Task Conversa_DuasGravacoesSobreOMesmoEstado_ASegundaRecebeConflito()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var paciente = NovoPaciente();
        var conversa = Conversa.Iniciar(paciente, Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        await Gravar(fila, fila.ClinicaId, contexto =>
        {
            contexto.Pacientes.Add(paciente);
            contexto.Conversas.Add(conversa);
        });

        await using var escopoDoWorker = fila.CriarEscopoDaClinica();
        await using var escopoDaRotina = fila.CriarEscopoDaClinica();
        var contextoDoWorker = escopoDoWorker.ServiceProvider.GetRequiredService<AppDbContext>();
        var contextoDaRotina = escopoDaRotina.ServiceProvider.GetRequiredService<AppDbContext>();
        var doWorker = await contextoDoWorker.Conversas.SingleAsync(Cancelamento);
        var daRotina = await contextoDaRotina.Conversas.SingleAsync(Cancelamento);

        doWorker.TransferirParaHumano("Reclamação.", Agora.AddMinutes(1));
        await contextoDoWorker.SaveChangesAsync(Cancelamento);

        // A rotina leu EmAtendimento antes da transferência: gravar por cima apagaria o handoff.
        daRotina.EncerrarPorInatividade(Agora.AddDays(1));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => contextoDaRotina.SaveChangesAsync(Cancelamento));
    }

    private static Paciente NovoPaciente() => Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora);

    private static async Task Gravar(FilaDeTeste fila, Guid clinicaId, Action<AppDbContext> alterar)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        alterar(contexto);
        await contexto.SaveChangesAsync(Cancelamento);
    }

    private static async Task<T> Ler<T>(FilaDeTeste fila, Guid clinicaId, Func<AppDbContext, Task<T>> consultar)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);

        return await consultar(escopo.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
