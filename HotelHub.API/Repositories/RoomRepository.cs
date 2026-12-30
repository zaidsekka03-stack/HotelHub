using System.Data;
using HotelHub.API.Data;
using HotelHub.API.DTOs;
using HotelHub.API.Models;
using Microsoft.Data.SqlClient;

namespace HotelHub.API.Repositories;

public class RoomRepository
{
    private readonly DbConnectionFactory _factory;

    public RoomRepository(DbConnectionFactory factory)
    {
        _factory = factory;
    }

    private const string SelectRoom = @"
        SELECT r.RoomId, r.HotelId, r.RoomNumber, r.RoomType, r.Capacity,
               r.PricePerNight, r.Description, r.IsAvailable, r.ImageUrl
        FROM Rooms r";

    // Rooms of a hotel. If dates are given, rooms already booked in that period are removed.
    public async Task<List<Room>> GetByHotelIdAsync(int hotelId, DateTime? checkIn,
                                                    DateTime? checkOut, bool onlyAvailable)
    {
        const string sql = SelectRoom + @"
            WHERE r.HotelId = @HotelId
              AND (@OnlyAvailable = 0 OR r.IsAvailable = 1)
              AND (@CheckIn IS NULL OR @CheckOut IS NULL OR NOT EXISTS (
                    SELECT 1
                    FROM BookingRooms br
                    JOIN Bookings b ON b.BookingId = br.BookingId
                    WHERE br.RoomId = r.RoomId
                      AND (b.BookingStatus = 'Confirmed'
                           OR (b.BookingStatus = 'PendingPayment'
                               AND b.BookingDate > DATEADD(MINUTE, -@Minutes, SYSDATETIME())))
                      AND b.CheckInDate < @CheckOut
                      AND b.CheckOutDate > @CheckIn))
            ORDER BY r.PricePerNight, r.RoomNumber;";

        var rooms = new List<Room>();
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@HotelId", hotelId);
        command.Parameters.AddWithValue("@OnlyAvailable", onlyAvailable ? 1 : 0);
        command.Parameters.AddWithValue("@Minutes", BookingRepository.PayWindowMinutes);
        command.Parameters.AddTyped("@CheckIn", SqlDbType.Date, checkIn?.Date);
        command.Parameters.AddTyped("@CheckOut", SqlDbType.Date, checkOut?.Date);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) rooms.Add(MapRoom(reader));
        return rooms;
    }

    public async Task<Room?> GetByIdAsync(int roomId)
    {
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand($"{SelectRoom} WHERE r.RoomId = @Id", connection);
        command.Parameters.AddWithValue("@Id", roomId);
        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapRoom(reader) : null;
    }

    public async Task<bool> RoomNumberExistsAsync(int hotelId, string roomNumber, int? excludeRoomId)
    {
        const string sql = @"SELECT COUNT(*) FROM Rooms
                             WHERE HotelId = @HotelId AND RoomNumber = @Number
                               AND (@Exclude IS NULL OR RoomId <> @Exclude);";
        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@HotelId", hotelId);
        command.Parameters.AddWithValue("@Number", roomNumber);
        command.Parameters.AddTyped("@Exclude", SqlDbType.Int, excludeRoomId);
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    public async Task<int> CreateAsync(int hotelId, RoomRequest r)
    {
        const string sql = @"
            INSERT INTO Rooms (HotelId, RoomNumber, RoomType, Capacity, PricePerNight,
                               Description, IsAvailable, ImageUrl)
            OUTPUT INSERTED.RoomId
            VALUES (@HotelId, @RoomNumber, @RoomType, @Capacity, @Price,
                    @Description, @IsAvailable, @ImageUrl);";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@HotelId", hotelId);
        AddRoomParameters(command.Parameters, r);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    public async Task<bool> UpdateAsync(int roomId, RoomRequest r)
    {
        const string sql = @"
            UPDATE Rooms
            SET RoomNumber = @RoomNumber, RoomType = @RoomType, Capacity = @Capacity,
                PricePerNight = @Price, Description = @Description,
                IsAvailable = @IsAvailable, ImageUrl = @ImageUrl
            WHERE RoomId = @RoomId;";

        await using var connection = _factory.CreateConnection();
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@RoomId", roomId);
        AddRoomParameters(command.Parameters, r);
        return await command.ExecuteNonQueryAsync() > 0;
    }

    private static void AddRoomParameters(SqlParameterCollection p, RoomRequest r)
    {
        p.AddWithValue("@RoomNumber", r.RoomNumber.Trim());
        p.AddWithValue("@RoomType", r.RoomType.Trim());
        p.AddWithValue("@Capacity", r.Capacity);
        p.AddWithValue("@Price", r.PricePerNight);
        p.AddTyped("@Description", SqlDbType.NVarChar, r.Description);
        p.AddWithValue("@IsAvailable", r.IsAvailable);
        p.AddTyped("@ImageUrl", SqlDbType.NVarChar, r.ImageUrl);
    }

    private static Room MapRoom(SqlDataReader r) => new()
    {
        RoomId = r.GetInt32(0),
        HotelId = r.GetInt32(1),
        RoomNumber = r.GetString(2),
        RoomType = r.GetString(3),
        Capacity = r.GetInt32(4),
        PricePerNight = r.GetDecimal(5),
        Description = r.GetNullableString(6),
        IsAvailable = r.GetBoolean(7),
        ImageUrl = r.GetNullableString(8)
    };
}