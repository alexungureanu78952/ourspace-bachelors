using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Domain;

namespace OurSpace.SocialGraph.Api;

public sealed class GraphExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (GraphValidationException or GraphConflictException or GraphForbiddenException
            or GraphNotFoundException or GraphTargetUnavailableException or GraphEligibilityUnavailableException
            or UnauthorizedAccessException))
        {
            return false;
        }

        var (status, title) = exception switch
        {
            GraphValidationException => (StatusCodes.Status400BadRequest, "Invalid relationship request"),
            GraphConflictException => (StatusCodes.Status409Conflict, "Relationship conflict"),
            GraphForbiddenException => (StatusCodes.Status403Forbidden, "Interaction not allowed"),
            GraphNotFoundException or GraphTargetUnavailableException => (StatusCodes.Status404NotFound, "Account or relationship not found"),
            GraphEligibilityUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Account eligibility unavailable"),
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
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = details });
    }
}
