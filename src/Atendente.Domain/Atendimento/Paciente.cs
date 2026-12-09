using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Atendimento;

/// <summary>
/// Quem escreve para a clínica pelo WhatsApp. O mesmo telefone pode ser paciente de várias clínicas,
/// mas cada clínica tem o seu próprio registro.
/// </summary>
public sealed class Paciente : IPertenceAClinica
{
    /// <summary>E.164 permite até 15 dígitos; a folga cobre formatos que a Meta venha a mandar.</summary>
    public const int TamanhoMaximoTelefone = 20;

    public const int TamanhoMaximoNome = 150;

    public const int TamanhoMaximoInteresse = 200;

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    /// <summary>O wa_id da Meta: o número no WhatsApp, só dígitos, com o código do país (ex.: 5563999999999).</summary>
    public string Telefone { get; private set; } = string.Empty;

    /// <summary>Nome informado na conversa. Fica vazio até o paciente dizer.</summary>
    public string? Nome { get; private set; }

    public OrigemContato Origem { get; private set; }

    public DateTimeOffset PrimeiroContatoEm { get; private set; }

    /// <summary>Quando o paciente aceitou o aviso de privacidade (LGPD). Vazio enquanto não aceitou.</summary>
    public DateTimeOffset? AvisoDePrivacidadeAceitoEm { get; private set; }

    public EtapaFunil EtapaNoFunil { get; private set; }

    /// <summary>O que o paciente procura, como "limpeza de pele". Registrado pelo agente na conversa.</summary>
    public string? Interesse { get; private set; }

    /// <summary>Com que pressa o paciente quer ser atendido. Vazio enquanto o agente não percebeu.</summary>
    public Urgencia? Urgencia { get; private set; }

    public bool AceitouAvisoDePrivacidade => AvisoDePrivacidadeAceitoEm is not null;

    // Usado pelo EF Core ao ler do banco.
    private Paciente()
    {
    }

    /// <summary>Registra o paciente na primeira mensagem que ele manda para a clínica.</summary>
    public static Paciente Registrar(string telefone, OrigemContato origem, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(telefone);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(telefone.Length, TamanhoMaximoTelefone, nameof(telefone));

        if (!telefone.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("O telefone deve conter só dígitos, como o wa_id da Meta.", nameof(telefone));
        }

        if (!Enum.IsDefined(origem))
        {
            throw new ArgumentOutOfRangeException(nameof(origem), origem, "Origem de contato desconhecida.");
        }

        var agoraUtc = agora.ToUniversalTime();

        return new Paciente
        {
            Id = Guid.CreateVersion7(agoraUtc),
            Telefone = telefone,
            Origem = origem,
            PrimeiroContatoEm = agoraUtc,
            EtapaNoFunil = EtapaFunil.Novo,
        };
    }

    public void InformarNome(string nome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        var limpo = nome.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, TamanhoMaximoNome, nameof(nome));

        Nome = limpo;
        QualificarSeCompleto();
    }

    public void RegistrarInteresse(string interesse)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(interesse);
        var limpo = interesse.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, TamanhoMaximoInteresse, nameof(interesse));

        Interesse = limpo;
        QualificarSeCompleto();
    }

    public void InformarUrgencia(Urgencia urgencia)
    {
        if (!Enum.IsDefined(urgencia))
        {
            throw new ArgumentOutOfRangeException(nameof(urgencia), urgencia, "Urgência desconhecida.");
        }

        Urgencia = urgencia;
    }

    /// <summary>Guarda o momento do primeiro aceite. Aceites repetidos não mudam a data.</summary>
    /// <returns>true se o aceite foi registrado agora.</returns>
    public bool AceitarAvisoDePrivacidade(DateTimeOffset agora)
    {
        if (AceitouAvisoDePrivacidade)
        {
            return false;
        }

        AvisoDePrivacidadeAceitoEm = agora.ToUniversalTime();
        return true;
    }

    /// <summary>
    /// Move o paciente para uma etapa mais adiante no funil. Nunca volta: um paciente que já pediu
    /// agendamento continua nessa etapa mesmo que a conversa siga com outras perguntas.
    /// </summary>
    /// <returns>true se a etapa mudou.</returns>
    public bool AvancarNoFunil(EtapaFunil etapa)
    {
        if (!Enum.IsDefined(etapa))
        {
            throw new ArgumentOutOfRangeException(nameof(etapa), etapa, "Etapa do funil desconhecida.");
        }

        if (etapa <= EtapaNoFunil)
        {
            return false;
        }

        EtapaNoFunil = etapa;
        return true;
    }

    // Qualificado: o agente já sabe quem é e o que procura.
    private void QualificarSeCompleto()
    {
        if (Nome is not null && Interesse is not null)
        {
            AvancarNoFunil(EtapaFunil.Qualificado);
        }
    }
}
