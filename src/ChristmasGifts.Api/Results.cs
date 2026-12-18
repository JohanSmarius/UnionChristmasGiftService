namespace ChristmasGifts.Api;

// Business rule outcomes
public record ListNotFound(Guid ListId);
public record GiftNotFound(Guid GiftId);
public record InvalidOwnerToken;
public record GiftAlreadyTaken(Guid GiftId);
public record GiftRemovedByRequestor(Guid GiftId);
public record TotalTooExpensive(decimal Max, decimal NewTotal);
public record ValidationFailed(string Message);

// Success markers
public record GiftRemoved;
public record GiftPurchased;

public union CreateListResult(CreateGiftListResponse, ValidationFailed);
public union AddGiftResult(OwnerGiftDto, ListNotFound, InvalidOwnerToken, ValidationFailed);
public union RemoveGiftResult(GiftRemoved, ListNotFound, InvalidOwnerToken, GiftNotFound);
public union OwnerGiftsResult(IReadOnlyList<OwnerGiftDto>, ListNotFound, InvalidOwnerToken);
public union BuyerGiftsResult(IReadOnlyList<BuyerGiftDto>, ListNotFound);
public union BuyGiftResult(GiftPurchased, ListNotFound, GiftNotFound, GiftRemovedByRequestor,
    GiftAlreadyTaken, TotalTooExpensive, ValidationFailed);
