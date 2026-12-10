using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Atendimento;

/// <summary>
/// O atendimento de um paciente pela clínica. Cada paciente tem uma conversa: quando ela é encerrada
/// e o paciente volta a escrever, a mesma conversa reabre, com o resumo do que já foi falado.
/// </summary>
public sealed class Conversa : IPertenceAClinica
{
    public const int TamanhoMaximoResumo = 4000;

    /// <summary>
    /// Regra da Meta: a clínica pode responder livremente por 24 horas depois da última mensagem do
    /// paciente. Fora dessa janela, só com template aprovado.
    /// </summary>
    public static readonly TimeSpan DuracaoDaJanela = TimeSpan.FromHours(24);

    private readonly List<TransicaoConversa> _transicoes = [];

    private readonly List<Handoff> _handoffs = [];

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    public Guid PacienteId { get; private set; }

    public EstadoConversa Estado { get; private set; }

    /// <summary>Até quando a janela de 24 horas da Meta está aberta. Vazio antes da primeira mensagem do paciente.</summary>
    public DateTimeOffset? JanelaAbertaAte { get; private set; }

    /// <summary>Resumo do que já foi conversado, para o agente não depender do histórico inteiro.</summary>
    public string? Resumo { get; private set; }

    /// <summary>
    /// Até qual mensagem o resumo cobre: as mensagens criadas até este instante já estão nele e
    /// não voltam inteiras para a IA. Vazio enquanto não há resumo.
    /// </summary>
    public DateTimeOffset? ResumoAte { get; private set; }

    public DateTimeOffset? TransferidaParaHumanoEm { get; private set; }

    /// <summary>O número da clínica pelo qual o paciente escreveu por último. Vazio em conversas antigas.</summary>
    public string? PhoneNumberId { get; private set; }

    public DateTimeOffset IniciadaEm { get; private set; }

    /// <summary>
    /// Histórico de mudanças de estado. Ao ler do banco, só vem preenchido se for carregado junto;
    /// as transições novas entram aqui e são gravadas com a conversa.
    /// </summary>
    public IReadOnlyList<TransicaoConversa> Transicoes => _transicoes;

    /// <summary>
    /// Passagens para a equipe. Como as transições, só vem preenchida se for carregada junto;
    /// os handoffs novos entram aqui e são gravados com a conversa.
    /// </summary>
    public IReadOnlyList<Handoff> Handoffs => _handoffs;

    // Usado pelo EF Core ao ler do banco.
    private Conversa()
    {
    }

    /// <summary>
    /// Abre a conversa de um paciente. Ela herda a clínica dele: se o paciente já foi gravado,
    /// a conversa não pode ser gravada em outra clínica.
    /// </summary>
    public static Conversa Iniciar(Paciente paciente, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(paciente);

        var agoraUtc = agora.ToUniversalTime();

        return new Conversa
        {
            Id = Guid.CreateVersion7(agoraUtc),
            ClinicaId = paciente.ClinicaId,
            PacienteId = paciente.Id,
            Estado = EstadoConversa.Nova,
            IniciadaEm = agoraUtc,
        };
    }

    /// <summary>
    /// Toda mensagem do paciente reabre a janela de 24 horas, contada a partir do momento em que ele escreveu.
    /// Mensagens processadas fora de ordem não encurtam a janela.
    /// A primeira mensagem, ou a volta numa conversa encerrada, põe o agente para atender.
    /// Nos outros estados a conversa continua onde está (em AguardandoHumano, a equipe segue com ela).
    /// </summary>
    public void RegistrarMensagemDoPaciente(DateTimeOffset enviadaEm)
    {
        var fim = enviadaEm.ToUniversalTime() + DuracaoDaJanela;

        if (JanelaAbertaAte is null || fim > JanelaAbertaAte)
        {
            JanelaAbertaAte = fim;
        }

        if (Estado == EstadoConversa.Nova)
        {
            IrPara(EstadoConversa.EmAtendimento, MotivoTransicao.PrimeiraMensagem, enviadaEm);
        }
        else if (Estado == EstadoConversa.Encerrada)
        {
            IrPara(EstadoConversa.EmAtendimento, MotivoTransicao.PacienteVoltou, enviadaEm);
        }
    }

    public bool JanelaAberta(DateTimeOffset agora) => JanelaAbertaAte > agora;

    /// <summary>
    /// Guarda o número da clínica pelo qual o paciente escreveu por último: os avisos desta conversa
    /// saem por ele, que é a conta do WhatsApp Business onde estão os templates aprovados.
    /// </summary>
    public void RegistrarNumeroDaClinica(string phoneNumberId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberId);
        var limpo = phoneNumberId.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, NumeroWhatsApp.TamanhoMaximoId, nameof(phoneNumberId));

        PhoneNumberId = limpo;
    }

    /// <summary>
    /// O agente registrou um pedido de agendamento. Um segundo pedido na mesma conversa
    /// mantém o estado: o pedido em si fica registrado à parte.
    /// </summary>
    /// <returns>true se o estado mudou.</returns>
    public bool RegistrarPedidoDeAgendamento(DateTimeOffset agora)
    {
        if (Estado == EstadoConversa.AgendamentoSolicitado)
        {
            return false;
        }

        IrPara(EstadoConversa.AgendamentoSolicitado, MotivoTransicao.PedidoDeAgendamento, agora);
        return true;
    }

    /// <summary>
    /// Passa a conversa para a equipe e abre o <see cref="Handoff"/>, gravado junto com a conversa.
    /// A partir daqui o agente fica em silêncio.
    /// </summary>
    /// <param name="motivo">Por que transferiu, como "paciente pediu para falar com uma pessoa".</param>
    /// <param name="resumo">O que a recepção precisa saber para continuar.</param>
    public Handoff TransferirParaHumano(
        string motivo,
        DateTimeOffset agora,
        string? resumo = null,
        OrigemHandoff origem = OrigemHandoff.Agente)
    {
        // Primeiro o handoff, que valida os textos: se algo não serve, a conversa não muda.
        var handoff = Handoff.Abrir(this, origem, motivo, resumo, agora);

        IrPara(EstadoConversa.AguardandoHumano, MotivoTransicao.TransferenciaParaHumano, agora, motivo);
        TransferidaParaHumanoEm = agora.ToUniversalTime();
        _handoffs.Add(handoff);

        return handoff;
    }

    /// <summary>Se o agente ainda pode transferir a conversa para a equipe.</summary>
    public bool PodeTransferirParaHumano =>
        MaquinaDeEstadosDaConversa.Permite(Estado, MotivoTransicao.TransferenciaParaHumano, EstadoConversa.AguardandoHumano);

    /// <summary>A recepção terminou o atendimento: o agente volta a responder e o handoff fecha.</summary>
    /// <remarks>Carregue os handoffs abertos junto com a conversa: são eles que fecham aqui.</remarks>
    public void DevolverAoAgentePelaRecepcao(DateTimeOffset agora) =>
        SairDaEquipe(EstadoConversa.EmAtendimento, MotivoTransicao.RecepcaoEncerrou, agora);

    /// <summary>Ninguém da equipe assumiu dentro do tempo limite: o agente volta a responder e o handoff fecha.</summary>
    /// <remarks>Carregue os handoffs abertos junto com a conversa: são eles que fecham aqui.</remarks>
    public void DevolverAoAgentePorTempoLimite(DateTimeOffset agora) =>
        SairDaEquipe(EstadoConversa.EmAtendimento, MotivoTransicao.TempoLimiteDoHandoff, agora);

    /// <summary>
    /// Ninguém escreveu por 24 horas. Se a conversa estava com a equipe, o handoff fecha.
    /// Se o paciente voltar, a conversa reabre com o agente.
    /// </summary>
    /// <remarks>Carregue os handoffs abertos junto com a conversa: são eles que fecham aqui.</remarks>
    public void EncerrarPorInatividade(DateTimeOffset agora) =>
        SairDaEquipe(EstadoConversa.Encerrada, MotivoTransicao.Inatividade, agora);

    /// <summary>
    /// Quando a conversa encerra por inatividade: 24 horas depois da última mensagem do paciente,
    /// o mesmo momento em que fecha a janela da Meta. Sem mensagem nenhuma, conta do início.
    /// </summary>
    public DateTimeOffset InativaApos => JanelaAbertaAte ?? IniciadaEm + DuracaoDaJanela;

    /// <summary>
    /// Aplica os prazos da conversa: encerra a que ficou 24 horas sem mensagem e devolve ao agente a
    /// que passou do tempo limite com a equipe. Se os dois venceram, encerra.
    /// </summary>
    /// <remarks>Carregue os handoffs abertos junto com a conversa: são eles que fecham aqui.</remarks>
    public PrazoVencido AplicarPrazos(DateTimeOffset agora, TimeSpan tempoLimiteDoHandoff)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(tempoLimiteDoHandoff, TimeSpan.Zero);

        if (Estado != EstadoConversa.Encerrada && agora >= InativaApos)
        {
            EncerrarPorInatividade(agora);
            return PrazoVencido.Inatividade;
        }

        if (Estado == EstadoConversa.AguardandoHumano
            && TransferidaParaHumanoEm is { } transferidaEm
            && agora >= transferidaEm + tempoLimiteDoHandoff)
        {
            DevolverAoAgentePorTempoLimite(agora);
            return PrazoVencido.TempoLimiteDoHandoff;
        }

        return PrazoVencido.Nenhum;
    }

    private void SairDaEquipe(EstadoConversa para, MotivoTransicao motivo, DateTimeOffset agora)
    {
        IrPara(para, motivo, agora);

        foreach (var handoff in _handoffs.Where(h => h.Aberto))
        {
            handoff.Resolver(motivo, agora);
        }
    }

    /// <summary>Troca o resumo por um que cobre as mensagens até <paramref name="ate"/>.</summary>
    /// <param name="ate">Quando foi criada a última mensagem resumida. Nunca volta para trás.</param>
    public void AtualizarResumo(string resumo, DateTimeOffset ate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumo);
        var limpo = resumo.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, TamanhoMaximoResumo, nameof(resumo));

        var ateUtc = ate.ToUniversalTime();
        if (ResumoAte is { } anterior && ateUtc < anterior)
        {
            throw new ArgumentException($"O resumo já cobre até {anterior:O}; não pode voltar para {ateUtc:O}.", nameof(ate));
        }

        Resumo = limpo;
        ResumoAte = ateUtc;
    }

    /// <summary>Único caminho para mudar o estado: confere a máquina de estados e registra a transição.</summary>
    private void IrPara(EstadoConversa para, MotivoTransicao motivo, DateTimeOffset quando, string? detalhe = null)
    {
        if (!MaquinaDeEstadosDaConversa.Permite(Estado, motivo, para))
        {
            throw new TransicaoInvalidaException(Estado, para, motivo);
        }

        _transicoes.Add(TransicaoConversa.Criar(this, para, motivo, detalhe, quando));
        Estado = para;
    }
}
