using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Atendimento;

public class AvisoARecepcaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static readonly PoliticaDeTentativas Politica = new(3, TimeSpan.FromSeconds(30));

    [Fact]
    public void HandoffNovo_AvisoPendenteJaPodeSair()
    {
        var handoff = NovoHandoff();

        Assert.Equal(SituacaoAvisoRecepcao.Pendente, handoff.AvisoARecepcao);
        Assert.Equal(Agora, handoff.ProximoAvisoARecepcaoEm);
        Assert.Equal(0, handoff.TentativasDeAvisoARecepcao);
    }

    [Fact]
    public void RegistrarRecepcaoAvisada_GuardaWamidEHoraENaoTentaMais()
    {
        var handoff = NovoHandoff();

        handoff.RegistrarRecepcaoAvisada("wamid.aviso-0001", Agora.AddSeconds(5));

        Assert.Equal(SituacaoAvisoRecepcao.Enviado, handoff.AvisoARecepcao);
        Assert.Equal("wamid.aviso-0001", handoff.WamidDoAvisoARecepcao);
        Assert.Equal(Agora.AddSeconds(5), handoff.RecepcaoAvisadaEm);
        Assert.Equal(1, handoff.TentativasDeAvisoARecepcao);
        Assert.Null(handoff.ProximoAvisoARecepcaoEm);
    }

    [Fact]
    public void RegistrarFalhaNoAvisoARecepcao_PrimeiraFalha_TentaDeNovoDepoisDaEspera()
    {
        var handoff = NovoHandoff();

        handoff.RegistrarFalhaNoAvisoARecepcao(Agora, "Meta fora do ar", Politica);
        handoff.RegistrarFalhaNoAvisoARecepcao(Agora.AddMinutes(1), "Meta fora do ar", Politica);

        Assert.Equal(SituacaoAvisoRecepcao.Pendente, handoff.AvisoARecepcao);
        Assert.Equal(2, handoff.TentativasDeAvisoARecepcao);
        Assert.Equal(Agora.AddMinutes(1).AddSeconds(60), handoff.ProximoAvisoARecepcaoEm);
        Assert.Equal("Meta fora do ar", handoff.UltimoErroDoAvisoARecepcao);
    }

    [Fact]
    public void RegistrarFalhaNoAvisoARecepcao_UltimaTentativa_Falhou()
    {
        var handoff = NovoHandoff();

        for (var tentativa = 0; tentativa < Politica.MaximoDeTentativas; tentativa++)
        {
            handoff.RegistrarFalhaNoAvisoARecepcao(Agora, "Meta fora do ar", Politica);
        }

        Assert.Equal(SituacaoAvisoRecepcao.Falhou, handoff.AvisoARecepcao);
        Assert.Null(handoff.ProximoAvisoARecepcaoEm);
    }

    [Fact]
    public void RegistrarFalhaNoAvisoARecepcao_Definitiva_FalhouNaPrimeira()
    {
        var handoff = NovoHandoff();

        handoff.RegistrarFalhaNoAvisoARecepcao(Agora, "Template não existe", Politica, definitiva: true);

        Assert.Equal(SituacaoAvisoRecepcao.Falhou, handoff.AvisoARecepcao);
        Assert.Equal(1, handoff.TentativasDeAvisoARecepcao);
    }

    [Fact]
    public void RegistrarFalhaNoAvisoARecepcao_ErroMuitoLongo_GuardaSoOComeco()
    {
        var handoff = NovoHandoff();

        handoff.RegistrarFalhaNoAvisoARecepcao(Agora, new string('e', Handoff.TamanhoMaximoErro + 50), Politica);

        Assert.Equal(Handoff.TamanhoMaximoErro, handoff.UltimoErroDoAvisoARecepcao!.Length);
    }

    [Fact]
    public void RegistrarRecepcaoSemTelefone_NaoTentaMais()
    {
        var handoff = NovoHandoff();

        handoff.RegistrarRecepcaoSemTelefone();

        Assert.Equal(SituacaoAvisoRecepcao.SemTelefone, handoff.AvisoARecepcao);
        Assert.Null(handoff.ProximoAvisoARecepcaoEm);
    }

    [Fact]
    public void AvisoJaTratado_NovoRegistro_LancaInvalidOperationException()
    {
        var handoff = NovoHandoff();
        handoff.RegistrarRecepcaoAvisada("wamid.aviso-0001", Agora);

        Assert.Throws<InvalidOperationException>(() => handoff.RegistrarRecepcaoAvisada("wamid.aviso-0002", Agora));
        Assert.Throws<InvalidOperationException>(() => handoff.RegistrarFalhaNoAvisoARecepcao(Agora, "erro", Politica));
        Assert.Throws<InvalidOperationException>(() => handoff.RegistrarRecepcaoSemTelefone());
    }

    private static Handoff NovoHandoff()
    {
        var conversa = Conversa.Iniciar(Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora), Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        return conversa.TransferirParaHumano("Reclamação.", Agora, "Paciente quer reclamar.");
    }
}
