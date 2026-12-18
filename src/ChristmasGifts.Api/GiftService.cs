namespace ChristmasGifts.Api;

public interface IGiftService
{
    CreateListResult CreateList(CreateGiftListRequest request);
    AddGiftResult AddGift(Guid listId, Guid ownerToken, AddGiftRequest request);
    RemoveGiftResult RemoveGift(Guid listId, Guid giftId, Guid ownerToken);
    OwnerGiftsResult GetOwnerGifts(Guid listId, Guid ownerToken);
    BuyerGiftsResult GetBuyerGifts(Guid listId);
    BuyGiftResult BuyGift(Guid listId, Guid giftId, BuyGiftRequest request);
}

public class GiftService(IGiftRepository repository, TimeProvider clock) : IGiftService
{
    public CreateListResult CreateList(CreateGiftListRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerName))
            return new ValidationFailed("OwnerName is required.");
        if (request.MaxTotalPerBuyer is <= 0)
            return new ValidationFailed("MaxTotalPerBuyer must be greater than zero.");

        var list = new GiftList { OwnerName = request.OwnerName.Trim(), MaxTotalPerBuyer = request.MaxTotalPerBuyer };
        repository.Add(list);
        return new CreateGiftListResponse(list.Id, list.OwnerToken);
    }

    public AddGiftResult AddGift(Guid listId, Guid ownerToken, AddGiftRequest request)
    {
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);
        if (list.OwnerToken != ownerToken) return new InvalidOwnerToken();
        if (string.IsNullOrWhiteSpace(request.Name))
            return new ValidationFailed("Name is required.");
        if (request.Price < 0)
            return new ValidationFailed("Price must not be negative.");

        var gift = new Gift { Name = request.Name.Trim(), Price = request.Price };
        lock (list) list.Gifts.Add(gift);
        return new OwnerGiftDto(gift.Id, gift.Name, gift.Price);
    }

    public RemoveGiftResult RemoveGift(Guid listId, Guid giftId, Guid ownerToken)
    {
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);
        if (list.OwnerToken != ownerToken) return new InvalidOwnerToken();

        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId && !g.IsRemoved);
            if (gift is null) return new GiftNotFound(giftId);
            gift.IsRemoved = true;
            return new GiftRemoved();
        }
    }

    public OwnerGiftsResult GetOwnerGifts(Guid listId, Guid ownerToken)
    {
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);
        if (list.OwnerToken != ownerToken) return new InvalidOwnerToken();
        lock (list)
        {
            IReadOnlyList<OwnerGiftDto> gifts = list.Gifts.Where(g => !g.IsRemoved)
                .Select(g => new OwnerGiftDto(g.Id, g.Name, g.Price)).ToList();
            return new OwnerGiftsResult(gifts);
        }
    }

    public BuyerGiftsResult GetBuyerGifts(Guid listId)
    {
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);
        lock (list)
        {
            IReadOnlyList<BuyerGiftDto> gifts = list.Gifts.Where(g => !g.IsRemoved)
                .Select(g => new BuyerGiftDto(g.Id, g.Name, g.Price, g.BoughtBy is null)).ToList();
            return new BuyerGiftsResult(gifts);
        }
    }

    public BuyGiftResult BuyGift(Guid listId, Guid giftId, BuyGiftRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.BuyerName))
            return new ValidationFailed("BuyerName is required.");
        var buyer = request.BuyerName.Trim();
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);

        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId);
            if (gift is null) return new GiftNotFound(giftId);
            if (gift.IsRemoved) return new GiftRemovedByRequestor(giftId);
            if (gift.BoughtBy is not null) return new GiftAlreadyTaken(giftId);

            if (list.MaxTotalPerBuyer is { } max)
            {
                var newTotal = gift.Price + list.Gifts
                    .Where(g => !g.IsRemoved && string.Equals(g.BoughtBy, buyer, StringComparison.OrdinalIgnoreCase))
                    .Sum(g => g.Price);
                if (newTotal > max) return new TotalTooExpensive(max, newTotal);
            }

            gift.BoughtBy = buyer;
            gift.BoughtAt = clock.GetUtcNow();
            return new GiftPurchased();
        }
    }
}
