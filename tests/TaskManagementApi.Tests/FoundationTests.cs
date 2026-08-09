using Microsoft.EntityFrameworkCore;
using TaskManagementApi.Data;
using TaskManagementApi.Entities;

namespace TaskManagementApi.Tests;

public sealed class FoundationTests
{
    [Fact]
    public void AppDbContext_ModelContainsCoreEntities()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=TaskManagementApiModelTest;Trusted_Connection=True")
            .Options;

        using var context = new AppDbContext(options);

        Assert.NotNull(context.Model.FindEntityType(typeof(User)));
        Assert.NotNull(context.Model.FindEntityType(typeof(TaskItem)));
        Assert.NotNull(context.Model.FindEntityType(typeof(RefreshToken)));
    }
}
