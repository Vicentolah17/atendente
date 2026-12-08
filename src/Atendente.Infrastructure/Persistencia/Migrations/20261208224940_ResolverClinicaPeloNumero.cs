using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class ResolverClinicaPeloNumero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "clinica_id",
                table: "mensagens_entrada",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "clinica_id",
                table: "mensagens",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "clinicas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    nicho = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fuso_horario = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    endereco = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clinicas", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "numeros_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    phone_number_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    waba_id = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    token_criptografado = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_numeros_whatsapp", x => x.id);
                    table.ForeignKey(
                        name: "fk_numeros_whatsapp_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_entrada_clinica_id",
                table: "mensagens_entrada",
                column: "clinica_id");

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_clinica_id",
                table: "mensagens",
                column: "clinica_id");

            migrationBuilder.CreateIndex(
                name: "ix_numeros_whatsapp_clinica_id",
                table: "numeros_whatsapp",
                column: "clinica_id");

            migrationBuilder.CreateIndex(
                name: "ix_numeros_whatsapp_phone_number_id",
                table: "numeros_whatsapp",
                column: "phone_number_id",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_mensagens_clinicas_clinica_id",
                table: "mensagens",
                column: "clinica_id",
                principalTable: "clinicas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_mensagens_entrada_clinicas_clinica_id",
                table: "mensagens_entrada",
                column: "clinica_id",
                principalTable: "clinicas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_mensagens_clinicas_clinica_id",
                table: "mensagens");

            migrationBuilder.DropForeignKey(
                name: "fk_mensagens_entrada_clinicas_clinica_id",
                table: "mensagens_entrada");

            migrationBuilder.DropTable(
                name: "numeros_whatsapp");

            migrationBuilder.DropTable(
                name: "clinicas");

            migrationBuilder.DropIndex(
                name: "ix_mensagens_entrada_clinica_id",
                table: "mensagens_entrada");

            migrationBuilder.DropIndex(
                name: "ix_mensagens_clinica_id",
                table: "mensagens");

            migrationBuilder.DropColumn(
                name: "clinica_id",
                table: "mensagens_entrada");

            migrationBuilder.DropColumn(
                name: "clinica_id",
                table: "mensagens");
        }
    }
}
