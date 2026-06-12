using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace FPTEventHub.Repository.Migrations
{
    /// <inheritdoc />
    public partial class UpdateFaceVectorTo128 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Vector>(
                name: "face_vector",
                table: "face_profiles",
                type: "vector(128)",
                nullable: false,
                oldClrType: typeof(Vector),
                oldType: "vector(512)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Vector>(
                name: "face_vector",
                table: "face_profiles",
                type: "vector(512)",
                nullable: false,
                oldClrType: typeof(Vector),
                oldType: "vector(128)");
        }
    }
}
