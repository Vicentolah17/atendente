using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Persistencia;

/// <summary>
/// Porta para o banco: os casos de uso consultam e gravam entidades sem conhecer o Postgres.
/// A implementação é o AppDbContext da Infrastructure.
/// </summary>
public interface IAppDbContext
{
    DbSet<Mensagem> Mensagens { get; }

    DbSet<Procedimento> Procedimentos { get; }

    DbSet<HorarioFuncionamento> HorariosFuncionamento { get; }

    DbSet<UsoMensal> UsosMensais { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
