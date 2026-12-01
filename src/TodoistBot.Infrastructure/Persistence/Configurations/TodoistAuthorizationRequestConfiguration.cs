namespace TodoistBot.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TodoistBot.Domain.Entities;

/// <summary>Конфигурация хранения одноразового запроса авторизации (data-model.md).</summary>
public sealed class TodoistAuthorizationRequestConfiguration : IEntityTypeConfiguration<TodoistAuthorizationRequest>
{
    public void Configure(EntityTypeBuilder<TodoistAuthorizationRequest> builder)
    {
        builder.ToTable("TodoistAuthorizationRequests");

        builder.HasKey(request => request.Id);

        builder.HasIndex(request => request.UserId)
            .IsUnique();

        builder.HasIndex(request => request.StateHash)
            .IsUnique();

        builder.HasIndex(request => request.ExpiresAtUtc);

        builder.HasOne(request => request.User)
            .WithOne()
            .HasForeignKey<TodoistAuthorizationRequest>(request => request.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(request => request.StateHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(request => request.CreatedAtUtc)
            .IsRequired();

        builder.Property(request => request.ExpiresAtUtc)
            .IsRequired();
    }
}