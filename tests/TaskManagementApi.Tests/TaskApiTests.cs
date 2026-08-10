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

        var list = await client.GetFromJsonAsync<JsonElement>("/api/tasks");
        var listedTask = Assert.Single(list.GetProperty("items").EnumerateArray());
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

        var otherList = await other.GetFromJsonAsync<JsonElement>("/api/tasks");
        Assert.Empty(otherList.GetProperty("items").EnumerateArray());
        Assert.Equal(0, otherList.GetProperty("totalCount").GetInt32());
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

    [Fact]
    public async Task GetAll_DefaultResponseHasPaginationShape()
    {
        using var client = CreateClient();
        await AuthenticateAsync(client, $"shape-{Guid.NewGuid():N}@example.com");

        var result = await client.GetFromJsonAsync<JsonElement>("/api/tasks");

        Assert.Equal(JsonValueKind.Array, result.GetProperty("items").ValueKind);
        Assert.Equal(1, result.GetProperty("pageNumber").GetInt32());
        Assert.Equal(10, result.GetProperty("pageSize").GetInt32());
        Assert.Equal(0, result.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, result.GetProperty("totalPages").GetInt32());
    }

    [Theory]
    [InlineData("pageNumber=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("status=999")]
    [InlineData("sortBy=updatedAt")]
    [InlineData("sortDirection=sideways")]
    [InlineData("dueAfter=2026-08-02T00:00:00Z&dueBefore=2026-08-01T00:00:00Z")]
    public async Task GetAll_InvalidQueryReturnsBadRequest(string query)
    {
        using var client = CreateClient();
        await AuthenticateAsync(client, $"invalid-{Guid.NewGuid():N}@example.com");

        var response = await client.GetAsync($"/api/tasks?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_SearchLongerThanMaximumReturnsBadRequest()
    {
        using var client = CreateClient();
        await AuthenticateAsync(client, $"long-search-{Guid.NewGuid():N}@example.com");

        var response = await client.GetAsync($"/api/tasks?search={new string('a', 201)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_PaginatesAcrossPagesAndReturnsEmptyPageBeyondLast()
    {
        using var client = CreateClient();
        await AuthenticateAsync(client, $"pages-{Guid.NewGuid():N}@example.com");
        foreach (var title in new[] { "Alpha", "Bravo", "Charlie", "Delta", "Echo" })
        {
            await CreateTaskAsync(client, title, null, null);
        }

        var firstResponse = await client.GetAsync(
            "/api/tasks?pageNumber=1&pageSize=2&sortBy=title&sortDirection=asc");
        var secondResponse = await client.GetAsync(
            "/api/tasks?pageNumber=2&pageSize=2&sortBy=title&sortDirection=asc");
        var beyondResponse = await client.GetAsync(
            "/api/tasks?pageNumber=4&pageSize=2&sortBy=title&sortDirection=asc");

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, beyondResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<JsonElement>();
        var second = await secondResponse.Content.ReadFromJsonAsync<JsonElement>();
        var beyond = await beyondResponse.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(new[] { "Alpha", "Bravo" }, ReadTitles(first));
        Assert.Equal(new[] { "Charlie", "Delta" }, ReadTitles(second));
        AssertPageMetadata(first, 1, 2, 5, 3);
        AssertPageMetadata(second, 2, 2, 5, 3);
        Assert.Empty(beyond.GetProperty("items").EnumerateArray());
        AssertPageMetadata(beyond, 4, 2, 5, 3);
    }

    [Fact]
    public async Task QueryFeatures_FilterSearchSortPaginateAndExcludeOtherOwnerFromItemsAndCount()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await AuthenticateAsync(owner, $"query-owner-{Guid.NewGuid():N}@example.com");
        await AuthenticateAsync(other, $"query-other-{Guid.NewGuid():N}@example.com");
        await CreateTaskAsync(owner, "Alpha JWT", "searchable", new DateTime(2026, 8, 10, 0, 0, 0, DateTimeKind.Utc));
        await CreateTaskAsync(owner, "Zulu JWT", "searchable", new DateTime(2026, 8, 20, 0, 0, 0, DateTimeKind.Utc));
        await CreateTaskAsync(owner, "Outside date", "searchable", new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));
        await CreateTaskAsync(other, "Other JWT", "searchable", new DateTime(2026, 8, 15, 0, 0, 0, DateTimeKind.Utc));

        var response = await owner.GetFromJsonAsync<JsonElement>(
            "/api/tasks?search=JWT&dueAfter=2026-08-01T00:00:00Z&dueBefore=2026-08-31T23:59:59Z&sortBy=title&sortDirection=desc&pageNumber=1&pageSize=1");

        var item = Assert.Single(response.GetProperty("items").EnumerateArray());
        Assert.Equal("Zulu JWT", item.GetProperty("title").GetString());
        Assert.Equal(2, response.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, response.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task GetAll_StatusAndDescriptionSearchAreApplied()
    {
        using var client = CreateClient();
        await AuthenticateAsync(client, $"filter-{Guid.NewGuid():N}@example.com");
        var id = await CreateTaskAsync(client, "Unmatched title", "description needle", null);
        var update = await client.PutAsJsonAsync($"/api/tasks/{id}", new
        {
            Title = "Unmatched title", Description = "description needle", Status = 2, DueDateUtc = (DateTime?)null
        });
        update.EnsureSuccessStatusCode();

        var result = await client.GetFromJsonAsync<JsonElement>("/api/tasks?status=Completed&search=needle");

        Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal(1, result.GetProperty("totalCount").GetInt32());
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

    private static async Task<Guid> CreateTaskAsync(HttpClient client, string title, string? description, DateTime? dueDateUtc)
    {
        var response = await client.PostAsJsonAsync("/api/tasks", new { Title = title, Description = description, DueDateUtc = dueDateUtc });
        response.EnsureSuccessStatusCode();
        var task = await response.Content.ReadFromJsonAsync<JsonElement>();
        return task.GetProperty("id").GetGuid();
    }

    private static string[] ReadTitles(JsonElement response) => response.GetProperty("items")
        .EnumerateArray()
        .Select(task => task.GetProperty("title").GetString()!)
        .ToArray();

    private static void AssertPageMetadata(
        JsonElement response,
        int pageNumber,
        int pageSize,
        int totalCount,
        int totalPages)
    {
        Assert.Equal(pageNumber, response.GetProperty("pageNumber").GetInt32());
        Assert.Equal(pageSize, response.GetProperty("pageSize").GetInt32());
        Assert.Equal(totalCount, response.GetProperty("totalCount").GetInt32());
        Assert.Equal(totalPages, response.GetProperty("totalPages").GetInt32());
    }
}
