using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Atendente.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class EncerrarConversasInativas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "resolvido_por",
                table: "handoffs",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_conversas_janela_aberta_ate_abertas",
                table: "conversas",
                column: "janela_aberta_ate",
                filter: "estado <> 'Encerrada'");

            migrationBuilder.CreateIndex(
                name: "ix_conversas_transferida_para_humano_em_aguardando",
                table: "conversas",
                column: "transferida_para_humano_em",
                filter: "estado = 'AguardandoHumano'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_conversas_janela_aberta_ate_abertas",
                table: "conversas");

            migrationBuilder.DropIndex(
                name: "ix_conversas_transferida_para_humano_em_aguardando",
                table: "conversas");

            migrationBuilder.DropColumn(
                name: "resolvido_por",
                table: "handoffs");
        }
    }
}
