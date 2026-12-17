namespace OurSpace.SocialGraph.Domain;

public sealed class GraphValidationException(string message) : Exception(message);

public sealed class GraphConflictException(string message) : Exception(message);

public sealed class GraphForbiddenException(string message) : Exception(message);

public sealed class GraphNotFoundException(string message) : Exception(message);
