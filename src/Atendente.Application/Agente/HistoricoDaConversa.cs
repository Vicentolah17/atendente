using System.Text;
using Atendente.Application.Ia;
using Atendente.Application.Persistencia;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Agente;

/// <summary>
/// Monta as mensagens que a IA vê: as mais recentes da conversa, inteiras, em turnos de paciente
/// e atendente. As mais antigas ficam no resumo da conversa, que vai no prompt de sistema.
/// </summary>
/// <remarks>
/// O resumo é refeito em lote: só quando passam de <see cref="LimiteSemResumo"/> mensagens fora
/// dele, as mais antigas entram no resumo e sobram <see cref="MensagensNoHistorico"/>. Assim a IA
/// não é chamada para resumir a cada mensagem.
/// </remarks>
public sealed class HistoricoDaConversa(IAppDbContext banco, ILlmClient llm, ILogger<HistoricoDaConversa> logger)
{
    /// <summary>Quantas mensagens ficam inteiras depois de um resumo.</summary>
    public const int MensagensNoHistorico = 20;

    /// <summary>A partir de quantas mensagens fora do resumo as mais antigas são resumidas.</summary>
    public const int LimiteSemResumo = 30;

    /// <summary>Folga para o raciocínio do modelo: o resumo em si tem no máximo 800 caracteres.</summary>
    public const int MaxTokensDoResumo = 4_000;

    private static readonly string InstrucoesDoResumo = ModelosDePrompt.Ler(ModelosDePrompt.Resumo);

    /// <summary>
    /// Carrega as mensagens gravadas da conversa e, se for a hora, atualiza o resumo (a conversa
    /// fica alterada; quem chamou grava). A última mensagem precisa ser do paciente.
    /// </summary>
    /// <param name="modelo">Modelo da clínica para o resumo; vazio usa o padrão.</param>
    /// <exception cref="InvalidOperationException">Não há mensagem do paciente para responder.</exception>
    public async Task<HistoricoMontado> MontarAsync(Conversa conversa, string? modelo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conversa);

        var resumoAte = conversa.ResumoAte;
        var mensagens = await banco.Mensagens
            .AsNoTracking()
            .Where(m => m.ConversaId == conversa.Id && (resumoAte == null || m.CriadaEm > resumoAte))
            .OrderBy(m => m.CriadaEm)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

        var uso = UsoDeTokens.Zero;
        var modeloDoResumo = string.Empty;
        var corte = PontoDeCorte(mensagens);
        if (corte > 0)
        {
            var resumidas = mensagens[..corte];
            var resposta = await ResumirAsync(conversa.Resumo, resumidas, modelo, cancellationToken);
            uso = resposta.Uso;
            modeloDoResumo = resposta.Modelo;

            if (resposta.MotivoParada == MotivoParada.Fim && !string.IsNullOrWhiteSpace(resposta.Texto))
            {
                conversa.AtualizarResumo(Recortar(resposta.Texto), resumidas[^1].CriadaEm);
                mensagens = mensagens[corte..];
                logger.LogInformation("Resumo da conversa atualizado com {Mensagens} mensagens antigas", resumidas.Count);
            }
            else
            {
                // Sem resumo novo, a IA recebe mais mensagens desta vez; na próxima, tenta de novo.
                logger.LogWarning("Resumo da conversa não foi gerado (parada {MotivoParada}); seguem as mensagens inteiras", resposta.MotivoParada);
            }
        }

        return new HistoricoMontado(ParaTurnos(mensagens), uso, modeloDoResumo);
    }

    /// <summary>
    /// Onde cortar para resumir: deixa as <see cref="MensagensNoHistorico"/> mais recentes, começando
    /// numa mensagem do paciente (a IA exige que a conversa comece por ele) e sem separar mensagens
    /// do mesmo instante. Zero quando ainda não é hora de resumir.
    /// </summary>
    internal static int PontoDeCorte(IReadOnlyList<Mensagem> mensagens)
    {
        if (mensagens.Count <= LimiteSemResumo)
        {
            return 0;
        }

        var corte = mensagens.Count - MensagensNoHistorico;
        while (corte < mensagens.Count
            && (mensagens[corte].Direcao != DirecaoMensagem.Entrada || mensagens[corte].CriadaEm == mensagens[corte - 1].CriadaEm))
        {
            corte++;
        }

        return corte < mensagens.Count ? corte : 0;
    }

    /// <summary>
    /// Entrada vira turno do paciente e saída, turno do atendente. Mensagens seguidas do mesmo lado
    /// ficam num turno só, com um bloco de texto cada.
    /// </summary>
    internal static IReadOnlyList<MensagemLlm> ParaTurnos(IEnumerable<Mensagem> mensagens)
    {
        // A conversa enviada à IA precisa começar pelo paciente.
        var lista = mensagens.SkipWhile(m => m.Direcao != DirecaoMensagem.Entrada).ToList();

        List<MensagemLlm> turnos = [];
        foreach (var grupo in Agrupar(lista))
        {
            List<BlocoLlm> blocos = [.. grupo.Select(m => new TextoLlm(Texto(m)))];
            turnos.Add(grupo[0].Direcao == DirecaoMensagem.Entrada ? MensagemLlm.DoUsuario(blocos) : MensagemLlm.DoAssistente(blocos));
        }

        if (turnos.Count == 0 || turnos[^1].Papel != PapelLlm.Usuario)
        {
            throw new InvalidOperationException("A conversa não tem mensagem do paciente esperando resposta.");
        }

        return turnos;
    }

    private static IEnumerable<List<Mensagem>> Agrupar(List<Mensagem> mensagens)
    {
        List<Mensagem> atual = [];
        foreach (var mensagem in mensagens)
        {
            if (atual.Count > 0 && atual[0].Direcao != mensagem.Direcao)
            {
                yield return atual;
                atual = [];
            }

            atual.Add(mensagem);
        }

        if (atual.Count > 0)
        {
            yield return atual;
        }
    }

    /// <summary>O texto como a IA lê. Mídia vira uma descrição: o agente só entende texto.</summary>
    internal static string Texto(Mensagem mensagem)
    {
        if (mensagem.Tipo == "text" || mensagem.Direcao == DirecaoMensagem.Saida)
        {
            return mensagem.Conteudo;
        }

        var descricao = $"[O paciente mandou {NomeDoTipo(mensagem.Tipo)}, que o atendimento não consegue abrir.]";
        return string.IsNullOrWhiteSpace(mensagem.Conteudo) ? descricao : $"{descricao} {mensagem.Conteudo}";
    }

    private static string NomeDoTipo(string tipo) => tipo switch
    {
        "image" => "uma imagem",
        "audio" => "um áudio",
        "video" => "um vídeo",
        "document" => "um documento",
        "sticker" => "uma figurinha",
        "location" => "uma localização",
        "contacts" => "um contato",
        _ => $"uma mensagem do tipo {tipo}",
    };

    private async Task<RespostaLlm> ResumirAsync(
        string? resumoAnterior, IReadOnlyList<Mensagem> mensagens, string? modelo, CancellationToken cancellationToken)
    {
        var texto = new StringBuilder();
        if (resumoAnterior is not null)
        {
            texto.Append("<resumo_anterior>\n").Append(Neutralizar(resumoAnterior)).Append("\n</resumo_anterior>\n\n");
        }

        texto.Append("<mensagens>\n");
        foreach (var mensagem in mensagens)
        {
            texto.Append(mensagem.Direcao == DirecaoMensagem.Entrada ? "Paciente: " : "Atendente: ")
                .Append(Neutralizar(Texto(mensagem).ReplaceLineEndings(" ")))
                .Append('\n');
        }

        texto.Append("</mensagens>");

        var pedido = new PedidoLlm(InstrucoesDoResumo, [MensagemLlm.DoUsuario(texto.ToString())])
        {
            Modelo = modelo,
            MaxTokens = MaxTokensDoResumo,
        };

        return await llm.GerarAsync(pedido, cancellationToken);
    }

    // O resumo fica no banco com tamanho máximo; um resumo comprido demais é cortado, não descartado.
    private static string Recortar(string resumo)
    {
        var limpo = resumo.Trim();
        return limpo.Length <= Conversa.TamanhoMaximoResumo ? limpo : limpo[..Conversa.TamanhoMaximoResumo];
    }

    private static string Neutralizar(string texto) => texto.Replace('<', '‹').Replace('>', '›');
}

/// <summary>As mensagens para a IA e o que custou resumir (zero e sem modelo quando não houve resumo).</summary>
public sealed record HistoricoMontado(IReadOnlyList<MensagemLlm> Mensagens, UsoDeTokens UsoDoResumo, string ModeloDoResumo = "");
