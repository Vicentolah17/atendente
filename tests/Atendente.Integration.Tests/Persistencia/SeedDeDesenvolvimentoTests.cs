using Atendente.Application.Acesso;
using Atendente.Domain.Acesso;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Persistencia.Seed;
using Atendente.Infrastructure.WhatsApp;
using Atendente.Infrastructure.WhatsApp.Webhook;
using Atendente.Integration.Tests.Mensageria;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Persistencia;

// Cada teste usa um banco novo. O FilaDeTeste já traz a clínica de teste, que o seed não deve tocar.
[Collection(ApiCollection.Nome)]
public class SeedDeDesenvolvimentoTests(ApiComPostgresFactory postgres)
{
    private const string NumeroDeTeste = "555555555555555";
    private const string WabaDeTeste = "666666666666666";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExecutarAsync_BancoSemAsClinicas_CriaEsteticaEFisioterapiaAtivas()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila);

        var clinicas = await ClinicasDoSeed(fila);
        Assert.Collection(
            clinicas.OrderBy(c => c.Nome),
            estetica =>
            {
                Assert.Equal(SeedDeDesenvolvimento.NomeEstetica, estetica.Nome);
                Assert.Equal("Estética", estetica.Nicho);
                Assert.True(estetica.EstaAtiva);
                Assert.Equal(SeedDeDesenvolvimento.PhoneNumberIdFicticioEstetica, Assert.Single(estetica.NumerosWhatsApp).PhoneNumberId);
            },
            fisioterapia =>
            {
                Assert.Equal(SeedDeDesenvolvimento.NomeFisioterapia, fisioterapia.Nome);
                Assert.Equal("Fisioterapia", fisioterapia.Nicho);
                Assert.True(fisioterapia.EstaAtiva);
                Assert.Equal(SeedDeDesenvolvimento.PhoneNumberIdFicticioFisioterapia, Assert.Single(fisioterapia.NumerosWhatsApp).PhoneNumberId);
            });
    }

    [Fact]
    public async Task ExecutarAsync_BancoSemAsClinicas_ConfiguraOAgenteDeCadaUma()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila);

        // Lidas do banco: confere também as colunas agente_* da tabela de clínicas.
        var clinicas = await ClinicasDoSeed(fila);
        Assert.Equal(SeedDeDesenvolvimento.AgenteDaEstetica, clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica).Agente);
        Assert.Equal(SeedDeDesenvolvimento.AgenteDaFisioterapia, clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeFisioterapia).Agente);
        Assert.Equal("Lia", SeedDeDesenvolvimento.AgenteDaEstetica.NomeDoAgente);
    }

    [Fact]
    public async Task ExecutarAsync_AgenteMudadoDepois_NaoSobrescreve()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await Executar(fila);
        var mudado = ConfiguracaoAgente.Criar(nomeDoAgente: "Bia", modelo: "claude-sonnet-5-5", maxTokens: 2_000);
        await using (var escopo = fila.Servicos.CreateAsyncScope())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var estetica = await contexto.Clinicas.SingleAsync(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica, Cancelamento);
            estetica.ConfigurarAgente(mudado);
            await contexto.SaveChangesAsync(Cancelamento);
        }

        await Executar(fila);

        var clinicas = await ClinicasDoSeed(fila);
        Assert.Equal(mudado, clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica).Agente);
    }

    [Fact]
    public async Task Clinica_SemAgenteConfigurado_VoltaDoBancoComOPadrao()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await using var escopo = fila.Servicos.CreateAsyncScope();
        var clinica = await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Clinicas
            .SingleAsync(c => c.Id == fila.ClinicaId, Cancelamento);

        Assert.Equal(ConfiguracaoAgente.Padrao, clinica.Agente);
    }

    [Fact]
    public async Task ExecutarAsync_BancoSemAsClinicas_CriaProcedimentosHorariosEConveniosDeCadaUma()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila);

        var clinicas = await ClinicasDoSeed(fila);
        var estetica = clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica);
        var fisioterapia = clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeFisioterapia);
        Assert.Equal(SeedDeDesenvolvimento.ConveniosDaEstetica, estetica.Convenios);
        Assert.Equal(SeedDeDesenvolvimento.ConveniosDaFisioterapia, fisioterapia.Convenios);
        Assert.Equal(SeedDeDesenvolvimento.PagamentoDaEstetica, estetica.FormasDePagamento);
        Assert.Equal(SeedDeDesenvolvimento.TelefonePrincipalDaFisioterapia, fisioterapia.TelefonePrincipal);

        var (procedimentosEstetica, horariosEstetica) = await CatalogoDe(fila, estetica.Id);
        Assert.Contains(procedimentosEstetica, p => p.Nome == "Limpeza de pele" && p.Preco == Preco.Fixo(150m));
        Assert.Contains(procedimentosEstetica, p => p.Preco.Tipo == TipoPreco.APartirDe);
        Assert.Contains(procedimentosEstetica, p => p.Preco.Tipo == TipoPreco.SobAvaliacao);
        Assert.Equal(11, horariosEstetica.Count);

        var (procedimentosFisioterapia, horariosFisioterapia) = await CatalogoDe(fila, fisioterapia.Id);
        Assert.Contains(procedimentosFisioterapia, p => p.Nome == "Avaliação fisioterapêutica");
        Assert.Equal(5, horariosFisioterapia.Count);
    }

    [Fact]
    public async Task ExecutarAsync_DuasVezes_NaoDuplicaOCatalogo()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila);
        var estetica = (await ClinicasDoSeed(fila)).Single(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica);
        var (antes, horariosAntes) = await CatalogoDe(fila, estetica.Id);
        await Executar(fila);
        var (depois, horariosDepois) = await CatalogoDe(fila, estetica.Id);

        Assert.Equal(antes.Count, depois.Count);
        Assert.Equal(horariosAntes.Count, horariosDepois.Count);
    }

    [Fact]
    public async Task ExecutarAsync_DuasVezes_NaoDuplicaNada()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var numero = NumeroDeTesteCompleto("token-ficticio-1");

        await Executar(fila, numero);
        await Executar(fila, numero);

        var clinicas = await ClinicasDoSeed(fila);
        Assert.Equal(2, clinicas.Count);
        Assert.Equal(3, clinicas.Sum(c => c.NumerosWhatsApp.Count));
    }

    [Fact]
    public async Task ExecutarAsync_ComNumeroDeTeste_WebhookDoNumeroChegaNaClinicaDeEstetica()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila, NumeroDeTesteCompleto("token-ficticio-1"));

        await using var escopo = fila.Servicos.CreateAsyncScope();
        var clinica = await escopo.ServiceProvider.GetRequiredService<ResolvedorDeClinica>().ResolverAsync(NumeroDeTeste, Cancelamento);
        var estetica = (await ClinicasDoSeed(fila)).Single(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica);
        Assert.Equal(new ClinicaDoNumero(estetica.Id, Ativa: true), clinica);
    }

    [Fact]
    public async Task ExecutarAsync_ComNumeroDeTeste_GuardaOTokenCriptografado()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila, NumeroDeTesteCompleto("token-ficticio-1"));

        var gravado = await TokenGravado(fila);
        Assert.DoesNotContain("token-ficticio-1", gravado);
        Assert.Equal("token-ficticio-1", fila.Servicos.GetRequiredService<ProtetorDeToken>().Revelar(gravado));
    }

    [Fact]
    public async Task ExecutarAsync_TokenDoNumeroDeTesteMudou_TrocaOToken()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await Executar(fila, NumeroDeTesteCompleto("token-que-venceu"));

        await Executar(fila, NumeroDeTesteCompleto("token-novo"));

        Assert.Equal("token-novo", fila.Servicos.GetRequiredService<ProtetorDeToken>().Revelar(await TokenGravado(fila)));
    }

    [Fact]
    public async Task ExecutarAsync_NumeroDeTesteSemToken_LancaENaoCriaNada()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var incompleto = new NumeroDeTesteOptions { PhoneNumberId = NumeroDeTeste, WabaId = WabaDeTeste };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Executar(fila, incompleto));

        Assert.Empty(await ClinicasDoSeed(fila));
    }

    [Fact]
    public async Task ExecutarAsync_NumeroDeTesteJaEhDeOutraClinica_Lanca()
    {
        // O FilaDeTeste já ligou este número à clínica de teste dele.
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var numero = new NumeroDeTesteOptions
        {
            PhoneNumberId = WebhookDeTeste.PhoneNumberId,
            WabaId = WabaDeTeste,
            AccessToken = "token-ficticio-1",
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Executar(fila, numero));
    }

    [Fact]
    public async Task ExecutarAsync_ComSenhaDosUsuarios_CriaUmUsuarioDaClinicaPorClinica()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var opcoes = new SeedOptions { SenhaDosUsuariosDasClinicas = "senha-ficticia-do-seed" };

        await Executar(fila, opcoes);
        await Executar(fila, opcoes);

        var clinicas = await ClinicasDoSeed(fila);
        var usuarios = await Usuarios(fila);
        Assert.Equal(2, usuarios.Count);
        Assert.All(usuarios, u => Assert.Equal(Papel.Clinica, u.Papel));
        Assert.Equal(clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeEstetica).Id, usuarios.Single(u => u.Email == SeedDeDesenvolvimento.EmailDaEstetica).ClinicaId);
        Assert.Equal(clinicas.Single(c => c.Nome == SeedDeDesenvolvimento.NomeFisioterapia).Id, usuarios.Single(u => u.Email == SeedDeDesenvolvimento.EmailDaFisioterapia).ClinicaId);
        Assert.All(usuarios, u => Assert.DoesNotContain("senha-ficticia-do-seed", u.SenhaHash, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExecutarAsync_SemSenhaDosUsuarios_NaoCriaUsuarios()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Executar(fila);

        Assert.Empty(await Usuarios(fila));
    }

    [Fact]
    public async Task ExecutarAsync_SenhaDosUsuariosCurta_Lanca()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Executar(fila, new SeedOptions { SenhaDosUsuariosDasClinicas = "curta" }));
    }

    private static Task Executar(FilaDeTeste fila, NumeroDeTesteOptions? numeroDeTeste = null) =>
        Executar(fila, new SeedOptions { NumeroDeTeste = numeroDeTeste });

    private static async Task Executar(FilaDeTeste fila, SeedOptions opcoes)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        var seed = new SeedDeDesenvolvimento(
            escopo.ServiceProvider.GetRequiredService<AppDbContext>(),
            escopo.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            escopo.ServiceProvider.GetRequiredService<ProtetorDeToken>(),
            escopo.ServiceProvider.GetRequiredService<IHashDeSenha>(),
            Options.Create(opcoes),
            fila.Relogio,
            NullLogger<SeedDeDesenvolvimento>.Instance);

        await seed.ExecutarAsync(Cancelamento);
    }

    private static NumeroDeTesteOptions NumeroDeTesteCompleto(string token) =>
        new() { PhoneNumberId = NumeroDeTeste, WabaId = WabaDeTeste, AccessToken = token };

    private static async Task<List<Usuario>> Usuarios(FilaDeTeste fila)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Usuarios.AsNoTracking().ToListAsync(Cancelamento);
    }

    private static async Task<List<Clinica>> ClinicasDoSeed(FilaDeTeste fila)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Clinicas
            .Include(c => c.NumerosWhatsApp)
            .Where(c => c.Id != fila.ClinicaId)
            .ToListAsync(Cancelamento);
    }

    private static async Task<(List<Procedimento> Procedimentos, List<HorarioFuncionamento> Horarios)> CatalogoDe(FilaDeTeste fila, Guid clinicaId)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        return (await contexto.Procedimentos.ToListAsync(Cancelamento), await contexto.HorariosFuncionamento.ToListAsync(Cancelamento));
    }

    private static async Task<string> TokenGravado(FilaDeTeste fila)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().NumerosWhatsApp
            .Where(n => n.PhoneNumberId == NumeroDeTeste)
            .Select(n => n.TokenCriptografado)
            .SingleAsync(Cancelamento);
    }
}
