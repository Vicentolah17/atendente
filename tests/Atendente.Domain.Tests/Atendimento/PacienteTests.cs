using Atendente.Domain.Atendimento;

namespace Atendente.Domain.Tests.Atendimento;

public class PacienteTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Registrar_DadosValidos_ComecaNovoSemNomeNemAceite()
    {
        var paciente = Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora);

        Assert.Equal("5563999990001", paciente.Telefone);
        Assert.Equal(OrigemContato.WhatsApp, paciente.Origem);
        Assert.Equal(Agora, paciente.PrimeiroContatoEm);
        Assert.Equal(EtapaFunil.Novo, paciente.EtapaNoFunil);
        Assert.Null(paciente.Nome);
        Assert.False(paciente.AceitouAvisoDePrivacidade);
        Assert.Equal(Guid.Empty, paciente.ClinicaId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("+5563999990001")]
    [InlineData("(63) 99999-0001")]
    [InlineData("123456789012345678901")]
    public void Registrar_TelefoneForaDoFormatoDoWaId_LancaArgumentException(string telefone)
    {
        Assert.ThrowsAny<ArgumentException>(() => Paciente.Registrar(telefone, OrigemContato.WhatsApp, Agora));
    }

    [Fact]
    public void Registrar_OrigemDesconhecida_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Paciente.Registrar("5563999990001", (OrigemContato)99, Agora));
    }

    [Fact]
    public void InformarNome_ComEspacosNasPontas_GuardaSemOsEspacos()
    {
        var paciente = NovoPaciente();

        paciente.InformarNome("  Maria Fictícia ");

        Assert.Equal("Maria Fictícia", paciente.Nome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void InformarNome_Vazio_LancaArgumentException(string nome)
    {
        Assert.ThrowsAny<ArgumentException>(() => NovoPaciente().InformarNome(nome));
    }

    [Fact]
    public void AceitarAvisoDePrivacidade_DuasVezes_GuardaADataDoPrimeiroAceite()
    {
        var paciente = NovoPaciente();

        Assert.True(paciente.AceitarAvisoDePrivacidade(Agora));
        Assert.False(paciente.AceitarAvisoDePrivacidade(Agora.AddDays(1)));

        Assert.True(paciente.AceitouAvisoDePrivacidade);
        Assert.Equal(Agora, paciente.AvisoDePrivacidadeAceitoEm);
    }

    [Fact]
    public void AvancarNoFunil_EtapaSeguinte_Avanca()
    {
        var paciente = NovoPaciente();

        Assert.True(paciente.AvancarNoFunil(EtapaFunil.Qualificado));
        Assert.True(paciente.AvancarNoFunil(EtapaFunil.AgendamentoSolicitado));

        Assert.Equal(EtapaFunil.AgendamentoSolicitado, paciente.EtapaNoFunil);
    }

    [Fact]
    public void AvancarNoFunil_EtapaAnterior_NaoVolta()
    {
        var paciente = NovoPaciente();
        paciente.AvancarNoFunil(EtapaFunil.AgendamentoSolicitado);

        Assert.False(paciente.AvancarNoFunil(EtapaFunil.Qualificado));
        Assert.Equal(EtapaFunil.AgendamentoSolicitado, paciente.EtapaNoFunil);
    }

    [Fact]
    public void AvancarNoFunil_EtapaDesconhecida_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NovoPaciente().AvancarNoFunil((EtapaFunil)99));
    }

    [Fact]
    public void RegistrarInteresse_TextoComEspacos_GuardaSemOsEspacos()
    {
        var paciente = NovoPaciente();

        paciente.RegistrarInteresse("  limpeza de pele ");

        Assert.Equal("limpeza de pele", paciente.Interesse);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RegistrarInteresse_EmBranco_LancaArgumentException(string interesse)
    {
        Assert.Throws<ArgumentException>(() => NovoPaciente().RegistrarInteresse(interesse));
    }

    [Fact]
    public void RegistrarInteresse_MaiorQueOLimite_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => NovoPaciente().RegistrarInteresse(new string('a', Paciente.TamanhoMaximoInteresse + 1)));
    }

    [Fact]
    public void RegistrarInteresse_SemNome_ContinuaNovo()
    {
        var paciente = NovoPaciente();

        paciente.RegistrarInteresse("limpeza de pele");

        Assert.Equal(EtapaFunil.Novo, paciente.EtapaNoFunil);
    }

    [Fact]
    public void InformarNome_DepoisDoInteresse_FicaQualificado()
    {
        var paciente = NovoPaciente();
        paciente.RegistrarInteresse("limpeza de pele");

        paciente.InformarNome("Maria Fictícia");

        Assert.Equal(EtapaFunil.Qualificado, paciente.EtapaNoFunil);
    }

    [Fact]
    public void RegistrarInteresse_JaPediuAgendamento_NaoVoltaParaQualificado()
    {
        var paciente = NovoPaciente();
        paciente.InformarNome("Maria Fictícia");
        paciente.AvancarNoFunil(EtapaFunil.AgendamentoSolicitado);

        paciente.RegistrarInteresse("drenagem linfática");

        Assert.Equal(EtapaFunil.AgendamentoSolicitado, paciente.EtapaNoFunil);
    }

    [Fact]
    public void InformarUrgencia_ValorValido_Guarda()
    {
        var paciente = NovoPaciente();

        paciente.InformarUrgencia(Urgencia.Media);

        Assert.Equal(Urgencia.Media, paciente.Urgencia);
    }

    [Fact]
    public void InformarUrgencia_ValorDesconhecido_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NovoPaciente().InformarUrgencia((Urgencia)99));
    }

    private static Paciente NovoPaciente() => Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora);
}
