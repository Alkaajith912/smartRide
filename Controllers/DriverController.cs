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
            ViewBag.DriverId = driverId.Value;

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
            ViewBag.AverageRating = driver?.AverageRating.ToString("0.0") ?? "N/A";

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

                string otp = OtpService.Generate(trip.Trip_ID);

                if (!string.IsNullOrEmpty(trip.SharedRideGroupId))
                {
                    var groupTrips = _context.Trips
                        .Where(t => t.SharedRideGroupId == trip.SharedRideGroupId && t.Status == "Pending")
                        .ToList();

                    foreach (var t in groupTrips)
                    {
                        t.Status = "Confirmed";
                        t.Driver_ID = driverId.Value;
                        // Register the same OTP for every trip in the group
                        // so any passenger in the group can verify it
                        if (t.Trip_ID != trip.Trip_ID)
                            OtpService.Generate(t.Trip_ID);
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

                if (!OtpService.Verify(trip.Trip_ID, otp))
                    return Json(new { success = false, message = "Invalid or expired OTP. Please check and try again." });

                OtpService.Invalidate(trip.Trip_ID);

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
        public IActionResult CompleteRide(int id, string paymentMethod = "Cash", string? transactionRef = null)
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

                string normalizedMethod = (paymentMethod?.ToLower() == "upi") ? "UPI" : "Cash";

                foreach (var t in tripsToComplete)
                {
                    t.Status = "Completed";

                    // Create payment record immediately from driver's selection
                    decimal fare = decimal.TryParse(t.TotalFare, out decimal f) ? f : 0;
                    decimal origFare = decimal.TryParse(t.OriginalFare ?? t.TotalFare, out decimal of) ? of : fare;

                    var existingPayment = _context.Payments.FirstOrDefault(p => p.Trip_ID == t.Trip_ID);
                    if (existingPayment == null)
                    {
                        _context.Payments.Add(new Payment
                        {
                            Trip_ID = t.Trip_ID,
                            AmountCharged = fare,
                            OriginalFare = origFare,
                            DiscountAmount = origFare - fare,
                            PaymentMethod = normalizedMethod,
                            Status = "Paid",
                            TransactionReference = string.IsNullOrWhiteSpace(transactionRef) ? null : transactionRef,
                            PaidAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        existingPayment.PaymentMethod = normalizedMethod;
                        existingPayment.Status = "Paid";
                        existingPayment.TransactionReference = string.IsNullOrWhiteSpace(transactionRef) ? null : transactionRef;
                        existingPayment.PaidAt = DateTime.UtcNow;
                    }
                }

                _context.SaveChanges();

                // Notify passenger — PaymentRequested lets them confirm on their side
                foreach (var t in tripsToComplete)
                {
                    decimal fare = decimal.TryParse(t.TotalFare, out decimal f2) ? f2 : 0;

                    _hubContext.Clients.Group($"Passenger_{t.User_ID}").SendAsync("PaymentRequested", new
                    {
                        tripId = t.Trip_ID,
                        amount = fare,
                        driverName = driver?.Name ?? "Driver",
                        driverUpiId = driver?.UpiId ?? "",
                        qrCodePath = driver?.QrCodePath ?? "",
                        paymentMethod = normalizedMethod
                    }).Wait();
                }

                return Json(new { success = true, message = "Ride completed. Payment recorded." });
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

            string? newUpi = updatedDriver.UpiId?.Trim();
            driver.UpiId = newUpi;

            // Regenerate QR whenever a UPI ID is present — covers first save AND re-save
            if (!string.IsNullOrWhiteSpace(newUpi))
            {
                try
                {
                    driver.QrCodePath = await _qrService.GenerateUpiQrAsync(
                        driver.DriverId, newUpi, driver.Name ?? "Driver");
                    ViewBag.Success = "Profile updated and QR code generated!";
                }
                catch (Exception ex)
                {
                    ViewBag.QrError = "QR generation failed: " + ex.Message;
                    ViewBag.Success = "Profile saved (QR generation failed — check internet connection).";
                }
            }
            else
            {
                // UPI cleared — remove QR path too
                driver.QrCodePath = null;
                ViewBag.Success = "Profile updated successfully.";
            }

            _context.SaveChanges();
            HttpContext.Session.SetString("DriverName", driver.Name ?? string.Empty);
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
                .Select(t => new
                {
                    Trip = t,
                    Payment = _context.Payments.FirstOrDefault(p => p.Trip_ID == t.Trip_ID),
                    Rating  = _context.RideRatings.FirstOrDefault(r => r.Trip_ID == t.Trip_ID)
                })
                .ToList()
                .Select(x => { x.Trip.Payment = x.Payment; x.Trip.Rating = x.Rating; return x.Trip; })
                .ToList();

            double totalEarned = history
                .Where(t => t.Status == "Completed")
                .Sum(t => { double.TryParse(t.TotalFare, out double f); return f; });

            ViewBag.TotalEarned = totalEarned.ToString("0.00");
            ViewBag.CompletedCount = history.Count(t => t.Status == "Completed");
            ViewBag.CancelledCount = history.Count(t => t.Status == "Cancelled");
            ViewBag.PaidCount = history.Count(t => t.Payment != null && t.Payment.Status == "Paid");

            var ratedTrips = history.Where(t => t.Rating != null).ToList();
            ViewBag.AvgRating = ratedTrips.Any()
                ? ratedTrips.Average(t => t.Rating!.Stars).ToString("0.0")
                : "—";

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
