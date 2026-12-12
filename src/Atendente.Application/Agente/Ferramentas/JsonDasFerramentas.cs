using System.Text.Encodings.Web;
using System.Text.Json;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>Lê a entrada das ferramentas e escreve o resultado em JSON.</summary>
internal static class JsonDasFerramentas
{
    // Acentos sem escape (ç): o resultado vai para a IA, não para uma página web, e fica mais curto.
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Escrever<T>(T resultado) => JsonSerializer.Serialize(resultado, Opcoes);

    public static JsonElement Esquema(object esquema) => JsonSerializer.SerializeToElement(esquema);

    /// <summary>Um texto opcional da entrada: ausente, nulo ou em branco vira null.</summary>
    public static string? TextoOpcional(JsonElement entrada, string campo)
    {
        if (entrada.ValueKind != JsonValueKind.Object)
        {
            throw new EntradaInvalidaException("A entrada deve ser um objeto JSON.");
        }

        if (!entrada.TryGetProperty(campo, out var valor) || valor.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (valor.ValueKind != JsonValueKind.String)
        {
            throw new EntradaInvalidaException($"O campo {campo} deve ser texto.");
        }

        var texto = valor.GetString();
        return string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
    }

    /// <summary>
    /// O telefone como o paciente lê: "(63) 99999-0000" para números do Brasil, "+" e os dígitos para
    /// os demais. Recebe só dígitos, com o código do país, como o cadastro guarda.
    /// </summary>
    public static string Telefone(string digitos)
    {
        if (digitos.StartsWith("55", StringComparison.Ordinal) && digitos.Length is 12 or 13)
        {
            var ddd = digitos[2..4];
            var numero = digitos[4..];
            return $"({ddd}) {numero[..^4]}-{numero[^4..]}";
        }

        return $"+{digitos}";
    }

    /// <summary>O preço como o paciente deve ouvir: o tipo já vem escrito junto do valor.</summary>
    public static string Preco(Preco preco) => preco.Tipo switch
    {
        TipoPreco.Fixo => Calendario.Reais(preco.Valor!.Value),
        TipoPreco.APartirDe => $"a partir de {Calendario.Reais(preco.Valor!.Value)}",
        TipoPreco.SobAvaliacao => "sob avaliação: o valor é definido na avaliação presencial",
        _ => throw new ArgumentOutOfRangeException(nameof(preco), preco.Tipo, "Tipo de preço desconhecido."),
    };
}
