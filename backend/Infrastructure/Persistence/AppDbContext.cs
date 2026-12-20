using backend.Features.Auth.Entities;
using backend.Features.Learning.Entities;
using backend.Features.Watchlists.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace backend.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<AppUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Watchlist> Watchlists => Set<Watchlist>();
    public DbSet<WatchlistItem> WatchlistItems => Set<WatchlistItem>();
    public DbSet<UserLessonProgress> LessonProgress => Set<UserLessonProgress>();
    public DbSet<UserQuizProgress> QuizProgress => Set<UserQuizProgress>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<GlossaryTerm> GlossaryTerms => Set<GlossaryTerm>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<QuizQuestion> QuizQuestions => Set<QuizQuestion>();
    public DbSet<QuizAnswerOption> QuizAnswerOptions => Set<QuizAnswerOption>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppUser>()
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique();

        modelBuilder.Entity<Watchlist>(entity =>
        {
            entity.Property(list => list.Name).HasMaxLength(100);
            entity.HasOne<AppUser>().WithMany(user => user.Watchlists)
                .HasForeignKey(list => list.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(list => list.UserId).IsUnique().HasFilter("\"IsDefault\"");
            entity.HasMany(list => list.Items).WithOne()
                .HasForeignKey(item => item.WatchlistId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WatchlistItem>(entity =>
        {
            entity.HasIndex(item => new { item.WatchlistId, item.CmcCoinId }).IsUnique();
        });

        modelBuilder.Entity<UserLessonProgress>(entity =>
        {
            entity.HasKey(p => new { p.UserId, p.LessonId });
            entity.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId);
            entity.HasOne<Lesson>().WithMany().HasForeignKey(p => p.LessonId);
        });

        modelBuilder.Entity<UserQuizProgress>(entity =>
        {
            entity.HasKey(p => new { p.UserId, p.QuizId });
            entity.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId);
            entity.HasOne<Quiz>().WithMany().HasForeignKey(p => p.QuizId);
        });

        modelBuilder.Entity<Lesson>(entity =>
        {
            entity.Property(lesson => lesson.Slug).HasMaxLength(160);
            entity.HasIndex(lesson => lesson.Slug).IsUnique();
            entity.Property(lesson => lesson.Title).HasMaxLength(200);
        });

        modelBuilder.Entity<GlossaryTerm>(entity =>
        {
            entity.Property(term => term.Term).HasMaxLength(120);
            entity.HasIndex(term => term.Term).IsUnique();
        });

        modelBuilder.Entity<Quiz>(entity =>
        {
            entity.Property(quiz => quiz.Slug).HasMaxLength(160);
            entity.HasIndex(quiz => quiz.Slug).IsUnique();
            entity.Property(quiz => quiz.Title).HasMaxLength(200);
            entity.HasMany(quiz => quiz.Questions).WithOne()
                .HasForeignKey(question => question.QuizId);
        });

        modelBuilder.Entity<QuizQuestion>(entity =>
        {
            entity.HasIndex(question => new { question.QuizId, question.SortOrder }).IsUnique();
            entity.HasMany(question => question.Options).WithOne()
                .HasForeignKey(option => option.QuizQuestionId);
        });

        modelBuilder.Entity<QuizAnswerOption>(entity =>
        {
            entity.HasIndex(option => new { option.QuizQuestionId, option.SortOrder }).IsUnique();
        });
    }
}
