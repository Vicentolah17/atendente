namespace Atendente.Domain.Clinicas;

/// <summary>Como a clínica informa o preço de um procedimento ao paciente.</summary>
public enum TipoPreco
{
    /// <summary>Valor fechado.</summary>
    Fixo,

    /// <summary>Valor mínimo: o final depende do caso.</summary>
    APartirDe,

    /// <summary>Sem valor antes da avaliação com o profissional.</summary>
    SobAvaliacao,
}
