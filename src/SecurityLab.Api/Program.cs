using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using SecurityLab.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // A real OIDC issuer is required for authenticated requests.
        options.Authority = builder.Configuration["Authentication:Authority"]
            ?? throw new InvalidOperationException("Configure Authentication:Authority.");
        options.Audience = builder.Configuration["Authentication:Audience"]
            ?? throw new InvalidOperationException("Configure Authentication:Audience.");
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("api", limiter =>
    {
        limiter.PermitLimit = 30;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
        limiter.AutoReplenishment = true;
    });
});
builder.Services.AddSingleton(new DocumentStore(
    builder.Configuration.GetConnectionString("Documents")
        ?? throw new InvalidOperationException("Configure the Documents connection string.")));

var app = builder.Build();
app.Services.GetRequiredService<DocumentStore>().Initialize();

app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

var api = app.MapGroup("/api").RequireAuthorization().RequireRateLimiting("api");
api.MapGet("/documents/{id:guid}", (Guid id, ClaimsPrincipal principal, DocumentStore store) =>
{
    var scope = DocumentScope.FromClaims(principal);
    if (scope is null)
        return Results.Forbid();

    var document = store.FindVisible(id, scope.TenantId, scope.Subject);
    // Return the same 404 for missing and unauthorized records to limit enumeration.
    return document is null ? Results.NotFound() : Results.Ok(document);
});

api.MapGet("/documents", (string? q, ClaimsPrincipal principal, DocumentStore store) =>
{
    var scope = DocumentScope.FromClaims(principal);
    if (scope is null)
        return Results.Forbid();

    if (string.IsNullOrWhiteSpace(q) || q.Length > 80)
        return Results.BadRequest(new { error = "q must contain 1 to 80 characters." });

    return Results.Ok(store.SearchVisible(scope.TenantId, scope.Subject, q));
});

app.Run();

public partial class Program { }
