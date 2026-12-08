using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Persistencia;

/// <summary>
/// A fila de mensagens recebidas, na tabela mensagens_entrada: o webhook grava, o worker consome.
/// </summary>
public sealed class FilaDeEntrada(AppDbContext contexto)
{
    /// <summary>
    /// Devolve false quando o wamid já estava na fila: é a Meta reenviando o mesmo webhook.
    /// </summary>
    /// <remarks>
    /// ON CONFLICT DO NOTHING resolve a repetição dentro do próprio Postgres, numa operação só.
    /// Consultar antes e inserir depois deixaria uma brecha: dois reenvios chegando ao mesmo
    /// tempo passariam pela consulta, e o segundo estouraria o índice único.
    /// </remarks>
    public async Task<bool> EnfileirarAsync(MensagemEntrada mensagem, CancellationToken cancellationToken)
    {
        var linhasInseridas = await contexto.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO mensagens_entrada
                (id, clinica_id, wamid, payload_bruto, status, tentativas, proximo_processamento_em, criada_em, atualizada_em)
            VALUES
                ({mensagem.Id}, {mensagem.ClinicaId}, {mensagem.Wamid}, {mensagem.PayloadBruto}::jsonb, {mensagem.Status.ToString()},
                 {mensagem.Tentativas}, {mensagem.ProximoProcessamentoEm}, {mensagem.CriadaEm}, {mensagem.AtualizadaEm})
            ON CONFLICT (wamid) DO NOTHING
            """,
            cancellationToken);

        return linhasInseridas == 1;
    }

    /// <summary>
    /// Reserva a próxima mensagem pronta para processar, ou devolve null se não houver nenhuma.
    /// </summary>
    /// <remarks>
    /// FOR UPDATE trava a linha escolhida até o fim da transação, e SKIP LOCKED faz outro worker
    /// pular linhas travadas em vez de esperar. Assim, dois workers nunca pegam a mesma mensagem.
    /// A transação dura só a reserva: o processamento (IA, envio) acontece depois, sem segurar o banco.
    /// Uma mensagem "Processando" com o tempo limite vencido é de um worker que caiu e pode ser retomada.
    /// </remarks>
    public async Task<MensagemEntrada?> ReservarProximaAsync(
        DateTimeOffset agora,
        TimeSpan tempoLimite,
        CancellationToken cancellationToken)
    {
        await using var transacao = await contexto.Database.BeginTransactionAsync(cancellationToken);

        var encontradas = await contexto.MensagensEntrada
            .FromSql(
                $"""
                SELECT * FROM mensagens_entrada
                WHERE status IN ({nameof(StatusMensagemEntrada.Pendente)}, {nameof(StatusMensagemEntrada.Processando)})
                  AND proximo_processamento_em <= {agora}
                ORDER BY proximo_processamento_em
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var mensagem = encontradas.SingleOrDefault();
        if (mensagem is null)
        {
            return null;
        }

        mensagem.IniciarProcessamento(agora, tempoLimite);
        await contexto.SaveChangesAsync(cancellationToken);
        await transacao.CommitAsync(cancellationToken);

        return mensagem;
    }

    /// <summary>Grava a mudança de status de uma mensagem já reservada.</summary>
    public Task SalvarAsync(CancellationToken cancellationToken) => contexto.SaveChangesAsync(cancellationToken);
}
