using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SumHistory.Data.Migrations;

/// <inheritdoc />
public partial class _20261215124815_AddSource : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Source",
            table: "SumResults",
            type: "text",
            nullable: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Source",
            table: "SumResults");
    }
}
