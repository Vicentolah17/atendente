using Atendente.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Atendente.Integration.Tests.Tenancy;

// Postgres de verdade: o filtro precisa virar WHERE no SQL, e o interceptor precisa barrar antes do banco.
[Collection(ApiCollection.Nome)]
public class IsolamentoPorClinicaTests(ApiComPostgresFactory postgres)
{
    private static readonly Guid ClinicaA = Guid.Parse("0193f0a0-0000-7000-8000-00000000000a");
    private static readonly Guid ClinicaB = Guid.Parse("0193f0a0-0000-7000-8000-00000000000b");

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Consulta_ClinicaA_SoEnxergaOsDadosDaClinicaA()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using var contexto = Contexto(banco, ClinicaA);

        var anotacoes = await contexto.Anotacoes.ToListAsync(Cancelamento);

        var anotacao = Assert.Single(anotacoes);
        Assert.Equal(ClinicaA, anotacao.ClinicaId);
        Assert.Equal("da clínica A", anotacao.Texto);
    }

    [Fact]
    public async Task Consulta_BuscaPeloIdDeOutraClinica_NaoEncontra()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        Guid idDaB;
        await using (var contextoDaB = Contexto(banco, ClinicaB))
        {
            idDaB = (await contextoDaB.Anotacoes.SingleAsync(Cancelamento)).Id;
        }

        await using var contextoDaA = Contexto(banco, ClinicaA);

        Assert.Null(await contextoDaA.Anotacoes.FirstOrDefaultAsync(a => a.Id == idDaB, Cancelamento));
    }

    [Fact]
    public async Task Consulta_SemClinicaDefinida_LancaTenantNaoDefinidoException()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using var contexto = Contexto(banco, clinica: null);

        await Assert.ThrowsAsync<TenantNaoDefinidoException>(() => contexto.Anotacoes.ToListAsync(Cancelamento));
    }

    [Fact]
    public async Task Consulta_IgnorandoOFiltroDeClinica_EnxergaTodas()
    {
        // A saída existe para casos raros e explícitos, como relatórios do operador da plataforma.
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using var contexto = Contexto(banco, ClinicaA);

        var todas = await contexto.Anotacoes.IgnoreQueryFilters([Infrastructure.Persistencia.Tenancy.FiltroDeClinica.Nome]).ToListAsync(Cancelamento);

        Assert.Equal(2, todas.Count);
    }

    [Fact]
    public async Task Gravar_RegistroNovoSemClinica_RecebeAClinicaDoEscopo()
    {
        var banco = await CriarBanco();
        await using (var contexto = Contexto(banco, ClinicaA))
        {
            contexto.Anotacoes.Add(AnotacaoDeTeste.Nova("sem clínica informada"));
            await contexto.SaveChangesAsync(Cancelamento);
        }

        await using var contextoDaA = Contexto(banco, ClinicaA);
        Assert.Equal(ClinicaA, (await contextoDaA.Anotacoes.SingleAsync(Cancelamento)).ClinicaId);
    }

    [Fact]
    public async Task Gravar_RegistroNovoDeOutraClinica_LancaENaoGrava()
    {
        var banco = await CriarBanco();
        await using (var contexto = Contexto(banco, ClinicaA))
        {
            contexto.Anotacoes.Add(AnotacaoDeTeste.Nova("tentando gravar na B", ClinicaB));

            await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        await using var contextoDaB = Contexto(banco, ClinicaB);
        Assert.Empty(await contextoDaB.Anotacoes.ToListAsync(Cancelamento));
    }

    [Fact]
    public async Task Gravar_SemClinicaDefinida_LancaTenantNaoDefinidoException()
    {
        var banco = await CriarBanco();
        await using var contexto = Contexto(banco, clinica: null);
        contexto.Anotacoes.Add(AnotacaoDeTeste.Nova("sem escopo"));

        await Assert.ThrowsAsync<TenantNaoDefinidoException>(() => contexto.SaveChangesAsync(Cancelamento));
    }

    [Fact]
    public async Task Alterar_RegistroDeOutraClinica_LancaENaoAltera()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using (var contexto = Contexto(banco, ClinicaA))
        {
            // Só chega ao registro da B quem desliga o filtro de propósito; mesmo assim, não grava.
            var daB = await contexto.Anotacoes.IgnoreQueryFilters().SingleAsync(a => a.ClinicaId == ClinicaB, Cancelamento);
            daB.Texto = "alterado pela A";

            await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        await using var contextoDaB = Contexto(banco, ClinicaB);
        Assert.Equal("da clínica B", (await contextoDaB.Anotacoes.SingleAsync(Cancelamento)).Texto);
    }

    [Fact]
    public async Task Excluir_RegistroDeOutraClinica_LancaENaoExclui()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using (var contexto = Contexto(banco, ClinicaA))
        {
            var daB = await contexto.Anotacoes.IgnoreQueryFilters().SingleAsync(a => a.ClinicaId == ClinicaB, Cancelamento);
            contexto.Anotacoes.Remove(daB);

            await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        await using var contextoDaB = Contexto(banco, ClinicaB);
        Assert.Single(await contextoDaB.Anotacoes.ToListAsync(Cancelamento));
    }

    [Fact]
    public async Task Alterar_ClinicaDeUmRegistroProprio_LancaAcessoAOutraClinicaException()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using var contexto = Contexto(banco, ClinicaA);
        var daA = await contexto.Anotacoes.SingleAsync(Cancelamento);

        contexto.Entry(daA).Property(a => a.ClinicaId).CurrentValue = ClinicaB;

        await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
    }

    [Fact]
    public async Task Alterar_RegistroDaPropriaClinica_Grava()
    {
        var banco = await CriarBancoComUmaAnotacaoPorClinica();
        await using (var contexto = Contexto(banco, ClinicaA))
        {
            (await contexto.Anotacoes.SingleAsync(Cancelamento)).Texto = "editado pela própria A";
            await contexto.SaveChangesAsync(Cancelamento);
        }

        await using var contextoDaA = Contexto(banco, ClinicaA);
        Assert.Equal("editado pela própria A", (await contextoDaA.Anotacoes.SingleAsync(Cancelamento)).Texto);
    }

    private static ContextoDeTesteDeIsolamento Contexto(string banco, Guid? clinica)
    {
        var tenant = new TenantContext();
        if (clinica is { } id)
        {
            tenant.Definir(id);
        }

        return ContextoDeTesteDeIsolamento.Criar(banco, tenant);
    }

    private async Task<string> CriarBanco()
    {
        var banco = await postgres.CriarBancoVazioAsync();
        await using var contexto = Contexto(banco, clinica: null);

        // O banco já tem as tabelas do AppDbContext; CreateTables acrescenta a tabela de teste.
        var criador = (IRelationalDatabaseCreator)contexto.GetService<IDatabaseCreator>();
        await criador.CreateTablesAsync(Cancelamento);

        return banco;
    }

    private async Task<string> CriarBancoComUmaAnotacaoPorClinica()
    {
        var banco = await CriarBanco();
        foreach (var (clinica, texto) in new[] { (ClinicaA, "da clínica A"), (ClinicaB, "da clínica B") })
        {
            await using var contexto = Contexto(banco, clinica);
            contexto.Anotacoes.Add(AnotacaoDeTeste.Nova(texto));
            await contexto.SaveChangesAsync(Cancelamento);
        }

        return banco;
    }
}
