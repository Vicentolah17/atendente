namespace Atendente.Domain.Clinicas;

/// <summary>
/// Número do WhatsApp Business de uma clínica. É por ele que o sistema descobre de qual clínica
/// é cada mensagem: o webhook traz o phone_number_id, e esta tabela aponta a ClinicaId.
/// </summary>
/// <remarks>
/// De propósito, não implementa <see cref="IPertenceAClinica"/>: a busca pelo phone_number_id
/// acontece antes de se saber a clínica, então esta tabela fica fora do filtro de tenant.
/// </remarks>
public sealed class NumeroWhatsApp
{
    public const int TamanhoMaximoId = 30;
    public const int TamanhoMaximoToken = 2000;

    public Guid Id { get; private set; }

    public Guid ClinicaId { get; private set; }

    /// <summary>Id do número na Cloud API. Usado na URL de envio e recebido em todo webhook.</summary>
    public string PhoneNumberId { get; private set; } = string.Empty;

    /// <summary>Id da conta do WhatsApp Business (WABA) à qual o número pertence.</summary>
    public string WabaId { get; private set; } = string.Empty;

    /// <summary>Token de acesso da Cloud API, guardado criptografado.</summary>
    public string TokenCriptografado { get; private set; } = string.Empty;

    // Usado pelo EF Core ao ler do banco.
    private NumeroWhatsApp()
    {
    }

    internal static NumeroWhatsApp Criar(Guid clinicaId, string phoneNumberId, string wabaId, string tokenCriptografado)
    {
        var numero = new NumeroWhatsApp
        {
            Id = Guid.CreateVersion7(),
            ClinicaId = clinicaId,
            PhoneNumberId = ValidarId(phoneNumberId, nameof(phoneNumberId)),
            WabaId = ValidarId(wabaId, nameof(wabaId)),
        };
        numero.TrocarToken(tokenCriptografado);

        return numero;
    }

    /// <summary>Tokens da Meta expiram ou são revogados: a clínica pode trocar sem recadastrar o número.</summary>
    public void TrocarToken(string tokenCriptografado)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenCriptografado);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tokenCriptografado.Length, TamanhoMaximoToken, nameof(tokenCriptografado));

        TokenCriptografado = tokenCriptografado;
    }

    private static string ValidarId(string valor, string nomeDoCampo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valor, nomeDoCampo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(valor.Length, TamanhoMaximoId, nomeDoCampo);

        if (!valor.All(char.IsAsciiDigit))
        {
            throw new ArgumentException($"{nomeDoCampo} deve conter só dígitos.", nomeDoCampo);
        }

        return valor;
    }
}
