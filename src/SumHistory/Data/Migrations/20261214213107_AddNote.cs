using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SumHistory.Data.Migrations;

/// <inheritdoc />
public partial class _20261214213107_AddNote : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Note",
            table: "SumResults",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Note",
            table: "SumResults");
    }
}
