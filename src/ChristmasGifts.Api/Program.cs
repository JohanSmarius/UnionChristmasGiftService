using ChristmasGifts.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IGiftRepository, InMemoryGiftRepository>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IGiftService, GiftService>();
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();

// A missing/malformed token becomes Guid.Empty, which never matches a list's owner token.
static Guid Token(HttpRequest r) => Guid.TryParse(r.Headers["X-Owner-Token"], out var t) ? t : Guid.Empty;

static IResult Problem(string title, int status, string detail) =>
    Results.Problem(title: title, statusCode: status, detail: detail);

static IResult ListNotFoundProblem(ListNotFound e) =>
    Problem("Gift list not found", StatusCodes.Status404NotFound, $"Gift list '{e.ListId}' was not found.");
static IResult GiftNotFoundProblem(GiftNotFound e) =>
    Problem("Gift not found", StatusCodes.Status404NotFound, $"Gift '{e.GiftId}' was not found.");
static IResult ForbiddenProblem() =>
    Problem("Forbidden", StatusCodes.Status403Forbidden, "Owner token is missing or invalid.");
static IResult AgeProblem(AgeRestrictionNotMet e) =>
    Problem("Age restriction not met", StatusCodes.Status422UnprocessableEntity,
        $"The {e.Who} must be at least {e.MinimumAge} for this gift.");
static IResult ValidationProblem(ValidationFailed e) =>
    Problem("Invalid request", StatusCodes.Status400BadRequest, e.Message);

var lists = app.MapGroup("/gift-lists");

// Owner endpoints (require X-Owner-Token; never reveal who bought what)
lists.MapPost("/", (CreateGiftListRequest req, IGiftService s) => s.CreateList(req) switch
{
    CreateGiftListResponse r => Results.Created($"/gift-lists/{r.GiftListId}", r),
    ValidationFailed e => ValidationProblem(e),
});

lists.MapPost("/{listId:guid}/gifts", (Guid listId, AddGiftRequest req, HttpRequest http, IGiftService s) =>
    s.AddGift(listId, Token(http), req) switch
    {
        OwnerGiftDto g => Results.Created($"/gift-lists/{listId}/gifts/{g.Id}", g),
        ListNotFound e => ListNotFoundProblem(e),
        InvalidOwnerToken => ForbiddenProblem(),
        ValidationFailed e => ValidationProblem(e),
        GiftPriceTooHigh e => Problem("Gift price too high", StatusCodes.Status422UnprocessableEntity,
            $"Price {e.Price:0.00} exceeds the maximum gift price of {e.Max:0.00}."),
        AgeRestrictionNotMet e => AgeProblem(e),
        GiftAlreadyOnList e => Problem("Gift already on list", StatusCodes.Status409Conflict,
            $"Gift '{e.Name}' is already on the list."),
    });

lists.MapGet("/{listId:guid}/gifts/{giftId:guid}", (Guid listId, Guid giftId, HttpRequest http, IGiftService s) =>
    s.GetOwnerGift(listId, giftId, Token(http)) switch
    {
        OwnerGiftDto g => Results.Ok(g),
        ListNotFound e => ListNotFoundProblem(e),
        InvalidOwnerToken => ForbiddenProblem(),
        GiftNotFound e => GiftNotFoundProblem(e),
    });

lists.MapGet("/{listId:guid}/owner-view", (Guid listId, HttpRequest http, IGiftService s) =>
    s.GetOwnerGifts(listId, Token(http)) switch
    {
        IReadOnlyList<OwnerGiftDto> gifts => Results.Ok(gifts),
        ListNotFound e => ListNotFoundProblem(e),
        InvalidOwnerToken => ForbiddenProblem(),
    });

lists.MapDelete("/{listId:guid}/gifts/{giftId:guid}", (Guid listId, Guid giftId, HttpRequest http, IGiftService s) =>
    s.RemoveGift(listId, giftId, Token(http)) switch
    {
        GiftRemoved => Results.NoContent(),
        ListNotFound e => ListNotFoundProblem(e),
        InvalidOwnerToken => ForbiddenProblem(),
        GiftNotFound e => GiftNotFoundProblem(e),
    });

// Buyer endpoints (only need the gift list id)
lists.MapGet("/{listId:guid}/gifts", (Guid listId, IGiftService s) => s.GetBuyerGifts(listId) switch
{
    IReadOnlyList<BuyerGiftDto> gifts => Results.Ok(gifts),
    ListNotFound e => ListNotFoundProblem(e),
});

lists.MapPost("/{listId:guid}/gifts/{giftId:guid}/purchase", (Guid listId, Guid giftId, BuyGiftRequest req, IGiftService s) =>
    s.BuyGift(listId, giftId, req) switch
    {
        GiftPurchased => Results.NoContent(),
        ListNotFound e => ListNotFoundProblem(e),
        GiftNotFound e => GiftNotFoundProblem(e),
        GiftRemovedByRequestor e => Problem("Gift removed by requestor", StatusCodes.Status409Conflict,
            $"Gift '{e.GiftId}' was removed by the list owner."),
        GiftAlreadyTaken e => Problem("Gift already taken", StatusCodes.Status409Conflict,
            $"Gift '{e.GiftId}' has already been taken."),
        TotalTooExpensive e => Problem("Total too expensive", StatusCodes.Status422UnprocessableEntity,
            $"Total of {e.NewTotal:0.00} would exceed the maximum of {e.Max:0.00} per buyer."),
        AgeRestrictionNotMet e => AgeProblem(e),
        ValidationFailed e => ValidationProblem(e),
    });

app.Run();

public partial class Program;
