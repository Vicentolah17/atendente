using System.ComponentModel.DataAnnotations;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>Qual página pedir: ?pagina=1&amp;tamanho=20. Página começa em 1; no máximo 100 itens.</summary>
/// <remarks>
/// Nas ações, o parâmetro não pode se chamar "pagina": o ASP.NET Core usaria o nome como prefixo
/// e procuraria "pagina.Pagina" na query, ignorando ?pagina= e ?tamanho=.
/// </remarks>
public sealed record PedidoDePagina
{
    public const int TamanhoPadrao = 20;
    public const int TamanhoMaximo = 100;

    [Range(1, 100_000)]
    public int Pagina { get; init; } = 1;

    [Range(1, TamanhoMaximo)]
    public int Tamanho { get; init; } = TamanhoPadrao;
}

/// <summary>Uma página de resultados e o total, para saber quantas páginas existem.</summary>
public sealed record Pagina<T>(IReadOnlyList<T> Itens, int NumeroDaPagina, int Tamanho, int Total)
{
    public int TotalDePaginas => Total == 0 ? 0 : (Total + Tamanho - 1) / Tamanho;
}

public static class Paginacao
{
    /// <summary>Conta e lê a página pedida. A consulta já precisa vir ordenada, com desempate.</summary>
    public static async Task<Pagina<T>> PaginarAsync<T>(this IQueryable<T> consulta, PedidoDePagina pedido, CancellationToken cancellationToken)
    {
        var total = await consulta.CountAsync(cancellationToken);
        var itens = await consulta
            .Skip((pedido.Pagina - 1) * pedido.Tamanho)
            .Take(pedido.Tamanho)
            .ToListAsync(cancellationToken);

        return new Pagina<T>(itens, pedido.Pagina, pedido.Tamanho, total);
    }
}

/// <summary>Quem é o paciente, nas listas que mostram de quem é cada item.</summary>
public sealed record PacienteResumido(Guid Id, string Telefone, string? Nome);

public sealed record PacienteDaClinica(
    Guid Id,
    string Telefone,
    string? Nome,
    OrigemContato Origem,
    EtapaFunil EtapaNoFunil,
    string? Interesse,
    Urgencia? Urgencia,
    DateTimeOffset PrimeiroContatoEm,
    DateTimeOffset? AvisoDePrivacidadeAceitoEm);

public sealed record ConversaDaClinica(
    Guid Id,
    PacienteResumido Paciente,
    EstadoConversa Estado,
    DateTimeOffset IniciadaEm,
    DateTimeOffset? JanelaAbertaAte,
    DateTimeOffset? TransferidaParaHumanoEm);

public sealed record TransicaoDaConversa(EstadoConversa De, EstadoConversa Para, MotivoTransicao Motivo, string? Detalhe, DateTimeOffset OcorreuEm);

public sealed record DetalhesDaConversa(
    Guid Id,
    PacienteResumido Paciente,
    EstadoConversa Estado,
    DateTimeOffset IniciadaEm,
    DateTimeOffset? JanelaAbertaAte,
    DateTimeOffset? TransferidaParaHumanoEm,
    string? Resumo,
    IReadOnlyList<TransicaoDaConversa> Transicoes);

public sealed record MensagemDaConversa(
    Guid Id,
    DirecaoMensagem Direcao,
    string Tipo,
    string Conteudo,
    StatusEntrega? StatusEntrega,
    DateTimeOffset CriadaEm);

public sealed record SolicitacaoDaClinica(
    Guid Id,
    PacienteResumido Paciente,
    Guid ConversaId,
    string Procedimento,
    DateOnly? DataPreferida,
    PeriodoDoDia? Periodo,
    string? Observacao,
    StatusSolicitacao Status,
    DateTimeOffset CriadaEm,
    DateTimeOffset AtualizadaEm);

public sealed record HandoffDaClinica(
    Guid Id,
    PacienteResumido Paciente,
    Guid ConversaId,
    OrigemHandoff Origem,
    string Motivo,
    string? Resumo,
    DateTimeOffset CriadoEm,
    DateTimeOffset? ResolvidoEm,
    MotivoTransicao? ResolvidoPor,
    SituacaoAvisoRecepcao AvisoARecepcao,
    DateTimeOffset? RecepcaoAvisadaEm);
