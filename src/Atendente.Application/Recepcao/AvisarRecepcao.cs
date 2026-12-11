using System.Text.RegularExpressions;
using Atendente.Application.Operacao;
using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Recepcao;

/// <summary>
/// Avisa a recepção de uma conversa transferida: manda ao WhatsApp da equipe, pelo número da
/// clínica, o template com nome, telefone, interesse e resumo. Roda fora do atendimento, chamado
/// pelo worker de avisos, depois que o handoff já está gravado.
/// </summary>
/// <remarks>
/// O template precisa ser criado e aprovado na conta do WhatsApp Business de cada clínica, com o
/// nome <see cref="NomeDoTemplate"/>, no idioma <see cref="IdiomaDoTemplate"/>, categoria utilidade
/// e quatro variáveis no corpo, nesta ordem: nome, telefone, interesse e resumo.
/// </remarks>
public sealed partial class AvisarRecepcao(
    IAppDbContext banco,
    IWhatsAppGateway whatsApp,
    ContadorDeUso contador,
    TimeProvider relogio,
    IAlertasDoOperador alertas,
    ILogger<AvisarRecepcao> logger) : IAvisarRecepcao
{
    public const string NomeDoTemplate = "aviso_de_handoff";

    public const string IdiomaDoTemplate = "pt_BR";

    public const string NaoInformado = "não informado";

    /// <summary>
    /// Limite do resumo dentro do template. Na criação, a Meta aceita até 1024 caracteres no corpo;
    /// por precaução, o aviso montado (texto fixo e as quatro variáveis) fica abaixo disso.
    /// </summary>
    public const int TamanhoMaximoResumoNoAviso = 500;

    /// <summary>
    /// Erros da Meta que não mudam tentando de novo: template inexistente ou não aprovado no idioma
    /// (132001), número de variáveis diferente (132000), texto longo (132005), violação de política
    /// (132007), variáveis mal formatadas (132012), template pausado (132015) ou desativado (132016).
    /// </summary>
    private static readonly HashSet<int> ErrosDefinitivos = [132000, 132001, 132005, 132007, 132012, 132015, 132016];

    public async Task ExecutarAsync(Guid handoffId, PoliticaDeTentativas politica, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(politica);

        var handoff = await banco.Handoffs.SingleOrDefaultAsync(h => h.Id == handoffId, cancellationToken);
        if (handoff is null || !handoff.Aberto || handoff.AvisoARecepcao != SituacaoAvisoRecepcao.Pendente)
        {
            // Resolvido antes do aviso sair, ou já tratado por outro worker: nada a fazer.
            logger.LogInformation("Handoff {HandoffId} sem aviso pendente para a recepção", handoffId);
            return;
        }

        var clinica = await banco.CarregarClinicaAtualAsync(cancellationToken);
        var agora = relogio.GetUtcNow();

        if (clinica.TelefoneDaRecepcao is not { } telefoneDaRecepcao)
        {
            handoff.RegistrarRecepcaoSemTelefone();
            await banco.SaveChangesAsync(CancellationToken.None);
            logger.LogWarning("Handoff {HandoffId} sem aviso: a clínica não informou o WhatsApp da recepção", handoffId);
            alertas.Alertar(new Alerta(
                TipoDeAlerta.RecepcaoNaoAvisada,
                clinica.Id,
                "A clínica não informou o WhatsApp da recepção: os handoffs não geram aviso. Cadastre o telefone da recepção.")
            {
                Agrupador = "sem-telefone",
            });
            return;
        }

        // Sai pelo número em que o paciente escreveu; em conversa antiga, sem esse dado, pelo primeiro da clínica.
        var conversa = await banco.Conversas.AsNoTracking().SingleAsync(c => c.Id == handoff.ConversaId, cancellationToken);
        var numero = clinica.NumerosWhatsApp.FirstOrDefault(n => n.PhoneNumberId == conversa.PhoneNumberId)
            ?? clinica.NumerosWhatsApp.FirstOrDefault();
        if (numero is null)
        {
            handoff.RegistrarFalhaNoAvisoARecepcao(agora, "A clínica não tem número de WhatsApp para enviar o aviso.", politica, definitiva: true);
            await banco.SaveChangesAsync(CancellationToken.None);
            logger.LogError("Handoff {HandoffId} sem aviso: a clínica não tem número de WhatsApp", handoffId);
            alertas.Alertar(new Alerta(
                TipoDeAlerta.RecepcaoNaoAvisada,
                clinica.Id,
                $"Handoff {handoffId} sem aviso: a clínica não tem número de WhatsApp para enviar.")
            {
                Agrupador = "sem-numero",
            });
            return;
        }

        var paciente = await banco.Pacientes.SingleAsync(p => p.Id == handoff.PacienteId, cancellationToken);

        string wamid;
        try
        {
            wamid = await whatsApp.EnviarTemplateAsync(numero.PhoneNumberId, telefoneDaRecepcao, Template(paciente, handoff), cancellationToken);
        }
        catch (FalhaNoEnvioException ex)
        {
            var definitiva = ex.CodigoErro is { } codigo && ErrosDefinitivos.Contains(codigo);
            handoff.RegistrarFalhaNoAvisoARecepcao(agora, ex.Message, politica, definitiva);
            await banco.SaveChangesAsync(CancellationToken.None);

            if (handoff.AvisoARecepcao == SituacaoAvisoRecepcao.Falhou)
            {
                logger.LogError(ex, "A recepção não foi avisada do handoff {HandoffId}: {Tentativas} tentativas", handoffId, handoff.TentativasDeAvisoARecepcao);
                alertas.Alertar(new Alerta(
                    TipoDeAlerta.RecepcaoNaoAvisada,
                    clinica.Id,
                    $"Handoff {handoffId}: o aviso à recepção falhou {handoff.TentativasDeAvisoARecepcao} vez(es) e não será mais tentado. {Alerta.DescreverErro(ex)}"));
            }
            else
            {
                logger.LogWarning(ex, "Aviso do handoff {HandoffId} à recepção falhou; nova tentativa em {ProximaTentativa}", handoffId, handoff.ProximoAvisoARecepcaoEm);
            }

            return;
        }

        // A Meta já aceitou: grava mesmo se a aplicação estiver parando, senão o aviso sairia duas vezes.
        handoff.RegistrarRecepcaoAvisada(wamid, agora);
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Utilidade), agora, CancellationToken.None);

        logger.LogInformation("Recepção avisada do handoff {HandoffId} com {Wamid}", handoffId, wamid);
    }

    /// <summary>As quatro variáveis do template, sempre preenchidas e numa linha só.</summary>
    internal static TemplateWhatsApp Template(Paciente paciente, Handoff handoff)
    {
        var resumo = Linha(handoff.Resumo ?? handoff.Motivo);
        if (resumo.Length > TamanhoMaximoResumoNoAviso)
        {
            resumo = $"{resumo[..(TamanhoMaximoResumoNoAviso - 1)].TrimEnd()}…";
        }

        return new TemplateWhatsApp(
            NomeDoTemplate,
            IdiomaDoTemplate,
            [
                paciente.Nome is { } nome ? Linha(nome) : NaoInformado,
                $"+{paciente.Telefone}",
                paciente.Interesse is { } interesse ? Linha(interesse) : NaoInformado,
                resumo,
            ]);
    }

    // Quebras de linha e espaços repetidos viram um espaço só: cada variável é um trecho de frase do template.
    private static string Linha(string texto) => EspacosEmBranco().Replace(texto, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex EspacosEmBranco();
}
