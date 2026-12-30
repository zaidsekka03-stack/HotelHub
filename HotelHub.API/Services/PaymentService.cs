using HotelHub.API.DTOs;
using HotelHub.API.Models;
using HotelHub.API.Repositories;

namespace HotelHub.API.Services;

// Pay flow: validate card -> check booking -> charge -> save result.
public class PaymentService
{
    private readonly BookingRepository _bookings;
    private readonly PaymentRepository _payments;
    private readonly FakePaymentGateway _gateway;

    public PaymentService(BookingRepository bookings, PaymentRepository payments, FakePaymentGateway gateway)
    {
        _bookings = bookings;
        _payments = payments;
        _gateway = gateway;
    }

    public async Task<OperationResult> PayAsync(int userId, int bookingId, PayRequest card)
    {
        string? cardError = _gateway.ValidateCard(card);
        if (cardError is not null)
            return OperationResult.Fail(400, cardError);

        var booking = await _bookings.GetByIdAsync(bookingId);
        if (booking is null || booking.UserId != userId)
            return OperationResult.Fail(404, "Booking was not found.");

        if (booking.BookingStatus != BookingStatuses.PendingPayment)
            return OperationResult.Fail(409, "This booking can not be paid (already paid, cancelled or expired).");

        var charge = _gateway.Charge(card);
        bool saved = await _payments.RecordAsync(bookingId, booking.TotalAmount, charge.Success, charge.Reference);

        if (!saved)
            return OperationResult.Fail(409, "The booking changed while paying. Please try again.");

        return charge.Success
            ? OperationResult.Ok(bookingId)
            : OperationResult.Fail(402, charge.Error ?? "Payment failed.");
    }
}