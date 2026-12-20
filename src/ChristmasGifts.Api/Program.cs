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

static IResult Problem(int status, string title, string? detail) =>
    Results.Problem(title: title, statusCode: status, detail: detail);

// Error statuses shared by all endpoints; success statuses are handled per endpoint.
static IResult MapError(ServiceStatus status, string? detail) => status switch
{
    ServiceStatus.ValidationFailed => Problem(StatusCodes.Status400BadRequest, "Invalid request", detail),
    ServiceStatus.Forbidden => Problem(StatusCodes.Status403Forbidden, "Forbidden", detail),
    ServiceStatus.ListNotFound => Problem(StatusCodes.Status404NotFound, "Gift list not found", detail),
    ServiceStatus.GiftNotFound => Problem(StatusCodes.Status404NotFound, "Gift not found", detail),
    ServiceStatus.GiftAlreadyTaken => Problem(StatusCodes.Status409Conflict, "Gift already taken", detail),
    ServiceStatus.GiftRemovedByRequestor => Problem(StatusCodes.Status409Conflict, "Gift removed by requestor", detail),
    ServiceStatus.GiftAlreadyOnList => Problem(StatusCodes.Status409Conflict, "Gift already on list", detail),
    ServiceStatus.GiftPriceTooHigh => Problem(StatusCodes.Status422UnprocessableEntity, "Gift price too high", detail),
    ServiceStatus.AgeRestrictionNotMet => Problem(StatusCodes.Status422UnprocessableEntity, "Age restriction not met", detail),
    ServiceStatus.TotalTooExpensive => Problem(StatusCodes.Status422UnprocessableEntity, "Total too expensive", detail),
    _ => Problem(StatusCodes.Status500InternalServerError, "Server error", "An unexpected error occurred.")
};

var lists = app.MapGroup("/gift-lists");

// Owner endpoints (require X-Owner-Token; never reveal who bought what)
lists.MapPost("/", (CreateGiftListRequest req, IGiftService s) =>
{
    var r = s.CreateList(req);
    return r.Status == ServiceStatus.Created
        ? Results.Created($"/gift-lists/{r.Payload!.GiftListId}", r.Payload)
        : MapError(r.Status, r.Detail);
});

lists.MapPost("/{listId:guid}/gifts", (Guid listId, AddGiftRequest req, HttpRequest http, IGiftService s) =>
{
    var r = s.AddGift(listId, Token(http), req);
    return r.Status == ServiceStatus.Created
        ? Results.Created($"/gift-lists/{listId}/gifts/{r.Payload!.Id}", r.Payload)
        : MapError(r.Status, r.Detail);
});

lists.MapGet("/{listId:guid}/gifts/{giftId:guid}", (Guid listId, Guid giftId, HttpRequest http, IGiftService s) =>
{
    var r = s.GetOwnerGift(listId, giftId, Token(http));
    return r.Status == ServiceStatus.Ok ? Results.Ok(r.Payload) : MapError(r.Status, r.Detail);
});

lists.MapGet("/{listId:guid}/owner-view", (Guid listId, HttpRequest http, IGiftService s) =>
{
    var r = s.GetOwnerGifts(listId, Token(http));
    return r.Status == ServiceStatus.Ok ? Results.Ok(r.Payload) : MapError(r.Status, r.Detail);
});

lists.MapDelete("/{listId:guid}/gifts/{giftId:guid}", (Guid listId, Guid giftId, HttpRequest http, IGiftService s) =>
{
    var r = s.RemoveGift(listId, giftId, Token(http));
    return r.Status == ServiceStatus.NoContent ? Results.NoContent() : MapError(r.Status, r.Detail);
});

// Buyer endpoints (only need the gift list id)
lists.MapGet("/{listId:guid}/gifts", (Guid listId, IGiftService s) =>
{
    var r = s.GetBuyerGifts(listId);
    return r.Status == ServiceStatus.Ok ? Results.Ok(r.Payload) : MapError(r.Status, r.Detail);
});

lists.MapPost("/{listId:guid}/gifts/{giftId:guid}/purchase", (Guid listId, Guid giftId, BuyGiftRequest req, IGiftService s) =>
{
    var r = s.BuyGift(listId, giftId, req);
    return r.Status == ServiceStatus.NoContent ? Results.NoContent() : MapError(r.Status, r.Detail);
});

app.Run();

public partial class Program;
