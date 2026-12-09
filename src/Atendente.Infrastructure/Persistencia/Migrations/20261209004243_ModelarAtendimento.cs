using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class ModelarAtendimento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "conversa_id",
                table: "mensagens",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tokens_entrada",
                table: "mensagens",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tokens_saida",
                table: "mensagens",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "horarios_funcionamento",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dia_da_semana = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    abertura = table.Column<TimeOnly>(type: "time", nullable: false),
                    fechamento = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_horarios_funcionamento", x => x.id);
                    table.ForeignKey(
                        name: "fk_horarios_funcionamento_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pacientes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    primeiro_contato_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aviso_de_privacidade_aceito_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    etapa_no_funil = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pacientes", x => x.id);
                    table.ForeignKey(
                        name: "fk_pacientes_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "procedimentos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    descricao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    duracao_em_minutos = table.Column<int>(type: "integer", nullable: true),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    preco_tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    preco_valor = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_procedimentos", x => x.id);
                    table.ForeignKey(
                        name: "fk_procedimentos_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conversas",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    clinica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    paciente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    janela_aberta_ate = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    resumo = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    transferida_para_humano_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    iniciada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversas", x => x.id);
                    table.ForeignKey(
                        name: "fk_conversas_clinicas_clinica_id",
                        column: x => x.clinica_id,
                        principalTable: "clinicas",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_conversas_pacientes_paciente_id",
                        column: x => x.paciente_id,
                        principalTable: "pacientes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mensagens_conversa_id_criada_em",
                table: "mensagens",
                columns: new[] { "conversa_id", "criada_em" });

            migrationBuilder.CreateIndex(
                name: "ix_conversas_clinica_id",
                table: "conversas",
                column: "clinica_id");

            migrationBuilder.CreateIndex(
                name: "ix_conversas_paciente_id",
                table: "conversas",
                column: "paciente_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_horarios_funcionamento_clinica_id",
                table: "horarios_funcionamento",
                column: "clinica_id");

            migrationBuilder.CreateIndex(
                name: "ix_pacientes_clinica_id_telefone",
                table: "pacientes",
                columns: new[] { "clinica_id", "telefone" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_procedimentos_clinica_id",
                table: "procedimentos",
                column: "clinica_id");

            migrationBuilder.AddForeignKey(
                name: "fk_mensagens_conversas_conversa_id",
                table: "mensagens",
                column: "conversa_id",
                principalTable: "conversas",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_mensagens_conversas_conversa_id",
                table: "mensagens");

            migrationBuilder.DropTable(
                name: "conversas");

            migrationBuilder.DropTable(
                name: "horarios_funcionamento");

            migrationBuilder.DropTable(
                name: "procedimentos");

            migrationBuilder.DropTable(
                name: "pacientes");

            migrationBuilder.DropIndex(
                name: "ix_mensagens_conversa_id_criada_em",
                table: "mensagens");

            migrationBuilder.DropColumn(
                name: "conversa_id",
                table: "mensagens");

            migrationBuilder.DropColumn(
                name: "tokens_entrada",
                table: "mensagens");

            migrationBuilder.DropColumn(
                name: "tokens_saida",
                table: "mensagens");
        }
    }
}
