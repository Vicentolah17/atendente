using Atendente.Application.Acesso;
using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Persistencia.Seed;

/// <summary>
/// Cria duas clínicas fictícias para desenvolver e testar à mão: uma de estética e uma de fisioterapia,
/// cada uma com agente, procedimentos, preços e horários. Todos os valores são inventados.
/// Roda só no ambiente Development e pode rodar a cada início: o que já existe não é duplicado.
/// </summary>
public sealed class SeedDeDesenvolvimento(
    AppDbContext contexto,
    IServiceScopeFactory escopos,
    ProtetorDeToken protetor,
    IHashDeSenha hashDeSenha,
    IOptions<SeedOptions> opcoes,
    TimeProvider relogio,
    ILogger<SeedDeDesenvolvimento> logger)
{
    public const string NomeEstetica = "Clínica Estética Fictícia";
    public const string NomeFisioterapia = "Fisioterapia Fictícia";

    // Usuários do papel Clinica para testar a API administrativa à mão, um por clínica fictícia.
    public const string EmailDaEstetica = "equipe@estetica-ficticia.example";
    public const string EmailDaFisioterapia = "equipe@fisioterapia-ficticia.example";

    // Ids que a Meta nunca daria a um número de verdade. Servem para a clínica existir por completo,
    // mas uma resposta por eles só chega à Cloud API e é recusada pelo token falso.
    public const string PhoneNumberIdFicticioEstetica = "900000000000001";
    public const string PhoneNumberIdFicticioFisioterapia = "900000000000002";
    private const string WabaIdFicticio = "900000000000000";
    private const string TokenFicticio = "token-ficticio-que-nao-envia";

    private const string EnderecoFicticio = "Endereço fictício, Palmas-TO";

    // O domínio .example é reservado para exemplos: o link nunca leva a lugar nenhum de verdade.
    public const string ConveniosDaEstetica = "Não atende convênios: só particular.";

    // Nomes de convênio inventados: o repositório não cita empresas reais.
    public const string ConveniosDaFisioterapia = "Plano Saúde Fictício e Convênio Exemplo. Outros planos: só particular.";

    public const string PagamentoDaEstetica =
        "Pix, dinheiro e cartão de débito ou crédito. Pix com 5% de desconto. Crédito em até 3x sem juros.";

    public const string PagamentoDaFisioterapia =
        "Pix, dinheiro e cartão de débito ou crédito. Pacotes de sessões no crédito em até 6x sem juros.";

    // Números que não existem: 9 seguido só de zeros, no DDD de Palmas.
    public const string TelefonePrincipalDaEstetica = "5563900000001";
    public const string TelefonePrincipalDaFisioterapia = "5563900000002";

    public static readonly ConfiguracaoAgente AgenteDaEstetica = ConfiguracaoAgente.Criar(
        nomeDoAgente: "Lia",
        tom: "Acolhedor e leve, com no máximo um emoji por mensagem.",
        regrasExtras: "Avaliação facial é sempre presencial antes de qualquer procedimento injetável.",
        linkDoAvisoDePrivacidade: "https://estetica-ficticia.example/privacidade");

    public static readonly ConfiguracaoAgente AgenteDaFisioterapia = ConfiguracaoAgente.Criar(
        nomeDoAgente: "Davi",
        tom: "Profissional e direto, sem emojis.",
        regrasExtras: "Quem vem por indicação médica deve trazer o pedido do médico na primeira sessão.",
        linkDoAvisoDePrivacidade: "https://fisioterapia-ficticia.example/privacidade");

    public async Task ExecutarAsync(CancellationToken cancellationToken)
    {
        var numeroDeTeste = LerNumeroDeTeste();

        var estetica = await GarantirClinicaAsync(NomeEstetica, "Estética", PhoneNumberIdFicticioEstetica, cancellationToken);
        var fisioterapia = await GarantirClinicaAsync(NomeFisioterapia, "Fisioterapia", PhoneNumberIdFicticioFisioterapia, cancellationToken);

        GarantirAgente(estetica, AgenteDaEstetica);
        GarantirAgente(fisioterapia, AgenteDaFisioterapia);
        GarantirConvenios(estetica, ConveniosDaEstetica);
        GarantirConvenios(fisioterapia, ConveniosDaFisioterapia);
        GarantirPagamentoETelefone(estetica, PagamentoDaEstetica, TelefonePrincipalDaEstetica);
        GarantirPagamentoETelefone(fisioterapia, PagamentoDaFisioterapia, TelefonePrincipalDaFisioterapia);

        if (numeroDeTeste is not null)
        {
            await GarantirNumeroDeTesteAsync(estetica, numeroDeTeste, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(opcoes.Value.TelefoneDaRecepcao))
        {
            estetica.InformarTelefoneDaRecepcao(opcoes.Value.TelefoneDaRecepcao);
        }

        await GarantirUsuariosDasClinicasAsync([(estetica, EmailDaEstetica), (fisioterapia, EmailDaFisioterapia)], cancellationToken);

        await contexto.SaveChangesAsync(cancellationToken);

        await GarantirCatalogoAsync(estetica, ProcedimentosDaEstetica, HorariosDaEstetica, cancellationToken);
        await GarantirCatalogoAsync(fisioterapia, ProcedimentosDaFisioterapia, HorariosDaFisioterapia, cancellationToken);
    }

    // Procedimentos e horários pertencem à clínica: cada uma é gravada num escopo com o tenant dela,
    // como numa requisição de verdade. O catálogo só entra se a clínica ainda não tiver nenhum.
    private async Task GarantirCatalogoAsync(
        Clinica clinica,
        Func<IEnumerable<Procedimento>> procedimentos,
        Func<IEnumerable<HorarioFuncionamento>> horarios,
        CancellationToken cancellationToken)
    {
        await using var escopo = escopos.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(clinica.Id);
        var daClinica = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!await daClinica.Procedimentos.AnyAsync(cancellationToken))
        {
            daClinica.Procedimentos.AddRange(procedimentos());
            logger.LogInformation("Seed: procedimentos fictícios criados na clínica {Nome}", clinica.Nome);
        }

        if (!await daClinica.HorariosFuncionamento.AnyAsync(cancellationToken))
        {
            daClinica.HorariosFuncionamento.AddRange(horarios());
            logger.LogInformation("Seed: horários fictícios criados na clínica {Nome}", clinica.Nome);
        }

        await daClinica.SaveChangesAsync(cancellationToken);
    }

    private static IEnumerable<Procedimento> ProcedimentosDaEstetica() =>
    [
        Procedimento.Criar("Avaliação estética", "Conversa com a profissional e análise da pele para indicar o tratamento.", Preco.Fixo(80m), 30),
        Procedimento.Criar("Limpeza de pele", "Limpeza profunda com extração e máscara calmante.", Preco.Fixo(150m), 60),
        Procedimento.Criar("Peeling químico", "Renovação da pele; o valor muda com o tipo de ácido.", Preco.APartirDe(250m), 45),
        Procedimento.Criar("Drenagem linfática", "Massagem para reduzir inchaço e retenção de líquido.", Preco.Fixo(120m), 50),
        Procedimento.Criar("Preenchimento labial", "Definido na avaliação, conforme a quantidade de produto.", Preco.SobAvaliacao(), 60),
    ];

    private static IEnumerable<HorarioFuncionamento> HorariosDaEstetica() =>
    [
        .. DiasUteis().SelectMany(dia => new[]
        {
            HorarioFuncionamento.Criar(dia, new TimeOnly(8, 0), new TimeOnly(12, 0)),
            HorarioFuncionamento.Criar(dia, new TimeOnly(13, 30), new TimeOnly(18, 0)),
        }),
        HorarioFuncionamento.Criar(DayOfWeek.Saturday, new TimeOnly(8, 0), new TimeOnly(12, 0)),
    ];

    private static IEnumerable<Procedimento> ProcedimentosDaFisioterapia() =>
    [
        Procedimento.Criar("Avaliação fisioterapêutica", "Primeira consulta, com exame físico e plano de tratamento.", Preco.Fixo(150m), 50),
        Procedimento.Criar("Sessão de fisioterapia ortopédica", "Tratamento de dores e lesões de músculos e articulações.", Preco.Fixo(110m), 50),
        Procedimento.Criar("Pilates clínico", "Aulas individuais ou em dupla; o valor muda com a frequência semanal.", Preco.APartirDe(90m), 50),
        Procedimento.Criar("RPG", "Reeducação postural global; o plano é definido na avaliação.", Preco.SobAvaliacao(), 60),
    ];

    private static IEnumerable<HorarioFuncionamento> HorariosDaFisioterapia() =>
        DiasUteis().Select(dia => HorarioFuncionamento.Criar(dia, new TimeOnly(7, 0), new TimeOnly(19, 0)));

    private static DayOfWeek[] DiasUteis() =>
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private void GarantirConvenios(Clinica clinica, string convenios)
    {
        if (clinica.Convenios is null)
        {
            clinica.InformarConvenios(convenios);
        }
    }

    private static void GarantirPagamentoETelefone(Clinica clinica, string formasDePagamento, string telefonePrincipal)
    {
        if (clinica.FormasDePagamento is null)
        {
            clinica.InformarFormasDePagamento(formasDePagamento);
        }

        if (clinica.TelefonePrincipal is null)
        {
            clinica.InformarTelefonePrincipal(telefonePrincipal);
        }
    }

    private async Task<Clinica> GarantirClinicaAsync(
        string nome, string nicho, string phoneNumberIdFicticio, CancellationToken cancellationToken)
    {
        var existente = await contexto.Clinicas.SingleOrDefaultAsync(c => c.Nome == nome, cancellationToken);
        if (existente is not null)
        {
            return existente;
        }

        var clinica = Clinica.Criar(nome, nicho, relogio.GetUtcNow(), endereco: EnderecoFicticio);
        clinica.AdicionarNumeroWhatsApp(phoneNumberIdFicticio, WabaIdFicticio, protetor.Proteger(TokenFicticio));
        contexto.Clinicas.Add(clinica);

        logger.LogInformation("Seed: clínica {Nome} criada ({ClinicaId})", nome, clinica.Id);
        return clinica;
    }

    // Só preenche o que está vazio: uma configuração mudada à mão no banco não é sobrescrita.
    private void GarantirAgente(Clinica clinica, ConfiguracaoAgente agente)
    {
        if (clinica.Agente == ConfiguracaoAgente.Padrao)
        {
            clinica.ConfigurarAgente(agente);
            logger.LogInformation("Seed: agente {NomeDoAgente} configurado na clínica {Nome}", agente.NomeDoAgente, clinica.Nome);
        }
    }

    private async Task GarantirNumeroDeTesteAsync(Clinica estetica, NumeroDeTeste numeroDeTeste, CancellationToken cancellationToken)
    {
        var existente = await contexto.NumerosWhatsApp
            .SingleOrDefaultAsync(n => n.PhoneNumberId == numeroDeTeste.PhoneNumberId, cancellationToken);

        if (existente is null)
        {
            var numero = estetica.AdicionarNumeroWhatsApp(
                numeroDeTeste.PhoneNumberId, numeroDeTeste.WabaId, protetor.Proteger(numeroDeTeste.AccessToken));
            contexto.NumerosWhatsApp.Add(numero);

            logger.LogInformation(
                "Seed: número de teste {PhoneNumberId} ligado à clínica {Nome}", numeroDeTeste.PhoneNumberId, estetica.Nome);
            return;
        }

        if (existente.ClinicaId != estetica.Id)
        {
            throw new InvalidOperationException(
                $"O número de teste {numeroDeTeste.PhoneNumberId} já está ligado a outra clínica ({existente.ClinicaId}).");
        }

        // O token temporário da Meta vence em 24 horas: basta trocar o user-secret e reiniciar a Api.
        if (!TokenConfere(existente.TokenCriptografado, numeroDeTeste.AccessToken))
        {
            existente.TrocarToken(protetor.Proteger(numeroDeTeste.AccessToken));
            logger.LogInformation("Seed: token do número de teste {PhoneNumberId} atualizado", numeroDeTeste.PhoneNumberId);
        }
    }

    // Cada Proteger gera um texto diferente, então a comparação é feita com o token aberto.
    // Se as chaves se perderam, o token antigo não abre mais e é trocado pelo novo.
    private bool TokenConfere(string tokenCriptografado, string token)
    {
        try
        {
            return protetor.Revelar(tokenCriptografado) == token;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    // A senha vem dos user-secrets, nunca do código. Usuário que já existe não muda.
    private async Task GarantirUsuariosDasClinicasAsync(
        IEnumerable<(Clinica Clinica, string Email)> usuarios, CancellationToken cancellationToken)
    {
        var senha = opcoes.Value.SenhaDosUsuariosDasClinicas;
        if (string.IsNullOrWhiteSpace(senha))
        {
            logger.LogInformation("Seed: sem Seed:SenhaDosUsuariosDasClinicas configurada; as clínicas ficam sem usuário");
            return;
        }

        if (!Usuario.SenhaAceitavel(senha))
        {
            throw new InvalidOperationException(
                $"Seed:SenhaDosUsuariosDasClinicas precisa ter de {Usuario.TamanhoMinimoSenha} a {Usuario.TamanhoMaximoSenha} caracteres.");
        }

        foreach (var (clinica, email) in usuarios)
        {
            if (!await contexto.Usuarios.AnyAsync(u => u.Email == email, cancellationToken))
            {
                contexto.Usuarios.Add(Usuario.CriarDaClinica(clinica.Id, email, hashDeSenha.Gerar(senha), relogio.GetUtcNow()));
            }
        }
    }

    private NumeroDeTeste? LerNumeroDeTeste()
    {
        var configurado = opcoes.Value.NumeroDeTeste;
        string?[] campos = [configurado?.PhoneNumberId, configurado?.WabaId, configurado?.AccessToken];

        if (campos.All(string.IsNullOrWhiteSpace))
        {
            logger.LogInformation("Seed: sem Seed:NumeroDeTeste configurado; as clínicas ficam só com números fictícios");
            return null;
        }

        if (campos.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException(
                "Seed:NumeroDeTeste incompleto: informe PhoneNumberId, WabaId e AccessToken nos user-secrets.");
        }

        return new NumeroDeTeste(configurado!.PhoneNumberId!, configurado.WabaId!, configurado.AccessToken!);
    }

    private sealed record NumeroDeTeste(string PhoneNumberId, string WabaId, string AccessToken);
}
