using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class CriarFilaDeEntrada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mensagens_entrada",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wamid = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    payload_bruto = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tentativas = table.Column<int>(type: "integer", nullable: false),
                    proximo_processamento_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mensagens_entrada", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_entrada_status_proximo_processamento_em",
                table: "mensagens_entrada",
                columns: new[] { "status", "proximo_processamento_em" });

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_entrada_wamid",
                table: "mensagens_entrada",
                column: "wamid",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mensagens_entrada");
        }
    }
}
