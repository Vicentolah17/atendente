namespace Atendente.Domain.Clinicas;

/// <summary>
/// Como o agente se apresenta e se comporta numa clínica: nome, tom, regras extras, o modelo de IA,
/// a agenda e os limites de uso.
/// Tudo é opcional: o que ficar vazio segue o prompt base e as configurações da plataforma.
/// </summary>
/// <remarks>
/// Procedimentos, preços e horários não entram aqui: ficam no cadastro e o agente consulta
/// pelas ferramentas.
/// </remarks>
public sealed record ConfiguracaoAgente
{
    public const int TamanhoMaximoNome = 60;
    public const int TamanhoMaximoTom = 300;
    public const int TamanhoMaximoRegrasExtras = 2_000;
    public const int TamanhoMaximoModelo = 60;
    public const int TamanhoMaximoLink = 300;
    public const int MaxTokensPermitido = 128_000;

    /// <summary>Quantas mensagens de um paciente a IA responde por dia, sem configuração.</summary>
    public const int MensagensPorPacientePorDiaPadrao = 50;
    public const int MensagensPorPacientePorDiaMaximo = 1_000;

    /// <summary>Quanto a clínica gasta com a IA por dia, em dólares, sem configuração.</summary>
    public const decimal GastoDiarioMaximoPadraoUsd = 10m;
    public const decimal GastoDiarioMaximoPermitidoUsd = 10_000m;

    /// <summary>Sem nada configurado: o agente usa o prompt base, o modelo e os limites padrão.</summary>
    public static readonly ConfiguracaoAgente Padrao = new(null, null, null, null, null, null, null, null, null);

    /// <summary>Como o agente se chama, como "Lia". Vazio: ele se apresenta só como assistente virtual.</summary>
    public string? NomeDoAgente { get; }

    /// <summary>Tom de voz pedido pela clínica, como "acolhedor e próximo, sem gírias".</summary>
    public string? Tom { get; }

    /// <summary>Regras próprias da clínica, em texto livre, combinadas com ela em reunião.</summary>
    public string? RegrasExtras { get; }

    /// <summary>Modelo de IA da clínica. Vazio: usa o padrão da plataforma.</summary>
    public string? Modelo { get; }

    /// <summary>Limite de tokens por resposta da IA. Vazio: usa o padrão da plataforma.</summary>
    public int? MaxTokens { get; }

    /// <summary>Página com a política de privacidade da clínica, enviada no aviso do primeiro contato.</summary>
    public string? LinkDoAvisoDePrivacidade { get; }

    /// <summary>Como o agente cuida do agendamento. Vazio: o padrão da plataforma.</summary>
    public TipoAgenda? Agenda { get; }

    /// <summary>A agenda que vale para a clínica: a configurada ou, sem configuração, a solicitação.</summary>
    public TipoAgenda AgendaEmUso => Agenda ?? TipoAgenda.Solicitacao;

    /// <summary>
    /// Quantas mensagens de um mesmo paciente a IA responde por dia, no fuso da clínica. Passou disso,
    /// o paciente recebe um aviso fixo e a IA só volta no dia seguinte. Vazio: o padrão.
    /// </summary>
    public int? MensagensPorPacientePorDia { get; }

    /// <summary>
    /// Quanto a clínica pode gastar com a IA por dia, em dólares, no fuso da clínica. Passou disso,
    /// as conversas vão para a equipe até o dia seguinte. Vazio: o padrão.
    /// </summary>
    public decimal? GastoDiarioMaximoUsd { get; }

    public int MensagensPorPacientePorDiaEmUso => MensagensPorPacientePorDia ?? MensagensPorPacientePorDiaPadrao;

    public decimal GastoDiarioMaximoEmUsoUsd => GastoDiarioMaximoUsd ?? GastoDiarioMaximoPadraoUsd;

    // Também usado pelo EF Core ao ler do banco.
    private ConfiguracaoAgente(
        string? nomeDoAgente,
        string? tom,
        string? regrasExtras,
        string? modelo,
        int? maxTokens,
        string? linkDoAvisoDePrivacidade,
        TipoAgenda? agenda,
        int? mensagensPorPacientePorDia,
        decimal? gastoDiarioMaximoUsd)
    {
        NomeDoAgente = nomeDoAgente;
        Tom = tom;
        RegrasExtras = regrasExtras;
        Modelo = modelo;
        MaxTokens = maxTokens;
        LinkDoAvisoDePrivacidade = linkDoAvisoDePrivacidade;
        Agenda = agenda;
        MensagensPorPacientePorDia = mensagensPorPacientePorDia;
        GastoDiarioMaximoUsd = gastoDiarioMaximoUsd;
    }

    public static ConfiguracaoAgente Criar(
        string? nomeDoAgente = null,
        string? tom = null,
        string? regrasExtras = null,
        string? modelo = null,
        int? maxTokens = null,
        string? linkDoAvisoDePrivacidade = null,
        TipoAgenda? agenda = null,
        int? mensagensPorPacientePorDia = null,
        decimal? gastoDiarioMaximoUsd = null)
    {
        if (maxTokens is { } limite)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limite, nameof(maxTokens));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(limite, MaxTokensPermitido, nameof(maxTokens));
        }

        if (mensagensPorPacientePorDia is { } mensagens)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mensagens, nameof(mensagensPorPacientePorDia));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(mensagens, MensagensPorPacientePorDiaMaximo, nameof(mensagensPorPacientePorDia));
        }

        if (gastoDiarioMaximoUsd is { } gasto)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gasto, nameof(gastoDiarioMaximoUsd));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(gasto, GastoDiarioMaximoPermitidoUsd, nameof(gastoDiarioMaximoUsd));
            if (decimal.Round(gasto, 2) != gasto)
            {
                throw new ArgumentException("O gasto diário deve ter no máximo duas casas decimais (centavos).", nameof(gastoDiarioMaximoUsd));
            }
        }

        return new ConfiguracaoAgente(
            Limpar(nomeDoAgente, TamanhoMaximoNome, nameof(nomeDoAgente)),
            Limpar(tom, TamanhoMaximoTom, nameof(tom)),
            Limpar(regrasExtras, TamanhoMaximoRegrasExtras, nameof(regrasExtras)),
            Limpar(modelo, TamanhoMaximoModelo, nameof(modelo)),
            maxTokens,
            ValidarLink(linkDoAvisoDePrivacidade),
            ValidarAgenda(agenda),
            mensagensPorPacientePorDia,
            gastoDiarioMaximoUsd);
    }

    private static string? Limpar(string? valor, int tamanhoMaximo, string nomeDoCampo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpo = valor.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, tamanhoMaximo, nomeDoCampo);

        return limpo;
    }

    private static TipoAgenda? ValidarAgenda(TipoAgenda? agenda) =>
        agenda is { } tipo && !Enum.IsDefined(tipo)
            ? throw new ArgumentOutOfRangeException(nameof(agenda), agenda, "Tipo de agenda desconhecido.")
            : agenda;

    private static string? ValidarLink(string? link)
    {
        var limpo = Limpar(link, TamanhoMaximoLink, nameof(link));
        if (limpo is null)
        {
            return null;
        }

        // O link vai para o paciente: só endereço completo e seguro.
        if (!Uri.TryCreate(limpo, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException($"O link do aviso de privacidade deve ser um endereço https completo: {limpo}.", nameof(link));
        }

        return limpo;
    }
}
