using System.ComponentModel.DataAnnotations;
using Atendente.Domain.Acesso;
using Atendente.Domain.Clinicas;

namespace Atendente.Api.Controllers;

/// <summary>Cadastro da clínica, para criar ou editar. O que não vier fica vazio (ou no fuso padrão).</summary>
public sealed record CadastroDaClinica(
    [Required, MaxLength(Clinica.TamanhoMaximoNome)] string Nome,
    [Required, MaxLength(Clinica.TamanhoMaximoNicho)] string Nicho,
    [MaxLength(Clinica.TamanhoMaximoFusoHorario)] string? FusoHorario,
    [MaxLength(Clinica.TamanhoMaximoEndereco)] string? Endereco,
    [MaxLength(Clinica.TamanhoMaximoConvenios)] string? Convenios,
    [MaxLength(20)] string? TelefoneDaRecepcao,
    [MaxLength(Clinica.TamanhoMaximoFormasDePagamento)] string? FormasDePagamento = null,
    [MaxLength(20)] string? TelefonePrincipal = null);

/// <summary>
/// Como o agente da clínica se comporta. O que vier vazio segue o padrão da plataforma, inclusive os
/// limites: 50 mensagens por paciente por dia e o gasto diário padrão com a IA, em dólares.
/// </summary>
public sealed record AgenteDaClinica(
    [MaxLength(ConfiguracaoAgente.TamanhoMaximoNome)] string? NomeDoAgente,
    [MaxLength(ConfiguracaoAgente.TamanhoMaximoTom)] string? Tom,
    [MaxLength(ConfiguracaoAgente.TamanhoMaximoRegrasExtras)] string? RegrasExtras,
    [MaxLength(ConfiguracaoAgente.TamanhoMaximoModelo)] string? Modelo,
    [Range(1, ConfiguracaoAgente.MaxTokensPermitido)] int? MaxTokens,
    [MaxLength(ConfiguracaoAgente.TamanhoMaximoLink)] string? LinkDoAvisoDePrivacidade,
    TipoAgenda? Agenda,
    [Range(1, ConfiguracaoAgente.MensagensPorPacientePorDiaMaximo)] int? MensagensPorPacientePorDia,
    decimal? GastoDiarioMaximoUsd)
{
    public static AgenteDaClinica De(ConfiguracaoAgente agente) => new(
        agente.NomeDoAgente,
        agente.Tom,
        agente.RegrasExtras,
        agente.Modelo,
        agente.MaxTokens,
        agente.LinkDoAvisoDePrivacidade,
        agente.Agenda,
        agente.MensagensPorPacientePorDia,
        agente.GastoDiarioMaximoUsd);

    /// <exception cref="ArgumentException">Algum valor fora do que o domínio aceita, como gasto com mais de dois decimais.</exception>
    public ConfiguracaoAgente ParaConfiguracao() => ConfiguracaoAgente.Criar(
        NomeDoAgente, Tom, RegrasExtras, Modelo, MaxTokens, LinkDoAvisoDePrivacidade, Agenda, MensagensPorPacientePorDia, GastoDiarioMaximoUsd);
}

/// <summary>Um número do WhatsApp Business da clínica. O token nunca sai da Api.</summary>
public sealed record NumeroDaClinica(string PhoneNumberId, string WabaId);

public sealed record DetalhesDaClinica(
    Guid Id,
    string Nome,
    string Nicho,
    StatusClinica Status,
    string FusoHorario,
    string? Endereco,
    string? Convenios,
    string? FormasDePagamento,
    string? TelefoneDaRecepcao,
    string? TelefonePrincipal,
    DateTimeOffset CriadaEm,
    int RetencaoEmMeses,
    AgenteDaClinica Agente,
    IReadOnlyList<NumeroDaClinica> NumerosWhatsApp)
{
    public static DetalhesDaClinica De(Clinica clinica) => new(
        clinica.Id,
        clinica.Nome,
        clinica.Nicho,
        clinica.Status,
        clinica.FusoHorario,
        clinica.Endereco,
        clinica.Convenios,
        clinica.FormasDePagamento,
        clinica.TelefoneDaRecepcao,
        clinica.TelefonePrincipal,
        clinica.CriadaEm,
        clinica.RetencaoEmMeses,
        AgenteDaClinica.De(clinica.Agente),
        [.. clinica.NumerosWhatsApp.OrderBy(n => n.PhoneNumberId).Select(n => new NumeroDaClinica(n.PhoneNumberId, n.WabaId))]);
}

/// <summary>Por quantos meses os dados de um paciente ficam guardados depois da última mensagem dele.</summary>
public sealed record RetencaoDaClinica([Required, Range(Clinica.RetencaoMinimaEmMeses, Clinica.RetencaoMaximaEmMeses)] int? Meses);

public sealed record ResumoDaClinica(Guid Id, string Nome, string Nicho, StatusClinica Status, DateTimeOffset CriadaEm);

/// <summary>Liga um número do WhatsApp Business à clínica, com o token de acesso da Cloud API.</summary>
public sealed record NovoNumeroWhatsApp(
    [Required, MaxLength(NumeroWhatsApp.TamanhoMaximoId)] string PhoneNumberId,
    [Required, MaxLength(NumeroWhatsApp.TamanhoMaximoId)] string WabaId,
    [Required, MaxLength(1_000)] string AccessToken);

public sealed record NovoToken([Required, MaxLength(1_000)] string AccessToken);

/// <summary>Usuário do papel Clinica: entra na API e vê só os dados desta clínica.</summary>
public sealed record NovoUsuarioDaClinica(
    [Required, MaxLength(Usuario.TamanhoMaximoEmail)] string Email,
    [Required, MinLength(Usuario.TamanhoMinimoSenha), MaxLength(Usuario.TamanhoMaximoSenha)] string Senha);

public sealed record UsuarioDaClinica(Guid Id, string Email, DateTimeOffset CriadoEm);
