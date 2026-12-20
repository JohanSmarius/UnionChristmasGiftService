namespace ChristmasGifts.Api;

public interface IGiftService
{
    CreateListResult CreateList(CreateGiftListRequest request);
    AddGiftResult AddGift(Guid listId, Guid ownerToken, AddGiftRequest request);
    GetGiftResult GetOwnerGift(Guid listId, Guid giftId, Guid ownerToken);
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

        if (request.MaxGiftPrice is <= 0)
            return new ValidationFailed("MaxGiftPrice must be greater than zero.");
        if (request.OwnerAge is < 0)
            return new ValidationFailed("OwnerAge must not be negative.");

        var list = new GiftList
        {
            OwnerName = request.OwnerName.Trim(),
            MaxTotalPerBuyer = request.MaxTotalPerBuyer,
            MaxGiftPrice = request.MaxGiftPrice,
            OwnerAge = request.OwnerAge
        };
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

        if (request.MinimumAge is < 0)
            return new ValidationFailed("MinimumAge must not be negative.");

        if (list.MaxGiftPrice is { } maxPrice && request.Price > maxPrice)
            return new GiftPriceTooHigh(request.Price, maxPrice);

        if (request.MinimumAge is { } minAge)
        {
            if (list.OwnerAge is not { } ownerAge)
                return new ValidationFailed("The list needs an OwnerAge to add an age-restricted gift.");
            if (ownerAge < minAge) return new AgeRestrictionNotMet("list owner", minAge);
        }

        var name = request.Name.Trim();
        var gift = new Gift { Name = name, Price = request.Price, MinimumAge = request.MinimumAge };
        lock (list)
        {
            if (list.Gifts.Any(g => !g.IsRemoved && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
                return new GiftAlreadyOnList(name);
            list.Gifts.Add(gift);
        }
        return new OwnerGiftDto(gift.Id, gift.Name, gift.Price, gift.MinimumAge);
    }

    public GetGiftResult GetOwnerGift(Guid listId, Guid giftId, Guid ownerToken)
    {
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);
        if (list.OwnerToken != ownerToken) return new InvalidOwnerToken();
        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId && !g.IsRemoved);
            if (gift is null) return new GiftNotFound(giftId);
            return new OwnerGiftDto(gift.Id, gift.Name, gift.Price, gift.MinimumAge);
        }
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
                .Select(g => new OwnerGiftDto(g.Id, g.Name, g.Price, g.MinimumAge)).ToList();
            return new OwnerGiftsResult(gifts);
        }
    }

    public BuyerGiftsResult GetBuyerGifts(Guid listId)
    {
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);
        lock (list)
        {
            IReadOnlyList<BuyerGiftDto> gifts = list.Gifts.Where(g => !g.IsRemoved)
                .Select(g => new BuyerGiftDto(g.Id, g.Name, g.Price, g.BoughtBy is null, g.MinimumAge)).ToList();
            return new BuyerGiftsResult(gifts);
        }
    }

    public BuyGiftResult BuyGift(Guid listId, Guid giftId, BuyGiftRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.BuyerName))
            return new ValidationFailed("BuyerName is required.");
        if (request.BuyerAge is < 0)
            return new ValidationFailed("BuyerAge must not be negative.");
        var buyer = request.BuyerName.Trim();
        if (repository.Find(listId) is not { } list) return new ListNotFound(listId);

        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId);
            if (gift is null) return new GiftNotFound(giftId);
            if (gift.IsRemoved) return new GiftRemovedByRequestor(giftId);
            if (gift.BoughtBy is not null) return new GiftAlreadyTaken(giftId);

            if (gift.MinimumAge is { } minAge)
            {
                if (request.BuyerAge is not { } buyerAge)
                    return new ValidationFailed("BuyerAge is required for this gift.");
                if (buyerAge < minAge) return new AgeRestrictionNotMet("buyer", minAge);
            }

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
