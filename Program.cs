using Microsoft.EntityFrameworkCore;
using SmartRide.Models;
using SmartRide.Services;
using SmartRide.Hubs;

var builder = WebApplication.CreateBuilder(args);

// 1. Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddSignalR();

// Register FareCalculator service
builder.Services.AddScoped<FareCalculator>();

// Register BookingService (advanced shared-ride, AI fare, concurrency-safe booking logic)
builder.Services.AddScoped<IBookingService, BookingService>();

// Register AIFareService with HttpClient
builder.Services.AddHttpClient<AIFareService>();

// Register QrService
builder.Services.AddHttpClient();
builder.Services.AddScoped<QrService>();

// 2. Database Connection & DbContext Registration
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// 3. Session Management
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// 4. HttpContextAccessor Registration 
builder.Services.AddHttpContextAccessor();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// 5. Use Session 
app.UseSession();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHub<TripHub>("/tripHub");

app.Run();