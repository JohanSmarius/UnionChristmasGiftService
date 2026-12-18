namespace ChristmasGifts.Api;

public interface IGiftService
{
    CreateGiftListResponse CreateList(CreateGiftListRequest request);
    OwnerGiftDto AddGift(Guid listId, Guid ownerToken, AddGiftRequest request);
    void RemoveGift(Guid listId, Guid giftId, Guid ownerToken);
    IReadOnlyList<OwnerGiftDto> GetOwnerGifts(Guid listId, Guid ownerToken);
    IReadOnlyList<BuyerGiftDto> GetBuyerGifts(Guid listId);
    void BuyGift(Guid listId, Guid giftId, BuyGiftRequest request);
}

public class GiftService(IGiftRepository repository, TimeProvider clock) : IGiftService
{
    public CreateGiftListResponse CreateList(CreateGiftListRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerName))
            throw new ValidationRuleException("OwnerName is required.");
        if (request.MaxTotalPerBuyer is <= 0)
            throw new ValidationRuleException("MaxTotalPerBuyer must be greater than zero.");

        var list = new GiftList { OwnerName = request.OwnerName.Trim(), MaxTotalPerBuyer = request.MaxTotalPerBuyer };
        repository.Add(list);
        return new CreateGiftListResponse(list.Id, list.OwnerToken);
    }

    public OwnerGiftDto AddGift(Guid listId, Guid ownerToken, AddGiftRequest request)
    {
        var list = GetOwnedList(listId, ownerToken);
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ValidationRuleException("Name is required.");
        if (request.Price < 0)
            throw new ValidationRuleException("Price must not be negative.");

        var gift = new Gift { Name = request.Name.Trim(), Price = request.Price };
        lock (list) list.Gifts.Add(gift);
        return new OwnerGiftDto(gift.Id, gift.Name, gift.Price);
    }

    public void RemoveGift(Guid listId, Guid giftId, Guid ownerToken)
    {
        var list = GetOwnedList(listId, ownerToken);
        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId && !g.IsRemoved)
                ?? throw new GiftNotFoundException(giftId);
            gift.IsRemoved = true;
        }
    }

    public IReadOnlyList<OwnerGiftDto> GetOwnerGifts(Guid listId, Guid ownerToken)
    {
        var list = GetOwnedList(listId, ownerToken);
        lock (list)
            return list.Gifts.Where(g => !g.IsRemoved).Select(g => new OwnerGiftDto(g.Id, g.Name, g.Price)).ToList();
    }

    public IReadOnlyList<BuyerGiftDto> GetBuyerGifts(Guid listId)
    {
        var list = GetList(listId);
        lock (list)
            return list.Gifts.Where(g => !g.IsRemoved)
                .Select(g => new BuyerGiftDto(g.Id, g.Name, g.Price, g.BoughtBy is null)).ToList();
    }

    public void BuyGift(Guid listId, Guid giftId, BuyGiftRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.BuyerName))
            throw new ValidationRuleException("BuyerName is required.");
        var buyer = request.BuyerName.Trim();
        var list = GetList(listId);

        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId) ?? throw new GiftNotFoundException(giftId);
            if (gift.IsRemoved) throw new GiftRemovedByRequestorException(giftId);
            if (gift.BoughtBy is not null) throw new GiftAlreadyTakenException(giftId);

            if (list.MaxTotalPerBuyer is { } max)
            {
                var newTotal = gift.Price + list.Gifts
                    .Where(g => !g.IsRemoved && string.Equals(g.BoughtBy, buyer, StringComparison.OrdinalIgnoreCase))
                    .Sum(g => g.Price);
                if (newTotal > max) throw new TotalTooExpensiveException(max, newTotal);
            }

            gift.BoughtBy = buyer;
            gift.BoughtAt = clock.GetUtcNow();
        }
    }

    private GiftList GetList(Guid id) => repository.Find(id) ?? throw new GiftListNotFoundException(id);

    private GiftList GetOwnedList(Guid id, Guid token)
    {
        var list = GetList(id);
        return list.OwnerToken == token ? list : throw new InvalidOwnerTokenException();
    }
}
