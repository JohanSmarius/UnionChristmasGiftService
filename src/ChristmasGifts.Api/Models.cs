namespace ChristmasGifts.Api;

public class GiftList
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerToken { get; init; } = Guid.NewGuid();
    public required string OwnerName { get; init; }
    public decimal? MaxTotalPerBuyer { get; init; }
    public List<Gift> Gifts { get; } = [];
}

public class Gift
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public bool IsRemoved { get; set; }
    public string? BoughtBy { get; set; }
    public DateTimeOffset? BoughtAt { get; set; }
}

public record CreateGiftListRequest(string OwnerName, decimal? MaxTotalPerBuyer);
public record CreateGiftListResponse(Guid GiftListId, Guid OwnerToken);
public record AddGiftRequest(string Name, decimal Price);
public record BuyGiftRequest(string BuyerName);

// Owner view: purchase state is deliberately absent so the surprise is kept.
public record OwnerGiftDto(Guid Id, string Name, decimal Price);
// Buyer view: shows whether a gift is still available.
public record BuyerGiftDto(Guid Id, string Name, decimal Price, bool Available);
