using System.Text.Json;
using Atendente.Application.Ia;
using Atendente.Domain.Atendimento;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// Guarda o que o paciente contou de si: nome, interesse e urgência. Altera só o paciente da
/// conversa atual; a gravação no banco acontece no fim do atendimento, junto com a resposta.
/// </summary>
public sealed class AtualizarDadosPaciente : IFerramentaDoAgente
{
    public const string Nome = "atualizar_dados_paciente";

    private static readonly Dictionary<string, Urgencia> Urgencias = new()
    {
        ["baixa"] = Urgencia.Baixa,
        ["media"] = Urgencia.Media,
        ["alta"] = Urgencia.Alta,
    };

    public FerramentaLlm Definicao { get; } = new(
        Nome,
        "Registra dados que o próprio paciente informou na conversa: o nome, o procedimento ou assunto de interesse " +
        "e a urgência. Use assim que ele disser algum deles. Mande só os campos que mudaram. " +
        "Não registre dados de saúde nem nada que o paciente não tenha dito.",
        JsonDasFerramentas.Esquema(new
        {
            type = "object",
            properties = new
            {
                nome = new { type = "string", description = "Nome do paciente, como ele se apresentou." },
                interesse = new
                {
                    type = "string",
                    description = "O que o paciente procura, em poucas palavras, como \"limpeza de pele\" ou \"dor no joelho\".",
                },
                urgencia = new
                {
                    type = "string",
                    @enum = new[] { "baixa", "media", "alta" },
                    description = "baixa: só pesquisando. media: quer fazer nas próximas semanas. " +
                        "alta: quer resolver nos próximos dias ou relata dor ou incômodo forte.",
                },
            },
            required = Array.Empty<string>(),
        }));

    public Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        var nome = JsonDasFerramentas.TextoOpcional(entrada, "nome");
        var interesse = JsonDasFerramentas.TextoOpcional(entrada, "interesse");
        var textoDaUrgencia = JsonDasFerramentas.TextoOpcional(entrada, "urgencia");

        if (nome is null && interesse is null && textoDaUrgencia is null)
        {
            throw new EntradaInvalidaException("Mande pelo menos um dos campos: nome, interesse ou urgencia.");
        }

        Urgencia? urgencia = null;
        if (textoDaUrgencia is not null)
        {
            urgencia = Urgencias.TryGetValue(textoDaUrgencia.ToLowerInvariant(), out var valor)
                ? valor
                : throw new EntradaInvalidaException("A urgencia deve ser baixa, media ou alta.");
        }

        var paciente = contexto.Paciente;
        List<string> atualizados = [];
        try
        {
            if (nome is not null)
            {
                paciente.InformarNome(nome);
                atualizados.Add("nome");
            }

            if (interesse is not null)
            {
                paciente.RegistrarInteresse(interesse);
                atualizados.Add("interesse");
            }
        }
        catch (ArgumentException erro)
        {
            throw new EntradaInvalidaException(
                $"Texto longo demais: nome até {Paciente.TamanhoMaximoNome} caracteres e interesse até {Paciente.TamanhoMaximoInteresse}.",
                erro);
        }

        if (urgencia is { } definida)
        {
            paciente.InformarUrgencia(definida);
            atualizados.Add("urgencia");
        }

        return Task.FromResult(JsonDasFerramentas.Escrever(new { Registrado = atualizados }));
    }
}
