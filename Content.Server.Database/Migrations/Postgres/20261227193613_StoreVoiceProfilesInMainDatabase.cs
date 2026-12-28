using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class StoreVoiceProfilesInMainDatabase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "voice_profile",
                columns: table => new
                {
                    voice_id = table.Column<string>(type: "text", nullable: false),
                    owner = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    base_speaker = table.Column<string>(type: "text", nullable: false),
                    sex = table.Column<string>(type: "text", nullable: false),
                    pitch_semitones = table.Column<double>(type: "double precision", nullable: false),
                    tempo = table.Column<double>(type: "double precision", nullable: false),
                    warmth_db = table.Column<double>(type: "double precision", nullable: false),
                    brightness_db = table.Column<double>(type: "double precision", nullable: false),
                    resonance_db = table.Column<double>(type: "double precision", nullable: false),
                    is_draft = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_voice_profile", x => x.voice_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_voice_profile_expires_at",
                table: "voice_profile",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "IX_voice_profile_owner",
                table: "voice_profile",
                column: "owner");

            migrationBuilder.CreateIndex(
                name: "IX_voice_profile_owner_is_draft",
                table: "voice_profile",
                columns: new[] { "owner", "is_draft" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "voice_profile");
        }
    }
}
