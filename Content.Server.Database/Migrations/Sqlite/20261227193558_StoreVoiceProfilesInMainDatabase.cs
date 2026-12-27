using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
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
                    voice_id = table.Column<string>(type: "TEXT", nullable: false),
                    owner = table.Column<Guid>(type: "TEXT", nullable: false),
                    name = table.Column<string>(type: "TEXT", nullable: false),
                    base_speaker = table.Column<string>(type: "TEXT", nullable: false),
                    sex = table.Column<string>(type: "TEXT", nullable: false),
                    pitch_semitones = table.Column<double>(type: "REAL", nullable: false),
                    tempo = table.Column<double>(type: "REAL", nullable: false),
                    warmth_db = table.Column<double>(type: "REAL", nullable: false),
                    brightness_db = table.Column<double>(type: "REAL", nullable: false),
                    resonance_db = table.Column<double>(type: "REAL", nullable: false),
                    is_draft = table.Column<bool>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    expires_at = table.Column<DateTime>(type: "TEXT", nullable: true)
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
