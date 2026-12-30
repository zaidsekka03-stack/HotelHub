namespace HotelHub.API.Models;

public class Hotel
{
    public int HotelId { get; set; }
    public int ManagerId { get; set; }
    public string? ManagerName { get; set; }
    public string HotelName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Country { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public byte StarRating { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? ImageUrl { get; set; }
    public string? Phone { get; set; }

    // Comma separated list, e.g. "Pool,Spa,WiFi" (the frontend splits it).
    public string? Amenities { get; set; }

    // Cheapest available room (for "from $X per night").
    public decimal? MinPrice { get; set; }
}