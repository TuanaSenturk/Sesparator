using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sesparator.Web.Migrations
{
    /// <inheritdoc />
    public partial class SesliLimitAyari : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SistemAyarlari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GunlukSesliLimit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SistemAyarlari", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "SistemAyarlari",
                columns: new[] { "Id", "GunlukSesliLimit" },
                values: new object[] { 1, 10000m });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SistemAyarlari");
        }
    }
}
