namespace ChristmasGifts.Api;

public interface IGiftService
{
    ServiceResult<CreateGiftListResponse> CreateList(CreateGiftListRequest request);
    ServiceResult<OwnerGiftDto> AddGift(Guid listId, Guid ownerToken, AddGiftRequest request);
    ServiceResult<OwnerGiftDto> GetOwnerGift(Guid listId, Guid giftId, Guid ownerToken);
    ServiceResult RemoveGift(Guid listId, Guid giftId, Guid ownerToken);
    ServiceResult<IReadOnlyList<OwnerGiftDto>> GetOwnerGifts(Guid listId, Guid ownerToken);
    ServiceResult<IReadOnlyList<BuyerGiftDto>> GetBuyerGifts(Guid listId);
    ServiceResult BuyGift(Guid listId, Guid giftId, BuyGiftRequest request);
}

public class GiftService(IGiftRepository repository, TimeProvider clock) : IGiftService
{
    public ServiceResult<CreateGiftListResponse> CreateList(CreateGiftListRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerName))
            return Invalid<CreateGiftListResponse>("OwnerName is required.");
        if (request.MaxTotalPerBuyer is <= 0)
            return Invalid<CreateGiftListResponse>("MaxTotalPerBuyer must be greater than zero.");

        if (request.MaxGiftPrice is <= 0)
            return Invalid<CreateGiftListResponse>("MaxGiftPrice must be greater than zero.");
        if (request.OwnerAge is < 0)
            return Invalid<CreateGiftListResponse>("OwnerAge must not be negative.");

        var list = new GiftList
        {
            OwnerName = request.OwnerName.Trim(),
            MaxTotalPerBuyer = request.MaxTotalPerBuyer,
            MaxGiftPrice = request.MaxGiftPrice,
            OwnerAge = request.OwnerAge
        };
        repository.Add(list);
        return ServiceResult<CreateGiftListResponse>.Created(new(list.Id, list.OwnerToken));
    }

    public ServiceResult<OwnerGiftDto> AddGift(Guid listId, Guid ownerToken, AddGiftRequest request)
    {
        var list = repository.Find(listId);
        if (list is null) return ListNotFound<OwnerGiftDto>(listId);
        if (list.OwnerToken != ownerToken) return Forbidden<OwnerGiftDto>();
        if (string.IsNullOrWhiteSpace(request.Name)) return Invalid<OwnerGiftDto>("Name is required.");
        if (request.Price < 0) return Invalid<OwnerGiftDto>("Price must not be negative.");

        if (request.MinimumAge is < 0) return Invalid<OwnerGiftDto>("MinimumAge must not be negative.");

        if (list.MaxGiftPrice is { } maxPrice && request.Price > maxPrice)
            return ServiceResult<OwnerGiftDto>.Fail(ServiceStatus.GiftPriceTooHigh,
                $"Price {request.Price:0.00} exceeds the maximum gift price of {maxPrice:0.00}.");

        if (request.MinimumAge is { } minAge)
        {
            if (list.OwnerAge is not { } ownerAge)
                return Invalid<OwnerGiftDto>("The list needs an OwnerAge to add an age-restricted gift.");
            if (ownerAge < minAge)
                return ServiceResult<OwnerGiftDto>.Fail(ServiceStatus.AgeRestrictionNotMet,
                    $"The list owner must be at least {minAge} for this gift.");
        }

        var name = request.Name.Trim();
        var gift = new Gift { Name = name, Price = request.Price, MinimumAge = request.MinimumAge };
        lock (list)
        {
            if (list.Gifts.Any(g => !g.IsRemoved && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)))
                return ServiceResult<OwnerGiftDto>.Fail(ServiceStatus.GiftAlreadyOnList,
                    $"Gift '{name}' is already on the list.");
            list.Gifts.Add(gift);
        }
        return ServiceResult<OwnerGiftDto>.Created(new(gift.Id, gift.Name, gift.Price, gift.MinimumAge));
    }

    public ServiceResult<OwnerGiftDto> GetOwnerGift(Guid listId, Guid giftId, Guid ownerToken)
    {
        var list = repository.Find(listId);
        if (list is null) return ListNotFound<OwnerGiftDto>(listId);
        if (list.OwnerToken != ownerToken) return Forbidden<OwnerGiftDto>();
        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId && !g.IsRemoved);
            return gift is null
                ? ServiceResult<OwnerGiftDto>.Fail(ServiceStatus.GiftNotFound, GiftMessage(giftId))
                : ServiceResult<OwnerGiftDto>.Success(new(gift.Id, gift.Name, gift.Price, gift.MinimumAge));
        }
    }

    public ServiceResult RemoveGift(Guid listId, Guid giftId, Guid ownerToken)
    {
        var list = repository.Find(listId);
        if (list is null) return ServiceResult.Fail(ServiceStatus.ListNotFound, ListMessage(listId));
        if (list.OwnerToken != ownerToken) return ServiceResult.Fail(ServiceStatus.Forbidden, ForbiddenMessage);

        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId && !g.IsRemoved);
            if (gift is null) return ServiceResult.Fail(ServiceStatus.GiftNotFound, GiftMessage(giftId));
            gift.IsRemoved = true;
            return ServiceResult.NoContent();
        }
    }

    public ServiceResult<IReadOnlyList<OwnerGiftDto>> GetOwnerGifts(Guid listId, Guid ownerToken)
    {
        var list = repository.Find(listId);
        if (list is null) return ListNotFound<IReadOnlyList<OwnerGiftDto>>(listId);
        if (list.OwnerToken != ownerToken) return Forbidden<IReadOnlyList<OwnerGiftDto>>();
        lock (list)
            return ServiceResult<IReadOnlyList<OwnerGiftDto>>.Success(
                list.Gifts.Where(g => !g.IsRemoved).Select(g => new OwnerGiftDto(g.Id, g.Name, g.Price, g.MinimumAge)).ToList());
    }

    public ServiceResult<IReadOnlyList<BuyerGiftDto>> GetBuyerGifts(Guid listId)
    {
        var list = repository.Find(listId);
        if (list is null) return ListNotFound<IReadOnlyList<BuyerGiftDto>>(listId);
        lock (list)
            return ServiceResult<IReadOnlyList<BuyerGiftDto>>.Success(
                list.Gifts.Where(g => !g.IsRemoved)
                    .Select(g => new BuyerGiftDto(g.Id, g.Name, g.Price, g.BoughtBy is null, g.MinimumAge)).ToList());
    }

    public ServiceResult BuyGift(Guid listId, Guid giftId, BuyGiftRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.BuyerName))
            return ServiceResult.Fail(ServiceStatus.ValidationFailed, "BuyerName is required.");
        if (request.BuyerAge is < 0)
            return ServiceResult.Fail(ServiceStatus.ValidationFailed, "BuyerAge must not be negative.");
        var buyer = request.BuyerName.Trim();
        var list = repository.Find(listId);
        if (list is null) return ServiceResult.Fail(ServiceStatus.ListNotFound, ListMessage(listId));

        lock (list)
        {
            var gift = list.Gifts.FirstOrDefault(g => g.Id == giftId);
            if (gift is null) return ServiceResult.Fail(ServiceStatus.GiftNotFound, GiftMessage(giftId));
            if (gift.IsRemoved)
                return ServiceResult.Fail(ServiceStatus.GiftRemovedByRequestor, $"Gift '{giftId}' was removed by the list owner.");
            if (gift.BoughtBy is not null)
                return ServiceResult.Fail(ServiceStatus.GiftAlreadyTaken, $"Gift '{giftId}' has already been taken.");

            if (gift.MinimumAge is { } minAge)
            {
                if (request.BuyerAge is not { } buyerAge)
                    return ServiceResult.Fail(ServiceStatus.ValidationFailed, "BuyerAge is required for this gift.");
                if (buyerAge < minAge)
                    return ServiceResult.Fail(ServiceStatus.AgeRestrictionNotMet, $"The buyer must be at least {minAge} for this gift.");
            }

            if (list.MaxTotalPerBuyer is { } max)
            {
                var newTotal = gift.Price + list.Gifts
                    .Where(g => !g.IsRemoved && string.Equals(g.BoughtBy, buyer, StringComparison.OrdinalIgnoreCase))
                    .Sum(g => g.Price);
                if (newTotal > max)
                    return ServiceResult.Fail(ServiceStatus.TotalTooExpensive,
                        $"Total of {newTotal:0.00} would exceed the maximum of {max:0.00} per buyer.");
            }

            gift.BoughtBy = buyer;
            gift.BoughtAt = clock.GetUtcNow();
            return ServiceResult.NoContent();
        }
    }

    private const string ForbiddenMessage = "Owner token is missing or invalid.";
    private static string ListMessage(Guid id) => $"Gift list '{id}' was not found.";
    private static string GiftMessage(Guid id) => $"Gift '{id}' was not found.";

    private static ServiceResult<T> Invalid<T>(string detail) => ServiceResult<T>.Fail(ServiceStatus.ValidationFailed, detail);
    private static ServiceResult<T> Forbidden<T>() => ServiceResult<T>.Fail(ServiceStatus.Forbidden, ForbiddenMessage);
    private static ServiceResult<T> ListNotFound<T>(Guid id) => ServiceResult<T>.Fail(ServiceStatus.ListNotFound, ListMessage(id));
}
