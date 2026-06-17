using Microsoft.EntityFrameworkCore;
using SmartRide.Models;
using SmartRide.Services;
using SmartRide.Hubs;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

// 1. Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    // Enable anti-forgery token validation
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddSignalR();

// Register FareCalculator service
builder.Services.AddScoped<FareCalculator>();

// Register BookingService (advanced shared-ride, AI fare, concurrency-safe booking logic)
builder.Services.AddScoped<IBookingService, BookingService>();

// Register AIFareService with HttpClient
builder.Services.AddHttpClient<AIFareService>();

// Register QrService
builder.Services.AddScoped<QrService>();

// 2. Database Connection & DbContext Registration
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// 3. Session Management with Security
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always; // HTTPS only
    options.Cookie.SameSite = SameSiteMode.Strict; // CSRF protection
});

// 4. Data Protection for sensitive data encryption
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(@"./keys"))
    .SetApplicationName("SmartRide");

// 5. HttpContextAccessor Registration 
builder.Services.AddHttpContextAccessor();

// 6. Add CORS policy (configure as needed)
builder.Services.AddCors(options =>
{
    options.AddPolicy("SmartRidePolicy", policy =>
    {
        policy.WithOrigins("https://yourdomain.com") // Update with your domain
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

// Security Headers Middleware
app.Use(async (context, next) =>
{
    // Prevent clickjacking
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    
    // Prevent MIME type sniffing
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    
    // XSS Protection
    context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");
    
    // Referrer Policy
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    
    // Content Security Policy
    context.Response.Headers.Append("Content-Security-Policy", 
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline' 'unsafe-eval' https://cdn.jsdelivr.net https://unpkg.com; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://cdn.jsdelivr.net; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data: https:; " +
        "connect-src 'self' wss: https:;");
    
    // Permissions Policy
    context.Response.Headers.Append("Permissions-Policy", 
        "geolocation=(self), microphone=(), camera=()");
    
    await next();
});

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Use CORS
app.UseCors("SmartRidePolicy");

// Use Session 
app.UseSession();

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHub<TripHub>("/tripHub");

app.Run();