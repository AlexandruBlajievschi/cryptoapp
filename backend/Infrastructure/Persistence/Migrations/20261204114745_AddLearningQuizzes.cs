using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace backend.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261204114745_AddLearningQuizzes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Quizzes",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Slug = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Quizzes", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "QuizQuestions",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                QuizId = table.Column<int>(type: "integer", nullable: false),
                Text = table.Column<string>(type: "text", nullable: false),
                Explanation = table.Column<string>(type: "text", nullable: false),
                SortOrder = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_QuizQuestions", x => x.Id);
                table.ForeignKey(
                    name: "FK_QuizQuestions_Quizzes_QuizId",
                    column: x => x.QuizId,
                    principalTable: "Quizzes",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "QuizAnswerOptions",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                QuizQuestionId = table.Column<int>(type: "integer", nullable: false),
                Text = table.Column<string>(type: "text", nullable: false),
                SortOrder = table.Column<int>(type: "integer", nullable: false),
                IsCorrect = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_QuizAnswerOptions", x => x.Id);
                table.ForeignKey(
                    name: "FK_QuizAnswerOptions_QuizQuestions_QuizQuestionId",
                    column: x => x.QuizQuestionId,
                    principalTable: "QuizQuestions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_QuizAnswerOptions_QuizQuestionId_SortOrder",
            table: "QuizAnswerOptions",
            columns: new[] { "QuizQuestionId", "SortOrder" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_QuizQuestions_QuizId_SortOrder",
            table: "QuizQuestions",
            columns: new[] { "QuizId", "SortOrder" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Quizzes_Slug",
            table: "Quizzes",
            column: "Slug",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "QuizAnswerOptions");

        migrationBuilder.DropTable(
            name: "QuizQuestions");

        migrationBuilder.DropTable(
            name: "Quizzes");
    }
}
