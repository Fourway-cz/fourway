using Fourway.Core.Features.Common;
using Microsoft.AspNetCore.Antiforgery;

namespace Fourway.Core.Infrastructure.Authentication;

public sealed class AntiforgeryValidationMiddleware(
    RequestDelegate next,
    ILogger<AntiforgeryValidationMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var isApiRequest = context.Request.Path.StartsWithSegments("/v1");
        var isSafeMethod = HttpMethods.IsGet(context.Request.Method)
            || HttpMethods.IsHead(context.Request.Method)
            || HttpMethods.IsOptions(context.Request.Method);

        if (!isApiRequest || isSafeMethod)
        {
            await next(context);
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            logger.LogWarning(
                "Rejected API request with an invalid antiforgery token. Method: {Method}, Path: {Path}",
                context.Request.Method,
                context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new ErrorResponse("Neplatný bezpečnostní token."));
            return;
        }

        await next(context);
    }
}
