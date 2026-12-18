namespace ChristmasGifts.Api;

public abstract class BusinessRuleException(string message, int statusCode, string title) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}

public class GiftListNotFoundException(Guid id)
    : BusinessRuleException($"Gift list '{id}' was not found.", StatusCodes.Status404NotFound, "Gift list not found");

public class GiftNotFoundException(Guid id)
    : BusinessRuleException($"Gift '{id}' was not found.", StatusCodes.Status404NotFound, "Gift not found");

public class InvalidOwnerTokenException()
    : BusinessRuleException("Owner token is missing or invalid.", StatusCodes.Status403Forbidden, "Forbidden");

public class GiftAlreadyTakenException(Guid id)
    : BusinessRuleException($"Gift '{id}' has already been taken.", StatusCodes.Status409Conflict, "Gift already taken");

public class GiftRemovedByRequestorException(Guid id)
    : BusinessRuleException($"Gift '{id}' was removed by the list owner.", StatusCodes.Status409Conflict, "Gift removed by requestor");

public class TotalTooExpensiveException(decimal max, decimal newTotal)
    : BusinessRuleException($"Total of {newTotal:0.00} would exceed the maximum of {max:0.00} per buyer.", StatusCodes.Status422UnprocessableEntity, "Total too expensive");

public class ValidationRuleException(string message)
    : BusinessRuleException(message, StatusCodes.Status400BadRequest, "Invalid request");
