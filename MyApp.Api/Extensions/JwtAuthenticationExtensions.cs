using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using MyApp.BLL.Options;
using MyApp.BLL.Security;
using MyApp.BLL.Services;

namespace MyApp.Api.Extensions;

public static class JwtAuthenticationExtensions
{
    private const string SessionEndedMessage = "The session has ended.";

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                  ?? throw new InvalidOperationException("The 'Jwt' configuration section is missing.");

        if (Encoding.UTF8.GetByteCount(jwt.SecretKey) < 32)
            throw new InvalidOperationException("Jwt:SecretKey must be at least 32 bytes long.");

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecretKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = AppClaimTypes.Name,
                    RoleClaimType = AppClaimTypes.Role
                };
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var userId = context.Principal?.FindFirst(AppClaimTypes.UserId)?.Value;
                        var stamp = context.Principal?.FindFirst(AppClaimTypes.SecurityStamp)?.Value;
                        var authService = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();

                        if (userId is null || stamp is null
                            || !await authService.IsSessionValidAsync(userId, stamp, context.HttpContext.RequestAborted))
                        {
                            context.Fail(SessionEndedMessage);
                        }
                    },
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.Headers.WWWAuthenticate = "Bearer";

                        var hasToken = context.Request.Headers.Authorization.ToString()
                            .StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

                        var detail = context.AuthenticateFailure switch
                        {
                            _ when !hasToken =>
                                "No access token was sent. Log in with POST /api/auth/login and send the token in the " +
                                "header 'Authorization: Bearer {token}'.",
                            SecurityTokenExpiredException =>
                                "Your access token has expired. Log in again to get a new one.",
                            { Message: SessionEndedMessage } =>
                                "Your session has ended because the account was blocked or its roles changed. Log in again.",
                            _ => "The access token is invalid. Log in again to get a new one."
                        };

                        await WriteProblemAsync(context.HttpContext, StatusCodes.Status401Unauthorized,
                            "You need to log in to do this.", detail);
                    },
                    OnForbidden = async context =>
                    {
                        var required = context.HttpContext.GetEndpoint()?.Metadata
                            .GetOrderedMetadata<IAuthorizeData>()
                            .Where(a => !string.IsNullOrWhiteSpace(a.Roles))
                            .SelectMany(a => a.Roles!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                            .Distinct()
                            .ToList() ?? [];

                        var mine = context.HttpContext.User.FindAll(AppClaimTypes.Role).Select(c => c.Value).ToList();

                        var detail = required.Count == 0
                            ? "Your account is not allowed to do this."
                            : $"This action requires the role: {string.Join(" or ", required)}. " +
                              $"Your roles: {(mine.Count == 0 ? "none" : string.Join(", ", mine))}.";

                        await WriteProblemAsync(context.HttpContext, StatusCodes.Status403Forbidden,
                            "You don't have permission to do this.", detail);
                    }
                };
            });

        services.AddAuthorization();

        return services;
    }

    private static async Task WriteProblemAsync(HttpContext httpContext, int status, string title, string detail)
    {
        httpContext.Response.StatusCode = status;

        var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail }
        });
    }
}
