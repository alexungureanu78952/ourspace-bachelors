using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Api;

public sealed class ContentExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (PostValidationException or InvalidCursorException or PostNotFoundException
            or PostConflictException or PostIdempotencyConflictException or PostPreconditionFailedException
            or ContentDependencyUnavailableException or UnauthorizedAccessException or MediaValidationException
            or MediaNotFoundException or MediaConflictException or InvalidMediaWorkerResultException
            or StaleMediaLeaseException))
        {
            return false;
        }

        var (status, title) = exception switch
        {
            PostValidationException or InvalidCursorException => (StatusCodes.Status400BadRequest, "Invalid post request"),
            PostNotFoundException => (StatusCodes.Status404NotFound, "Post not found"),
            PostConflictException => (StatusCodes.Status409Conflict, "Post conflict"),
            PostIdempotencyConflictException => (StatusCodes.Status409Conflict, "Idempotency key reused"),
            PostPreconditionFailedException => (StatusCodes.Status412PreconditionFailed, "Post version mismatch"),
            MediaValidationException => (StatusCodes.Status400BadRequest, "Invalid media"),
            MediaNotFoundException => (StatusCodes.Status404NotFound, "Media not found"),
            MediaConflictException => (StatusCodes.Status409Conflict, "Media conflict"),
            InvalidMediaWorkerResultException => (StatusCodes.Status400BadRequest, "Malformed media worker result"),
            StaleMediaLeaseException => (StatusCodes.Status409Conflict, "Media lease not held"),
            ContentDependencyUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Dependency unavailable"),
            _ => (StatusCodes.Status401Unauthorized, "Authentication required"),
        };
        httpContext.Response.StatusCode = status;
        var details = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = exception.Message,
            Extensions = { ["correlationId"] = httpContext.TraceIdentifier },
        };
        if (exception is PostIdempotencyConflictException) details.Extensions["code"] = "IDEMPOTENCY_KEY_REUSED";
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = details });
    }
}
