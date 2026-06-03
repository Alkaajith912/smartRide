using Microsoft.AspNetCore.Mvc;
using SmartRide.Models;
using SmartRide.Hubs;
using SmartRide.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;

namespace SmartRide.Controllers
{
    public class DriverController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IHubContext<TripHub> _hubContext;
        private readonly QrService _qrService;

        public DriverController(ApplicationDbContext context, IHubContext<TripHub> hubContext, QrService qrService)
        {
            _context = context;
            _hubContext = hubContext;
            _qrService = qrService;
        }

        // 1. Driver Dashboard
        public IActionResult Dashboard()
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return RedirectToAction("Login", "Account");

            var driver = _context.Drivers.Find(driverId);
            ViewBag.DriverName = driver?.Name ?? "Driver";

            var completedRides = _context.Trips
                .Where(t => t.Driver_ID == driverId.Value && t.Status == "Completed")
                .ToList();

            ViewBag.TotalRidesCount = completedRides.Count;

            double todayEarnings = 0;
            foreach (var r in completedRides)
            {
                if (r.BookingDate.Date == DateTime.Today && double.TryParse(r.TotalFare, out double fare))
                    todayEarnings += fare;
            }
            ViewBag.TodayEarnings = todayEarnings.ToString("0.00");

            var newRequests = _context.Trips.Where(t => t.Status == "Pending").ToList();

            ViewBag.ActiveRides = _context.Trips
                .Where(t => t.Driver_ID == driverId.Value && (t.Status == "Confirmed" || t.Status == "Started"))
                .ToList();

            return View(newRequests);
        }

        // 2. Accept Ride Request
        [HttpPost]
        public IActionResult AcceptRide(int id, double? driverLat, double? driverLng)
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                var trip = _context.Trips.Find(id);
                if (trip == null) return Json(new { success = false, message = "Ride not found" });

                var driver = _context.Drivers.Find(driverId.Value);
                if (driver == null) return Json(new { success = false, message = "Driver not found" });

                string otp = OtpService.GenerateAndStamp(trip);

                if (!string.IsNullOrEmpty(trip.SharedRideGroupId))
                {
                    var groupTrips = _context.Trips
                        .Where(t => t.SharedRideGroupId == trip.SharedRideGroupId && t.Status == "Pending")
                        .ToList();

                    foreach (var t in groupTrips)
                    {
                        t.Status = "Confirmed";
                        t.Driver_ID = driverId.Value;
                        t.OtpHash = trip.OtpHash;
                        t.OtpExpiresAt = trip.OtpExpiresAt;
                    }
                    _context.SaveChanges();

                    foreach (var t in groupTrips)
                    {
                        _hubContext.Clients.Group($"Passenger_{t.User_ID}").SendAsync("TripAccepted", new
                        {
                            tripId = t.Trip_ID,
                            status = "Confirmed",
                            otp,
                            driver = new
                            {
                                driverId = driver.DriverId,
                                name = driver.Name,
                                email = driver.Email,
                                vehicleNumber = driver.CarModel,
                                licensePlate = driver.LicenseNo,
                                profilePicture = driver.LicenseFileName,
                                lat = driverLat,
                                lng = driverLng
                            }
                        }).Wait();
                    }
                }
                else
                {
                    trip.Status = "Confirmed";
                    trip.Driver_ID = driverId.Value;
                    _context.SaveChanges();

                    _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("TripAccepted", new
                    {
                        tripId = trip.Trip_ID,
                        status = trip.Status,
                        otp,
                        driver = new
                        {
                            driverId = driver.DriverId,
                            name = driver.Name,
                            email = driver.Email,
                            vehicleNumber = driver.CarModel,
                            licensePlate = driver.LicenseNo,
                            profilePicture = driver.LicenseFileName,
                            lat = driverLat,
                            lng = driverLng
                        }
                    }).Wait();
                }

                return Json(new { success = true, message = "Ride accepted successfully!", otp });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // 2b. Start Ride
        [HttpPost]
        public IActionResult StartRide(int id, string otp)
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                var trip = _context.Trips.Find(id);
                if (trip == null) return Json(new { success = false, message = "Ride not found" });

                if (trip.Driver_ID != driverId.Value)
                    return Json(new { success = false, message = "You are not assigned to this ride" });

                if (string.IsNullOrEmpty(trip.OtpHash))
                    return Json(new { success = false, message = "OTP not generated for this ride" });

                if (!OtpService.Verify(trip, otp))
                    return Json(new { success = false, message = "Invalid or expired OTP. Please check and try again." });

                OtpService.Invalidate(trip);

                if (!string.IsNullOrEmpty(trip.SharedRideGroupId))
                {
                    var groupTrips = _context.Trips
                        .Where(t => t.SharedRideGroupId == trip.SharedRideGroupId && t.Driver_ID == driverId.Value && t.Status == "Confirmed")
                        .ToList();

                    foreach (var t in groupTrips) t.Status = "Started";
                    _context.SaveChanges();

                    foreach (var t in groupTrips)
                        _hubContext.Clients.Group($"Passenger_{t.User_ID}").SendAsync("TripStatusUpdate",
                            new { tripId = t.Trip_ID, status = "Started", timestamp = DateTime.Now }).Wait();
                }
                else
                {
                    trip.Status = "Started";
                    _context.SaveChanges();
                    _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("TripStatusUpdate",
                        new { tripId = trip.Trip_ID, status = "Started", timestamp = DateTime.Now }).Wait();
                }

                return Json(new { success = true, message = "Ride started successfully!" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // 3. Complete Ride — marks trip complete then asks passenger to pay
        [HttpPost]
        public IActionResult CompleteRide(int id)
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                var driver = _context.Drivers.Find(driverId.Value);

                var tripsToComplete = new List<TripModel>();

                var trip = _context.Trips.Find(id);
                if (trip == null) return Json(new { success = false, message = "Ride not found" });

                if (!string.IsNullOrEmpty(trip.SharedRideGroupId))
                {
                    tripsToComplete = _context.Trips
                        .Where(t => t.SharedRideGroupId == trip.SharedRideGroupId && t.Driver_ID == driverId.Value)
                        .ToList();
                }
                else
                {
                    tripsToComplete.Add(trip);
                }

                foreach (var t in tripsToComplete)
                    t.Status = "Completed";

                _context.SaveChanges();

                // Notify each passenger — send PaymentRequested so they see the payment modal
                foreach (var t in tripsToComplete)
                {
                    decimal fare = decimal.TryParse(t.TotalFare, out decimal f) ? f : 0;

                    _hubContext.Clients.Group($"Passenger_{t.User_ID}").SendAsync("PaymentRequested", new
                    {
                        tripId = t.Trip_ID,
                        amount = fare,
                        driverName = driver?.Name ?? "Driver",
                        driverUpiId = driver?.UpiId ?? "",
                        qrCodePath = driver?.QrCodePath ?? ""
                    }).Wait();
                }

                return Json(new { success = true, message = "Ride completed. Payment request sent to passenger." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // 4. Reject/Cancel Accepted Ride
        [HttpPost]
        public IActionResult RejectRide(int id)
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                var trip = _context.Trips.Find(id);
                if (trip == null) return Json(new { success = false, message = "Ride not found" });

                if (!string.IsNullOrEmpty(trip.SharedRideGroupId))
                {
                    var groupTrips = _context.Trips
                        .Where(t => t.SharedRideGroupId == trip.SharedRideGroupId && t.Driver_ID == driverId.Value)
                        .ToList();

                    foreach (var t in groupTrips) { t.Status = "Pending"; t.Driver_ID = null; }
                    _context.SaveChanges();

                    foreach (var t in groupTrips)
                        _hubContext.Clients.Group($"Passenger_{t.User_ID}").SendAsync("TripStatusUpdate",
                            new { tripId = t.Trip_ID, status = "Cancelled", timestamp = DateTime.Now }).Wait();
                }
                else
                {
                    trip.Status = "Pending";
                    trip.Driver_ID = null;
                    _context.SaveChanges();
                    _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("TripStatusUpdate",
                        new { tripId = trip.Trip_ID, status = "Cancelled", timestamp = DateTime.Now }).Wait();
                }

                return Json(new { success = true, message = "Ride returned to search queue." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // 5. Edit Profile (GET)
        [HttpGet]
        public IActionResult EditProfile()
        {
            var email = HttpContext.Session.GetString("UserEmail");
            if (string.IsNullOrEmpty(email)) return RedirectToAction("Login", "Account");

            var driver = _context.Drivers.FirstOrDefault(d => d.Email == email);
            return View(driver);
        }

        // 6. Edit Profile (POST) — saves basic fields + UPI ID + regenerates QR
        [HttpPost]
        public async Task<IActionResult> EditProfile(DriverViewModel updatedDriver)
        {
            var driver = _context.Drivers.Find(updatedDriver.DriverId);
            if (driver == null) return View(updatedDriver);

            driver.Name = updatedDriver.Name;
            driver.CarModel = updatedDriver.CarModel;
            driver.LicenseNo = updatedDriver.LicenseNo;
            driver.Experience = updatedDriver.Experience;

            // UPI — regenerate QR whenever UPI ID changes
            bool upiChanged = !string.IsNullOrWhiteSpace(updatedDriver.UpiId) &&
                              updatedDriver.UpiId != driver.UpiId;

            driver.UpiId = updatedDriver.UpiId?.Trim();

            if (upiChanged && !string.IsNullOrWhiteSpace(driver.UpiId))
            {
                try
                {
                    driver.QrCodePath = await _qrService.GenerateUpiQrAsync(
                        driver.DriverId, driver.UpiId!, driver.Name ?? "Driver");
                }
                catch
                {
                    // QR generation is non-critical — keep old path
                }
            }

            _context.SaveChanges();
            HttpContext.Session.SetString("DriverName", driver.Name ?? string.Empty);
            ViewBag.Success = "Profile updated successfully.";
            return View(driver);
        }

        // 7. Ride History
        public IActionResult RideHistory()
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return RedirectToAction("Login", "Account");

            var driver = _context.Drivers.Find(driverId);
            ViewBag.DriverName = driver?.Name ?? "Driver";

            var history = _context.Trips
                .Where(t => t.Driver_ID == driverId.Value)
                .OrderByDescending(t => t.BookingDate)
                .ToList();

            double totalEarned = history
                .Where(t => t.Status == "Completed")
                .Sum(t => { double.TryParse(t.TotalFare, out double f); return f; });

            ViewBag.TotalEarned = totalEarned.ToString("0.00");
            ViewBag.CompletedCount = history.Count(t => t.Status == "Completed");
            ViewBag.CancelledCount = history.Count(t => t.Status == "Pending" && t.Driver_ID == driverId.Value);

            return View(history);
        }

        // 8. Earnings chart data
        [HttpGet]
        public IActionResult GetEarningsStats()
        {
            var driverId = HttpContext.Session.GetInt32("DriverId");
            if (driverId == null) return Json(new { success = false });

            var dates = new List<string>();
            var earnings = new List<double>();

            for (int i = 6; i >= 0; i--)
            {
                var date = DateTime.Today.AddDays(-i);
                dates.Add(date.ToString("MMM dd"));
                var dayEarnings = _context.Trips
                    .Where(t => t.Driver_ID == driverId.Value && t.Status == "Completed" && t.BookingDate.Date == date)
                    .ToList()
                    .Sum(t => { double.TryParse(t.TotalFare, out double f); return f; });
                earnings.Add(dayEarnings);
            }

            return Json(new { dates, earnings });
        }

        // 9. Get driver QR info (called by passenger to show QR)
        [HttpGet]
        public IActionResult GetDriverQr(int driverId)
        {
            var driver = _context.Drivers.Find(driverId);
            if (driver == null) return NotFound();
            return Json(new
            {
                upiId = driver.UpiId ?? "",
                qrCodePath = driver.QrCodePath ?? "",
                driverName = driver.Name ?? "Driver"
            });
        }
    }
}
