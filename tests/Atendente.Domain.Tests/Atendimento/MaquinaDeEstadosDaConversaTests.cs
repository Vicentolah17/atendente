using Atendente.Domain.Atendimento;

namespace Atendente.Domain.Tests.Atendimento;

public class MaquinaDeEstadosDaConversaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    // Escrita à parte da implementação, para o teste pegar qualquer transição a mais ou a menos.
    private static readonly HashSet<(EstadoConversa De, MotivoTransicao Motivo, EstadoConversa Para)> Esperadas =
    [
        (EstadoConversa.Nova, MotivoTransicao.PrimeiraMensagem, EstadoConversa.EmAtendimento),
        (EstadoConversa.EmAtendimento, MotivoTransicao.PedidoDeAgendamento, EstadoConversa.AgendamentoSolicitado),
        (EstadoConversa.EmAtendimento, MotivoTransicao.TransferenciaParaHumano, EstadoConversa.AguardandoHumano),
        (EstadoConversa.AgendamentoSolicitado, MotivoTransicao.TransferenciaParaHumano, EstadoConversa.AguardandoHumano),
        (EstadoConversa.AguardandoHumano, MotivoTransicao.RecepcaoEncerrou, EstadoConversa.EmAtendimento),
        (EstadoConversa.AguardandoHumano, MotivoTransicao.TempoLimiteDoHandoff, EstadoConversa.EmAtendimento),
        (EstadoConversa.Encerrada, MotivoTransicao.PacienteVoltou, EstadoConversa.EmAtendimento),
        (EstadoConversa.Nova, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
        (EstadoConversa.EmAtendimento, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
        (EstadoConversa.AgendamentoSolicitado, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
        (EstadoConversa.AguardandoHumano, MotivoTransicao.Inatividade, EstadoConversa.Encerrada),
    ];

    public static TheoryData<EstadoConversa, MotivoTransicao, EstadoConversa> TodasAsCombinacoes
    {
        get
        {
            var combinacoes = new TheoryData<EstadoConversa, MotivoTransicao, EstadoConversa>();
            foreach (var de in Enum.GetValues<EstadoConversa>())
            {
                foreach (var motivo in Enum.GetValues<MotivoTransicao>())
                {
                    foreach (var para in Enum.GetValues<EstadoConversa>())
                    {
                        combinacoes.Add(de, motivo, para);
                    }
                }
            }

            return combinacoes;
        }
    }

    public static TheoryData<EstadoConversa, EstadoConversa> TodosOsPares
    {
        get
        {
            var pares = new TheoryData<EstadoConversa, EstadoConversa>();
            foreach (var de in Enum.GetValues<EstadoConversa>())
            {
                foreach (var para in Enum.GetValues<EstadoConversa>())
                {
                    pares.Add(de, para);
                }
            }

            return pares;
        }
    }

    [Theory]
    [MemberData(nameof(TodosOsPares))]
    public void Permite_CadaParDeEstados_SoAceitaAsTransicoesDaArquitetura(EstadoConversa de, EstadoConversa para)
    {
        Assert.Equal(Esperadas.Any(t => t.De == de && t.Para == para), MaquinaDeEstadosDaConversa.Permite(de, para));
    }

    [Theory]
    [MemberData(nameof(TodasAsCombinacoes))]
    public void Permite_CadaEstadoMotivoEDestino_SoAceitaOMotivoCertoDeCadaTransicao(EstadoConversa de, MotivoTransicao motivo, EstadoConversa para)
    {
        Assert.Equal(Esperadas.Contains((de, motivo, para)), MaquinaDeEstadosDaConversa.Permite(de, motivo, para));
    }

    [Fact]
    public void RegistrarMensagemDoPaciente_ConversaNova_VaiParaEmAtendimento()
    {
        var conversa = ConversaEm(EstadoConversa.Nova);

        conversa.RegistrarMensagemDoPaciente(Agora);

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        var transicao = Assert.Single(conversa.Transicoes);
        Assert.Equal(conversa.Id, transicao.ConversaId);
        Assert.Equal(EstadoConversa.Nova, transicao.De);
        Assert.Equal(EstadoConversa.EmAtendimento, transicao.Para);
        Assert.Equal(MotivoTransicao.PrimeiraMensagem, transicao.Motivo);
        Assert.Null(transicao.Detalhe);
        Assert.Equal(Agora, transicao.OcorreuEm);
    }

    [Fact]
    public void RegistrarMensagemDoPaciente_ConversaEncerrada_ReabreEmAtendimento()
    {
        var conversa = ConversaEm(EstadoConversa.Encerrada);

        conversa.RegistrarMensagemDoPaciente(Agora.AddDays(3));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        AssertUltima(conversa, EstadoConversa.Encerrada, EstadoConversa.EmAtendimento, MotivoTransicao.PacienteVoltou);
    }

    [Theory]
    [InlineData(EstadoConversa.EmAtendimento)]
    [InlineData(EstadoConversa.AgendamentoSolicitado)]
    [InlineData(EstadoConversa.AguardandoHumano)]
    public void RegistrarMensagemDoPaciente_ConversaEmAndamento_ContinuaNoMesmoEstado(EstadoConversa estado)
    {
        var conversa = ConversaEm(estado);
        var transicoesAntes = conversa.Transicoes.Count;

        conversa.RegistrarMensagemDoPaciente(Agora.AddMinutes(10));

        Assert.Equal(estado, conversa.Estado);
        Assert.Equal(transicoesAntes, conversa.Transicoes.Count);
    }

    [Fact]
    public void RegistrarPedidoDeAgendamento_EmAtendimento_VaiParaAgendamentoSolicitado()
    {
        var conversa = ConversaEm(EstadoConversa.EmAtendimento);

        Assert.True(conversa.RegistrarPedidoDeAgendamento(Agora));

        Assert.Equal(EstadoConversa.AgendamentoSolicitado, conversa.Estado);
        AssertUltima(conversa, EstadoConversa.EmAtendimento, EstadoConversa.AgendamentoSolicitado, MotivoTransicao.PedidoDeAgendamento);
    }

    [Fact]
    public void RegistrarPedidoDeAgendamento_SegundoPedido_MantemOEstadoSemNovaTransicao()
    {
        var conversa = ConversaEm(EstadoConversa.AgendamentoSolicitado);
        var transicoesAntes = conversa.Transicoes.Count;

        Assert.False(conversa.RegistrarPedidoDeAgendamento(Agora));

        Assert.Equal(EstadoConversa.AgendamentoSolicitado, conversa.Estado);
        Assert.Equal(transicoesAntes, conversa.Transicoes.Count);
    }

    [Theory]
    [InlineData(EstadoConversa.Nova)]
    [InlineData(EstadoConversa.AguardandoHumano)]
    [InlineData(EstadoConversa.Encerrada)]
    public void RegistrarPedidoDeAgendamento_ForaDoAtendimento_LancaTransicaoInvalidaException(EstadoConversa estado)
    {
        var conversa = ConversaEm(estado);

        AssertTransicaoInvalida(conversa, EstadoConversa.AgendamentoSolicitado, MotivoTransicao.PedidoDeAgendamento, () => conversa.RegistrarPedidoDeAgendamento(Agora));
    }

    [Theory]
    [InlineData(EstadoConversa.EmAtendimento)]
    [InlineData(EstadoConversa.AgendamentoSolicitado)]
    public void TransferirParaHumano_AgenteAtendendo_VaiParaAguardandoHumanoComOMotivo(EstadoConversa estado)
    {
        var conversa = ConversaEm(estado);

        conversa.TransferirParaHumano("  Paciente pediu para falar com uma pessoa. ", Agora.AddMinutes(5));

        Assert.Equal(EstadoConversa.AguardandoHumano, conversa.Estado);
        Assert.Equal(Agora.AddMinutes(5), conversa.TransferidaParaHumanoEm);
        var transicao = AssertUltima(conversa, estado, EstadoConversa.AguardandoHumano, MotivoTransicao.TransferenciaParaHumano);
        Assert.Equal("Paciente pediu para falar com uma pessoa.", transicao.Detalhe);
    }

    [Theory]
    [InlineData(EstadoConversa.Nova)]
    [InlineData(EstadoConversa.AguardandoHumano)]
    [InlineData(EstadoConversa.Encerrada)]
    public void TransferirParaHumano_ForaDoAtendimento_LancaTransicaoInvalidaException(EstadoConversa estado)
    {
        var conversa = ConversaEm(estado);
        var transferidaAntes = conversa.TransferidaParaHumanoEm;

        AssertTransicaoInvalida(conversa, EstadoConversa.AguardandoHumano, MotivoTransicao.TransferenciaParaHumano, () => conversa.TransferirParaHumano("Reclamação.", Agora.AddHours(1)));
        Assert.Equal(transferidaAntes, conversa.TransferidaParaHumanoEm);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TransferirParaHumano_SemMotivo_LancaArgumentExceptionSemMudarOEstado(string motivo)
    {
        var conversa = ConversaEm(EstadoConversa.EmAtendimento);

        Assert.ThrowsAny<ArgumentException>(() => conversa.TransferirParaHumano(motivo, Agora));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        Assert.Null(conversa.TransferidaParaHumanoEm);
    }

    [Fact]
    public void TransferirParaHumano_MotivoAcimaDoLimite_LancaSemMudarOEstado()
    {
        var conversa = ConversaEm(EstadoConversa.EmAtendimento);
        var motivo = new string('a', TransicaoConversa.TamanhoMaximoDetalhe + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => conversa.TransferirParaHumano(motivo, Agora));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        Assert.Single(conversa.Transicoes);
    }

    [Fact]
    public void DevolverAoAgentePelaRecepcao_AguardandoHumano_VoltaParaEmAtendimento()
    {
        var conversa = ConversaEm(EstadoConversa.AguardandoHumano);

        conversa.DevolverAoAgentePelaRecepcao(Agora.AddHours(2));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        AssertUltima(conversa, EstadoConversa.AguardandoHumano, EstadoConversa.EmAtendimento, MotivoTransicao.RecepcaoEncerrou);
    }

    [Fact]
    public void DevolverAoAgentePorTempoLimite_AguardandoHumano_VoltaParaEmAtendimento()
    {
        var conversa = ConversaEm(EstadoConversa.AguardandoHumano);

        conversa.DevolverAoAgentePorTempoLimite(Agora.AddHours(2));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        AssertUltima(conversa, EstadoConversa.AguardandoHumano, EstadoConversa.EmAtendimento, MotivoTransicao.TempoLimiteDoHandoff);
    }

    [Theory]
    [InlineData(EstadoConversa.Nova)]
    [InlineData(EstadoConversa.EmAtendimento)]
    [InlineData(EstadoConversa.AgendamentoSolicitado)]
    [InlineData(EstadoConversa.Encerrada)]
    public void DevolverAoAgente_SemEstarComAEquipe_LancaTransicaoInvalidaException(EstadoConversa estado)
    {
        var pelaRecepcao = ConversaEm(estado);
        var porTempoLimite = ConversaEm(estado);

        AssertTransicaoInvalida(pelaRecepcao, EstadoConversa.EmAtendimento, MotivoTransicao.RecepcaoEncerrou, () => pelaRecepcao.DevolverAoAgentePelaRecepcao(Agora));
        AssertTransicaoInvalida(porTempoLimite, EstadoConversa.EmAtendimento, MotivoTransicao.TempoLimiteDoHandoff, () => porTempoLimite.DevolverAoAgentePorTempoLimite(Agora));
    }

    [Theory]
    [InlineData(EstadoConversa.Nova)]
    [InlineData(EstadoConversa.EmAtendimento)]
    [InlineData(EstadoConversa.AgendamentoSolicitado)]
    [InlineData(EstadoConversa.AguardandoHumano)]
    public void EncerrarPorInatividade_ConversaAberta_VaiParaEncerrada(EstadoConversa estado)
    {
        var conversa = ConversaEm(estado);

        conversa.EncerrarPorInatividade(Agora.AddDays(1));

        Assert.Equal(EstadoConversa.Encerrada, conversa.Estado);
        AssertUltima(conversa, estado, EstadoConversa.Encerrada, MotivoTransicao.Inatividade);
    }

    [Fact]
    public void EncerrarPorInatividade_JaEncerrada_LancaTransicaoInvalidaException()
    {
        var conversa = ConversaEm(EstadoConversa.Encerrada);

        AssertTransicaoInvalida(conversa, EstadoConversa.Encerrada, MotivoTransicao.Inatividade, () => conversa.EncerrarPorInatividade(Agora.AddDays(2)));
    }

    [Fact]
    public void Transicoes_AtendimentoCompleto_FicamRegistradasEmOrdem()
    {
        var conversa = ConversaEm(EstadoConversa.Nova);

        conversa.RegistrarMensagemDoPaciente(Agora);
        conversa.RegistrarPedidoDeAgendamento(Agora.AddMinutes(5));
        conversa.TransferirParaHumano("Pergunta clínica.", Agora.AddMinutes(8));
        conversa.DevolverAoAgentePelaRecepcao(Agora.AddMinutes(40));
        conversa.EncerrarPorInatividade(Agora.AddDays(1).AddMinutes(40));
        conversa.RegistrarMensagemDoPaciente(Agora.AddDays(5));

        Assert.Equal(
            [
                (EstadoConversa.Nova, EstadoConversa.EmAtendimento, MotivoTransicao.PrimeiraMensagem),
                (EstadoConversa.EmAtendimento, EstadoConversa.AgendamentoSolicitado, MotivoTransicao.PedidoDeAgendamento),
                (EstadoConversa.AgendamentoSolicitado, EstadoConversa.AguardandoHumano, MotivoTransicao.TransferenciaParaHumano),
                (EstadoConversa.AguardandoHumano, EstadoConversa.EmAtendimento, MotivoTransicao.RecepcaoEncerrou),
                (EstadoConversa.EmAtendimento, EstadoConversa.Encerrada, MotivoTransicao.Inatividade),
                (EstadoConversa.Encerrada, EstadoConversa.EmAtendimento, MotivoTransicao.PacienteVoltou),
            ],
            conversa.Transicoes.Select(t => (t.De, t.Para, t.Motivo)));
        Assert.Equal(conversa.Transicoes.OrderBy(t => t.OcorreuEm), conversa.Transicoes);
    }

    /// <summary>Leva uma conversa nova até o estado pedido pelos caminhos permitidos.</summary>
    private static Conversa ConversaEm(EstadoConversa estado)
    {
        var conversa = Conversa.Iniciar(Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora), Agora);

        switch (estado)
        {
            case EstadoConversa.Nova:
                break;
            case EstadoConversa.EmAtendimento:
                conversa.RegistrarMensagemDoPaciente(Agora);
                break;
            case EstadoConversa.AgendamentoSolicitado:
                conversa.RegistrarMensagemDoPaciente(Agora);
                conversa.RegistrarPedidoDeAgendamento(Agora);
                break;
            case EstadoConversa.AguardandoHumano:
                conversa.RegistrarMensagemDoPaciente(Agora);
                conversa.TransferirParaHumano("Paciente pediu atendente.", Agora);
                break;
            case EstadoConversa.Encerrada:
                conversa.RegistrarMensagemDoPaciente(Agora);
                conversa.EncerrarPorInatividade(Agora.AddDays(1));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(estado), estado, null);
        }

        Assert.Equal(estado, conversa.Estado);
        return conversa;
    }

    private static TransicaoConversa AssertUltima(Conversa conversa, EstadoConversa de, EstadoConversa para, MotivoTransicao motivo)
    {
        var ultima = conversa.Transicoes[^1];
        Assert.Equal(de, ultima.De);
        Assert.Equal(para, ultima.Para);
        Assert.Equal(motivo, ultima.Motivo);

        return ultima;
    }

    private static void AssertTransicaoInvalida(Conversa conversa, EstadoConversa para, MotivoTransicao motivo, Action acao)
    {
        var estadoAntes = conversa.Estado;
        var transicoesAntes = conversa.Transicoes.Count;

        var erro = Assert.Throws<TransicaoInvalidaException>(acao);

        Assert.Equal(estadoAntes, erro.De);
        Assert.Equal(para, erro.Para);
        Assert.Equal(motivo, erro.Motivo);
        Assert.Equal(estadoAntes, conversa.Estado);
        Assert.Equal(transicoesAntes, conversa.Transicoes.Count);
    }
}
