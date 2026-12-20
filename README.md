# ChristmasGiftService

ASP.NET Core minimal API (.NET 11) for Christmas gift lists. An owner registers gifts; others use the gift list id to register that they bought a gift, without the owner seeing it.

Business rules (service layer, returned as a `ServiceResult` (status + optional payload)): gift already taken, total too expensive (per-buyer limit), gift removed by the list owner.

Run: `dotnet run --project src/ChristmasGifts.Api`

License: MIT
