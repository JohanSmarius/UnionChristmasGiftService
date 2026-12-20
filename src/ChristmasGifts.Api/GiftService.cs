namespace ChristmasGifts.Api;

public interface IGiftService
{
    ServiceResult<CreateGiftListResponse> CreateList(CreateGiftListRequest request);
    ServiceResult<OwnerGiftDto> AddGift(Guid listId, Guid ownerToken, AddGiftRequest request);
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

        var list = new GiftList { OwnerName = request.OwnerName.Trim(), MaxTotalPerBuyer = request.MaxTotalPerBuyer };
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

        var gift = new Gift { Name = request.Name.Trim(), Price = request.Price };
        lock (list) list.Gifts.Add(gift);
        return ServiceResult<OwnerGiftDto>.Created(new(gift.Id, gift.Name, gift.Price));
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
                list.Gifts.Where(g => !g.IsRemoved).Select(g => new OwnerGiftDto(g.Id, g.Name, g.Price)).ToList());
    }

    public ServiceResult<IReadOnlyList<BuyerGiftDto>> GetBuyerGifts(Guid listId)
    {
        var list = repository.Find(listId);
        if (list is null) return ListNotFound<IReadOnlyList<BuyerGiftDto>>(listId);
        lock (list)
            return ServiceResult<IReadOnlyList<BuyerGiftDto>>.Success(
                list.Gifts.Where(g => !g.IsRemoved)
                    .Select(g => new BuyerGiftDto(g.Id, g.Name, g.Price, g.BoughtBy is null)).ToList());
    }

    public ServiceResult BuyGift(Guid listId, Guid giftId, BuyGiftRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.BuyerName))
            return ServiceResult.Fail(ServiceStatus.ValidationFailed, "BuyerName is required.");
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
