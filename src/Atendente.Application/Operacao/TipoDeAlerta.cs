namespace Atendente.Application.Operacao;

/// <summary>O que deu errado na operação da plataforma, para o alerta ao operador.</summary>
public enum TipoDeAlerta
{
    /// <summary>Mensagens saíram da fila sem resposta da IA; o paciente recebeu a mensagem fixa e a equipe assumiu.</summary>
    FalhaNoAtendimento,

    /// <summary>Nem a mensagem fixa de falha chegou: o paciente ficou sem resposta.</summary>
    PacienteSemResposta,

    /// <summary>A Meta avisou que uma mensagem enviada não foi entregue.</summary>
    FalhaNaEntrega,

    /// <summary>A recepção não foi avisada de um handoff.</summary>
    RecepcaoNaoAvisada,

    /// <summary>Mensagens ou avisos esperando além do normal: algum worker parou.</summary>
    FilaTravada,

    /// <summary>A clínica passou do limite de gasto diário com a IA.</summary>
    LimiteDeGasto,
}
