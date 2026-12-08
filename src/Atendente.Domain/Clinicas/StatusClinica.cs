namespace Atendente.Domain.Clinicas;

public enum StatusClinica
{
    /// <summary>Atendendo pacientes normalmente.</summary>
    Ativa,

    /// <summary>Atendimento pausado (fim de contrato, pedido da clínica). Os dados continuam guardados.</summary>
    Suspensa,
}
