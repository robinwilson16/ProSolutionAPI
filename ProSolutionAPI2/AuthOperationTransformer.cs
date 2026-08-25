namespace ProSolutionAPI2
{
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.OpenApi;
    using Microsoft.OpenApi;

    public class AuthOperationTransformer : IOpenApiOperationTransformer
    {
        public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
        {
            // Get metadata associated with the endpoint
            var metadata = context.Description.ActionDescriptor.EndpointMetadata;

            // Check if [AllowAnonymous] is present on this route
            bool isAnonymous = metadata.Any(m => m is AllowAnonymousAttribute);

            if (!isAnonymous)
            {
                // Build the reference pointing back to our "Bearer" global scheme definition
                var requirements = new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = new List<string>()
                };

                // Enforce token authentication only on protected endpoints
                operation.Security = new List<OpenApiSecurityRequirement> { requirements };
            }
            else
            {
                // Leave public routes unauthenticated (removes the lock symbol in Scalar)
                operation.Security = new List<OpenApiSecurityRequirement>();
            }

            return Task.CompletedTask;
        }
    }
}
