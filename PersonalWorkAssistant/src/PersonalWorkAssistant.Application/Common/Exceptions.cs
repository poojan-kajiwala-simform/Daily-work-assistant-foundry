namespace PersonalWorkAssistant.Application.Common;

public class NotFoundException(string entity, object key)
    : Exception($"{entity} with id '{key}' was not found.");

/// <summary>Raised when a request is well-formed but violates a business rule.</summary>
public class BusinessRuleException(string message) : Exception(message);

/// <summary>Raised when an AI-dependent action cannot run (runtime down, model missing, etc.).</summary>
public class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
