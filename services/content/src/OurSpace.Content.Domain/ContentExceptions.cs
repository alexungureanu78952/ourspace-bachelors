namespace OurSpace.Content.Domain;

public sealed class PostValidationException(string message) : Exception(message);

public sealed class PostNotFoundException(string message) : Exception(message);

public sealed class PostConflictException(string message) : Exception(message);

public sealed class PostPreconditionFailedException(string message) : Exception(message);

public sealed class PostIdempotencyConflictException(string message) : Exception(message);

public sealed class InvalidCursorException(string message) : Exception(message);

public sealed class ContentDependencyUnavailableException(string message, Exception? inner = null)
    : Exception(message, inner);

public sealed class MediaValidationException(string message) : Exception(message);

public sealed class MediaNotFoundException(string message) : Exception(message);

public sealed class MediaConflictException(string message) : Exception(message);

public sealed class InvalidMediaWorkerResultException(string message) : Exception(message);

public sealed class StaleMediaLeaseException() : Exception("The media lease is no longer held.");
