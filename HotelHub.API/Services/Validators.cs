using HotelHub.API.DTOs;

namespace HotelHub.API.Services;

// Simple validation rules. Returns an error message, or null when everything is OK.
public static class Validators
{
    public static string? ValidateHotel(HotelRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.HotelName)) return "Hotel name is required.";
        if (string.IsNullOrWhiteSpace(r.Country)) return "Country is required.";
        if (string.IsNullOrWhiteSpace(r.City)) return "City is required.";
        if (string.IsNullOrWhiteSpace(r.Address)) return "Address is required.";
        if (r.StarRating < 1 || r.StarRating > 5) return "Star rating must be between 1 and 5.";
        return null;
    }

    public static string? ValidateRoom(RoomRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.RoomNumber)) return "Room number is required.";
        if (string.IsNullOrWhiteSpace(r.RoomType)) return "Room type is required.";
        if (r.Capacity < 1 || r.Capacity > 10) return "Capacity must be between 1 and 10.";
        if (r.PricePerNight <= 0) return "Price per night must be greater than zero.";
        return null;
    }
}