using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TaskManagementApi.Tests;

public sealed class TaskApiTests(AuthenticationApiFactory factory) : IClassFixture<AuthenticationApiFactory>
{
    private readonly AuthenticationApiFactory _factory = factory;

    [Fact]
    public async Task GetAll_AnonymousCallerReturnsUnauthorized()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedUser_CanCreateListReadUpdateAndDeleteOwnTaskWithoutSensitiveData()
    {
        using var client = CreateClient();
        await AuthenticateAsync(client, $"crud-{Guid.NewGuid():N}@example.com");

        var create = await client.PostAsJsonAsync("/api/tasks", new
        {
            Title = "Original",
            Description = "Safe response",
            DueDateUtc = (DateTime?)null
        });

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var createdDocument = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var created = createdDocument.RootElement;
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal(0, created.GetProperty("status").GetInt32());
        Assert.False(created.TryGetProperty("userId", out _));
        Assert.False(created.TryGetProperty("user", out _));
        Assert.False(created.TryGetProperty("passwordHash", out _));
        Assert.False(created.TryGetProperty("refreshToken", out _));

        var list = await client.GetFromJsonAsync<JsonElement[]>("/api/tasks");
        var listedTask = Assert.Single(list!);
        Assert.Equal(id, listedTask.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/tasks/{id}")).StatusCode);

        var update = await client.PutAsJsonAsync($"/api/tasks/{id}", new
        {
            Title = "Updated",
            Description = "Done",
            Status = 2,
            DueDateUtc = DateTime.UtcNow.AddDays(1)
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        using var updatedDocument = JsonDocument.Parse(await update.Content.ReadAsStringAsync());
        Assert.Equal("Updated", updatedDocument.RootElement.GetProperty("title").GetString());
        Assert.Equal(2, updatedDocument.RootElement.GetProperty("status").GetInt32());
        Assert.True(updatedDocument.RootElement.GetProperty("updatedAtUtc").GetDateTime() <= DateTime.UtcNow);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/tasks/{id}")).StatusCode);
    }

    [Fact]
    public async Task OtherUser_CannotDiscoverModifyOrDeleteTaskAndOwnerRetainsAccess()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await AuthenticateAsync(owner, $"owner-{Guid.NewGuid():N}@example.com");
        await AuthenticateAsync(other, $"other-{Guid.NewGuid():N}@example.com");
        var create = await owner.PostAsJsonAsync("/api/tasks", new
        {
            Title = "Owner only",
            Description = (string?)null,
            DueDateUtc = (DateTime?)null
        });
        create.EnsureSuccessStatusCode();
        var task = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = task.GetProperty("id").GetGuid();

        Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>("/api/tasks"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/tasks/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/tasks/{id}", new
        {
            Title = "Stolen",
            Description = (string?)null,
            Status = 3,
            DueDateUtc = (DateTime?)null
        })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/tasks/{id}")).StatusCode);

        var ownerRead = await owner.GetAsync($"/api/tasks/{id}");
        Assert.Equal(HttpStatusCode.OK, ownerRead.StatusCode);
        using var ownerDocument = JsonDocument.Parse(await ownerRead.Content.ReadAsStringAsync());
        Assert.Equal("Owner only", ownerDocument.RootElement.GetProperty("title").GetString());
    }

    private HttpClient CreateClient() => _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });

    private static async Task AuthenticateAsync(HttpClient client, string email)
    {
        var register = await client.PostAsJsonAsync("/api/auth/register", new
        {
            FirstName = "Task",
            LastName = "Owner",
            Email = email,
            Password = "StrongPassword123!",
            ConfirmPassword = "StrongPassword123!"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = email,
            Password = "StrongPassword123!"
        });
        login.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            document.RootElement.GetProperty("accessToken").GetString());
    }
}
