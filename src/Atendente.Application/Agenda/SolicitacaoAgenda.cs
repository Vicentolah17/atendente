using Atendente.Application.Persistencia;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Agenda;

/// <summary>
/// A agenda padrão: grava uma <see cref="SolicitacaoAgendamento"/> Pendente com a preferência do
/// paciente, e a recepção confirma o horário com ele.
/// </summary>
/// <remarks>
/// Um paciente tem no máximo um pedido pendente por procedimento: pedir de novo o mesmo procedimento
/// troca a preferência do pedido que já existe, em vez de criar outro para a recepção.
/// </remarks>
public sealed class SolicitacaoAgenda(IAppDbContext banco) : IAgenda
{
    public const string ProximoPasso = "A equipe da clínica vai entrar em contato para confirmar o dia e o horário.";

    public TipoAgenda Tipo => TipoAgenda.Solicitacao;

    public async Task<ResultadoDoAgendamento> SolicitarAsync(PedidoDeAgendamento pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);

        var existente = await PendenteDoProcedimentoAsync(pedido.Paciente.Id, pedido.Procedimento, cancellationToken);
        if (existente is not null)
        {
            if (existente.TemAPreferencia(pedido.DataPreferida, pedido.Periodo, pedido.Observacao))
            {
                return new ResultadoDoAgendamento(existente.Id, SituacaoDoPedido.JaRegistrado, ProximoPasso);
            }

            existente.AlterarPreferencia(pedido.DataPreferida, pedido.Periodo, pedido.Observacao, pedido.Agora);
            return new ResultadoDoAgendamento(existente.Id, SituacaoDoPedido.Atualizado, ProximoPasso);
        }

        var solicitacao = SolicitacaoAgendamento.Criar(
            pedido.Paciente,
            pedido.Conversa,
            pedido.Procedimento,
            pedido.DataPreferida,
            pedido.Periodo,
            pedido.Observacao,
            pedido.Agora);
        banco.SolicitacoesAgendamento.Add(solicitacao);

        // O agente só chega aqui atendendo; se a conversa já foi para a equipe, ela fica com a equipe.
        if (pedido.Conversa.Estado == EstadoConversa.EmAtendimento)
        {
            pedido.Conversa.RegistrarPedidoDeAgendamento(pedido.Agora);
        }

        pedido.Paciente.AvancarNoFunil(EtapaFunil.AgendamentoSolicitado);

        return new ResultadoDoAgendamento(solicitacao.Id, SituacaoDoPedido.Registrado, ProximoPasso);
    }

    // Olha o banco e também os pedidos deste atendimento que ainda não foram gravados.
    private async Task<SolicitacaoAgendamento?> PendenteDoProcedimentoAsync(
        Guid pacienteId, string procedimento, CancellationToken cancellationToken)
    {
        var gravadas = await banco.SolicitacoesAgendamento
            .Where(s => s.PacienteId == pacienteId && s.Status == StatusSolicitacao.Pendente)
            .ToListAsync(cancellationToken);

        return banco.SolicitacoesAgendamento.Local
            .Where(s => s.PacienteId == pacienteId && s.Status == StatusSolicitacao.Pendente)
            .Concat(gravadas)
            .FirstOrDefault(s => s.EhDoProcedimento(procedimento));
    }
}
