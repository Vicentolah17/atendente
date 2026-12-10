using Atendente.Domain.Acesso;

namespace Atendente.Application.Acesso;

/// <summary>Gera e confere hashes de senha. A senha em si nunca é guardada.</summary>
public interface IHashDeSenha
{
    string Gerar(string senha);

    ConferenciaDaSenha Conferir(string senhaHash, string senha);
}

public enum ConferenciaDaSenha
{
    Errada,

    Certa,

    /// <summary>A senha confere, mas o hash foi feito com parâmetros antigos: gere um novo.</summary>
    CertaComHashAntigo,
}
