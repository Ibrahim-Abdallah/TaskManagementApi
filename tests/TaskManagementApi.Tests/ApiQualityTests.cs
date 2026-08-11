using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TaskManagementApi.Common.Pagination;
using TaskManagementApi.Data;
using TaskManagementApi.DTOs.Tasks;
using TaskManagementApi.Interfaces;

namespace TaskManagementApi.Tests;

public sealed class ApiQualityTests
{
    [Fact]
    public async Task UnexpectedServiceFailure_InProduction_ReturnsSafeProblemDetails()
    {
        await using var factory = new ApiQualityFactory("Production");
        using var client = factory.CreateHttpsClient();
        await RegisterAndAuthenticateAsync(client);

        var response = await client.GetAsync($"/api/tasks/{ThrowingTaskService.ThrowingId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(500, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("An unexpected error occurred.", document.RootElement.GetProperty("title").GetString());
        Assert.True(!document.RootElement.TryGetProperty("detail", out var detail) || detail.ValueKind == JsonValueKind.Null);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("traceId").GetString()));
        Assert.DoesNotContain(ThrowingTaskService.DistinctiveMessage, body);
        Assert.DoesNotContain(nameof(InvalidOperationException), body);
        Assert.DoesNotContain("stack", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ApiQualityTests.cs", body);
        Assert.DoesNotContain("sql", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("database", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("connection string", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"D:\", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/src/", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TaskManagementApi.Tests", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingTask_ReturnsSafeProblemDetailsAndPreservesOwnershipHiding()
    {
        await using var factory = new ApiQualityFactory("Production");
        using var client = factory.CreateHttpsClient();
        await RegisterAndAuthenticateAsync(client);

        var response = await client.GetAsync($"/api/tasks/{Guid.NewGuid()}");
        var problem = await ReadProblemAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.False(problem.TryGetProperty("detail", out _));
    }

    [Fact]
    public async Task AnonymousAndNonAdminRequests_ReturnProblemDetailsWithoutBreakingBearerChallenge()
    {
        await using var factory = new ApiQualityFactory("Production");
        using var client = factory.CreateHttpsClient();

        var unauthorized = await client.GetAsync("/api/tasks");
        var unauthorizedProblem = await ReadProblemAsync(unauthorized);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Contains(unauthorized.Headers.WwwAuthenticate, value => value.Scheme == "Bearer");
        Assert.Equal(401, unauthorizedProblem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(unauthorizedProblem.GetProperty("traceId").GetString()));

        await RegisterAndAuthenticateAsync(client);
        var forbidden = await client.GetAsync("/api/admin/users");
        var forbiddenProblem = await ReadProblemAsync(forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(403, forbiddenProblem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(forbiddenProblem.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task OtherUsersTaskAndMissingTask_ReturnEquivalentPublicProblemDetails()
    {
        await using var factory = new ApiQualityFactory("Production", useThrowingTaskService: false);
        using var owner = factory.CreateHttpsClient();
        using var other = factory.CreateHttpsClient();
        await RegisterAndAuthenticateAsync(owner);
        await RegisterAndAuthenticateAsync(other);

        var create = await owner.PostAsJsonAsync("/api/tasks", new
        {
            Title = "Owner only",
            Description = (string?)null,
            DueDateUtc = (DateTime?)null
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        var taskId = created.GetProperty("id").GetGuid();

        var otherUsersTaskResponse = await other.GetAsync($"/api/tasks/{taskId}");
        var missingTaskResponse = await other.GetAsync($"/api/tasks/{Guid.NewGuid()}");
        var otherUsersTaskProblem = await ReadProblemAsync(otherUsersTaskResponse);
        var missingTaskProblem = await ReadProblemAsync(missingTaskResponse);

        Assert.Equal(HttpStatusCode.NotFound, otherUsersTaskResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingTaskResponse.StatusCode);
        Assert.Equal(404, otherUsersTaskProblem.GetProperty("status").GetInt32());
        Assert.Equal(404, missingTaskProblem.GetProperty("status").GetInt32());
        Assert.Equal(
            otherUsersTaskProblem.GetProperty("title").GetString(),
            missingTaskProblem.GetProperty("title").GetString());
        Assert.Equal(ReadOptionalString(otherUsersTaskProblem, "type"), ReadOptionalString(missingTaskProblem, "type"));
        Assert.True(!otherUsersTaskProblem.TryGetProperty("detail", out var otherDetail) || otherDetail.ValueKind == JsonValueKind.Null);
        Assert.True(!missingTaskProblem.TryGetProperty("detail", out var missingDetail) || missingDetail.ValueKind == JsonValueKind.Null);
        Assert.False(string.IsNullOrWhiteSpace(otherUsersTaskProblem.GetProperty("traceId").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(missingTaskProblem.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task ValidationAndConflict_ReturnConsistentSafeProblemDetails()
    {
        await using var factory = new ApiQualityFactory("Production");
        using var client = factory.CreateHttpsClient();

        var email = $"quality-{Guid.NewGuid():N}@example.com";
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(client, email)).StatusCode);
        var duplicate = await RegisterAsync(client, email);
        var conflictProblem = await ReadProblemAsync(duplicate);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(409, conflictProblem.GetProperty("status").GetInt32());

        var validation = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = "not-an-email",
            Password = ""
        });
        var validationProblem = await ReadProblemAsync(validation);
        Assert.Equal(HttpStatusCode.BadRequest, validation.StatusCode);
        Assert.Equal(400, validationProblem.GetProperty("status").GetInt32());
        Assert.True(validationProblem.GetProperty("errors").TryGetProperty("Email", out _));
        Assert.True(validationProblem.GetProperty("errors").TryGetProperty("Password", out _));
        Assert.DoesNotContain("not-an-email", await validation.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApi_DescribesRepresentativeOperationsAndErrorResponses()
    {
        await using var factory = new ApiQualityFactory("Development");
        using var client = factory.CreateHttpsClient();

        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var taskGet = document.GetProperty("paths").GetProperty("/api/tasks/{id}").GetProperty("get");
        Assert.Equal("Get a task", taskGet.GetProperty("summary").GetString());
        Assert.True(taskGet.GetProperty("responses").TryGetProperty("401", out _));
        Assert.True(taskGet.GetProperty("responses").TryGetProperty("404", out _));
        Assert.True(taskGet.GetProperty("responses").TryGetProperty("500", out _));
        Assert.Contains(taskGet.GetProperty("security").EnumerateArray(), requirement =>
            requirement.TryGetProperty("Bearer", out _));

        var register = document.GetProperty("paths").GetProperty("/api/auth/register").GetProperty("post");
        Assert.Equal("Register a user", register.GetProperty("summary").GetString());
        Assert.True(register.GetProperty("responses").TryGetProperty("400", out _));
        Assert.True(register.GetProperty("responses").TryGetProperty("409", out _));
        Assert.True(register.GetProperty("responses").TryGetProperty("500", out _));

        var admin = document.GetProperty("paths").GetProperty("/api/admin/users").GetProperty("get");
        Assert.Equal("List users", admin.GetProperty("summary").GetString());
        Assert.True(admin.GetProperty("responses").TryGetProperty("400", out _));
        Assert.True(admin.GetProperty("responses").TryGetProperty("401", out _));
        Assert.True(admin.GetProperty("responses").TryGetProperty("403", out _));
        Assert.True(admin.GetProperty("responses").TryGetProperty("500", out _));
        Assert.Contains(admin.GetProperty("security").EnumerateArray(), requirement =>
            requirement.TryGetProperty("Bearer", out _));
    }

    private static string? ReadOptionalString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.ValueKind != JsonValueKind.Null
            ? property.GetString()
            : null;

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task RegisterAndAuthenticateAsync(HttpClient client)
    {
        var email = $"quality-{Guid.NewGuid():N}@example.com";
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(client, email)).StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            Email = email,
            Password = "StrongPassword123!"
        });
        login.EnsureSuccessStatusCode();
        var response = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            response.GetProperty("accessToken").GetString());
    }

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email) =>
        client.PostAsJsonAsync("/api/auth/register", new
        {
            FirstName = "API",
            LastName = "Quality",
            Email = email,
            Password = "StrongPassword123!",
            ConfirmPassword = "StrongPassword123!"
        });
}

internal sealed class ApiQualityFactory(string environment, bool useThrowingTaskService = true) : WebApplicationFactory<Program>
{
    private const string SigningKey = "ApiQualityTestsSigningKey-AtLeast-32-Bytes-Long!";
    private readonly string _databaseName = $"ApiQualityTests-{Guid.NewGuid()}";

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("Jwt:Issuer", "TaskManagementApi.ApiQualityTests");
        builder.UseSetting("Jwt:Audience", "TaskManagementApi.ApiQualityTests.Client");
        builder.UseSetting("Jwt:Key", SigningKey);
        builder.UseSetting("Jwt:AccessTokenExpirationMinutes", "15");
        builder.UseSetting("Jwt:RefreshTokenExpirationDays", "7");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            var provider = new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<IDatabaseProvider>();
            services.AddDbContext<AppDbContext>(options => options
                .UseInMemoryDatabase(_databaseName)
                .UseInternalServiceProvider(provider));
            if (useThrowingTaskService)
            {
                services.RemoveAll<ITaskService>();
                services.AddScoped<ITaskService, ThrowingTaskService>();
            }
        });
    }
}

internal sealed class ThrowingTaskService : ITaskService
{
    public static readonly Guid ThrowingId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    public const string DistinctiveMessage = "DISTINCTIVE_TEST_EXCEPTION_MUST_NOT_LEAK";

    public Task<PagedResponse<TaskResponse>> GetAllAsync(TaskQueryParameters query, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PagedResponse<TaskResponse>([], query.PageNumber, query.PageSize, 0, 0));

    public Task<TaskResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        id == ThrowingId
            ? Task.FromException<TaskResponse?>(new InvalidOperationException(DistinctiveMessage))
            : Task.FromResult<TaskResponse?>(null);

    public Task<TaskResponse> CreateAsync(CreateTaskRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<TaskResponse?> UpdateAsync(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
