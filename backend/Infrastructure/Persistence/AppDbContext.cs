using backend.Features.Auth.Entities;
using backend.Features.Billing.Entities;
using backend.Features.Learning.Entities;
using backend.Features.Portfolio.Entities;
using backend.Features.Watchlists.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace backend.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<AppUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<CheckoutAttempt> CheckoutAttempts => Set<CheckoutAttempt>();
    public DbSet<BillingSubscription> BillingSubscriptions => Set<BillingSubscription>();
    public DbSet<ProcessedStripeEvent> ProcessedStripeEvents => Set<ProcessedStripeEvent>();
    public DbSet<VirtualPortfolio> VirtualPortfolios => Set<VirtualPortfolio>();
    public DbSet<VirtualTransaction> VirtualTransactions => Set<VirtualTransaction>();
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

        modelBuilder.Entity<CheckoutAttempt>(entity =>
        {
            entity.HasKey(a => a.UserId);
            entity.HasOne<AppUser>().WithOne().HasForeignKey<CheckoutAttempt>(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Property(a => a.SessionId).HasMaxLength(255);
        });

        modelBuilder.Entity<BillingSubscription>(entity =>
        {
            entity.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(s => s.StripeSubscriptionId).IsUnique();
            entity.Property(s => s.StripeSubscriptionId).HasMaxLength(255);
            entity.Property(s => s.StripeCustomerId).HasMaxLength(255);
            entity.Property(s => s.StripePriceId).HasMaxLength(255);
            entity.Property(s => s.Status).HasMaxLength(64);
        });

        modelBuilder.Entity<ProcessedStripeEvent>(entity =>
        {
            entity.HasKey(e => e.EventId);
            entity.Property(e => e.EventId).HasMaxLength(255);
            entity.Property(e => e.EventType).HasMaxLength(255);
        });

        modelBuilder.Entity<VirtualPortfolio>(entity =>
        {
            entity.HasOne<AppUser>().WithOne()
                .HasForeignKey<VirtualPortfolio>(portfolio => portfolio.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Property(portfolio => portfolio.QuoteCurrency).HasMaxLength(3);
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_VirtualPortfolios_USD", "\"QuoteCurrency\" = 'USD'"));
            entity.HasMany(portfolio => portfolio.Transactions).WithOne()
                .HasForeignKey(trade => trade.PortfolioId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<VirtualTransaction>(entity =>
        {
            entity.Property(trade => trade.Side).HasConversion<string>().HasMaxLength(4);
            entity.Property(trade => trade.Quantity).HasPrecision(28, 16);
            entity.Property(trade => trade.UnitPriceUsd).HasPrecision(28, 16);
            entity.Property(trade => trade.OccurredAtUtc).HasColumnType("timestamp with time zone");
            entity.HasIndex(trade => new { trade.PortfolioId, trade.OccurredAtUtc, trade.Id });
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_VirtualTransactions_Side", "\"Side\" IN ('BUY', 'SELL')");
                table.HasCheckConstraint("CK_VirtualTransactions_Coin", "\"CmcCoinId\" > 0");
                table.HasCheckConstraint("CK_VirtualTransactions_Quantity", "\"Quantity\" > 0");
                table.HasCheckConstraint("CK_VirtualTransactions_Price", "\"UnitPriceUsd\" > 0");
            });
        });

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
