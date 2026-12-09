using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Persistencia.Seed;

/// <summary>
/// Cria duas clínicas fictícias para desenvolver e testar à mão: uma de estética e uma de fisioterapia.
/// Roda só no ambiente Development e pode rodar a cada início: o que já existe não é duplicado.
/// </summary>
public sealed class SeedDeDesenvolvimento(
    AppDbContext contexto,
    ProtetorDeToken protetor,
    IOptions<SeedOptions> opcoes,
    TimeProvider relogio,
    ILogger<SeedDeDesenvolvimento> logger)
{
    public const string NomeEstetica = "Clínica Estética Fictícia";
    public const string NomeFisioterapia = "Fisioterapia Fictícia";

    // Ids que a Meta nunca daria a um número de verdade. Servem para a clínica existir por completo,
    // mas uma resposta por eles só chega à Cloud API e é recusada pelo token falso.
    public const string PhoneNumberIdFicticioEstetica = "900000000000001";
    public const string PhoneNumberIdFicticioFisioterapia = "900000000000002";
    private const string WabaIdFicticio = "900000000000000";
    private const string TokenFicticio = "token-ficticio-que-nao-envia";

    private const string EnderecoFicticio = "Endereço fictício, Palmas-TO";

    // O domínio .example é reservado para exemplos: o link nunca leva a lugar nenhum de verdade.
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

        if (numeroDeTeste is not null)
        {
            await GarantirNumeroDeTesteAsync(estetica, numeroDeTeste, cancellationToken);
        }

        await contexto.SaveChangesAsync(cancellationToken);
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
