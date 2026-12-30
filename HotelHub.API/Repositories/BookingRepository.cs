using System.Data;
using HotelHub.API.Data;
using HotelHub.API.DTOs;
using HotelHub.API.Models;
using Microsoft.Data.SqlClient;

namespace HotelHub.API.Repositories;

public class BookingRepository
{
    // A booking waiting for payment holds the rooms for 30 minutes only.
    public const int PayWindowMinutes = 30;

    private readonly DbConnectionFactory _factory;

    public BookingRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    // ---------------------------------------------------------------
    // Housekeeping: expire unpaid bookings, complete finished stays.
    // ---------------------------------------------------------------
    public async Task RefreshStatusesAsync()
    {
        const string sql = @"
            UPDATE Bookings SET BookingStatus = 'Cancelled'
            WHERE BookingStatus = 'PendingPayment'
              AND BookingDate < DATEADD(MINUTE, -@Minutes, SYSDATETIME());

            UPDATE Bookings SET BookingStatus = 'Completed'
            WHERE BookingStatus = 'Confirmed'
              AND CheckOutDate < CAST(SYSDATETIME() AS DATE);";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@Minutes", PayWindowMinutes);
        await command.ExecuteNonQueryAsync();
    }

    // ---------------------------------------------------------------
    // READ
    // ---------------------------------------------------------------
    public Task<List<BookingDto>> GetByUserAsync(int userId) =>
        QueryAsync("WHERE b.UserId = @Id", p => p.AddWithValue("@Id", userId));

    public Task<List<BookingDto>> GetByHotelAsync(int hotelId) =>
        QueryAsync("WHERE b.HotelId = @Id", p => p.AddWithValue("@Id", hotelId));

    public Task<List<BookingDto>> GetAllAsync() => QueryAsync("", _ => { });

    public async Task<BookingDto?> GetByIdAsync(int bookingId)
    {
        var list = await QueryAsync("WHERE b.BookingId = @Id", p => p.AddWithValue("@Id", bookingId));
        return list.FirstOrDefault();
    }

    private async Task<List<BookingDto>> QueryAsync(string where, Action<SqlParameterCollection> addParams)
    {
        await RefreshStatusesAsync();

        string sql = $@"
            SELECT b.BookingId, b.UserId, u.FullName, u.Email, b.HotelId, h.HotelName, h.City,
                   h.ImageUrl, b.BookingDate, b.CheckInDate, b.CheckOutDate, b.TotalAmount,
                   b.BookingStatus,
                   (SELECT TOP 1 p.PaymentStatus FROM Payments p
                     WHERE p.BookingId = b.BookingId ORDER BY p.PaymentId DESC),
                   (SELECT TOP 1 p.TransactionReference FROM Payments p
                     WHERE p.BookingId = b.BookingId AND p.PaymentStatus = 'Successful'
                     ORDER BY p.PaymentId DESC),
                   br.RoomId, r.RoomNumber, r.RoomType, r.ImageUrl,
                   br.PricePerNight, br.NumberOfGuests
            FROM Bookings b
            JOIN Users u         ON u.UserId = b.UserId
            JOIN Hotels h        ON h.HotelId = b.HotelId
            JOIN BookingRooms br ON br.BookingId = b.BookingId
            JOIN Rooms r         ON r.RoomId = br.RoomId
            {where}
            ORDER BY b.BookingId DESC, r.RoomNumber;";

        var list = new List<BookingDto>();
        var map = new Dictionary<int, BookingDto>();

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        addParams(command.Parameters);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            int id = reader.GetInt32(0);

            // One booking = many rows (one per room). Create the booking once.
            if (!map.TryGetValue(id, out var dto))
            {
                dto = new BookingDto
                {
                    BookingId = id,
                    UserId = reader.GetInt32(1),
                    CustomerName = reader.GetString(2),
                    CustomerEmail = reader.GetString(3),
                    HotelId = reader.GetInt32(4),
                    HotelName = reader.GetString(5),
                    City = reader.GetString(6),
                    HotelImageUrl = reader.GetNullableString(7),
                    BookingDate = reader.GetDateTime(8),
                    CheckInDate = reader.GetDateTime(9),
                    CheckOutDate = reader.GetDateTime(10),
                    TotalAmount = reader.GetDecimal(11),
                    BookingStatus = reader.GetString(12),
                    PaymentStatus = reader.GetNullableString(13),
                    TransactionReference = reader.GetNullableString(14)
                };
                dto.Nights = (dto.CheckOutDate - dto.CheckInDate).Days;

                if (dto.BookingStatus == BookingStatuses.PendingPayment)
                {
                    double left = PayWindowMinutes - (DateTime.Now - dto.BookingDate).TotalMinutes;
                    dto.PayWindowMinutesLeft = Math.Max(0, (int)Math.Ceiling(left));
                }

                map[id] = dto;
                list.Add(dto);
            }

            dto.Rooms.Add(new BookingRoomDto
            {
                RoomId = reader.GetInt32(15),
                RoomNumber = reader.GetString(16),
                RoomType = reader.GetString(17),
                RoomImageUrl = reader.GetNullableString(18),
                PricePerNight = reader.GetDecimal(19),
                NumberOfGuests = reader.GetInt32(20)
            });
        }

        return list;
    }

    // ---------------------------------------------------------------
    // CREATE: check overlap + insert, all inside ONE transaction.
    // Serializable = nobody else can book the same room between our check and our insert.
    // ---------------------------------------------------------------
    public async Task<OperationResult> CreateAsync(int userId, CreateBookingRequest request)
    {
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);

        try
        {
            // 1) The hotel must exist and be active.
            await using (var hotelCmd = new SqlCommand(
                "SELECT IsActive FROM Hotels WHERE HotelId = @HotelId", connection, tx))
            {
                hotelCmd.Parameters.AddWithValue("@HotelId", request.HotelId);
                var isActive = await hotelCmd.ExecuteScalarAsync();
                if (isActive is null || !(bool)isActive)
                    return OperationResult.Fail(404, "Hotel was not found.");
            }

            var checkIn = request.CheckInDate.Date;
            var checkOut = request.CheckOutDate.Date;
            int nights = (checkOut - checkIn).Days;

            decimal sumPerNight = 0;
            var lines = new List<(int RoomId, decimal Price, int Guests)>();

            // 2) Check every requested room.
            foreach (var item in request.Rooms)
            {
                var room = await GetRoomInfoAsync(connection, tx, item.RoomId);

                if (room is null || room.Value.HotelId != request.HotelId)
                    return OperationResult.Fail(404, $"Room {item.RoomId} does not belong to this hotel.");

                if (!room.Value.IsAvailable)
                    return OperationResult.Fail(409, $"Room {room.Value.RoomNumber} is not available for booking.");

                if (item.NumberOfGuests > room.Value.Capacity)
                    return OperationResult.Fail(400,
                        $"Room {room.Value.RoomNumber} fits {room.Value.Capacity} guests at most.");

                if (await IsRoomBusyAsync(connection, tx, item.RoomId, checkIn, checkOut))
                    return OperationResult.Fail(409,
                        $"Room {room.Value.RoomNumber} is already booked for these dates.");

                lines.Add((item.RoomId, room.Value.Price, item.NumberOfGuests));
                sumPerNight += room.Value.Price;
            }

            decimal total = sumPerNight * nights;

            // 3) Insert the booking.
            int bookingId;
            await using (var cmd = new SqlCommand(@"
                INSERT INTO Bookings (UserId, HotelId, CheckInDate, CheckOutDate, TotalAmount)
                OUTPUT INSERTED.BookingId
                VALUES (@UserId, @HotelId, @CheckIn, @CheckOut, @Total);", connection, tx))
            {
                cmd.Parameters.AddWithValue("@UserId", userId);
                cmd.Parameters.AddWithValue("@HotelId", request.HotelId);
                cmd.Parameters.AddTyped("@CheckIn", SqlDbType.Date, checkIn);
                cmd.Parameters.AddTyped("@CheckOut", SqlDbType.Date, checkOut);
                cmd.Parameters.AddWithValue("@Total", total);
                bookingId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }

            // 4) Insert one BookingRooms row per room (price is saved at booking time).
            foreach (var line in lines)
            {
                await using var cmd = new SqlCommand(@"
                    INSERT INTO BookingRooms (BookingId, HotelId, RoomId, PricePerNight, NumberOfGuests)
                    VALUES (@BookingId, @HotelId, @RoomId, @Price, @Guests);", connection, tx);
                cmd.Parameters.AddWithValue("@BookingId", bookingId);
                cmd.Parameters.AddWithValue("@HotelId", request.HotelId);
                cmd.Parameters.AddWithValue("@RoomId", line.RoomId);
                cmd.Parameters.AddWithValue("@Price", line.Price);
                cmd.Parameters.AddWithValue("@Guests", line.Guests);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
            return OperationResult.Ok(bookingId);
        }
        catch (SqlException ex) when (ex.Number == 1205) // deadlock victim: two people booked at the same moment
        {
            return OperationResult.Fail(409, "The system is busy, please try again.");
        }
    }

    // ---------------------------------------------------------------
    // CANCEL (+ refund the successful payment)
    // ---------------------------------------------------------------
    public async Task<OperationResult> CancelAsync(int bookingId, bool byCustomer)
    {
        await RefreshStatusesAsync();

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync();

        string? status = null;
        DateTime checkIn = default;

        await using (var cmd = new SqlCommand(
            "SELECT BookingStatus, CheckInDate FROM Bookings WHERE BookingId = @Id", connection, tx))
        {
            cmd.Parameters.AddWithValue("@Id", bookingId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                status = reader.GetString(0);
                checkIn = reader.GetDateTime(1);
            }
        }

        if (status is null)
            return OperationResult.Fail(404, "Booking was not found.");

        if (status is not (BookingStatuses.PendingPayment or BookingStatuses.Confirmed))
            return OperationResult.Fail(409, "This booking can no longer be cancelled.");

        if (byCustomer && checkIn.Date <= DateTime.Today)
            return OperationResult.Fail(409, "You can not cancel a booking after the check-in date.");

        await ExecAsync(connection, tx,
            "UPDATE Bookings SET BookingStatus = 'Cancelled' WHERE BookingId = @Id", bookingId);
        await ExecAsync(connection, tx,
            "UPDATE Payments SET PaymentStatus = 'Refunded' WHERE BookingId = @Id AND PaymentStatus = 'Successful'",
            bookingId);

        await tx.CommitAsync();
        return OperationResult.Ok(bookingId);
    }

    // Manager/Admin: mark a confirmed booking as completed (guest checked out).
    public async Task<OperationResult> CompleteAsync(int bookingId)
    {
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE Bookings SET BookingStatus = 'Completed' WHERE BookingId = @Id AND BookingStatus = 'Confirmed'",
            connection);
        command.Parameters.AddWithValue("@Id", bookingId);
        return await command.ExecuteNonQueryAsync() > 0
            ? OperationResult.Ok(bookingId)
            : OperationResult.Fail(409, "Only a confirmed booking can be completed.");
    }

    // ---------------------------------------------------------------
    // helpers (they all run inside the caller's transaction)
    // ---------------------------------------------------------------
    private static async Task<(int HotelId, string RoomNumber, int Capacity, decimal Price, bool IsAvailable)?>
        GetRoomInfoAsync(SqlConnection connection, SqlTransaction tx, int roomId)
    {
        await using var cmd = new SqlCommand(
            "SELECT HotelId, RoomNumber, Capacity, PricePerNight, IsAvailable FROM Rooms WHERE RoomId = @Id",
            connection, tx);
        cmd.Parameters.AddWithValue("@Id", roomId);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return (reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2),
                reader.GetDecimal(3), reader.GetBoolean(4));
    }

    // Overlap rule: existing.CheckIn < new.CheckOut AND existing.CheckOut > new.CheckIn
    private static async Task<bool> IsRoomBusyAsync(SqlConnection connection, SqlTransaction tx,
                                                    int roomId, DateTime checkIn, DateTime checkOut)
    {
        const string sql = @"
            SELECT COUNT(*)
            FROM BookingRooms br
            JOIN Bookings b ON b.BookingId = br.BookingId
            WHERE br.RoomId = @RoomId
              AND (b.BookingStatus = 'Confirmed'
                   OR (b.BookingStatus = 'PendingPayment'
                       AND b.BookingDate > DATEADD(MINUTE, -@Minutes, SYSDATETIME())))
              AND b.CheckInDate < @CheckOut
              AND b.CheckOutDate > @CheckIn;";

        await using var cmd = new SqlCommand(sql, connection, tx);
        cmd.Parameters.AddWithValue("@RoomId", roomId);
        cmd.Parameters.AddWithValue("@Minutes", PayWindowMinutes);
        cmd.Parameters.AddTyped("@CheckIn", SqlDbType.Date, checkIn);
        cmd.Parameters.AddTyped("@CheckOut", SqlDbType.Date, checkOut);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
    }

    private static async Task ExecAsync(SqlConnection connection, SqlTransaction tx, string sql, int id)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        cmd.Parameters.AddWithValue("@Id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}