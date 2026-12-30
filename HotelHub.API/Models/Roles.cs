namespace HotelHub.API.Models;

// Role names (same as the Roles table). Use these constants to avoid typos.
public static class Roles
{
    public const string Admin = "Admin";
    public const string HotelManager = "HotelManager";
    public const string Customer = "Customer";

    public static readonly string[] All = { Admin, HotelManager, Customer };
}

public static class BookingStatuses
{
    public const string PendingPayment = "PendingPayment";
    public const string Confirmed = "Confirmed";
    public const string Cancelled = "Cancelled";
    public const string Completed = "Completed";
}

public static class PaymentStatuses
{
    public const string Pending = "Pending";
    public const string Successful = "Successful";
    public const string Failed = "Failed";
    public const string Refunded = "Refunded";
}