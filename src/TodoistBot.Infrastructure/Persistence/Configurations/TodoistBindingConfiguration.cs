namespace TodoistBot.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoistBot.Domain.Entities;

/// <summary>Конфигурация хранения привязки Todoist (data-model.md).</summary>
public sealed class TodoistBindingConfiguration : IEntityTypeConfiguration<TodoistBinding>
{
    public void Configure(EntityTypeBuilder<TodoistBinding> builder)
    {
        builder.ToTable("TodoistBindings");

        builder.HasKey(binding => binding.Id);

        builder.HasIndex(binding => binding.UserId)
            .IsUnique();

        builder.HasOne(binding => binding.User)
            .WithOne()
            .HasForeignKey<TodoistBinding>(binding => binding.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(binding => binding.TodoistUserId)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(binding => binding.DisplayName)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(binding => binding.AccessTokenProtected)
            .IsRequired()
            .HasMaxLength(4096);

        builder.Property(binding => binding.RefreshTokenProtected)
            .IsRequired()
            .HasMaxLength(4096);

        builder.Property(binding => binding.AccessTokenExpiresAtUtc)
            .IsRequired();

        builder.Property(binding => binding.GrantedScopes)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(binding => binding.LinkedAtUtc)
            .IsRequired();

        builder.Property(binding => binding.LastValidatedAtUtc)
            .IsRequired();

        builder.Property(binding => binding.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(binding => binding.UnlinkRequestTokenHash)
            .HasMaxLength(64);

        builder.Property(binding => binding.UnlinkRequestExpiresAtUtc);

        builder.Property(binding => binding.Version)
            .IsConcurrencyToken();
    }
}