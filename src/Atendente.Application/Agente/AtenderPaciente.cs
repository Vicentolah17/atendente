using System.Globalization;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Operacao;
using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Agente;

/// <summary>
/// O agente de IA responde a um grupo de mensagens do paciente: grava o que chegou, monta o
/// histórico e o prompt, roda o loop de ferramentas e envia a resposta pelo WhatsApp.
/// </summary>
/// <remarks>
/// Pode rodar de novo para o mesmo grupo (nova tentativa da fila): mensagens já gravadas não são
/// gravadas nem contadas outra vez. Os tokens são contados logo depois da IA, antes do envio,
/// porque foram gastos mesmo que o envio falhe e a IA precise ser chamada de novo.
/// </remarks>
public sealed class AtenderPaciente(
    IAppDbContext banco,
    IWhatsAppGateway whatsApp,
    PromptBuilder prompts,
    HistoricoDaConversa historico,
    LoopDeFerramentas loop,
    ContadorDeUso contador,
    LimitesDeUso limites,
    IAlertasDoOperador alertas,
    TimeProvider relogio,
    ILogger<AtenderPaciente> logger) : IProcessarMensagemRecebida
{
    /// <summary>O aviso único para quem escreve enquanto a conversa está com a equipe.</summary>
    public const string AvisoDeEspera = "Já avisamos a equipe da clínica, e logo alguém entra em contato com você.";

    /// <summary>O aviso, uma vez por dia, para o paciente que passou do limite diário de mensagens.</summary>
    public const string AvisoDeLimiteDoPaciente = "Por hoje atingimos o limite de mensagens deste atendimento. Amanhã eu sigo com você por aqui!";

    /// <summary>O que o paciente recebe quando a clínica passou do limite de gasto e a equipe assume.</summary>
    public const string AvisoDeLimiteDeGasto = "Recebemos sua mensagem! A equipe da clínica vai continuar seu atendimento por aqui em breve.";

    public const string MotivoDoLimiteDeGasto = "A clínica atingiu o limite de gasto diário com a IA.";

    public async Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken)
    {
        var primeira = GrupoDeUmPaciente(mensagens);
        var agora = relogio.GetUtcNow();

        var clinica = await banco.CarregarClinicaAtualAsync(cancellationToken);
        if (!clinica.NumerosWhatsApp.Any(n => n.PhoneNumberId == primeira.PhoneNumberId))
        {
            throw new InvalidOperationException($"O número {primeira.PhoneNumberId} não é da clínica do escopo.");
        }

        var (paciente, conversa) = await CarregarAtendimentoAsync(primeira.Remetente, agora, cancellationToken);
        var conversaComecando = conversa.Estado is EstadoConversa.Nova or EstadoConversa.Encerrada;

        var (novas, ultimaRecebida) = await GravarRecebidasAsync(conversa, mensagens, agora, cancellationToken);
        conversa.RegistrarNumeroDaClinica(primeira.PhoneNumberId);
        await banco.SaveChangesAsync(cancellationToken);
        await contador.RegistrarAsync(
            IncrementoDeUso.DeMensagensRecebidas(novas)
                + (conversaComecando ? IncrementoDeUso.DeConversaIniciada() : IncrementoDeUso.Nenhum),
            agora,
            cancellationToken);

        if (conversa.Estado == EstadoConversa.AguardandoHumano)
        {
            await AvisarQueAEquipeFoiChamadaAsync(primeira, conversa, ultimaRecebida, agora, cancellationToken);
            return;
        }

        // Antes de qualquer chamada à IA, inclusive a do resumo do histórico.
        var limite = await limites.VerificarAsync(clinica, conversa, agora, cancellationToken);
        if (limite != LimiteDeUso.Nenhum)
        {
            await ResponderNoLimiteAsync(limite, primeira, clinica, paciente, conversa, ultimaRecebida, agora, cancellationToken);
            return;
        }

        var montado = await historico.MontarAsync(conversa, clinica.Agente.Modelo, cancellationToken);
        await banco.SaveChangesAsync(cancellationToken);
        await contador.RegistrarAsync(contador.DaIa(montado.ModeloDoResumo, montado.UsoDoResumo), agora, cancellationToken);

        var pedido = new PedidoLlm(prompts.Montar(clinica, paciente, conversa, agora), montado.Mensagens)
        {
            Modelo = clinica.Agente.Modelo,
            MaxTokens = clinica.Agente.MaxTokens,
        };
        var resposta = await loop.ExecutarAsync(pedido, new ContextoDasFerramentas(clinica, paciente, conversa, agora), cancellationToken);
        await contador.RegistrarAsync(contador.DaIa(resposta.Modelo, resposta.Uso), agora, cancellationToken);

        var texto = TextoParaEnviar(resposta, clinica, paciente);
        var wamid = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, texto, cancellationToken);

        // Daqui em diante a resposta já saiu: grava mesmo se a aplicação estiver parando,
        // senão a nova tentativa mandaria a mesma resposta de novo.
        // A resposta fica depois das mensagens que ela responde, mesmo com relógios iguais.
        var enviadaEm = Maximo(relogio.GetUtcNow(), ultimaRecebida.AddMilliseconds(1));
        var enviada = Mensagem.CriarTextoEnviado(wamid, texto, enviadaEm, conversa);
        enviada.RegistrarTokens(ParaInt(resposta.Uso.TotalEntrada), ParaInt(resposta.Uso.Saida));
        banco.Mensagens.Add(enviada);
        paciente.AceitarAvisoDePrivacidade(agora);
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), agora, CancellationToken.None);

        logger.LogInformation(
            "Agente respondeu {Quantidade} mensagens em {Rodadas} rodadas com {Wamid}", mensagens.Count, resposta.Rodadas, wamid);
    }

    /// <summary>
    /// A equipe está com a conversa e o agente fica em silêncio. Se o paciente insistir, recebe
    /// uma vez por handoff um aviso fixo, sem IA, de que a equipe já foi chamada.
    /// </summary>
    private async Task AvisarQueAEquipeFoiChamadaAsync(
        MensagemRecebida primeira,
        Conversa conversa,
        DateTimeOffset ultimaRecebida,
        DateTimeOffset agora,
        CancellationToken cancellationToken)
    {
        var conversaId = conversa.Id;
        var handoff = await banco.Handoffs
            .Where(h => h.ConversaId == conversaId && h.ResolvidoEm == null)
            .SingleOrDefaultAsync(cancellationToken);

        if (handoff is null || !handoff.DeveAvisarEspera)
        {
            logger.LogInformation("Conversa com a equipe: mensagens gravadas sem resposta do agente");
            return;
        }

        var wamid = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, AvisoDeEspera, cancellationToken);

        var enviadaEm = Maximo(relogio.GetUtcNow(), ultimaRecebida.AddMilliseconds(1));
        banco.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, AvisoDeEspera, enviadaEm, conversa));
        handoff.RegistrarAvisoDeEspera(agora);
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), agora, CancellationToken.None);

        logger.LogInformation("Conversa com a equipe: paciente recebeu o aviso de espera {Wamid}", wamid);
    }

    /// <summary>
    /// Um limite de uso foi atingido e a IA não é chamada. Paciente acima do limite dele recebe um
    /// aviso fixo uma vez por dia e depois fica sem resposta até o dia seguinte. Clínica acima do
    /// limite de gasto: a conversa vai para a equipe, e a recepção recebe o aviso de handoff de sempre.
    /// </summary>
    private async Task ResponderNoLimiteAsync(
        LimiteDeUso limite,
        MensagemRecebida primeira,
        Clinica clinica,
        Paciente paciente,
        Conversa conversa,
        DateTimeOffset ultimaRecebida,
        DateTimeOffset agora,
        CancellationToken cancellationToken)
    {
        string aviso;
        if (limite == LimiteDeUso.MensagensDoPaciente)
        {
            if (await limites.JaAvisouHojeAsync(clinica, conversa, AvisoDeLimiteDoPaciente, agora, cancellationToken))
            {
                logger.LogInformation("Paciente acima do limite diário de mensagens: gravadas sem resposta");
                return;
            }

            aviso = AvisoDeLimiteDoPaciente;
        }
        else
        {
            // Uma vez por clínica e dia: as conversas seguintes que batem no limite não geram outro alerta.
            var limiteDoDia = clinica.Agente.GastoDiarioMaximoEmUsoUsd.ToString("0.00", CultureInfo.InvariantCulture);
            alertas.Alertar(new Alerta(
                TipoDeAlerta.LimiteDeGasto,
                clinica.Id,
                $"A clínica passou do limite de gasto diário com a IA (US$ {limiteDoDia}). Até o fim do dia no fuso dela, as conversas vão para a equipe.")
            {
                Agrupador = GastoDiario.DiaDe(clinica.HorarioLocal(agora)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Silencio = TimeSpan.FromDays(1),
            });

            // Antes do envio: mesmo que o aviso não saia, a equipe fica com a conversa.
            if (conversa.PodeTransferirParaHumano)
            {
                conversa.TransferirParaHumano(MotivoDoLimiteDeGasto, agora, origem: OrigemHandoff.LimiteDeGasto);
                await banco.SaveChangesAsync(cancellationToken);
            }

            aviso = AvisoDeLimiteDeGasto;
        }

        var texto = PromptBuilder.ComAvisoDePrivacidade(aviso, clinica, paciente);
        var wamid = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, texto, cancellationToken);

        var enviadaEm = Maximo(relogio.GetUtcNow(), ultimaRecebida.AddMilliseconds(1));
        banco.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, texto, enviadaEm, conversa));
        paciente.AceitarAvisoDePrivacidade(agora);
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), agora, CancellationToken.None);

        logger.LogWarning("Limite de uso atingido ({Limite}): paciente recebeu o aviso fixo {Wamid}", limite, wamid);
    }

    /// <summary>
    /// O que vai para o paciente. Resposta cortada, recusada ou vazia não sai: é falha definitiva,
    /// e o paciente recebe a mensagem fixa. No primeiro contato, o aviso de privacidade vai junto,
    /// mesmo que a IA tenha esquecido dele.
    /// </summary>
    internal static string TextoParaEnviar(RespostaDoAgente resposta, Clinica clinica, Paciente paciente)
    {
        if (resposta.MotivoParada != MotivoParada.Fim)
        {
            throw new FalhaNaIaException($"A IA parou sem uma resposta completa (parada {resposta.MotivoParada}).", transitoria: false);
        }

        var texto = resposta.Texto.Trim();
        if (texto.Length == 0)
        {
            throw new FalhaNaIaException("A IA terminou sem texto para o paciente.", transitoria: false);
        }

        var aviso = paciente.AceitouAvisoDePrivacidade ? null : PromptBuilder.AvisoDePrivacidade(clinica);
        if (aviso is not null && texto.Contains(aviso, StringComparison.Ordinal))
        {
            aviso = null;
        }

        var limite = IWhatsAppGateway.TamanhoMaximoTexto - (aviso is null ? 0 : aviso.Length + 2);
        texto = Recortar(texto, limite);

        return aviso is null ? texto : $"{texto}\n\n{aviso}";
    }

    // O prompt pede respostas curtas; se mesmo assim passar do limite do WhatsApp, corta num espaço.
    private static string Recortar(string texto, int limite)
    {
        if (texto.Length <= limite)
        {
            return texto;
        }

        var corte = texto.LastIndexOfAny([' ', '\n'], limite - 1);
        return texto[..(corte > 0 ? corte : limite)].TrimEnd();
    }

    private static MensagemRecebida GrupoDeUmPaciente(IReadOnlyList<MensagemRecebida> mensagens)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        ArgumentOutOfRangeException.ThrowIfZero(mensagens.Count, nameof(mensagens));

        var primeira = mensagens[0];
        if (mensagens.Any(m => m.Remetente != primeira.Remetente || m.PhoneNumberId != primeira.PhoneNumberId))
        {
            throw new ArgumentException("Um grupo só pode ter mensagens de um remetente para um número.", nameof(mensagens));
        }

        return primeira;
    }

    /// <summary>O paciente é o telefone na clínica; cada paciente tem uma conversa, que reabre quando ele volta.</summary>
    private async Task<(Paciente Paciente, Conversa Conversa)> CarregarAtendimentoAsync(
        string telefone, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var paciente = await banco.Pacientes.SingleOrDefaultAsync(p => p.Telefone == telefone, cancellationToken);
        if (paciente is null)
        {
            paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, agora);
            banco.Pacientes.Add(paciente);
        }

        var pacienteId = paciente.Id;
        var conversa = await banco.Conversas.SingleOrDefaultAsync(c => c.PacienteId == pacienteId, cancellationToken);
        if (conversa is null)
        {
            conversa = Conversa.Iniciar(paciente, agora);
            banco.Conversas.Add(conversa);
        }

        return (paciente, conversa);
    }

    /// <summary>
    /// Grava as mensagens do grupo que ainda não estão no banco. Devolve quantas eram novas e a hora
    /// da última mensagem da conversa.
    /// </summary>
    /// <remarks>
    /// A hora de cada uma é a do envio pelo paciente (relógio da Meta), nunca no futuro e sempre
    /// depois da última mensagem já gravada e do resumo: o histórico depende dessa ordem.
    /// </remarks>
    private async Task<(int Novas, DateTimeOffset Ultima)> GravarRecebidasAsync(
        Conversa conversa, IReadOnlyList<MensagemRecebida> mensagens, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var wamids = mensagens.Select(m => m.Wamid).ToList();
        var jaGravadas = await banco.Mensagens
            .Where(m => wamids.Contains(m.Wamid))
            .Select(m => m.Wamid)
            .ToListAsync(cancellationToken);

        var conversaId = conversa.Id;
        var ultimaGravada = await banco.Mensagens
            .Where(m => m.ConversaId == conversaId)
            .MaxAsync(m => (DateTimeOffset?)m.CriadaEm, cancellationToken);

        var anterior = Maximo(conversa.ResumoAte ?? DateTimeOffset.MinValue, ultimaGravada ?? DateTimeOffset.MinValue);
        var novas = 0;
        foreach (var recebida in mensagens.Where(m => !jaGravadas.Contains(m.Wamid)))
        {
            var enviadaEm = recebida.EnviadaEm is { } quando && quando < agora ? quando : agora;
            var criadaEm = enviadaEm > anterior ? enviadaEm : anterior.AddMilliseconds(1);
            anterior = criadaEm;

            conversa.RegistrarMensagemDoPaciente(enviadaEm);
            banco.Mensagens.Add(Mensagem.CriarRecebida(conversa, recebida.Wamid, recebida.Tipo, recebida.Texto ?? string.Empty, criadaEm));
            novas++;
        }

        return (novas, anterior);
    }

    private static DateTimeOffset Maximo(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static int ParaInt(long tokens) => tokens > int.MaxValue ? int.MaxValue : (int)tokens;
}
