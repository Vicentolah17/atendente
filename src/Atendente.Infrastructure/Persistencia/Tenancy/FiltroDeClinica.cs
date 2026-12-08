using System.Linq.Expressions;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Persistencia.Tenancy;

public static class FiltroDeClinica
{
    /// <summary>Nome do filtro, para conviver com outros filtros e ser desligado só ele quando preciso.</summary>
    public const string Nome = "Clinica";

    /// <summary>
    /// Em toda entidade que implementa <see cref="IPertenceAClinica"/>, acrescenta a toda consulta
    /// "WHERE clinica_id = clínica atual". Entidades novas entram sozinhas: basta implementar a interface.
    /// </summary>
    /// <remarks>
    /// O filtro aponta para a propriedade <see cref="IContextoDeClinica.ClinicaIdAtual"/> do DbContext.
    /// O EF Core reconhece essa referência e lê o valor do DbContext da consulta, não do que montou o modelo.
    /// </remarks>
    public static ModelBuilder AplicarFiltroDeClinica<TContexto>(this ModelBuilder modelBuilder, TContexto contexto)
        where TContexto : DbContext, IContextoDeClinica
    {
        var tiposDeClinica = modelBuilder.Model.GetEntityTypes()
            .Where(t => typeof(IPertenceAClinica).IsAssignableFrom(t.ClrType))
            .ToList();

        foreach (var tipo in tiposDeClinica)
        {
            // entidade => entidade.ClinicaId == contexto.ClinicaIdAtual
            var entidade = Expression.Parameter(tipo.ClrType, "entidade");
            var condicao = Expression.Equal(
                Expression.Property(entidade, nameof(IPertenceAClinica.ClinicaId)),
                Expression.Property(Expression.Constant(contexto), nameof(IContextoDeClinica.ClinicaIdAtual)));

            modelBuilder.Entity(tipo.ClrType).HasQueryFilter(Nome, Expression.Lambda(condicao, entidade));
        }

        return modelBuilder;
    }
}
