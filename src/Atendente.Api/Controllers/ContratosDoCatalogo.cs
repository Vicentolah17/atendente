using System.ComponentModel.DataAnnotations;
using Atendente.Domain.Clinicas;

namespace Atendente.Api.Controllers;

/// <summary>Preço como chega na API: o tipo e, para Fixo e APartirDe, o valor em reais.</summary>
public sealed record PrecoDoProcedimento([Required] TipoPreco? Tipo, decimal? Valor)
{
    public static PrecoDoProcedimento De(Preco preco) => new(preco.Tipo, preco.Valor);

    /// <exception cref="ArgumentException">Tipo e valor não combinam, ou o valor é inválido.</exception>
    public Preco ParaPreco() => Tipo switch
    {
        TipoPreco.Fixo => Preco.Fixo(Valor ?? throw ValorObrigatorio()),
        TipoPreco.APartirDe => Preco.APartirDe(Valor ?? throw ValorObrigatorio()),
        TipoPreco.SobAvaliacao when Valor is null => Preco.SobAvaliacao(),
        TipoPreco.SobAvaliacao => throw new ArgumentException("Preço sob avaliação não tem valor.", "preco"),
        _ => throw new ArgumentException("Tipo de preço desconhecido.", "preco"),
    };

    private static ArgumentException ValorObrigatorio() =>
        new("Informe o valor para preço Fixo ou APartirDe.", "preco");
}

public sealed record CadastroDoProcedimento(
    [Required, MaxLength(Procedimento.TamanhoMaximoNome)] string Nome,
    [MaxLength(Procedimento.TamanhoMaximoDescricao)] string? Descricao,
    [Required] PrecoDoProcedimento Preco,
    [Range(1, Procedimento.DuracaoMaximaEmMinutos)] int? DuracaoEmMinutos);

public sealed record ProcedimentoDaClinica(
    Guid Id,
    string Nome,
    string? Descricao,
    PrecoDoProcedimento Preco,
    int? DuracaoEmMinutos,
    bool Ativo)
{
    public static ProcedimentoDaClinica De(Procedimento procedimento) => new(
        procedimento.Id,
        procedimento.Nome,
        procedimento.Descricao,
        PrecoDoProcedimento.De(procedimento.Preco),
        procedimento.DuracaoEmMinutos,
        procedimento.Ativo);
}

/// <summary>Uma faixa de atendimento num dia da semana, no fuso da clínica.</summary>
public sealed record FaixaDeHorario([Required] DayOfWeek? DiaDaSemana, [Required] TimeOnly? Abertura, [Required] TimeOnly? Fechamento)
{
    public static FaixaDeHorario De(HorarioFuncionamento horario) => new(horario.DiaDaSemana, horario.Abertura, horario.Fechamento);
}

/// <summary>A semana inteira de atendimento. Lista vazia: a clínica fica sem horários cadastrados.</summary>
public sealed record SemanaDeAtendimento([Required, MaxLength(SemanaDeAtendimento.MaximoDeFaixas)] IReadOnlyList<FaixaDeHorario> Faixas)
{
    public const int MaximoDeFaixas = 50;
}
