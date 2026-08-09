using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using Yarp.ReverseProxy.Configuration;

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
            ValidAudience = "gateway-api",
            NameClaimType = "preferred_username",
            RoleClaimType = "roles"
        };
        options.MapInboundClaims = false;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("orders.create", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireAssertion(context =>
            context.User.HasRealmRole("orders.create"));
    });
});

builder.Services.AddReverseProxy().LoadFromMemory(
    new[]
    {
        new RouteConfig
        {
            RouteId = "orders",
            ClusterId = "orders",
            Match = new RouteMatch { Path = "/orders/{**catch-all}" },
            AuthorizationPolicy = "orders.create"
        }
    },
    new[]
    {
        new ClusterConfig
        {
            ClusterId = "orders",
            Destinations = new Dictionary<string, DestinationConfig>
            {
                ["order"] = new DestinationConfig
                {
                    Address = $"{builder.Configuration["Services:Order"]}/"
                }
            }
        }
    });

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "up", service = "gateway" }));
app.MapReverseProxy();
app.Run();

static class KeycloakClaimsPrincipalExtensions
{
    public static bool HasRealmRole(this ClaimsPrincipal principal, string requiredRole)
    {
        var realmAccess = principal.FindFirst("realm_access")?.Value;
        if (string.IsNullOrWhiteSpace(realmAccess))
            return false;

        using var document = System.Text.Json.JsonDocument.Parse(realmAccess);
        if (!document.RootElement.TryGetProperty("roles", out var roles) ||
            roles.ValueKind != System.Text.Json.JsonValueKind.Array)
            return false;

        return roles.EnumerateArray().Any(role =>
            string.Equals(role.GetString(), requiredRole, StringComparison.Ordinal));
    }
}
