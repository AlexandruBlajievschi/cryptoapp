using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261220120544_AddLearningProgress : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LessonProgress",
            columns: table => new
            {
                UserId = table.Column<string>(type: "text", nullable: false),
                LessonId = table.Column<int>(type: "integer", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LessonProgress", x => new { x.UserId, x.LessonId });
                table.ForeignKey(
                    name: "FK_LessonProgress_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_LessonProgress_Lessons_LessonId",
                    column: x => x.LessonId,
                    principalTable: "Lessons",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "QuizProgress",
            columns: table => new
            {
                UserId = table.Column<string>(type: "text", nullable: false),
                QuizId = table.Column<int>(type: "integer", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_QuizProgress", x => new { x.UserId, x.QuizId });
                table.ForeignKey(
                    name: "FK_QuizProgress_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_QuizProgress_Quizzes_QuizId",
                    column: x => x.QuizId,
                    principalTable: "Quizzes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LessonProgress_LessonId",
            table: "LessonProgress",
            column: "LessonId");

        migrationBuilder.CreateIndex(
            name: "IX_QuizProgress_QuizId",
            table: "QuizProgress",
            column: "QuizId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LessonProgress");

        migrationBuilder.DropTable(
            name: "QuizProgress");
    }
}
