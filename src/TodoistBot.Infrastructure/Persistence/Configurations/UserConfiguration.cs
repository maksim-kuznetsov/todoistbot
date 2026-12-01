namespace TodoistBot.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoistBot.Domain.Entities;

/// <summary>Конфигурация хранения сущности <see cref="User"/> (data-model.md).</summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");

        builder.HasKey(user => user.Id);

        builder.Property(user => user.TelegramUserId)
            .IsRequired();

        builder.HasIndex(user => user.TelegramUserId)
            .IsUnique();

        builder.Property(user => user.Username)
            .HasMaxLength(64);

        builder.Property(user => user.FirstName)
            .HasMaxLength(256);

        builder.Property(user => user.CreatedAtUtc)
            .IsRequired();

        builder.Property(user => user.State)
            .HasConversion<string>()
            .HasMaxLength(64)
            .IsRequired();

        // Выбранный проект Todoist: nullable, без FK, не секрет. null = «Входящие». data-model.md User.SelectedProjectId.
        builder.Property(user => user.SelectedProjectId);
    }
}
