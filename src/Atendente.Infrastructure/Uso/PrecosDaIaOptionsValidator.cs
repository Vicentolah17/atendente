using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Uso;

// Escrito à mão: o validador gerado não entra nos valores de um dicionário.
internal sealed class PrecosDaIaOptionsValidator : IValidateOptions<PrecosDaIaOptions>
{
    public ValidateOptionsResult Validate(string? name, PrecosDaIaOptions options)
    {
        List<string> erros = [];
        foreach (var (modelo, preco) in options.Modelos)
        {
            if (string.IsNullOrWhiteSpace(modelo))
            {
                erros.Add("PrecosDaIa:Modelos tem um modelo sem nome.");
            }

            if (preco is null)
            {
                erros.Add($"PrecosDaIa:Modelos:{modelo} está vazio.");
                continue;
            }

            if (preco.EntradaPorMilhao < 0 || preco.SaidaPorMilhao < 0 || preco.LeituraDoCachePorMilhao < 0 || preco.EscritaNoCachePorMilhao < 0)
            {
                erros.Add($"PrecosDaIa:Modelos:{modelo} tem preço negativo.");
            }
        }

        return erros.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(erros);
    }
}
