using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MyApp.Api.OpenApi;

public class AuthorizeOperationTransformer : IOpenApiOperationTransformer
{
    public async Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;

        if (metadata.OfType<IAllowAnonymous>().Any())
            return;

        var authorizeData = metadata.OfType<IAuthorizeData>().ToList();
        if (authorizeData.Count == 0)
            return;

        await AddProblemBodyAsync(operation, context, "401", "Not logged in, or the token is missing, invalid or expired.",
            cancellationToken);
        await AddProblemBodyAsync(operation, context, "403", "Logged in, but without the required role.", cancellationToken);

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(ApiInfoTransformer.BearerScheme, context.Document)] = []
        });

        var roles = authorizeData
            .Where(a => !string.IsNullOrWhiteSpace(a.Roles))
            .SelectMany(a => a.Roles!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Distinct()
            .ToList();

        var access = roles.Count == 0
            ? "**Requires login** (any role)."
            : $"**Requires role:** {string.Join(" or ", roles)}.";

        operation.Description = string.IsNullOrWhiteSpace(operation.Description)
            ? access
            : $"{access}\n\n{operation.Description}";
    }

    private static async Task AddProblemBodyAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context,
        string statusCode, string fallbackDescription, CancellationToken cancellationToken)
    {
        if (operation.Responses is null
            || !operation.Responses.TryGetValue(statusCode, out var existing)
            || existing is not OpenApiResponse response)
            return;

        var schema = await context.GetOrCreateSchemaAsync(typeof(ProblemDetails), null, cancellationToken);
        response.Content ??= new Dictionary<string, OpenApiMediaType>();
        response.Content["application/problem+json"] = new OpenApiMediaType { Schema = schema };

        if (string.IsNullOrWhiteSpace(response.Description) || response.Description is "Unauthorized" or "Forbidden")
            response.Description = fallbackDescription;
    }
}
