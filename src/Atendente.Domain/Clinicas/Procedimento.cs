namespace Atendente.Domain.Clinicas;

/// <summary>
/// Um serviço que a clínica oferece. É daqui que o agente tira nomes, preços e durações:
/// esses dados ficam no cadastro, nunca no texto do prompt.
/// </summary>
public sealed class Procedimento : IPertenceAClinica
{
    public const int TamanhoMaximoNome = 150;

    public const int TamanhoMaximoDescricao = 1000;

    public const int DuracaoMaximaEmMinutos = 24 * 60;

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    public string Nome { get; private set; } = string.Empty;

    public string? Descricao { get; private set; }

    public Preco Preco { get; private set; } = null!;

    /// <summary>Duração da sessão, quando a clínica informa.</summary>
    public int? DuracaoEmMinutos { get; private set; }

    /// <summary>Procedimento inativo continua no cadastro, mas o agente não oferece.</summary>
    public bool Ativo { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private Procedimento()
    {
    }

    public static Procedimento Criar(string nome, string? descricao, Preco preco, int? duracaoEmMinutos)
    {
        var procedimento = new Procedimento
        {
            Id = Guid.CreateVersion7(),
            Ativo = true,
        };
        procedimento.Atualizar(nome, descricao, preco, duracaoEmMinutos);

        return procedimento;
    }

    public void Atualizar(string nome, string? descricao, Preco preco, int? duracaoEmMinutos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        ArgumentNullException.ThrowIfNull(preco);

        var nomeLimpo = nome.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(nomeLimpo.Length, TamanhoMaximoNome, nameof(nome));

        var descricaoLimpa = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();
        if (descricaoLimpa is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(descricaoLimpa.Length, TamanhoMaximoDescricao, nameof(descricao));
        }

        if (duracaoEmMinutos is { } duracao)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(duracao, nameof(duracaoEmMinutos));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(duracao, DuracaoMaximaEmMinutos, nameof(duracaoEmMinutos));
        }

        Nome = nomeLimpo;
        Descricao = descricaoLimpa;
        Preco = preco;
        DuracaoEmMinutos = duracaoEmMinutos;
    }

    public void Desativar() => Ativo = false;

    public void Reativar() => Ativo = true;
}
