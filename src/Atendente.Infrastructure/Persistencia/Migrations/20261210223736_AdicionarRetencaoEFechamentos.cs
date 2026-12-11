using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarRetencaoEFechamentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // As clínicas que já existem ficam com o prazo padrão (Clinica.RetencaoPadraoEmMeses).
            // Com o 0 que o EF Core gera, elas não passariam na check constraint abaixo.
            migrationBuilder.AddColumn<int>(
                name: "retencao_em_meses",
                table: "clinicas",
                type: "integer",
                nullable: false,
                defaultValue: 12);

            migrationBuilder.CreateTable(
                name: "fechamentos_mensais",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<DateOnly>(type: "date", nullable: false),
                    leads_novos = table.Column<int>(type: "integer", nullable: false),
                    leads_qualificados = table.Column<int>(type: "integer", nullable: false),
                    agendamentos_solicitados = table.Column<int>(type: "integer", nullable: false),
                    agendamentos_pendentes = table.Column<int>(type: "integer", nullable: false),
                    agendamentos_confirmados = table.Column<int>(type: "integer", nullable: false),
                    agendamentos_cancelados = table.Column<int>(type: "integer", nullable: false),
                    handoffs = table.Column<int>(type: "integer", nullable: false),
                    handoffs_pelo_agente = table.Column<int>(type: "integer", nullable: false),
                    handoffs_por_falha_no_atendimento = table.Column<int>(type: "integer", nullable: false),
                    handoffs_devolvidos_por_tempo_limite = table.Column<int>(type: "integer", nullable: false),
                    respostas = table.Column<int>(type: "integer", nullable: false),
                    media_de_resposta_em_segundos = table.Column<double>(type: "double precision", nullable: true),
                    fechado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fechamentos_mensais", x => x.id);
                    table.ForeignKey(
                        name: "fk_fechamentos_mensais_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_clinicas_retencao_em_meses",
                table: "clinicas",
                sql: "retencao_em_meses BETWEEN 1 AND 120");

            migrationBuilder.CreateIndex(
                name: "ix_fechamentos_mensais_clinica_id_mes",
                table: "fechamentos_mensais",
                columns: new[] { "clinica_id", "mes" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fechamentos_mensais");

            migrationBuilder.DropCheckConstraint(
                name: "ck_clinicas_retencao_em_meses",
                table: "clinicas");

            migrationBuilder.DropColumn(
                name: "retencao_em_meses",
                table: "clinicas");
        }
    }
}
