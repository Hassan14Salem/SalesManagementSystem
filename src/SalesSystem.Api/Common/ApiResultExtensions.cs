using Microsoft.AspNetCore.Mvc;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Api.Common;

public static class ApiResultExtensions
{
    public static IActionResult ToActionResult(this Result result, HttpContext httpContext)
    {
        if (result.IsSuccess)
            return new NoContentResult();

        return ToErrorResult(result.Error!, httpContext);
    }

    public static IActionResult ToActionResult<T>(this Result<T> result, HttpContext httpContext, int successStatusCode = StatusCodes.Status200OK)
    {
        if (result.IsSuccess)
        {
            return successStatusCode == StatusCodes.Status201Created
                ? new ObjectResult(result.Value) { StatusCode = StatusCodes.Status201Created }
                : new OkObjectResult(result.Value);
        }

        return ToErrorResult(result.Error!, httpContext);
    }

    public static IActionResult ToFileActionResult(this Result<ExportFileResponse> result, HttpContext httpContext)
    {
        if (result.IsSuccess && result.Value is not null)
        {
            return new FileContentResult(result.Value.Content, result.Value.ContentType)
            {
                FileDownloadName = result.Value.FileName
            };
        }

        return ToErrorResult(result.Error!, httpContext);
    }

    private static ObjectResult ToErrorResult(ApiError error, HttpContext httpContext)
    {
        var lang = ResolveRequestLanguage(httpContext);
        var localizedMessage = LocalizedErrorCatalog.Resolve(
            error.Code,
            lang,
            error.Message,
            httpContext.TraceIdentifier);

        var enriched = error with
        {
            Message = localizedMessage,
            CorrelationId = httpContext.TraceIdentifier
        };
        var statusCode = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };

        return new ObjectResult(enriched) { StatusCode = statusCode };
    }

    public static string ResolveRequestLanguage(HttpContext httpContext)
    {
        if (httpContext.Request.Query.TryGetValue("lang", out var qLang) && !string.IsNullOrWhiteSpace(qLang))
            return LocalizedErrorCatalog.NormalizeLanguage(qLang.ToString());

        var header = httpContext.Request.Headers.AcceptLanguage.ToString();
        return LocalizedErrorCatalog.NormalizeLanguage(header);
    }
}
