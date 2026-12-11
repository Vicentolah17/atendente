using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Privacidade;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Atendente.Integration.Tests.Privacidade.DadosDePacienteDeTeste;

namespace Atendente.Integration.Tests.Privacidade;

// A rotina de retenção com o relógio em junho de 2021. Os outros testes gravam dados de 2026, que
// ficam "no futuro" para ela: só os pacientes daqui podem vencer.
[Collection(ApiCollection.Nome)]
public class RetencaoTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset Agora = new(2021, 6, 15, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task VerificarLote_PrazoDe12Meses_ApagaQuemPassouEMantemQuemNao()
    {
        var clinicaId = await ClinicaComRetencao(12);
        var vencido = await GravarAsync(postgres, clinicaId, Agora.AddMonths(-13));
        var noPrazo = await GravarAsync(postgres, clinicaId, Agora.AddMonths(-11));

        var apagados = await Verificador().VerificarLoteAsync(Cancelamento);

        Assert.True(apagados >= 1);
        Assert.True((await ContarAsync(postgres, clinicaId, vencido)).Nenhuma);
        Assert.Equal(1, (await ContarAsync(postgres, clinicaId, noPrazo)).Pacientes);
    }

    [Fact]
    public async Task VerificarLote_ClinicaCom24Meses_Mantem13MesesSemMensagem()
    {
        var clinicaId = await ClinicaComRetencao(24);
        var paciente = await GravarAsync(postgres, clinicaId, Agora.AddMonths(-13));

        await Verificador().VerificarLoteAsync(Cancelamento);

        Assert.Equal(1, (await ContarAsync(postgres, clinicaId, paciente)).Pacientes);
    }

    [Fact]
    public async Task VerificarLote_ContaDaUltimaMensagemNaoDoPrimeiroContato()
    {
        var clinicaId = await ClinicaComRetencao(12);
        var paciente = await GravarAsync(postgres, clinicaId, Agora.AddMonths(-20));

        // Escreveu de novo há dois meses: a conversa se abriu de novo e o prazo recomeçou.
        await using (var escopo = postgres.CriarEscopoDaClinica(clinicaId))
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var conversa = await contexto.Conversas.SingleAsync(c => c.PacienteId == paciente.Id, Cancelamento);
            conversa.RegistrarMensagemDoPaciente(Agora.AddMonths(-2));
            await contexto.SaveChangesAsync(Cancelamento);
        }

        await Verificador().VerificarLoteAsync(Cancelamento);

        Assert.Equal(1, (await ContarAsync(postgres, clinicaId, paciente)).Pacientes);
    }

    [Fact]
    public async Task VerificarLote_PacienteSemConversa_ContaDoPrimeiroContato()
    {
        var clinicaId = await ClinicaComRetencao(12);
        Guid pacienteId;
        await using (var escopo = postgres.CriarEscopoDaClinica(clinicaId))
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var paciente = Paciente.Registrar("5563912345678", OrigemContato.WhatsApp, Agora.AddMonths(-14));
            contexto.Pacientes.Add(paciente);
            await contexto.SaveChangesAsync(Cancelamento);
            pacienteId = paciente.Id;
        }

        await Verificador().VerificarLoteAsync(Cancelamento);

        await using var depois = postgres.CriarEscopoDaClinica(clinicaId);
        Assert.False(await depois.ServiceProvider.GetRequiredService<AppDbContext>().Pacientes.AnyAsync(p => p.Id == pacienteId, Cancelamento));
    }

    private VerificadorDeRetencao Verificador() => new(
        postgres.Services.GetRequiredService<IServiceScopeFactory>(),
        new RelogioDeTeste(Agora),
        Options.Create(new RetencaoOptions()),
        NullLogger<VerificadorDeRetencao>.Instance);

    private async Task<Guid> ClinicaComRetencao(int meses)
    {
        var clinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        await using var escopo = postgres.Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var clinica = await contexto.Clinicas.SingleAsync(c => c.Id == clinicaId, Cancelamento);
        clinica.DefinirRetencao(meses);
        await contexto.SaveChangesAsync(Cancelamento);
        return clinicaId;
    }
}
