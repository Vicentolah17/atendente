namespace Atendente.Domain.Clinicas;

/// <summary>
/// A clínica cliente: o tenant do sistema. Tudo o que pertence a ela carrega a ClinicaId.
/// </summary>
public sealed class Clinica
{
    public const int TamanhoMaximoNome = 150;
    public const int TamanhoMaximoNicho = 60;
    public const int TamanhoMaximoEndereco = 300;
    public const int TamanhoMaximoFusoHorario = 60;
    public const int TamanhoMaximoConvenios = 500;
    public const int TamanhoMaximoFormasDePagamento = 500;
    public const int TamanhoMinimoTelefone = 10;
    public const int TamanhoMaximoTelefone = 15;

    /// <summary>Por quantos meses os dados de um paciente ficam guardados depois da última mensagem dele (LGPD).</summary>
    public const int RetencaoPadraoEmMeses = 12;
    public const int RetencaoMinimaEmMeses = 1;
    public const int RetencaoMaximaEmMeses = 120;

    /// <summary>Palmas-TO não tem horário de verão e segue o fuso do Tocantins.</summary>
    public const string FusoHorarioPadrao = "America/Araguaina";

    private readonly List<NumeroWhatsApp> _numerosWhatsApp = [];

    public Guid Id { get; private set; }

    public string Nome { get; private set; } = string.Empty;

    /// <summary>Área de atuação, como "Estética" ou "Fisioterapia". Ajuda a dar o tom do atendimento.</summary>
    public string Nicho { get; private set; } = string.Empty;

    public StatusClinica Status { get; private set; }

    /// <summary>Fuso no formato IANA (ex.: America/Araguaina), usado para horários e prazos.</summary>
    public string FusoHorario { get; private set; } = FusoHorarioPadrao;

    public string? Endereco { get; private set; }

    /// <summary>
    /// Convênios aceitos, em texto livre, como a clínica informou (ex.: "Só particular").
    /// Vazio quando a clínica ainda não informou: o agente não pode concluir nada.
    /// </summary>
    public string? Convenios { get; private set; }

    /// <summary>
    /// Formas de pagamento, parcelamento e condições, em texto livre, como a clínica informou
    /// (ex.: "Pix com 5% de desconto; crédito em até 3x sem juros"). Vazio: o agente não pode concluir nada.
    /// </summary>
    public string? FormasDePagamento { get; private set; }

    /// <summary>WhatsApp da recepção, que recebe o aviso das conversas transferidas. Vazio: sem aviso.</summary>
    public string? TelefoneDaRecepcao { get; private set; }

    /// <summary>
    /// Número principal da clínica, pelo qual a equipe chama o paciente depois de uma transferência.
    /// O agente avisa o paciente de qual número vem o contato. Vazio: o agente não cita número.
    /// </summary>
    public string? TelefonePrincipal { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    /// <summary>
    /// Meses que os dados de um paciente ficam guardados depois da última mensagem dele. Vencido o
    /// prazo, a rotina de retenção apaga o paciente e tudo o que é dele.
    /// </summary>
    public int RetencaoEmMeses { get; private set; } = RetencaoPadraoEmMeses;

    /// <summary>Nome, tom, regras extras e modelo de IA do agente desta clínica.</summary>
    public ConfiguracaoAgente Agente { get; private set; } = ConfiguracaoAgente.Padrao;

    /// <summary>Números do WhatsApp Business pelos quais a clínica atende.</summary>
    public IReadOnlyList<NumeroWhatsApp> NumerosWhatsApp => _numerosWhatsApp;

    // Usado pelo EF Core ao ler do banco.
    private Clinica()
    {
    }

    public static Clinica Criar(
        string nome,
        string nicho,
        DateTimeOffset agora,
        string fusoHorario = FusoHorarioPadrao,
        string? endereco = null)
    {
        var clinica = new Clinica
        {
            Id = Guid.CreateVersion7(agora),
            Status = StatusClinica.Ativa,
            CriadaEm = agora.ToUniversalTime(),
        };
        clinica.AtualizarCadastro(nome, nicho, fusoHorario, endereco);

        return clinica;
    }

    public void AtualizarCadastro(string nome, string nicho, string fusoHorario, string? endereco)
    {
        Nome = Validar(nome, TamanhoMaximoNome, nameof(nome));
        Nicho = Validar(nicho, TamanhoMaximoNicho, nameof(nicho));
        FusoHorario = ValidarFusoHorario(fusoHorario);
        Endereco = string.IsNullOrWhiteSpace(endereco) ? null : Validar(endereco, TamanhoMaximoEndereco, nameof(endereco));
    }

    public void InformarConvenios(string? convenios) =>
        Convenios = string.IsNullOrWhiteSpace(convenios) ? null : Validar(convenios, TamanhoMaximoConvenios, nameof(convenios));

    public void InformarFormasDePagamento(string? formasDePagamento) =>
        FormasDePagamento = string.IsNullOrWhiteSpace(formasDePagamento)
            ? null
            : Validar(formasDePagamento, TamanhoMaximoFormasDePagamento, nameof(formasDePagamento));

    /// <summary>
    /// Informa o WhatsApp da recepção (o celular comum da equipe), que recebe o aviso de cada
    /// conversa transferida. Só dígitos, com o código do país, como "5563999990000"; vazio desliga o aviso.
    /// </summary>
    public void InformarTelefoneDaRecepcao(string? telefone) =>
        TelefoneDaRecepcao = ValidarTelefone(telefone, "O telefone da recepção", nameof(telefone));

    /// <summary>
    /// Informa o número principal da clínica, de onde a equipe chama o paciente. Só dígitos, com o
    /// código do país, como "5563999990000"; vazio apaga.
    /// </summary>
    public void InformarTelefonePrincipal(string? telefone) =>
        TelefonePrincipal = ValidarTelefone(telefone, "O telefone principal", nameof(telefone));

    public void ConfigurarAgente(ConfiguracaoAgente configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        Agente = configuracao;
    }

    /// <exception cref="ArgumentOutOfRangeException">Fora de 1 a 120 meses.</exception>
    public void DefinirRetencao(int meses)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(meses, RetencaoMinimaEmMeses);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(meses, RetencaoMaximaEmMeses);

        RetencaoEmMeses = meses;
    }

    public void Suspender() => Status = StatusClinica.Suspensa;

    public void Reativar() => Status = StatusClinica.Ativa;

    public bool EstaAtiva => Status == StatusClinica.Ativa;

    /// <summary>
    /// Liga um número do WhatsApp Business à clínica. O token chega já criptografado:
    /// o Domain nunca vê o token em texto puro.
    /// </summary>
    public NumeroWhatsApp AdicionarNumeroWhatsApp(string phoneNumberId, string wabaId, string tokenCriptografado)
    {
        if (_numerosWhatsApp.Any(n => n.PhoneNumberId == phoneNumberId))
        {
            throw new InvalidOperationException($"O número {phoneNumberId} já está ligado a esta clínica.");
        }

        var numero = NumeroWhatsApp.Criar(Id, phoneNumberId, wabaId, tokenCriptografado);
        _numerosWhatsApp.Add(numero);

        return numero;
    }

    /// <summary>Converte um horário para o fuso da clínica.</summary>
    public DateTimeOffset HorarioLocal(DateTimeOffset instante) =>
        TimeZoneInfo.ConvertTime(instante, TimeZoneInfo.FindSystemTimeZoneById(FusoHorario));

    /// <summary>O instante, em UTC, em que o dia começa no fuso da clínica.</summary>
    /// <remarks>
    /// Onde o horário de verão começa à meia-noite, a meia-noite não existe e o dia começa no
    /// primeiro horário válido. Onde termina à meia-noite, ela acontece duas vezes e vale a primeira.
    /// </remarks>
    public DateTimeOffset InicioDoDia(DateOnly dia)
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(FusoHorario);
        var local = dia.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (fuso.IsInvalidTime(local))
        {
            local = local.AddMinutes(15);
        }

        var deslocamento = fuso.IsAmbiguousTime(local) ? fuso.GetAmbiguousTimeOffsets(local).Max() : fuso.GetUtcOffset(local);
        return new DateTimeOffset(local, deslocamento).ToUniversalTime();
    }

    private static string Validar(string valor, int tamanhoMaximo, string nomeDoCampo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valor, nomeDoCampo);
        var limpo = valor.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, tamanhoMaximo, nomeDoCampo);

        return limpo;
    }

    private static string? ValidarTelefone(string? telefone, string descricao, string nomeDoCampo)
    {
        if (string.IsNullOrWhiteSpace(telefone))
        {
            return null;
        }

        var limpo = telefone.Trim().TrimStart('+');
        if (limpo.Length is < TamanhoMinimoTelefone or > TamanhoMaximoTelefone || !limpo.All(char.IsAsciiDigit))
        {
            throw new ArgumentException(
                $"{descricao} deve ter de {TamanhoMinimoTelefone} a {TamanhoMaximoTelefone} dígitos, com o código do país.",
                nomeDoCampo);
        }

        return limpo;
    }

    private static string ValidarFusoHorario(string fusoHorario)
    {
        var valor = Validar(fusoHorario, TamanhoMaximoFusoHorario, nameof(fusoHorario));
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(valor, out _))
        {
            throw new ArgumentException($"Fuso horário desconhecido: {valor}. Use o formato IANA, como {FusoHorarioPadrao}.", nameof(fusoHorario));
        }

        return valor;
    }
}
