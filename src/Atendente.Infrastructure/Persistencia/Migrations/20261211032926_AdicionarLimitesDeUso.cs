using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarLimitesDeUso : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "handoffs_por_limite_de_gasto",
                table: "fechamentos_mensais",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "agente_gasto_diario_maximo_usd",
                table: "clinicas",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "agente_mensagens_por_paciente_por_dia",
                table: "clinicas",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "gastos_diarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dia = table.Column<DateOnly>(type: "date", nullable: false),
                    custo_estimado_ia_usd = table.Column<decimal>(type: "numeric(14,6)", precision: 14, scale: 6, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gastos_diarios", x => x.id);
                    table.ForeignKey(
                        name: "fk_gastos_diarios_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gastos_diarios_clinica_id_dia",
                table: "gastos_diarios",
                columns: new[] { "clinica_id", "dia" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gastos_diarios");

            migrationBuilder.DropColumn(
                name: "handoffs_por_limite_de_gasto",
                table: "fechamentos_mensais");

            migrationBuilder.DropColumn(
                name: "agente_gasto_diario_maximo_usd",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "agente_mensagens_por_paciente_por_dia",
                table: "clinicas");
        }
    }
}
