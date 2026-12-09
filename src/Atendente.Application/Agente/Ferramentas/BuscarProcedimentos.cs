using System.Globalization;
using System.Text;
using System.Text.Json;
using Atendente.Application.Ia;
using Atendente.Application.Persistencia;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// Procura procedimentos ativos da clínica pelo nome ou pela descrição, sem ligar para acentos
/// nem maiúsculas. Sem termo, lista o catálogo.
/// </summary>
/// <remarks>
/// O catálogo de uma clínica tem dezenas de itens, então a busca é feita em memória: assim
/// "avaliacao" encontra "Avaliação" sem extensão nenhuma no Postgres.
/// </remarks>
public sealed class BuscarProcedimentos(IAppDbContext banco) : IFerramentaDoAgente
{
    public const string Nome = "buscar_procedimentos";
    public const int MaximoDeResultados = 15;

    // Palavras curtas como "de" e "da" não ajudam a achar nada.
    private const int TamanhoMinimoDaPalavra = 3;

    public FerramentaLlm Definicao { get; } = new(
        Nome,
        "Busca os procedimentos da clínica com preço, descrição e duração. Use sempre que o paciente perguntar " +
        "de um procedimento, de valores ou do que a clínica faz. Os preços só podem vir daqui. " +
        "Passe no termo o nome ou parte do nome do procedimento, como o paciente escreveu. " +
        "Sem termo, devolve a lista de procedimentos da clínica.",
        JsonDasFerramentas.Esquema(new
        {
            type = "object",
            properties = new
            {
                termo = new
                {
                    type = "string",
                    description = "Nome ou parte do nome do procedimento, como \"limpeza de pele\". Vazio para listar todos.",
                },
            },
            required = Array.Empty<string>(),
        }));

    public async Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        var termo = JsonDasFerramentas.TextoOpcional(entrada, "termo");

        // O filtro de clínica do DbContext garante que só vêm procedimentos da clínica atual.
        var ativos = await banco.Procedimentos
            .AsNoTracking()
            .Where(p => p.Ativo)
            .OrderBy(p => p.Nome)
            .ToListAsync(cancellationToken);

        var palavras = termo is null ? [] : Palavras(termo);
        string? observacao = null;
        List<Procedimento> encontrados;

        if (palavras.Count == 0)
        {
            encontrados = ativos;
        }
        else
        {
            encontrados = [.. ativos.Where(p => palavras.All(palavra => Contem(p, palavra)))];
            if (encontrados.Count == 0)
            {
                encontrados = [.. ativos.Where(p => palavras.Any(palavra => Contem(p, palavra)))];
                if (encontrados.Count > 0)
                {
                    observacao = "Nenhum procedimento tem todas as palavras do termo; estes têm parte delas. Confirme com o paciente se é algum destes.";
                }
            }
        }

        if (ativos.Count == 0)
        {
            observacao = "A clínica não tem procedimentos cadastrados. Não invente: diga que vai confirmar com a equipe.";
        }
        else if (encontrados.Count == 0)
        {
            observacao = "Nenhum procedimento encontrado com esse termo. Não invente: ofereça a lista de procedimentos ou confirme com a equipe.";
        }
        else if (encontrados.Count > MaximoDeResultados)
        {
            observacao = $"Há {encontrados.Count} procedimentos; aparecem só os {MaximoDeResultados} primeiros. Peça um termo mais específico se precisar.";
        }

        return JsonDasFerramentas.Escrever(new
        {
            Termo = termo,
            Encontrados = encontrados.Count,
            Procedimentos = encontrados.Take(MaximoDeResultados).Select(p => new
            {
                p.Nome,
                p.Descricao,
                Preco = JsonDasFerramentas.Preco(p.Preco),
                DuracaoEmMinutos = p.DuracaoEmMinutos,
            }),
            Observacao = observacao,
        });
    }

    private static bool Contem(Procedimento procedimento, string palavra)
    {
        var texto = Normalizar($"{procedimento.Nome} {procedimento.Descricao}");

        // Plural simples: "limpezas" também encontra "limpeza".
        return texto.Contains(palavra, StringComparison.Ordinal)
            || (palavra.Length > TamanhoMinimoDaPalavra && palavra.EndsWith('s') && texto.Contains(palavra[..^1], StringComparison.Ordinal));
    }

    private static List<string> Palavras(string termo) =>
        [.. Normalizar(termo)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= TamanhoMinimoDaPalavra)
            .Distinct()];

    /// <summary>Minúsculas, sem acento e só com letras, números e espaços.</summary>
    private static string Normalizar(string texto)
    {
        var resultado = new StringBuilder(texto.Length);
        foreach (var caractere in texto.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            resultado.Append(char.IsLetterOrDigit(caractere) ? caractere : ' ');
        }

        return resultado.ToString();
    }
}
