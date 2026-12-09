using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class RegistrarTransicoesDaConversa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "transicoes_conversa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    de = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    para = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    motivo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    detalhe = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ocorreu_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transicoes_conversa", x => x.id);
                    table.ForeignKey(
                        name: "fk_transicoes_conversa_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transicoes_conversa_conversas_conversa_id",
                        column: x => x.conversa_id,
                        principalTable: "conversas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_transicoes_conversa_clinica_id",
                table: "transicoes_conversa",
                column: "clinica_id");

            migrationBuilder.CreateIndex(
                name: "ix_transicoes_conversa_conversa_id_ocorreu_em",
                table: "transicoes_conversa",
                columns: new[] { "conversa_id", "ocorreu_em" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transicoes_conversa");
        }
    }
}
