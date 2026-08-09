using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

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
            ValidAudience = "order-api",
            NameClaimType = "preferred_username"
        };

        options.MapInboundClaims = false;
    });

builder.Services.AddAuthorization();
builder.Services.AddHttpClient();

var app = builder.Build();
var audits = new List<object>();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () =>
    Results.Ok(new { status = "up", service = "order-api" }));

app.MapGet("/audit", () => Results.Ok(audits))
   .RequireAuthorization();

app.MapPost("/orders", async (
    CreateOrderRequest request,
    HttpContext context,
    IHttpClientFactory factory,
    IConfiguration configuration) =>
{
    var user = context.User;
    var tenantId = user.FindFirst("tenant_id")?.Value ?? string.Empty;
    var roles = user.GetRealmRoles();

    var policyInput = new
    {
        subject = new
        {
            type = "user",
            id = user.Identity?.Name ?? user.FindFirst("sub")?.Value,
            tenant_id = tenantId,
            roles
        },
        caller = new
        {
            service = "gateway-api"
        },
        action = "order:create",
        resource = new
        {
            tenant_id = request.TenantId,
            amount = request.Amount,
            currency = request.Currency
        }
    };

    bool allowed;

    try
    {
        allowed = await EvaluateOpaAsync(
            factory.CreateClient(),
            configuration["Opa:Url"]!,
            "zt/order/allow",
            policyInput);
    }
    catch (HttpRequestException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    if (!allowed)
    {
        audits.Add(new
        {
            decision = "deny",
            tenant = tenantId,
            action = "order:create",
            reason = "opa"
        });

        return Results.Forbid();
    }

    string serviceToken;

    try
    {
        serviceToken = await GetServiceTokenAsync(
            factory.CreateClient(),
            configuration);
    }
    catch (HttpRequestException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    using var inventoryRequest = new HttpRequestMessage(
        HttpMethod.Post,
        $"{configuration["Services:Inventory"]}/reservations")
    {
        Content = JsonContent.Create(new
        {
            tenantId = request.TenantId,
            sku = request.Sku,
            quantity = request.Quantity
        })
    };

    inventoryRequest.Headers.Authorization =
        new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            serviceToken);

    using var inventoryResponse = await factory
        .CreateClient()
        .SendAsync(inventoryRequest);

    if (!inventoryResponse.IsSuccessStatusCode)
    {
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    }

    using var paymentRequest = new HttpRequestMessage(
        HttpMethod.Post,
        $"{configuration["Services:Payment"]}/payments/authorize")
    {
        Content = JsonContent.Create(new
        {
            tenantId = request.TenantId,
            amount = request.Amount,
            currency = request.Currency
        })
    };

    paymentRequest.Headers.Authorization =
        new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            serviceToken);

    using var paymentResponse = await factory
        .CreateClient()
        .SendAsync(paymentRequest);

    if (!paymentResponse.IsSuccessStatusCode)
    {
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    }

    var orderId = Guid.NewGuid().ToString("N");

    audits.Add(new
    {
        decision = "allow",
        tenant = tenantId,
        action = "order:create",
        orderId,
        policy = "zt/order/allow"
    });

    return Results.Created(
        $"/orders/{orderId}",
        new
        {
            id = orderId,
            status = "AUTHORIZED",
            tenant = request.TenantId
        });
})
.RequireAuthorization();

app.Run();

static async Task<bool> EvaluateOpaAsync(
    HttpClient client,
    string opaUrl,
    string path,
    object input)
{
    using var response = await client.PostAsJsonAsync(
        $"{opaUrl}/v1/data/{path}",
        new { input });

    response.EnsureSuccessStatusCode();

    var decision = await response.Content.ReadFromJsonAsync<OpaDecision>();

    return decision?.result == true;
}

static async Task<string> GetServiceTokenAsync(
    HttpClient client,
    IConfiguration configuration)
{
    var form = new Dictionary<string, string>
    {
        ["grant_type"] = "client_credentials",
        ["client_id"] = configuration["Keycloak:ClientId"]!,
        ["client_secret"] = configuration["Keycloak:ClientSecret"]!
    };

    using var response = await client.PostAsync(
        configuration["Keycloak:TokenUrl"],
        new FormUrlEncodedContent(form));

    response.EnsureSuccessStatusCode();

    using var document = JsonDocument.Parse(
        await response.Content.ReadAsStringAsync());

    return document.RootElement
               .GetProperty("access_token")
               .GetString()
           ?? throw new InvalidOperationException(
               "Keycloak did not return access_token.");
}

static class KeycloakClaimsPrincipalExtensions
{
    public static string[] GetRealmRoles(this ClaimsPrincipal principal)
    {
        var realmAccess = principal.FindFirst("realm_access")?.Value;

        if (string.IsNullOrWhiteSpace(realmAccess))
        {
            return Array.Empty<string>();
        }

        using var document = JsonDocument.Parse(realmAccess);

        if (!document.RootElement.TryGetProperty("roles", out var roles) ||
            roles.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return roles
            .EnumerateArray()
            .Select(role => role.GetString())
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Cast<string>()
            .ToArray();
    }
}

sealed record OpaDecision(bool result);

sealed record CreateOrderRequest(
    string TenantId,
    string Sku,
    int Quantity,
    decimal Amount,
    string Currency);