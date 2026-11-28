using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bookia.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class Phase9AuditActorIndex : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_AuditLogs_ActorUserId_OccurredAtUtc",
            table: "AuditLogs",
            columns: new[] { "ActorUserId", "OccurredAtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AuditLogs_ActorUserId_OccurredAtUtc",
            table: "AuditLogs");
    }
}
