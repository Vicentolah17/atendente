namespace Atendente.Application.Tenancy;

/// <summary>
/// Registrado como scoped: cada requisição e cada mensagem do worker tem o próprio,
/// começando sem clínica definida.
/// </summary>
public sealed class TenantContext : ITenantContext
{
    private Guid? _clinicaId;

    public bool EstaDefinido => _clinicaId is not null;

    public Guid ClinicaId => _clinicaId ?? throw new TenantNaoDefinidoException();

    public void Definir(Guid clinicaId)
    {
        if (clinicaId == Guid.Empty)
        {
            throw new ArgumentException("A clínica não pode ser vazia.", nameof(clinicaId));
        }

        if (_clinicaId is { } atual && atual != clinicaId)
        {
            throw new InvalidOperationException(
                $"Este escopo já pertence à clínica {atual} e não pode passar para a clínica {clinicaId}.");
        }

        _clinicaId = clinicaId;
    }
}
