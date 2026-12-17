using LinkTracker.Bot.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Data
{
    public class LinkTrackerDbContext : DbContext
    {
        public LinkTrackerDbContext(DbContextOptions<LinkTrackerDbContext> options) : base(options)
        {
        }

        public DbSet<Chat> Chats { get; set; }
        public DbSet<LinkEntity> Links { get; set; }
        public DbSet<LinkChat> LinkChats { get; set; }
        public DbSet<Tag> Tags { get; set; }
        public DbSet<LinkTag> LinkTags { get; set; }
        public DbSet<OutboxEvent> OutboxEvents { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Конфигурация чата
            modelBuilder.Entity<Chat>()
                .HasKey(c => c.Id);
            modelBuilder.Entity<Chat>()
                .Property(c => c.Id)
                .ValueGeneratedNever();

            // Конфигурация ссылки
            modelBuilder.Entity<LinkEntity>()
                .HasKey(l => l.Id);
            modelBuilder.Entity<LinkEntity>()
                .HasIndex(l => l.Url);

            // Конфигурация связи ссылка-чат
            modelBuilder.Entity<LinkChat>()
                .HasKey(lc => lc.Id);
            modelBuilder.Entity<LinkChat>()
                .HasOne<LinkEntity>()
                .WithMany()
                .HasForeignKey(lc => lc.LinkId)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<LinkChat>()
                .HasOne<Chat>()
                .WithMany()
                .HasForeignKey(lc => lc.ChatId)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<LinkChat>()
                .HasIndex(lc => lc.ChatId);
            modelBuilder.Entity<LinkChat>()
                .HasIndex(lc => lc.LinkId);
            modelBuilder.Entity<LinkChat>()
                .HasIndex(lc => new { lc.LinkId, lc.ChatId })
                .IsUnique();

            // Конфигурация тега
            modelBuilder.Entity<Tag>()
                .HasKey(t => t.Id);
            modelBuilder.Entity<Tag>()
                .HasIndex(t => t.Name)
                .IsUnique();

            // Конфигурация связи ссылка-тег
            modelBuilder.Entity<LinkTag>()
                .HasKey(lt => lt.Id);
            modelBuilder.Entity<LinkTag>()
                .HasOne<LinkEntity>()
                .WithMany()
                .HasForeignKey(lt => lt.LinkId)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<LinkTag>()
                .HasOne<Tag>()
                .WithMany()
                .HasForeignKey(lt => lt.TagId)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<LinkTag>()
                .HasIndex(lt => lt.LinkId);
            modelBuilder.Entity<LinkTag>()
                .HasIndex(lt => lt.TagId);
            // Добавляем уникальный индекс для предотвращения дублей
            modelBuilder.Entity<LinkTag>()
                .HasIndex(lt => new { lt.LinkId, lt.TagId })
                .IsUnique();

            // Конфигурация Outbox события
            modelBuilder.Entity<OutboxEvent>()
                .HasKey(e => e.Id);
            modelBuilder.Entity<OutboxEvent>()
                .Property(e => e.Id)
                .ValueGeneratedOnAdd();
            modelBuilder.Entity<OutboxEvent>()
                .HasIndex(e => e.Status);
            modelBuilder.Entity<OutboxEvent>()
                .HasIndex(e => e.ChatId);
            modelBuilder.Entity<OutboxEvent>()
                .HasIndex(e => new { e.Status, e.NextRetryAt })
                .HasDatabaseName("IX_OutboxEvents_Status_NextRetryAt");
            modelBuilder.Entity<OutboxEvent>()
                .HasIndex(e => e.CreatedAt);
            modelBuilder.Entity<OutboxEvent>()
                .Property(e => e.EventType)
                .HasMaxLength(100);
            modelBuilder.Entity<OutboxEvent>()
                .Property(e => e.Payload)
                .HasColumnType("jsonb");
            modelBuilder.Entity<OutboxEvent>()
                .Property(e => e.ErrorMessage)
                .HasMaxLength(1000);
        }
    }
}
