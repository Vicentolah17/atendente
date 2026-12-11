namespace Atendente.Application.Privacidade;

/// <summary>Por que os dados de um paciente foram apagados. Vai para o log.</summary>
public enum MotivoDaExclusao
{
    /// <summary>O paciente pediu à clínica, que pediu pela API (direito de eliminação da LGPD).</summary>
    PedidoDoPaciente,

    /// <summary>O prazo de retenção da clínica venceu.</summary>
    Retencao,
}
