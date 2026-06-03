using Microsoft.AspNetCore.Mvc;
using SmartRide.Models;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace SmartRide.Controllers
{
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AdminController(ApplicationDbContext context)
        {
            _context = context;
        }

        private bool IsAdmin()
        {
            var email = HttpContext.Session.GetString("UserEmail");
            var name = HttpContext.Session.GetString("UserName");
            return name != null && _context.Users.Any(u => u.Email == email && u.Role == "Admin");
        }

        // --- DASHBOARD ---
        public IActionResult Dashboard()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            int passengerCount = _context.Users.Count(u => u.Role == "Passenger");
            int driverCount = _context.Drivers.Count();

            ViewBag.TotalUsers = passengerCount + driverCount;
            ViewBag.ActiveDrivers = _context.Drivers.Count(d => d.AccountStatus == "Active");
            ViewBag.PendingRequests = _context.Drivers.Count(d => d.IsVerified == "Pending");
            ViewBag.DailyRides = _context.Trips.Count(t => t.BookingDate.Date == DateTime.Today);

            var pendingDrivers = _context.Drivers
                                         .Where(d => d.IsVerified == "Pending")
                                         .ToList();

            return View(pendingDrivers);
        }

        // --- DRIVER MANAGEMENT ---
        public IActionResult ApproveDriver(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var driver = _context.Drivers.Find(id);
            if (driver != null)
            {
                driver.IsVerified = "Approved";
                driver.AccountStatus = "Active";
                _context.SaveChanges();
            }
            return RedirectToAction("Dashboard");
        }

        public IActionResult RejectDriver(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var driver = _context.Drivers.Find(id);
            if (driver != null)
            {
                driver.IsVerified = "Rejected";
                driver.AccountStatus = "Inactive";
                _context.SaveChanges();
            }
            return RedirectToAction("Dashboard");
        }

        public IActionResult Drivers()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var allDrivers = _context.Drivers.ToList();
            return View(allDrivers);
        }

        public IActionResult DeleteDriver(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var driver = _context.Drivers.Find(id);
            if (driver != null)
            {
                _context.Drivers.Remove(driver);
                _context.SaveChanges();
            }
            return RedirectToAction("Drivers");
        }

        // --- PASSENGER MANAGEMENT ---
        public IActionResult Passengers()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var passengers = _context.Users.Where(u => u.Role == "Passenger").ToList();
            return View(passengers);
        }

        // --- CAB TYPES MANAGEMENT ---
        public IActionResult CabTypes()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var cabList = _context.CabTypes.ToList();
            return View(cabList);
        }

        [HttpPost]
        public IActionResult AddCabType(CabType model)
        {
            if (ModelState.IsValid)
            {
                model.Status = "Active";
                _context.CabTypes.Add(model);
                _context.SaveChanges();
                return RedirectToAction("CabTypes");
            }
            return View("CabTypes", _context.CabTypes.ToList());
        }

        public IActionResult EditCabType(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var cab = _context.CabTypes.Find(id);
            if (cab == null) return NotFound();
            return View(cab);
        }

        [HttpPost]
        public IActionResult EditCabType(CabType model)
        {
            if (ModelState.IsValid)
            {
                _context.CabTypes.Update(model);
                _context.SaveChanges();
                return RedirectToAction("CabTypes");
            }
            return View(model);
        }

        public IActionResult ToggleCabStatus(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var cab = _context.CabTypes.Find(id);
            if (cab != null)
            {
                cab.Status = (cab.Status == "Active") ? "Disabled" : "Active";
                _context.SaveChanges();
            }
            return RedirectToAction("CabTypes");
        }

        public IActionResult DeleteCabType(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var cab = _context.CabTypes.Find(id);
            if (cab != null)
            {
                _context.CabTypes.Remove(cab);
                _context.SaveChanges();
            }
            return RedirectToAction("CabTypes");
        }

        // --- RIDE LOGS & EXPORT ---
        public IActionResult RideLogs()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var allTrips = _context.Trips.OrderByDescending(t => t.BookingDate).ToList();

           
            var driverNames = _context.Drivers
                .ToDictionary(d => d.DriverId, d => d.Name);
            ViewBag.DriverNames = driverNames;

            return View(allTrips);
        }

        public IActionResult ExportRideLogsCsv()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            var trips = _context.Trips.OrderBy(t => t.BookingDate).ToList();
            var csvLines = new List<string>
            {
                "Trip_ID,Pickup,Destination,Driver_ID,CabType,RideMode,Distance,TotalFare,Status,BookingDate"
            };
            foreach (var t in trips)
            {
                var line = $"{t.Trip_ID},\"{t.PickupLocation}\",\"{t.Destination}\",{(t.Driver_ID.HasValue ? t.Driver_ID.Value.ToString() : "")} ,{t.CabType},{t.RideMode},{t.Distance},{t.TotalFare},{t.Status},{t.BookingDate:O}";
                csvLines.Add(line);
            }
            var csvContent = string.Join("\n", csvLines);
            var bytes = System.Text.Encoding.UTF8.GetBytes(csvContent);
            return File(bytes, "text/csv", "RideLogs.csv");
        }

        // --- STATS API FOR CHART ---
        [HttpGet]
        public IActionResult GetRideStats()
        {
            var dates = new List<string>();
            var rideCounts = new List<int>();

            for (int i = 6; i >= 0; i--)
            {
                var date = DateTime.Today.AddDays(-i);
                dates.Add(date.ToString("MMM dd"));

                int dailyRides = _context.Trips
                    .Count(t => t.BookingDate.Date == date);

                rideCounts.Add(dailyRides);
            }

            return Json(new { dates = dates, counts = rideCounts });
        }
    }
}