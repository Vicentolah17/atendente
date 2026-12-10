using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class RegistrarSolicitacoesDeAgendamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "agente_agenda",
                table: "clinicas",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "solicitacoes_agendamento",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    paciente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    procedimento = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    data_preferida = table.Column<DateOnly>(type: "date", nullable: true),
                    periodo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_solicitacoes_agendamento", x => x.id);
                    table.ForeignKey(
                        name: "fk_solicitacoes_agendamento_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_solicitacoes_agendamento_conversas_conversa_id",
                        column: x => x.conversa_id,
                        principalTable: "conversas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_solicitacoes_agendamento_pacientes_paciente_id",
                        column: x => x.paciente_id,
                        principalTable: "pacientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_solicitacoes_agendamento_clinica_id_status_criada_em",
                table: "solicitacoes_agendamento",
                columns: new[] { "clinica_id", "status", "criada_em" });

            migrationBuilder.CreateIndex(
                name: "ix_solicitacoes_agendamento_conversa_id",
                table: "solicitacoes_agendamento",
                column: "conversa_id");

            migrationBuilder.CreateIndex(
                name: "ix_solicitacoes_agendamento_paciente_id_status",
                table: "solicitacoes_agendamento",
                columns: new[] { "paciente_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "solicitacoes_agendamento");

            migrationBuilder.DropColumn(
                name: "agente_agenda",
                table: "clinicas");
        }
    }
}
