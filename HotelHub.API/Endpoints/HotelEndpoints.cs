using HotelHub.API.Repositories;
using static HotelHub.API.Endpoints.EndpointHelpers;

namespace HotelHub.API.Endpoints;

// PUBLIC endpoints: anyone can browse hotels and rooms (no login needed).
public static class HotelEndpoints
{
    public static void MapHotelEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/hotels");

        // GET /api/hotels?search=amman&city=Amman&minStars=4
        group.MapGet("/", async (string? search, string? city, byte? minStars, HotelRepository hotels) =>
            Results.Ok(await hotels.SearchAsync(search, city, minStars)));

        // GET /api/hotels/cities -> for the search dropdown
        group.MapGet("/cities", async (HotelRepository hotels) =>
            Results.Ok(await hotels.GetCitiesAsync()));

        // GET /api/hotels/5
        group.MapGet("/{id:int}", async (int id, HotelRepository hotels) =>
        {
            var hotel = await hotels.GetByIdAsync(id);
            return hotel is null || !hotel.IsActive
                ? Error(404, "Hotel was not found.")
                : Results.Ok(hotel);
        });

        // GET /api/hotels/5/rooms?checkIn=2026-12-01&checkOut=2026-12-05
        // With dates: only rooms that are FREE in that period are returned.
        group.MapGet("/{hotelId:int}/rooms", async (int hotelId, DateTime? checkIn, DateTime? checkOut,
                                                    HotelRepository hotels, RoomRepository rooms) =>
        {
            var hotel = await hotels.GetByIdAsync(hotelId);
            if (hotel is null || !hotel.IsActive) return Error(404, "Hotel was not found.");

            if (checkIn.HasValue && checkOut.HasValue && checkOut <= checkIn)
                return Error(400, "Check-out must be after check-in.");

            return Results.Ok(await rooms.GetByHotelIdAsync(hotelId, checkIn, checkOut, onlyAvailable: true));
        });
    }
}