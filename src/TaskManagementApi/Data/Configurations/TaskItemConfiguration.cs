using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskManagementApi.Entities;

namespace TaskManagementApi.Data.Configurations;

public sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.HasKey(task => task.Id);
        builder.Property(task => task.Title).HasMaxLength(200).IsRequired();
        builder.Property(task => task.Description).HasMaxLength(2_000);
        builder.Property(task => task.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(task => task.DueDateUtc).HasPrecision(0);
        builder.Property(task => task.CreatedAtUtc).HasPrecision(0).IsRequired();
        builder.Property(task => task.UpdatedAtUtc).HasPrecision(0);

        builder.HasIndex(task => new { task.UserId, task.Status });
        builder.HasIndex(task => new { task.UserId, task.DueDateUtc });
        builder.HasOne(task => task.User)
            .WithMany(user => user.Tasks)
            .HasForeignKey(task => task.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
