using System.Security.Claims;
using System.Text;
using HotelHub.API.Data;
using HotelHub.API.Endpoints;
using HotelHub.API.Middleware;
using HotelHub.API.Models;
using HotelHub.API.Repositories;
using HotelHub.API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// =====================================================
// PART 1: SERVICES ("hire the staff")
// =====================================================
builder.Services.AddOpenApi();

// --- Data access (ADO.NET) ---
builder.Services.AddSingleton<DbConnectionFactory>();
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<HotelRepository>();
builder.Services.AddScoped<RoomRepository>();
builder.Services.AddScoped<BookingRepository>();
builder.Services.AddScoped<PaymentRepository>();
builder.Services.AddScoped<StatsRepository>();

// --- Services ---
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddSingleton<FakePaymentGateway>();

// --- Authentication: "how do we check the badge?" ---
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
            ClockSkew = TimeSpan.Zero,
            NameClaimType = ClaimTypes.Name,
            RoleClaimType = ClaimTypes.Role
        };
    });

// --- Authorization: "who may enter which room?" ---
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", p => p.RequireRole(Roles.Admin));
    options.AddPolicy("ManagerOrAdmin", p => p.RequireRole(Roles.HotelManager, Roles.Admin));
    options.AddPolicy("CustomerOnly", p => p.RequireRole(Roles.Customer));
});

// --- CORS: lets a frontend served from another address call the API ---
builder.Services.AddCors(options =>
    options.AddPolicy("Frontend", p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

// Create the fixed Admin + demo data if they do not exist
await DataSeeder.SeedAsync(app.Services);

// =====================================================
// PART 2: MIDDLEWARE PIPELINE (ORDER MATTERS!)
// =====================================================
app.UseGlobalExceptionHandling();   // 1. catch every error below
app.UseRequestLogging();            // 2. log every request
app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseDefaultFiles();              // serves wwwroot/index.html (our frontend, later)
app.UseStaticFiles();               // serves wwwroot/css, js, images
app.UseAuthentication();            // 3. read the token
app.UseAuthorization();             // 4. check roles

// =====================================================
// PART 3: ENDPOINTS
// =====================================================
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/api/health", () => Results.Ok(new { status = "HotelHub API is running" }));

app.MapAuthEndpoints();
app.MapHotelEndpoints();
app.MapBookingEndpoints();
app.MapManagerEndpoints();
app.MapAdminEndpoints();

app.Run();