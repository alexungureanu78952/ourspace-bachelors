using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Api;

public sealed class ProfileExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (ProfileValidationException or UnauthorizedAccessException or ProfileAlreadyExistsException
            or RevisionRejectedException or InvalidCursorException or StaleLeaseException or InvalidWorkerResultException
            or ArtifactRejectedException or ConcurrentUpdateException or GenerationRejectedException or GenerationLimitException
            or ContentVersionMismatchException or PublicationVersionMismatchException or PublicationRejectedException
            or PublicationValidationRejectedException))
        {
            return false;
        }

        var (status, title) = exception switch
        {
            ProfileValidationException => (StatusCodes.Status400BadRequest, "Invalid profile"),
            ProfileAlreadyExistsException => (StatusCodes.Status409Conflict, "Profile already exists"),
            RevisionRejectedException => (StatusCodes.Status422UnprocessableEntity, "Revision rejected"),
            InvalidCursorException => (StatusCodes.Status400BadRequest, "Invalid cursor"),
            StaleLeaseException => (StatusCodes.Status409Conflict, "Lease not held"),
            ConcurrentUpdateException => (StatusCodes.Status409Conflict, "Concurrent update"),
            InvalidWorkerResultException => (StatusCodes.Status400BadRequest, "Malformed worker result"),
            ArtifactRejectedException => (StatusCodes.Status422UnprocessableEntity, "Artifact rejected"),
            GenerationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Generation rejected"),
            GenerationLimitException => (StatusCodes.Status429TooManyRequests, "Generation limit reached"),
            ContentVersionMismatchException => (StatusCodes.Status412PreconditionFailed, "Content version mismatch"),
            PublicationVersionMismatchException => (StatusCodes.Status412PreconditionFailed, "Publication version mismatch"),
            PublicationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Publication rejected"),
            PublicationValidationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Publication validation failed"),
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
        if (exception is RevisionRejectedException rejected) details.Extensions["code"] = rejected.Code;
        if (exception is GenerationRejectedException generation) details.Extensions["code"] = generation.Code;
        if (exception is PublicationValidationRejectedException publication)
        {
            details.Extensions["code"] = publication.Code;
            details.Extensions["validation"] = publication.Report;
        }
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = details });
    }
}
