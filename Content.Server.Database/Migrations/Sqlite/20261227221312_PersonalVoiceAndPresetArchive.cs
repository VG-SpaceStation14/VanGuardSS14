using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class PersonalVoiceAndPresetArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                table: "voice_profile",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "voicebase",
                table: "profile",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "voicebrightness",
                table: "profile",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<DateTime>(
                name: "voicecreated",
                table: "profile",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "voicename",
                table: "profile",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "voicepitch",
                table: "profile",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "voiceresonance",
                table: "profile",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<string>(
                name: "voicesex",
                table: "profile",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "voicetempo",
                table: "profile",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "voicewarmth",
                table: "profile",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.CreateIndex(
                name: "IX_profile_ttsprofile",
                table: "profile",
                column: "ttsprofile");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_profile_ttsprofile",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "is_archived",
                table: "voice_profile");

            migrationBuilder.DropColumn(
                name: "voicebase",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicebrightness",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicecreated",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicename",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicepitch",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voiceresonance",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicesex",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicetempo",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voicewarmth",
                table: "profile");
        }
    }
}
