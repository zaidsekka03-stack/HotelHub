using HotelHub.API.Data;
using HotelHub.API.Models;
using Microsoft.Data.SqlClient;

namespace HotelHub.API.Repositories;

public class PaymentRepository
{
    private readonly DbConnectionFactory _factory;

    public PaymentRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // Save the payment attempt. If it succeeded, confirm the booking (same transaction).
    public async Task<bool> RecordAsync(int bookingId, decimal amount, bool success, string? reference)
    {
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync();

        await using (var cmd = new SqlCommand(@"
            INSERT INTO Payments (BookingId, Amount, PaymentStatus, TransactionReference, PaymentDate)
            VALUES (@BookingId, @Amount, @Status, @Reference, @Date);", connection, tx))
        {
            cmd.Parameters.AddWithValue("@BookingId", bookingId);
            cmd.Parameters.AddWithValue("@Amount", amount);
            cmd.Parameters.AddWithValue("@Status", success ? PaymentStatuses.Successful : PaymentStatuses.Failed);
            cmd.Parameters.AddWithValue("@Reference", (object?)reference ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Date", success ? DateTime.Now : DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }

        if (success)
        {
            await using var cmd = new SqlCommand(@"
                UPDATE Bookings SET BookingStatus = 'Confirmed'
                WHERE BookingId = @Id AND BookingStatus = 'PendingPayment';", connection, tx);
            cmd.Parameters.AddWithValue("@Id", bookingId);
            if (await cmd.ExecuteNonQueryAsync() == 0)
                return false; // booking changed meanwhile -> transaction is rolled back
        }

        await tx.CommitAsync();
        return true;
    }
}