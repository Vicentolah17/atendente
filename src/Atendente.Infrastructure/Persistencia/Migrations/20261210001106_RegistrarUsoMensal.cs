using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class RegistrarUsoMensal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "usos_mensais",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<DateOnly>(type: "date", nullable: false),
                    conversas = table.Column<int>(type: "integer", nullable: false),
                    mensagens_recebidas = table.Column<int>(type: "integer", nullable: false),
                    mensagens_servico = table.Column<int>(type: "integer", nullable: false),
                    mensagens_utilidade = table.Column<int>(type: "integer", nullable: false),
                    mensagens_marketing = table.Column<int>(type: "integer", nullable: false),
                    tokens_entrada = table.Column<long>(type: "bigint", nullable: false),
                    tokens_saida = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_leitura = table.Column<long>(type: "bigint", nullable: false),
                    tokens_cache_escrita = table.Column<long>(type: "bigint", nullable: false),
                    custo_estimado_ia_usd = table.Column<decimal>(type: "numeric(14,6)", precision: 14, scale: 6, nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usos_mensais", x => x.id);
                    table.ForeignKey(
                        name: "fk_usos_mensais_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_usos_mensais_clinica_id_mes",
                table: "usos_mensais",
                columns: new[] { "clinica_id", "mes" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "usos_mensais");
        }
    }
}
