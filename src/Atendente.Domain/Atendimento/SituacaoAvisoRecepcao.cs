namespace Atendente.Domain.Atendimento;

/// <summary>Onde está o aviso de um handoff para o WhatsApp da recepção.</summary>
public enum SituacaoAvisoRecepcao
{
    /// <summary>Ainda vai sair (ou vai ser tentado de novo).</summary>
    Pendente,

    /// <summary>A Meta aceitou o template.</summary>
    Enviado,

    /// <summary>Não saiu, e não adianta mais tentar: o erro fica no handoff e no log.</summary>
    Falhou,

    /// <summary>A clínica não informou o WhatsApp da recepção.</summary>
    SemTelefone,

    /// <summary>O handoff foi resolvido antes de o aviso sair: não há mais o que avisar.</summary>
    Cancelado,
}
