using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SecurityLab.Api;

namespace SecurityLab.Tests;

public sealed class ApiSecurityTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"security-api-{Guid.NewGuid():N}.db");
    private readonly Guid aliceDocumentId = Guid.NewGuid();
    private readonly WebApplicationFactory<Program> factory;
    private readonly HttpClient client;

    public ApiSecurityTests()
    {
        var store = new DocumentStore($"Data Source={path}");
        store.Initialize();
        store.Insert(new StoredDocument(aliceDocumentId, "tenant-a", "alice", "Annual access review"));
        store.Insert(new StoredDocument(Guid.NewGuid(), "tenant-a", "bob", "Confidential vendor review"));
        store.Insert(new StoredDocument(Guid.NewGuid(), "tenant-b", "alice", "Other tenant review"));

        factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DocumentStore>();
                services.AddSingleton(store);
                // The test scheme is only registered in this test assembly, never in the API.
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                    options.DefaultForbidScheme = "Test";
                }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
            }));
        client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
    }

    [Fact]
    public async Task AnonymousUserReceives401()
    {
        using var result = await Send($"/api/documents/{aliceDocumentId}");
        Assert.Equal(HttpStatusCode.Unauthorized, result.StatusCode);
    }

    [Fact]
    public async Task OwnerCanRetrieveDocument()
    {
        using var result = await Send($"/api/documents/{aliceDocumentId}", "alice", "tenant-a");
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Contains("Annual access review", await result.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AnotherUserReceives404ForTheSameId()
    {
        using var result = await Send($"/api/documents/{aliceDocumentId}", "bob", "tenant-a");
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task CrossTenantRequestReceives404()
    {
        using var result = await Send($"/api/documents/{aliceDocumentId}", "alice", "tenant-b");
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task MissingTenantClaimIsForbidden()
    {
        using var result = await Send($"/api/documents/{aliceDocumentId}", "alice");
        Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
    }

    [Fact]
    public async Task InvalidSearchIsRejected()
    {
        using var result = await Send("/api/documents?q=", "alice", "tenant-a");
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task InjectionLikeSearchDoesNotExposeForeignDocuments()
    {
        var payload = Uri.EscapeDataString("' OR 1=1 --");
        using var result = await Send($"/api/documents?q={payload}", "alice", "tenant-a");
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Equal("[]", await result.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SearchReturnsOnlyOwnersDocuments()
    {
        using var result = await Send("/api/documents?q=review", "alice", "tenant-a");
        var json = await result.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Contains("Annual access review", json);
        Assert.DoesNotContain("Confidential vendor review", json);
        Assert.DoesNotContain("Other tenant review", json);
    }

    private async Task<HttpResponseMessage> Send(string pathAndQuery, string? subject = null, string? tenant = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, pathAndQuery);
        if (subject is not null)
            request.Headers.Add("X-Test-Subject", subject);
        if (tenant is not null)
            request.Headers.Add("X-Test-Tenant", tenant);
        return await client.SendAsync(request);
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
        if (File.Exists(path))
            File.Delete(path);
    }
}

internal sealed class TestAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var subject = Request.Headers["X-Test-Subject"].ToString();
        if (string.IsNullOrWhiteSpace(subject))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim> { new("sub", subject) };
        var tenant = Request.Headers["X-Test-Tenant"].ToString();
        if (!string.IsNullOrWhiteSpace(tenant))
            claims.Add(new Claim("tenant_id", tenant));

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
