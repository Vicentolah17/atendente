using Atendente.Application.Tenancy;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Atendente.Infrastructure.Persistencia.Tenancy;

/// <summary>
/// Confere cada gravação de dado de clínica antes de ir ao banco:
/// registro novo recebe a clínica atual, e nada de outra clínica é inserido, alterado ou excluído.
/// </summary>
/// <remarks>
/// O filtro global protege as leituras; este interceptor protege as escritas. Não guarda estado:
/// lê a clínica do DbContext que está salvando, então uma instância serve para todos.
/// </remarks>
public sealed class IsolamentoPorClinicaInterceptor : SaveChangesInterceptor
{
    private const string PropriedadeClinicaId = nameof(IPertenceAClinica.ClinicaId);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Conferir(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Conferir(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Conferir(DbContext? contexto)
    {
        if (contexto is not IContextoDeClinica contextoDeClinica)
        {
            return;
        }

        var entradas = contexto.ChangeTracker.Entries()
            .Where(e => e.Entity is IPertenceAClinica && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (entradas.Count == 0)
        {
            return;
        }

        // Só lê a clínica se houver dado de clínica para gravar: sem tenant definido, lança aqui.
        var clinicaAtual = contextoDeClinica.Tenant.ClinicaId;

        foreach (var entrada in entradas)
        {
            var clinicaId = entrada.Property(PropriedadeClinicaId);

            if (entrada.State == EntityState.Added)
            {
                ConferirInclusao(entrada, clinicaId, clinicaAtual);
            }
            else
            {
                ConferirAlteracaoOuExclusao(entrada, clinicaId, clinicaAtual);
            }
        }
    }

    private static void ConferirInclusao(EntityEntry entrada, PropertyEntry clinicaId, Guid clinicaAtual)
    {
        var informada = (Guid)clinicaId.CurrentValue!;

        if (informada == Guid.Empty)
        {
            clinicaId.CurrentValue = clinicaAtual;
            return;
        }

        if (informada != clinicaAtual)
        {
            throw new AcessoAOutraClinicaException(
                $"{entrada.Metadata.ClrType.Name} da clínica {informada} não pode ser incluído no escopo da clínica {clinicaAtual}.");
        }
    }

    private static void ConferirAlteracaoOuExclusao(EntityEntry entrada, PropertyEntry clinicaId, Guid clinicaAtual)
    {
        // O valor original é o que veio do banco: de quem o registro é de verdade.
        var dona = (Guid)clinicaId.OriginalValue!;
        var acao = entrada.State == EntityState.Deleted ? "excluído" : "alterado";

        if (dona != clinicaAtual)
        {
            throw new AcessoAOutraClinicaException(
                $"{entrada.Metadata.ClrType.Name} da clínica {dona} não pode ser {acao} no escopo da clínica {clinicaAtual}.");
        }

        if ((Guid)clinicaId.CurrentValue! != dona)
        {
            throw new AcessoAOutraClinicaException(
                $"{entrada.Metadata.ClrType.Name} não pode mudar de clínica.");
        }
    }
}
