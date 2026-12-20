namespace ChristmasGifts.Api;

public enum ServiceStatus
{
    Ok,
    Created,
    NoContent,
    ValidationFailed,
    Forbidden,
    ListNotFound,
    GiftNotFound,
    GiftAlreadyTaken,
    GiftRemovedByRequestor,
    TotalTooExpensive,
    GiftPriceTooHigh,
    AgeRestrictionNotMet,
    GiftAlreadyOnList
}

// Status plus optional payload (on success); Detail explains a failure.
public record ServiceResult<T>(ServiceStatus Status, T? Payload = default, string? Detail = null)
{
    public static ServiceResult<T> Success(T payload) => new(ServiceStatus.Ok, payload);
    public static ServiceResult<T> Created(T payload) => new(ServiceStatus.Created, payload);
    public static ServiceResult<T> Fail(ServiceStatus status, string detail) => new(status, default, detail);
}

// For operations that return no payload.
public record ServiceResult(ServiceStatus Status, string? Detail = null)
{
    public static ServiceResult NoContent() => new(ServiceStatus.NoContent);
    public static ServiceResult Fail(ServiceStatus status, string detail) => new(status, detail);
}
