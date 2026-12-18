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
            or PublicationValidationRejectedException or PublicationModerationRejectedException
            or ModerationForbiddenException or ModerationStateException or StaleModerationLeaseException
            or StaleAvatarLeaseException or EligibilityAuthorityUnavailableException))
        {
            return false;
        }

        var (status, title) = exception switch
        {
            ProfileValidationException => (StatusCodes.Status400BadRequest, "Invalid profile"),
            ProfileAlreadyExistsException => (StatusCodes.Status409Conflict, "Profile already exists"),
            RevisionRejectedException => (StatusCodes.Status422UnprocessableEntity, "Revision rejected"),
            InvalidCursorException => (StatusCodes.Status400BadRequest, "Invalid cursor"),
            StaleLeaseException or StaleAvatarLeaseException => (StatusCodes.Status409Conflict, "Lease not held"),
            ConcurrentUpdateException => (StatusCodes.Status409Conflict, "Concurrent update"),
            InvalidWorkerResultException => (StatusCodes.Status400BadRequest, "Malformed worker result"),
            ArtifactRejectedException => (StatusCodes.Status422UnprocessableEntity, "Artifact rejected"),
            GenerationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Generation rejected"),
            GenerationLimitException => (StatusCodes.Status429TooManyRequests, "Generation limit reached"),
            ContentVersionMismatchException => (StatusCodes.Status412PreconditionFailed, "Content version mismatch"),
            PublicationVersionMismatchException => (StatusCodes.Status412PreconditionFailed, "Publication version mismatch"),
            PublicationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Publication rejected"),
            PublicationValidationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Publication validation failed"),
            PublicationModerationRejectedException => (StatusCodes.Status422UnprocessableEntity, "Publication rejected by moderation"),
            ModerationForbiddenException => (StatusCodes.Status403Forbidden, "Moderator access required"),
            ModerationStateException => (StatusCodes.Status409Conflict, "Moderation state changed"),
            StaleModerationLeaseException => (StatusCodes.Status409Conflict, "Moderation lease not held"),
            EligibilityAuthorityUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Account eligibility unavailable"),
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
        if (exception is PublicationModerationRejectedException moderation)
        {
            details.Extensions["code"] = "PUBLICATION_MODERATION_REJECTED";
            details.Extensions["reason"] = moderation.Reason;
        }
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = details });
    }
}
