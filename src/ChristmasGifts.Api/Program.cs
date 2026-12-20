using ChristmasGifts.Api;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IGiftRepository, InMemoryGiftRepository>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IGiftService, GiftService>();
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var ex = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, title, detail) = ex is BusinessRuleException b
        ? (b.StatusCode, b.Title, b.Message)
        : (StatusCodes.Status500InternalServerError, "Server error", "An unexpected error occurred.");
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new { title, status, detail });
}));

static Guid Token(HttpRequest r) =>
    Guid.TryParse(r.Headers["X-Owner-Token"], out var t) ? t : throw new InvalidOwnerTokenException();

var lists = app.MapGroup("/gift-lists");

// Owner endpoints (require X-Owner-Token; never reveal who bought what)
lists.MapPost("/", (CreateGiftListRequest req, IGiftService s) =>
{
    var r = s.CreateList(req);
    return Results.Created($"/gift-lists/{r.GiftListId}", r);
});
lists.MapPost("/{listId:guid}/gifts", (Guid listId, AddGiftRequest req, HttpRequest http, IGiftService s) =>
{
    var g = s.AddGift(listId, Token(http), req);
    return Results.Created($"/gift-lists/{listId}/gifts/{g.Id}", g);
});
lists.MapGet("/{listId:guid}/gifts/{giftId:guid}", (Guid listId, Guid giftId, HttpRequest http, IGiftService s) =>
    Results.Ok(s.GetOwnerGift(listId, giftId, Token(http))));
lists.MapGet("/{listId:guid}/owner-view", (Guid listId, HttpRequest http, IGiftService s) =>
    Results.Ok(s.GetOwnerGifts(listId, Token(http))));
lists.MapDelete("/{listId:guid}/gifts/{giftId:guid}", (Guid listId, Guid giftId, HttpRequest http, IGiftService s) =>
{
    s.RemoveGift(listId, giftId, Token(http));
    return Results.NoContent();
});

// Buyer endpoints (only need the gift list id)
lists.MapGet("/{listId:guid}/gifts", (Guid listId, IGiftService s) => Results.Ok(s.GetBuyerGifts(listId)));
lists.MapPost("/{listId:guid}/gifts/{giftId:guid}/purchase", (Guid listId, Guid giftId, BuyGiftRequest req, IGiftService s) =>
{
    s.BuyGift(listId, giftId, req);
    return Results.NoContent();
});

app.Run();

public partial class Program;
