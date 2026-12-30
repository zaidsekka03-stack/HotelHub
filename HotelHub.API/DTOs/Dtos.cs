using HotelHub.API.Models;

namespace HotelHub.API.DTOs;

// ---------- Auth ----------
public record RegisterRequest(string FullName, string Email, string Password, string? PhoneNumber);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string Token, int UserId, string FullName, string Email, string Role);
public record UpdateProfileRequest(string FullName, string? PhoneNumber);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record UserDto(int UserId, string FullName, string Email, string? PhoneNumber,
                      string Role, bool IsActive, DateTime CreatedAt)
{
    public static UserDto From(User u) =>
        new(u.UserId, u.FullName, u.Email, u.PhoneNumber, u.RoleName, u.IsActive, u.CreatedAt);
}

// ---------- Admin ----------
public record CreateUserRequest(string FullName, string Email, string Password,
                                string? PhoneNumber, string Role);
public record SetActiveRequest(bool IsActive);

// ---------- Hotels & rooms ----------
public record HotelRequest(int? ManagerId, string HotelName, string? Description,
                           string Country, string City, string Address, byte StarRating,
                           string? ImageUrl, string? Phone, string? Amenities);

public record RoomRequest(string RoomNumber, string RoomType, int Capacity,
                          decimal PricePerNight, string? Description,
                          string? ImageUrl, bool IsAvailable);

// ---------- Bookings & payments ----------
public record BookingRoomRequest(int RoomId, int NumberOfGuests);
public record CreateBookingRequest(int HotelId, DateTime CheckInDate, DateTime CheckOutDate,
                                   List<BookingRoomRequest> Rooms);
public record PayRequest(string CardHolder, string CardNumber, string Expiry, string Cvv);
public record UpdateStatusRequest(string Status);

public class BookingRoomDto
{
    public int RoomId { get; set; }
    public string RoomNumber { get; set; } = string.Empty;
    public string RoomType { get; set; } = string.Empty;
    public string? RoomImageUrl { get; set; }
    public decimal PricePerNight { get; set; }
    public int NumberOfGuests { get; set; }
}

public class BookingDto
{
    public int BookingId { get; set; }
    public int UserId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public int HotelId { get; set; }
    public string HotelName { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string? HotelImageUrl { get; set; }
    public DateTime BookingDate { get; set; }
    public DateTime CheckInDate { get; set; }
    public DateTime CheckOutDate { get; set; }
    public int Nights { get; set; }
    public decimal TotalAmount { get; set; }
    public string BookingStatus { get; set; } = string.Empty;
    public string? PaymentStatus { get; set; }
    public string? TransactionReference { get; set; }

    // Minutes left to pay (only while PendingPayment).
    public int? PayWindowMinutesLeft { get; set; }

    public List<BookingRoomDto> Rooms { get; set; } = new();
}

// ---------- Statistics ----------
public record AdminStats(int Users, int Hotels, int Rooms, int Bookings, decimal Revenue);
public record ManagerStats(int Hotels, int Rooms, int Bookings, int ConfirmedBookings, decimal Revenue);