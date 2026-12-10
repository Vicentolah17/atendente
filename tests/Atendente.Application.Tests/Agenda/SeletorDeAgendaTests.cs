using Atendente.Application.Agenda;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Tests.Agenda;

public class SeletorDeAgendaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Para_ClinicaSemAgendaConfigurada_EntregaASolicitacao()
    {
        var solicitacao = new AgendaFalsa(TipoAgenda.Solicitacao);
        var seletor = new SeletorDeAgenda([solicitacao]);

        Assert.Same(solicitacao, seletor.Para(Clinica.Criar("Clínica Fictícia", "Estética", Agora)));
    }

    [Fact]
    public void Para_ClinicaComAgendaEscolhida_EntregaAEscolhida()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.ConfigurarAgente(ConfiguracaoAgente.Criar(agenda: TipoAgenda.Solicitacao));
        var solicitacao = new AgendaFalsa(TipoAgenda.Solicitacao);

        Assert.Same(solicitacao, new SeletorDeAgenda([solicitacao]).Para(clinica));
    }

    [Fact]
    public void Para_AgendaDaClinicaNaoRegistrada_LancaInvalidOperationException()
    {
        var seletor = new SeletorDeAgenda([]);

        var erro = Assert.Throws<InvalidOperationException>(() => seletor.Para(Clinica.Criar("Clínica Fictícia", "Estética", Agora)));

        Assert.Contains(nameof(TipoAgenda.Solicitacao), erro.Message, StringComparison.Ordinal);
    }

    private sealed class AgendaFalsa(TipoAgenda tipo) : IAgenda
    {
        public TipoAgenda Tipo => tipo;

        public Task<ResultadoDoAgendamento> SolicitarAsync(PedidoDeAgendamento pedido, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
