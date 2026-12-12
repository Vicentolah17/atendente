using System.Text.Json;
using Atendente.Application.Agente;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Tests.Agente;

// Ferramentas que não leem o banco. As que leem têm teste de integração, com o filtro de clínica de verdade.
public class FerramentasTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    public static TheoryData<string> Nomes() =>
        [BuscarProcedimentos.Nome, ConsultarHorarios.Nome, ConsultarInformacoesClinica.Nome, AtualizarDadosPaciente.Nome];

    [Theory]
    [MemberData(nameof(Nomes))]
    public void PromptBase_CadaFerramenta_ECitadaPeloNome(string nome)
    {
        Assert.Contains(nome, ModelosDePrompt.Ler(ModelosDePrompt.Base), StringComparison.Ordinal);
    }

    [Fact]
    public void Definicoes_TodasAsFerramentas_TemEsquemaDeObjetoQueOClienteAceita()
    {
        IFerramentaDoAgente[] ferramentas = [new BuscarProcedimentos(null!), new ConsultarHorarios(null!), new ConsultarInformacoesClinica(), new AtualizarDadosPaciente()];

        foreach (var definicao in ferramentas.Select(f => f.Definicao))
        {
            Assert.Matches("^[a-z_]+$", definicao.Nome);
            Assert.False(string.IsNullOrWhiteSpace(definicao.Descricao));
            Assert.Equal("object", definicao.EsquemaDeEntrada.GetProperty("type").GetString());
            Assert.Subset(
                new HashSet<string> { "type", "properties", "required" },
                definicao.EsquemaDeEntrada.EnumerateObject().Select(p => p.Name).ToHashSet());
        }
    }

    [Fact]
    public async Task ConsultarInformacoesClinica_ClinicaCompleta_DevolveNomeAreaEnderecoConveniosPagamentoETelefone()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora, endereco: "Quadra Fictícia, Palmas-TO");
        clinica.InformarConvenios("Só particular.");
        clinica.InformarFormasDePagamento("Pix e cartão.");
        clinica.InformarTelefonePrincipal("5563900000001");

        var json = await Executar(new ConsultarInformacoesClinica(), new { }, clinica);

        Assert.Equal("Clínica Fictícia", json.GetProperty("nome").GetString());
        Assert.Equal("Estética", json.GetProperty("area").GetString());
        Assert.Equal("Quadra Fictícia, Palmas-TO", json.GetProperty("endereco").GetString());
        Assert.Equal("Só particular.", json.GetProperty("convenios").GetString());
        Assert.Equal("Pix e cartão.", json.GetProperty("formas_de_pagamento").GetString());
        Assert.Equal("(63) 90000-0001", json.GetProperty("telefone_principal").GetString());
    }

    [Fact]
    public async Task ConsultarInformacoesClinica_SemEnderecoNemConvenios_AvisaParaNaoInventar()
    {
        var json = await Executar(new ConsultarInformacoesClinica(), new { }, Clinica.Criar("Clínica Fictícia", "Estética", Agora));

        Assert.StartsWith("não cadastrado", json.GetProperty("endereco").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("não cadastrado", json.GetProperty("convenios").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("não cadastrado", json.GetProperty("formas_de_pagamento").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("não cadastrado", json.GetProperty("telefone_principal").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("5563900000001", "(63) 90000-0001")]
    [InlineData("556332140000", "(63) 3214-0000")]
    [InlineData("351910000000", "+351910000000")]
    public void Telefone_DigitosComCodigoDoPais_FicaNoFormatoQueOPacienteLe(string digitos, string esperado)
    {
        Assert.Equal(esperado, JsonDasFerramentas.Telefone(digitos));
    }

    [Fact]
    public void ProximoPassoComTelefone_CitaONumeroPeloQualAEquipeVaiChamar()
    {
        Assert.Contains("(63) 90000-0001", TransferirParaHumano.ProximoPassoComTelefone("(63) 90000-0001"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AtualizarDadosPaciente_TodosOsCampos_RegistraNoPacienteEQualifica()
    {
        var paciente = NovoPaciente();

        var json = await Executar(new AtualizarDadosPaciente(), new { nome = " Maria Fictícia ", interesse = "limpeza de pele", urgencia = "alta" }, paciente: paciente);

        Assert.Equal("Maria Fictícia", paciente.Nome);
        Assert.Equal("limpeza de pele", paciente.Interesse);
        Assert.Equal(Urgencia.Alta, paciente.Urgencia);
        Assert.Equal(EtapaFunil.Qualificado, paciente.EtapaNoFunil);
        Assert.Equal(["nome", "interesse", "urgencia"], json.GetProperty("registrado").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task AtualizarDadosPaciente_SoUmCampo_NaoMexeNosOutros()
    {
        var paciente = NovoPaciente();
        paciente.InformarNome("Maria Fictícia");

        await Executar(new AtualizarDadosPaciente(), new { urgencia = "Media" }, paciente: paciente);

        Assert.Equal("Maria Fictícia", paciente.Nome);
        Assert.Null(paciente.Interesse);
        Assert.Equal(Urgencia.Media, paciente.Urgencia);
        Assert.Equal(EtapaFunil.Novo, paciente.EtapaNoFunil);
    }

    public static TheoryData<object> EntradasInvalidas() =>
    [
        new { },
        new { nome = " ", interesse = (string?)null },
        new { urgencia = "urgentissima" },
        new { nome = 42 },
        new { interesse = new string('a', Paciente.TamanhoMaximoInteresse + 1) },
    ];

    [Theory]
    [MemberData(nameof(EntradasInvalidas))]
    public async Task AtualizarDadosPaciente_EntradaInvalida_LancaEntradaInvalidaException(object entrada)
    {
        await Assert.ThrowsAsync<EntradaInvalidaException>(() => Executar(new AtualizarDadosPaciente(), entrada));
    }

    [Theory]
    [InlineData("150", "R$ 150,00")]
    [InlineData("1250.5", "R$ 1.250,50")]
    [InlineData("999999.99", "R$ 999.999,99")]
    [InlineData("0.9", "R$ 0,90")]
    public void Reais_Valor_FormataNoJeitoBrasileiro(string valor, string esperado)
    {
        Assert.Equal(esperado, Calendario.Reais(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Preco_CadaTipo_JaVemEscritoParaOPaciente()
    {
        Assert.Equal("R$ 150,00", JsonDasFerramentas.Preco(Preco.Fixo(150m)));
        Assert.Equal("a partir de R$ 250,00", JsonDasFerramentas.Preco(Preco.APartirDe(250m)));
        Assert.StartsWith("sob avaliação", JsonDasFerramentas.Preco(Preco.SobAvaliacao()), StringComparison.Ordinal);
    }

    private static async Task<JsonElement> Executar(IFerramentaDoAgente ferramenta, object entrada, Clinica? clinica = null, Paciente? paciente = null)
    {
        paciente ??= NovoPaciente();
        var contexto = new ContextoDasFerramentas(
            clinica ?? Clinica.Criar("Clínica Fictícia", "Estética", Agora), paciente, Conversa.Iniciar(paciente, Agora), Agora);

        var resultado = await ferramenta.ExecutarAsync(JsonSerializer.SerializeToElement(entrada), contexto, Cancelamento);

        return JsonDocument.Parse(resultado).RootElement;
    }

    private static Paciente NovoPaciente() => Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
}
