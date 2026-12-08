using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class CriarTabelaDeMensagens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mensagens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    direcao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    conteudo = table.Column<string>(type: "text", nullable: false),
                    wamid = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    status_entrega = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    erro_entrega = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mensagens", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_wamid",
                table: "mensagens",
                column: "wamid",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mensagens");
        }
    }
}
