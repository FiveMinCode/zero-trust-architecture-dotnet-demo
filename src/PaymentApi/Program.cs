using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Net.Http.Json;

var builder = WebApplication.CreateBuilder(args);
var audience = "payment-api";
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = builder.Configuration["Auth:Authority"];
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = builder.Configuration["Auth:ValidIssuer"],
            ValidateAudience = true,
            ValidAudience = audience,
            NameClaimType = "preferred_username",
            RoleClaimType = "roles"
        };
        options.MapInboundClaims = false;
    });
builder.Services.AddAuthorization();
builder.Services.AddHttpClient();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "up", service = "payment-api" }));

app.MapPost("/payments/authorize", async (
    PaymentRequest request,
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration) =>
{
    var principal = context.User;
    var clientId = GetClientId(principal);
    var tenantId = GetTenant(principal);
    var roles = GetRoles(principal);

    if (clientId != "order-api" || !roles.Contains("payments.authorize"))
        return Results.Forbid();

    var input = new
    {
        subject = new
        {
            client_id = clientId,
            tenant_id = tenantId,
            roles
        },
        action = "payment:authorize",
        resource = new { tenant_id = request.TenantId, amount = request.Amount }
    };

    try
    {
        var allowed = await EvaluateOpaAsync(
            httpClientFactory.CreateClient(),
            configuration["Opa:Url"]!,
            "zt/payment/allow",
            input);

        if (!allowed)
            return Results.Forbid();
    }
    catch (HttpRequestException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    return Results.Ok(new { status = "AUTHORIZED", tenant = request.TenantId });
}).RequireAuthorization();

app.Run();

static string GetTenant(ClaimsPrincipal user) =>
    user.FindFirst("tenant_id")?.Value ?? string.Empty;

static string GetClientId(ClaimsPrincipal user) =>
    user.FindFirst("azp")?.Value ??
    user.FindFirst("clientId")?.Value ??
    string.Empty;

static string[] GetRoles(ClaimsPrincipal user) =>
    user.FindAll("roles").Select(claim => claim.Value).ToArray();

static async Task<bool> EvaluateOpaAsync(
    HttpClient client,
    string opaUrl,
    string policyPath,
    object input)
{
    using var response = await client.PostAsJsonAsync(
        $"{opaUrl}/v1/data/{policyPath}",
        new { input });

    response.EnsureSuccessStatusCode();
    var decision = await response.Content.ReadFromJsonAsync<OpaDecision>();
    return decision?.result == true;
}

sealed record OpaDecision(bool result);
sealed record PaymentRequest(string TenantId, decimal Amount, string Currency);
