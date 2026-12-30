using HotelHub.API.DTOs;
using HotelHub.API.Models;
using HotelHub.API.Repositories;

namespace HotelHub.API.Data;

// Runs once at startup. Creates the fixed Admin + demo data if they do not exist yet.
public static class DataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var users = scope.ServiceProvider.GetRequiredService<UserRepository>();
        var hotels = scope.ServiceProvider.GetRequiredService<HotelRepository>();
        var rooms = scope.ServiceProvider.GetRequiredService<RoomRepository>();

        // 1) The fixed Admin account (email + password come from appsettings.json)
        await EnsureUserAsync(users, Roles.Admin,
            config["AdminSeed:FullName"]!, config["AdminSeed:Email"]!, config["AdminSeed:Password"]!, null);

        // 2) Demo manager + demo customer (for testing)
        int managerId = await EnsureUserAsync(users, Roles.HotelManager,
            "Demo Manager", "manager@hotelhub.com", "Manager@123", "0791110000");

        await EnsureUserAsync(users, Roles.Customer,
            "Demo Customer", "customer@hotelhub.com", "Customer@123", "0792220000");

        // 3) Demo hotels + rooms (only when there are no hotels at all)
        if ((await hotels.GetAllForAdminAsync()).Count > 0) return;

        async Task AddHotel(HotelRequest hotel, params RoomRequest[] hotelRooms)
        {
            int hotelId = await hotels.CreateAsync(hotel, managerId);
            foreach (var room in hotelRooms) await rooms.CreateAsync(hotelId, room);
        }

        RoomRequest R(string number, string type, int capacity, decimal price, string description) =>
            new(number, type, capacity, price, description, $"/images/rooms/{type.ToLower()}.jpg", true);

        await AddHotel(
            new HotelRequest(null, "Amman Royal Palace Hotel",
                "A luxury 5-star hotel in the heart of Abdali with panoramic city views, a rooftop pool and fine dining.",
                "Jordan", "Amman", "Abdali Boulevard, Abdali", 5, "/images/hotels/amman-royal.jpg",
                "+962 6 555 0101", "Pool,Spa,Gym,Restaurant,WiFi,Parking,Airport Shuttle"),
            R("101", "Single", 1, 95, "Cozy single room with city view."),
            R("102", "Double", 2, 130, "Spacious double room with king bed."),
            R("201", "Deluxe", 3, 175, "Deluxe room with balcony and lounge area."),
            R("301", "Suite", 4, 290, "Executive suite with living room and panoramic view."));

        await AddHotel(
            new HotelRequest(null, "Dead Sea Serenity Resort & Spa",
                "A beachfront resort on the lowest point on Earth. Mineral spa, private beach and infinity pools.",
                "Jordan", "Dead Sea", "Sweimeh, Dead Sea Road", 5, "/images/hotels/dead-sea-serenity.jpg",
                "+962 5 555 0202", "Private Beach,Pool,Spa,Restaurant,WiFi,Kids Club,Parking"),
            R("101", "Double", 2, 185, "Double room with garden view."),
            R("201", "Deluxe", 3, 235, "Deluxe room with Dead Sea view."),
            R("301", "Family", 5, 340, "Large family suite with two bedrooms."));

        await AddHotel(
            new HotelRequest(null, "Aqaba Blue Bay Hotel",
                "A modern 4-star hotel on the Red Sea corniche, steps away from the beach and diving centers.",
                "Jordan", "Aqaba", "Corniche Street", 4, "/images/hotels/aqaba-blue-bay.jpg",
                "+962 3 555 0303", "Beach,Pool,Diving Center,Restaurant,WiFi"),
            R("101", "Single", 1, 70, "Comfortable single room."),
            R("102", "Double", 2, 95, "Double room with sea view."),
            R("201", "Family", 4, 150, "Family room with two beds and balcony."));

        await AddHotel(
            new HotelRequest(null, "Petra Nabatean Lodge",
                "A charming 4-star lodge minutes from the entrance of Petra, with a rooftop terrace and local cuisine.",
                "Jordan", "Petra", "Tourism Street, Wadi Musa", 4, "/images/hotels/petra-nabatean.jpg",
                "+962 3 555 0404", "Restaurant,WiFi,Rooftop Terrace,Parking"),
            R("101", "Double", 2, 85, "Double room with stone walls and mountain view."),
            R("102", "Twin", 2, 85, "Twin room with two single beds."),
            R("201", "Suite", 3, 140, "Suite with private terrace facing Petra mountains."));

        await AddHotel(
            new HotelRequest(null, "Downtown Amman Boutique Inn",
                "A friendly 3-star boutique inn on Rainbow Street, close to cafes, galleries and the old city.",
                "Jordan", "Amman", "Rainbow Street, Jabal Amman", 3, "/images/hotels/amman-boutique.jpg",
                "+962 6 555 0505", "WiFi,Breakfast,Rooftop Cafe"),
            R("101", "Single", 1, 45, "Small and quiet single room."),
            R("102", "Double", 2, 60, "Double room with vintage decor."),
            R("201", "Triple", 3, 75, "Triple room for friends or small families."));
    }

    private static async Task<int> EnsureUserAsync(UserRepository users, string role, string fullName,
                                                   string email, string password, string? phone)
    {
        email = email.ToLowerInvariant();
        var existing = await users.GetByEmailAsync(email);
        if (existing is not null) return existing.UserId;

        return await users.CreateAsync(role, fullName, email, BCrypt.Net.BCrypt.HashPassword(password), phone);
    }
}