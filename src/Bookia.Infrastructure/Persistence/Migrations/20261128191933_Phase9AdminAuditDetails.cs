using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookia.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class Phase9AdminAuditDetails : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ActorUserId",
            table: "AuditLogs",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "AfterJson",
            table: "AuditLogs",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "BeforeJson",
            table: "AuditLogs",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "IpAddress",
            table: "AuditLogs",
            type: "nvarchar(45)",
            maxLength: 45,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ActorUserId",
            table: "AuditLogs");

        migrationBuilder.DropColumn(
            name: "AfterJson",
            table: "AuditLogs");

        migrationBuilder.DropColumn(
            name: "BeforeJson",
            table: "AuditLogs");

        migrationBuilder.DropColumn(
            name: "IpAddress",
            table: "AuditLogs");
    }
}
