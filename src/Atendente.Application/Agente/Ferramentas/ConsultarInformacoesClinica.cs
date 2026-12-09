using System.Text.Json;
using Atendente.Application.Ia;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>Os dados fixos da clínica: nome, área, endereço e convênios.</summary>
public sealed class ConsultarInformacoesClinica : IFerramentaDoAgente
{
    public const string Nome = "consultar_informacoes_clinica";

    private const string NaoCadastrado = "não cadastrado: não invente, diga que vai confirmar com a equipe";

    public FerramentaLlm Definicao { get; } = new(
        Nome,
        "Devolve o nome, a área de atuação, o endereço e os convênios aceitos pela clínica. " +
        "Use quando o paciente perguntar onde fica a clínica, se atende algum convênio ou plano de saúde, " +
        "ou outra informação geral da clínica.",
        JsonDasFerramentas.Esquema(new
        {
            type = "object",
            properties = new { },
            required = Array.Empty<string>(),
        }));

    // A clínica já vem carregada no contexto: é sempre a do escopo atual.
    public Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        var clinica = contexto.Clinica;

        return Task.FromResult(JsonDasFerramentas.Escrever(new
        {
            clinica.Nome,
            Area = clinica.Nicho,
            Endereco = clinica.Endereco ?? NaoCadastrado,
            Convenios = clinica.Convenios ?? NaoCadastrado,
        }));
    }
}
