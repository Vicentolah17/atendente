using Atendente.Application.Mensageria;
using Atendente.Application.Tenancy;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Persistencia;

/// <summary>
/// A fila de mensagens recebidas, na tabela mensagens_entrada: o webhook grava, o worker consome.
/// </summary>
/// <remarks>
/// A tabela não tem filtro de clínica, porque o worker lê todas. Só a limpeza, pedida por um caso
/// de uso, usa a clínica do escopo.
/// </remarks>
public sealed class FilaDeEntrada(AppDbContext contexto, ITenantContext tenant) : IFilaDeEntrada
{
    /// <summary>
    /// Devolve false quando o wamid já estava na fila: é a Meta reenviando o mesmo webhook.
    /// Quando entra, empurra a espera das outras mensagens pendentes do mesmo paciente, para
    /// que todas sejam respondidas juntas (agrupamento).
    /// </summary>
    /// <remarks>
    /// ON CONFLICT DO NOTHING resolve a repetição dentro do próprio Postgres, numa operação só.
    /// Consultar antes e inserir depois deixaria uma brecha: dois reenvios chegando ao mesmo
    /// tempo passariam pela consulta, e o segundo estouraria o índice único.
    /// A espera do grupo nunca passa de <paramref name="esperaMaxima"/> depois da primeira mensagem,
    /// e nunca diminui: uma mensagem esperando nova tentativa continua esperando.
    /// </remarks>
    public async Task<bool> EnfileirarAsync(MensagemEntrada mensagem, TimeSpan esperaMaxima, CancellationToken cancellationToken)
    {
        await using var transacao = await contexto.Database.BeginTransactionAsync(cancellationToken);

        var linhasInseridas = await contexto.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO mensagens_entrada
                (id, clinica_id, wamid, remetente, payload_bruto, status, tentativas, proximo_processamento_em, criada_em, atualizada_em)
            VALUES
                ({mensagem.Id}, {mensagem.ClinicaId}, {mensagem.Wamid}, {mensagem.Remetente}, {mensagem.PayloadBruto}::jsonb,
                 {mensagem.Status.ToString()}, {mensagem.Tentativas}, {mensagem.ProximoProcessamentoEm}, {mensagem.CriadaEm},
                 {mensagem.AtualizadaEm})
            ON CONFLICT (wamid) DO NOTHING
            """,
            cancellationToken);

        if (linhasInseridas == 1)
        {
            await contexto.Database.ExecuteSqlAsync(
                $"""
                UPDATE mensagens_entrada
                SET proximo_processamento_em =
                        GREATEST(proximo_processamento_em, LEAST({mensagem.ProximoProcessamentoEm}, criada_em + {esperaMaxima})),
                    atualizada_em = {mensagem.AtualizadaEm}
                WHERE clinica_id = {mensagem.ClinicaId}
                  AND remetente = {mensagem.Remetente}
                  AND status = {nameof(StatusMensagemEntrada.Pendente)}
                  AND id <> {mensagem.Id}
                """,
                cancellationToken);
        }

        await transacao.CommitAsync(cancellationToken);
        return linhasInseridas == 1;
    }

    /// <summary>
    /// Reserva a próxima mensagem pronta e, junto com ela, as outras do mesmo paciente na mesma
    /// clínica que ainda esperam resposta. Devolve a lista vazia se nada estiver pronto.
    /// </summary>
    /// <remarks>
    /// FOR UPDATE trava as linhas escolhidas até o fim da transação, e SKIP LOCKED faz outro worker
    /// pular linhas travadas em vez de esperar. Assim, dois workers nunca pegam a mesma mensagem.
    /// A transação dura só a reserva: o processamento (IA, envio) acontece depois, sem segurar o banco.
    /// Um paciente é atendido por um worker de cada vez: mensagens que chegam enquanto outro worker
    /// responde a ele esperam esse atendimento terminar, em vez de gerar uma segunda resposta em paralelo.
    /// Uma mensagem "Processando" com o tempo limite vencido é de um worker que caiu e pode ser retomada.
    /// As mensagens do grupo vêm na ordem em que chegaram.
    /// </remarks>
    public async Task<IReadOnlyList<MensagemEntrada>> ReservarProximoGrupoAsync(
        DateTimeOffset agora,
        TimeSpan tempoLimite,
        CancellationToken cancellationToken)
    {
        await using var transacao = await contexto.Database.BeginTransactionAsync(cancellationToken);

        var encontradas = await contexto.MensagensEntrada
            .FromSql(
                $"""
                SELECT * FROM mensagens_entrada m
                WHERE m.status IN ({nameof(StatusMensagemEntrada.Pendente)}, {nameof(StatusMensagemEntrada.Processando)})
                  AND m.proximo_processamento_em <= {agora}
                  AND NOT EXISTS (
                      SELECT 1 FROM mensagens_entrada em_andamento
                      WHERE em_andamento.clinica_id = m.clinica_id
                        AND em_andamento.remetente = m.remetente
                        AND em_andamento.status = {nameof(StatusMensagemEntrada.Processando)}
                        AND em_andamento.proximo_processamento_em > {agora})
                ORDER BY m.proximo_processamento_em
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var primeira = encontradas.SingleOrDefault();
        if (primeira is null)
        {
            return [];
        }

        var doMesmoPaciente = await contexto.MensagensEntrada
            .FromSql(
                $"""
                SELECT * FROM mensagens_entrada
                WHERE clinica_id = {primeira.ClinicaId}
                  AND remetente = {primeira.Remetente}
                  AND id <> {primeira.Id}
                  AND (status = {nameof(StatusMensagemEntrada.Pendente)}
                       OR (status = {nameof(StatusMensagemEntrada.Processando)} AND proximo_processamento_em <= {agora}))
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        List<MensagemEntrada> grupo = [.. doMesmoPaciente.Append(primeira).OrderBy(m => m.CriadaEm).ThenBy(m => m.Id)];
        foreach (var mensagem in grupo)
        {
            mensagem.IniciarProcessamento(agora, tempoLimite);
        }

        await contexto.SaveChangesAsync(cancellationToken);
        await transacao.CommitAsync(cancellationToken);

        return grupo;
    }

    /// <summary>Grava a mudança de status de uma mensagem já reservada.</summary>
    public Task SalvarAsync(CancellationToken cancellationToken) => contexto.SaveChangesAsync(cancellationToken);

    public Task<int> ApagarTerminadasDoRemetenteAsync(string remetente, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(remetente);
        var clinicaId = tenant.ClinicaId;

        return contexto.MensagensEntrada
            .Where(m => m.ClinicaId == clinicaId
                && m.Remetente == remetente
                && (m.Status == StatusMensagemEntrada.Processada || m.Status == StatusMensagemEntrada.Falhou))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
