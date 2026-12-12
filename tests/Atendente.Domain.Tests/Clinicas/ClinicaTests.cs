using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Tests.Clinicas;

public class ClinicaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Criar_DadosValidos_ComecaAtivaNoFusoDePalmas()
    {
        var clinica = Clinica.Criar("Clínica Bem Estar Fictícia", "Estética", Agora);

        Assert.Equal("Clínica Bem Estar Fictícia", clinica.Nome);
        Assert.Equal("Estética", clinica.Nicho);
        Assert.Equal(StatusClinica.Ativa, clinica.Status);
        Assert.True(clinica.EstaAtiva);
        Assert.Equal("America/Araguaina", clinica.FusoHorario);
        Assert.Null(clinica.Endereco);
        Assert.Equal(Agora, clinica.CriadaEm);
        Assert.Empty(clinica.NumerosWhatsApp);
    }

    [Fact]
    public void Criar_TextosComEspacosNasPontas_GuardaSemOsEspacos()
    {
        var clinica = Clinica.Criar("  Fisio Movimento Fictícia  ", " Fisioterapia ", Agora, endereco: "  Quadra Fictícia, Palmas-TO ");

        Assert.Equal("Fisio Movimento Fictícia", clinica.Nome);
        Assert.Equal("Fisioterapia", clinica.Nicho);
        Assert.Equal("Quadra Fictícia, Palmas-TO", clinica.Endereco);
    }

    [Theory]
    [InlineData("", "Estética")]
    [InlineData("   ", "Estética")]
    [InlineData("Clínica Fictícia", "")]
    public void Criar_NomeOuNichoVazio_LancaArgumentException(string nome, string nicho)
    {
        Assert.ThrowsAny<ArgumentException>(() => Clinica.Criar(nome, nicho, Agora));
    }

    [Fact]
    public void Criar_NomeAcimaDoLimite_LancaArgumentOutOfRangeException()
    {
        var nome = new string('a', Clinica.TamanhoMaximoNome + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => Clinica.Criar(nome, "Estética", Agora));
    }

    [Theory]
    [InlineData("Brasilia")]
    [InlineData("GMT-3")]
    [InlineData("America/Nao_Existe")]
    public void Criar_FusoHorarioDesconhecido_LancaArgumentException(string fusoHorario)
    {
        Assert.Throws<ArgumentException>(() => Clinica.Criar("Clínica Fictícia", "Estética", Agora, fusoHorario));
    }

    [Fact]
    public void HorarioLocal_FusoDePalmas_FicaTresHorasAtrasDoUtc()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        var local = clinica.HorarioLocal(Agora);

        Assert.Equal(TimeSpan.FromHours(-3), local.Offset);
        Assert.Equal(11, local.Hour);
    }

    [Fact]
    public void Criar_SemRetencaoInformada_Guarda12Meses()
    {
        Assert.Equal(12, Clinica.Criar("Clínica Fictícia", "Estética", Agora).RetencaoEmMeses);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(24)]
    [InlineData(120)]
    public void DefinirRetencao_DentroDoLimite_Guarda(int meses)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        clinica.DefinirRetencao(meses);

        Assert.Equal(meses, clinica.RetencaoEmMeses);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(121)]
    public void DefinirRetencao_ForaDoLimite_LancaENaoMuda(int meses)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Throws<ArgumentOutOfRangeException>(() => clinica.DefinirRetencao(meses));
        Assert.Equal(12, clinica.RetencaoEmMeses);
    }

    [Fact]
    public void InicioDoDia_FusoDePalmas_MeiaNoiteLocalEhTresDaManhaEmUtc()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        var inicio = clinica.InicioDoDia(new DateOnly(2026, 11, 1));

        Assert.Equal(new DateTimeOffset(2026, 11, 1, 3, 0, 0, TimeSpan.Zero), inicio);
        Assert.Equal(TimeSpan.Zero, inicio.Offset);
    }

    [Fact]
    public void InicioDoDia_FusoDeTokyo_MeiaNoiteLocalEhDiaAnteriorEmUtc()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora, "Asia/Tokyo");

        Assert.Equal(new DateTimeOffset(2026, 10, 31, 15, 0, 0, TimeSpan.Zero), clinica.InicioDoDia(new DateOnly(2026, 11, 1)));
    }

    // Em Cuba o horário de verão começa à meia-noite (00:00 vira 01:00) e termina à 01:00 (que volta para 00:00).
    [Fact]
    public void InicioDoDia_MeiaNoiteQueNaoExiste_ComecaNoPrimeiroHorarioValido()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora, "America/Havana");

        Assert.Equal(new DateTimeOffset(2026, 3, 8, 5, 0, 0, TimeSpan.Zero), clinica.InicioDoDia(new DateOnly(2026, 3, 8)));
    }

    [Fact]
    public void InicioDoDia_MeiaNoiteQueAconteceDuasVezes_ValeAPrimeira()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora, "America/Havana");

        Assert.Equal(new DateTimeOffset(2026, 11, 1, 4, 0, 0, TimeSpan.Zero), clinica.InicioDoDia(new DateOnly(2026, 11, 1)));
    }

    [Theory]
    [InlineData("5563900000002", "5563900000002")]
    [InlineData(" +5563900000002 ", "5563900000002")]
    public void InformarTelefoneDaRecepcao_TelefoneValido_GuardaSoOsDigitos(string telefone, string esperado)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        clinica.InformarTelefoneDaRecepcao(telefone);

        Assert.Equal(esperado, clinica.TelefoneDaRecepcao);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void InformarTelefoneDaRecepcao_Vazio_TiraOTelefone(string? telefone)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.InformarTelefoneDaRecepcao("5563900000002");

        clinica.InformarTelefoneDaRecepcao(telefone);

        Assert.Null(clinica.TelefoneDaRecepcao);
    }

    [Theory]
    [InlineData("63900000")]
    [InlineData("5563900000000000")]
    [InlineData("(63) 90000-0002")]
    [InlineData("556390000000a")]
    public void InformarTelefoneDaRecepcao_TelefoneInvalido_LancaArgumentException(string telefone)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Throws<ArgumentException>(() => clinica.InformarTelefoneDaRecepcao(telefone));
        Assert.Null(clinica.TelefoneDaRecepcao);
    }

    [Fact]
    public void Suspender_ClinicaAtiva_DeixaDeEstarAtiva()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        clinica.Suspender();

        Assert.Equal(StatusClinica.Suspensa, clinica.Status);
        Assert.False(clinica.EstaAtiva);
    }

    [Fact]
    public void Reativar_ClinicaSuspensa_VoltaAEstarAtiva()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.Suspender();

        clinica.Reativar();

        Assert.True(clinica.EstaAtiva);
    }

    [Fact]
    public void AdicionarNumeroWhatsApp_DadosValidos_LigaONumeroAClinica()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        var numero = clinica.AdicionarNumeroWhatsApp("123456789012345", "100000000000001", "token-criptografado-ficticio");

        Assert.Same(numero, Assert.Single(clinica.NumerosWhatsApp));
        Assert.Equal(clinica.Id, numero.ClinicaId);
        Assert.Equal("123456789012345", numero.PhoneNumberId);
        Assert.Equal("100000000000001", numero.WabaId);
        Assert.Equal("token-criptografado-ficticio", numero.TokenCriptografado);
    }

    [Fact]
    public void AdicionarNumeroWhatsApp_MesmoNumeroDuasVezes_LancaInvalidOperationException()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.AdicionarNumeroWhatsApp("123456789012345", "100000000000001", "token-ficticio");

        Assert.Throws<InvalidOperationException>(
            () => clinica.AdicionarNumeroWhatsApp("123456789012345", "100000000000001", "outro-token-ficticio"));
    }

    [Theory]
    [InlineData("", "100000000000001")]
    [InlineData("+5563999999999", "100000000000001")]
    [InlineData("123456789012345", "waba-abc")]
    public void AdicionarNumeroWhatsApp_IdForaDoFormato_LancaArgumentException(string phoneNumberId, string wabaId)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.ThrowsAny<ArgumentException>(() => clinica.AdicionarNumeroWhatsApp(phoneNumberId, wabaId, "token-ficticio"));
    }

    [Fact]
    public void AdicionarNumeroWhatsApp_TokenVazio_LancaArgumentException()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.ThrowsAny<ArgumentException>(() => clinica.AdicionarNumeroWhatsApp("123456789012345", "100000000000001", " "));
    }

    [Fact]
    public void TrocarToken_TokenNovo_SubstituiOAntigo()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        var numero = clinica.AdicionarNumeroWhatsApp("123456789012345", "100000000000001", "token-antigo-ficticio");

        numero.TrocarToken("token-novo-ficticio");

        Assert.Equal("token-novo-ficticio", numero.TokenCriptografado);
    }

    [Fact]
    public void InformarConvenios_TextoComEspacos_GuardaSemOsEspacos()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        clinica.InformarConvenios("  Só particular. ");

        Assert.Equal("Só particular.", clinica.Convenios);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void InformarConvenios_Vazio_VoltaParaNaoInformado(string? convenios)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.InformarConvenios("Só particular.");

        clinica.InformarConvenios(convenios);

        Assert.Null(clinica.Convenios);
    }

    [Fact]
    public void InformarConvenios_MaiorQueOLimite_LancaArgumentOutOfRangeException()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Throws<ArgumentOutOfRangeException>(() => clinica.InformarConvenios(new string('a', Clinica.TamanhoMaximoConvenios + 1)));
    }

    [Fact]
    public void InformarFormasDePagamento_TextoComEspacos_GuardaSemOsEspacos()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        clinica.InformarFormasDePagamento("  Pix e cartão. ");

        Assert.Equal("Pix e cartão.", clinica.FormasDePagamento);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void InformarFormasDePagamento_Vazio_VoltaParaNaoInformado(string? formasDePagamento)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.InformarFormasDePagamento("Pix e cartão.");

        clinica.InformarFormasDePagamento(formasDePagamento);

        Assert.Null(clinica.FormasDePagamento);
    }

    [Fact]
    public void InformarFormasDePagamento_MaiorQueOLimite_LancaArgumentOutOfRangeException()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => clinica.InformarFormasDePagamento(new string('a', Clinica.TamanhoMaximoFormasDePagamento + 1)));
    }

    [Theory]
    [InlineData("5563900000001", "5563900000001")]
    [InlineData(" +5563900000001 ", "5563900000001")]
    public void InformarTelefonePrincipal_TelefoneValido_GuardaSoOsDigitos(string telefone, string esperado)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        clinica.InformarTelefonePrincipal(telefone);

        Assert.Equal(esperado, clinica.TelefonePrincipal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void InformarTelefonePrincipal_Vazio_TiraOTelefone(string? telefone)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.InformarTelefonePrincipal("5563900000001");

        clinica.InformarTelefonePrincipal(telefone);

        Assert.Null(clinica.TelefonePrincipal);
    }

    [Theory]
    [InlineData("63 90000-0001")]
    [InlineData("556390")]
    public void InformarTelefonePrincipal_ForaDoFormato_LancaArgumentException(string telefone)
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Throws<ArgumentException>(() => clinica.InformarTelefonePrincipal(telefone));
    }

    [Fact]
    public void NumeroWhatsApp_FicaForaDoFiltroDeTenant_NaoImplementaIPertenceAClinica()
    {
        Assert.False(typeof(IPertenceAClinica).IsAssignableFrom(typeof(NumeroWhatsApp)));
    }
}
