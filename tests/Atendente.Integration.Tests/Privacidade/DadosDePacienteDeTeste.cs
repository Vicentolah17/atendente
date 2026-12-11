using System.Globalization;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Privacidade;

/// <summary>Um paciente com tudo o que pode ser dele, e a contagem do que sobrou depois de apagar.</summary>
internal static class DadosDePacienteDeTeste
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    /// <summary>Quantas linhas de cada tabela são do paciente.</summary>
    public sealed record Linhas(int Pacientes, int Conversas, int Mensagens, int Transicoes, int Solicitacoes, int Handoffs, int FilaTerminada, int FilaPendente)
    {
        public bool Nenhuma => this == new Linhas(0, 0, 0, 0, 0, 0, 0, FilaPendente);
    }

    public sealed record PacienteGravado(Guid Id, string Telefone);

    /// <summary>
    /// Paciente com conversa, duas mensagens, um pedido de agendamento, um handoff e três mensagens
    /// na fila (processada, com falha e pendente). <paramref name="ultimaMensagem"/> é quando ele escreveu.
    /// </summary>
    public static async Task<PacienteGravado> GravarAsync(ApiComPostgresFactory postgres, Guid clinicaId, DateTimeOffset ultimaMensagem)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var telefone = NovoTelefone();

        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, ultimaMensagem);
        paciente.InformarNome("Paciente Fictícia");
        var conversa = Conversa.Iniciar(paciente, ultimaMensagem);
        conversa.RegistrarMensagemDoPaciente(ultimaMensagem);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
        contexto.Mensagens.Add(Mensagem.CriarRecebida(conversa, NovoWamid(), "text", "Quero agendar uma limpeza de pele", ultimaMensagem));
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(NovoWamid(), "A equipe vai confirmar.", ultimaMensagem.AddSeconds(5), conversa));

        conversa.RegistrarPedidoDeAgendamento(ultimaMensagem.AddSeconds(5));
        contexto.SolicitacoesAgendamento.Add(SolicitacaoAgendamento.Criar(
            paciente, conversa, "Limpeza de pele", null, PeriodoDoDia.Tarde, null, ultimaMensagem.AddSeconds(5)));
        conversa.TransferirParaHumano("Pediu para falar com a recepção.", ultimaMensagem.AddSeconds(6));

        var processada = NaFila(clinicaId, telefone, ultimaMensagem);
        processada.IniciarProcessamento(ultimaMensagem, TimeSpan.FromMinutes(1));
        processada.ConcluirProcessamento(ultimaMensagem);
        var comFalha = NaFila(clinicaId, telefone, ultimaMensagem);
        comFalha.IniciarProcessamento(ultimaMensagem, TimeSpan.FromMinutes(1));
        comFalha.RegistrarFalha(ultimaMensagem, "Falha de teste.", new PoliticaDeTentativas(3, TimeSpan.FromSeconds(10)), definitiva: true);
        contexto.MensagensEntrada.AddRange(processada, comFalha, NaFila(clinicaId, telefone, ultimaMensagem));

        await contexto.SaveChangesAsync(Cancelamento);
        return new PacienteGravado(paciente.Id, telefone);
    }

    public static async Task<Linhas> ContarAsync(ApiComPostgresFactory postgres, Guid clinicaId, PacienteGravado paciente)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var conversaIds = await contexto.Conversas.Where(c => c.PacienteId == paciente.Id).Select(c => c.Id).ToListAsync(Cancelamento);
        var fila = contexto.MensagensEntrada.Where(m => m.ClinicaId == clinicaId && m.Remetente == paciente.Telefone);

        return new Linhas(
            await contexto.Pacientes.CountAsync(p => p.Id == paciente.Id, Cancelamento),
            conversaIds.Count,
            await contexto.Mensagens.CountAsync(m => m.ConversaId != null && conversaIds.Contains(m.ConversaId.Value), Cancelamento),
            await contexto.TransicoesConversa.CountAsync(t => conversaIds.Contains(t.ConversaId), Cancelamento),
            await contexto.SolicitacoesAgendamento.CountAsync(s => s.PacienteId == paciente.Id, Cancelamento),
            await contexto.Handoffs.CountAsync(h => h.PacienteId == paciente.Id, Cancelamento),
            await fila.CountAsync(m => m.Status != StatusMensagemEntrada.Pendente, Cancelamento),
            await fila.CountAsync(m => m.Status == StatusMensagemEntrada.Pendente, Cancelamento));
    }

    private static MensagemEntrada NaFila(Guid clinicaId, string telefone, DateTimeOffset quando) =>
        MensagemEntrada.Criar(clinicaId, NovoWamid(), telefone, """{"from":"teste"}""", quando);

    private static string NovoTelefone() =>
        "5563" + Random.Shared.NextInt64(900_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);

    private static string NovoWamid() => $"wamid.{Guid.NewGuid():N}";
}
