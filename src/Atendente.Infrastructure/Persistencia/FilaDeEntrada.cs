using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Persistencia;

/// <summary>
/// Grava mensagens recebidas na tabela mensagens_entrada.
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
                (id, wamid, payload_bruto, status, tentativas, proximo_processamento_em, criada_em, atualizada_em)
            VALUES
                ({mensagem.Id}, {mensagem.Wamid}, {mensagem.PayloadBruto}::jsonb, {mensagem.Status.ToString()},
                 {mensagem.Tentativas}, {mensagem.ProximoProcessamentoEm}, {mensagem.CriadaEm}, {mensagem.AtualizadaEm})
            ON CONFLICT (wamid) DO NOTHING
            """,
            cancellationToken);

        return linhasInseridas == 1;
    }
}
