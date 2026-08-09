using TaskManagementApi.Data;

namespace TaskManagementApi.Tests;

public sealed class FoundationTests
{
    [Fact]
    public void AppDbContext_IsAvailableToTheTestProject()
    {
        Assert.NotNull(typeof(AppDbContext));
    }
}
