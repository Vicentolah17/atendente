using Atendente.Domain.Acesso;

namespace Atendente.Domain.Tests.Acesso;

public class UsuarioTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private const string Hash = "hash-ficticio";

    [Fact]
    public void CriarAdmin_EmailComMaiusculasEEspacos_GuardaNormalizadoESemClinica()
    {
        var admin = Usuario.CriarAdmin("  Operador@Exemplo.Example ", Hash, Agora);

        Assert.Equal("operador@exemplo.example", admin.Email);
        Assert.Equal(Papel.Admin, admin.Papel);
        Assert.Null(admin.ClinicaId);
        Assert.Equal(Agora, admin.CriadoEm);
    }

    [Fact]
    public void CriarDaClinica_GuardaAClinica()
    {
        var clinicaId = Guid.CreateVersion7();

        var usuario = Usuario.CriarDaClinica(clinicaId, "equipe@clinica.example", Hash, Agora);

        Assert.Equal(Papel.Clinica, usuario.Papel);
        Assert.Equal(clinicaId, usuario.ClinicaId);
    }

    [Fact]
    public void CriarDaClinica_SemClinica_LancaArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Usuario.CriarDaClinica(Guid.Empty, "equipe@clinica.example", Hash, Agora));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sem-arroba.example")]
    [InlineData("@clinica.example")]
    [InlineData("equipe@")]
    [InlineData("dois@@clinica.example")]
    [InlineData("com espaco@clinica.example")]
    public void CriarAdmin_EmailInvalido_LancaArgumentException(string email)
    {
        Assert.Throws<ArgumentException>(() => Usuario.CriarAdmin(email, Hash, Agora));
    }

    [Fact]
    public void CriarAdmin_HashVazio_LancaArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Usuario.CriarAdmin("operador@exemplo.example", " ", Agora));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("curta-11ch", false)]
    [InlineData("            ", false)]
    [InlineData("doze-letras!", true)]
    public void SenhaAceitavel_ConfereOTamanho(string? senha, bool aceitavel)
    {
        Assert.Equal(aceitavel, Usuario.SenhaAceitavel(senha));
    }

    [Fact]
    public void SenhaAceitavel_AcimaDe128_Recusa()
    {
        Assert.False(Usuario.SenhaAceitavel(new string('a', Usuario.TamanhoMaximoSenha + 1)));
        Assert.True(Usuario.SenhaAceitavel(new string('a', Usuario.TamanhoMaximoSenha)));
    }
}
