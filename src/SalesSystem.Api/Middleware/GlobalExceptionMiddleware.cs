using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Api.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;

namespace SalesSystem.Api.Middleware;

public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(ex, "Concurrency conflict detected. CorrelationId: {CorrelationId}", context.TraceIdentifier);
            var lang = ApiResultExtensions.ResolveRequestLanguage(context);
            await WriteErrorAsync(context, StatusCodes.Status409Conflict, new ApiError(
                "Concurrency.Conflict",
                LocalizedErrorCatalog.Resolve("Concurrency.Conflict", lang, null, context.TraceIdentifier),
                ErrorType.Conflict,
                context.TraceIdentifier));
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Database constraint violation. CorrelationId: {CorrelationId}", context.TraceIdentifier);
            var lang = ApiResultExtensions.ResolveRequestLanguage(context);
            await WriteErrorAsync(context, StatusCodes.Status409Conflict, new ApiError(
                "Database.ConstraintViolation",
                LocalizedErrorCatalog.Resolve("Database.ConstraintViolation", lang, null, context.TraceIdentifier),
                ErrorType.Conflict,
                context.TraceIdentifier));
        }
        catch (DomainException ex)
        {
            logger.LogWarning(ex, "Domain rule violation. CorrelationId: {CorrelationId}", context.TraceIdentifier);
            var lang = ApiResultExtensions.ResolveRequestLanguage(context);
            await WriteErrorAsync(context, StatusCodes.Status422UnprocessableEntity, new ApiError(
                "Domain.RuleViolation",
                LocalizedErrorCatalog.Resolve("Domain.RuleViolation", lang, ex.Message, context.TraceIdentifier),
                ErrorType.BusinessRule,
                context.TraceIdentifier));
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            context.Response.StatusCode = 499;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception. CorrelationId: {CorrelationId}", context.TraceIdentifier);
            var lang = ApiResultExtensions.ResolveRequestLanguage(context);
            await WriteErrorAsync(context, StatusCodes.Status500InternalServerError, new ApiError(
                "Server.UnexpectedError",
                LocalizedErrorCatalog.Resolve("Server.UnexpectedError", lang, null, context.TraceIdentifier),
                ErrorType.Unexpected,
                context.TraceIdentifier));
        }
    }

    private static Task WriteErrorAsync(HttpContext context, int statusCode, ApiError error)
    {
        if (context.Response.HasStarted)
            return Task.CompletedTask;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(JsonSerializer.Serialize(error, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    }
}
