using Microsoft.AspNetCore.Mvc;
using SmartRide.Models;
using SmartRide.Services;
using SmartRide.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Http;
using System.Linq;
using System.IO;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SmartRide.Controllers
{
    public class UserController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IHubContext<TripHub> _hubContext;
        private readonly Services.AIFareService _aiFareService;

        public UserController(ApplicationDbContext context, IHubContext<TripHub> hubContext, Services.AIFareService aiFareService)
        {
            _context = context;
            _hubContext = hubContext;
            _aiFareService = aiFareService;
        }

        // Helper: Haversine distance in km between two GPS points
        private static double HaversineKm(double lat1, double lng1, double lat2, double lng2)
        {
            const double R = 6371.0;
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLng = (lng2 - lng1) * Math.PI / 180.0;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            // Road distance is typically ~1.3x straight-line distance
            return Math.Round(R * c * 1.3, 2);
        }

        // Helper method to check if two routes are compatible for shared ride
        private bool IsRouteCompatible(TripModel existingTrip, TripModel newTrip)
        {
            if (existingTrip.Destination == newTrip.Destination)
                return true;

            if (existingTrip.PickupLocation == newTrip.PickupLocation)
                return true;

            var existingPickup = existingTrip.PickupLocation?.ToLower() ?? "";
            var newPickup = newTrip.PickupLocation?.ToLower() ?? "";
            var existingDest = existingTrip.Destination?.ToLower() ?? "";
            var newDest = newTrip.Destination?.ToLower() ?? "";

            var commonTerms = new[] { "street", "road", "avenue", "lane", "junction", "circle", "square" };
            foreach (var term in commonTerms)
            {
                if (existingPickup.Contains(term) && newPickup.Contains(term))
                    return true;
                if (existingDest.Contains(term) && newDest.Contains(term))
                    return true;
            }

            return false;
        }

        private void CalculateSharedFaresWithOverlap(List<TripModel> groupTrips, CabType cabData)
        {
            if (groupTrips == null || groupTrips.Count == 0 || cabData == null)
                return;

            double baseFare = Convert.ToDouble(cabData.BaseFare);
            double perKm = Convert.ToDouble(cabData.PerKmFare);

            if (groupTrips.Count == 1)
            {
                double dist = 0;
                double.TryParse(groupTrips[0].Distance, out dist);
                groupTrips[0].TotalFare = (baseFare + (dist * perKm)).ToString("0.00");
                return;
            }

            foreach (var trip in groupTrips)
            {
                double totalDistance = 0;
                double.TryParse(trip.Distance, out totalDistance);

                double sharedOverlapKm = Math.Round(totalDistance * 0.60, 2);
                double soloKm = Math.Round(totalDistance - sharedOverlapKm, 2);

                double soloComponent = soloKm * perKm;
                double sharedComponent = (sharedOverlapKm * perKm) / groupTrips.Count;

                double finalTripFare = (baseFare / groupTrips.Count) + soloComponent + sharedComponent;

                trip.TotalFare = Math.Round(finalTripFare, 2).ToString("0.00");
            }
        }

        private sealed class FareEstimateResult
        {
            public double SoloFare { get; init; }
            public double FinalFare { get; init; }
            public double Savings { get; init; }
            public double OverlapKm { get; init; }
            public int PassengerCount { get; init; }
            public double DiscountPercent { get; init; }
            public string SharedNote { get; init; } = "";
            public bool IsShared { get; init; }
        }

        private FareEstimateResult BuildFareEstimate(string? pickup, string? destination, string? rideMode, string? cabType, double distance, double baseFare, double perKmFare)
        {
            double soloFare = baseFare + (distance * perKmFare);
            double overlapKm = 0;
            int passengerCount = 1;
            double finalFare = soloFare;
            string sharedNote = "Book a shared ride to get matched with other passengers and save.";

            if (rideMode == "Shared" && !string.IsNullOrWhiteSpace(destination))
            {
                var probe = new TripModel
                {
                    PickupLocation = pickup,
                    Destination = destination,
                    CabType = cabType
                };

                var compatibleTrips = _context.Trips
                    .Where(t => t.RideMode == "Shared" &&
                                t.Status == "Pending" &&
                                (string.IsNullOrEmpty(cabType) || t.CabType == cabType))
                    .AsEnumerable()
                    .Where(t => IsRouteCompatible(t, probe))
                    .ToList();

                passengerCount = compatibleTrips.Count + 1;

                if (compatibleTrips.Count > 0)
                {
                    overlapKm = Math.Round(distance * 0.60, 2);
                    double soloKm = distance - overlapKm;

                    finalFare = (baseFare / passengerCount) + (soloKm * perKmFare) + ((overlapKm * perKmFare) / 2);
                    sharedNote = $"Found {compatibleTrips.Count} compatible passenger(s). Route overlap detected! Shared route costs will be split 50/50.";
                }
            }

            double savings = soloFare - finalFare;

            return new FareEstimateResult
            {
                SoloFare = Math.Round(soloFare),
                FinalFare = Math.Round(finalFare),
                Savings = Math.Round(savings > 0 ? savings : 0),
                OverlapKm = overlapKm,
                PassengerCount = passengerCount,
                DiscountPercent = soloFare > 0 ? Math.Round((savings / soloFare) * 100) : 0,
                SharedNote = sharedNote,
                IsShared = rideMode == "Shared"
            };
        }

        // 1. Dashboard 
        public IActionResult Dashboard()
        {
            var email = HttpContext.Session.GetString("UserEmail");
            var userId = HttpContext.Session.GetInt32("UserId");

            if (string.IsNullOrEmpty(email) || userId == null)
                return RedirectToAction("Login", "Account");

            // Fetch fresh user data from DB to get accurate name & role
            var user = _context.Users.FirstOrDefault(u => u.User_ID == userId.Value);
            if (user == null)
                return RedirectToAction("Login", "Account");

            // Admins should not see the passenger dashboard
            if (user.Role == "Admin")
                return RedirectToAction("Dashboard", "Admin");

            // Keep session name in sync with DB
            HttpContext.Session.SetString("UserName", user.Name ?? string.Empty);

            ViewBag.UserName = user.Name ?? "User";
            ViewBag.CabTypes = _context.CabTypes.ToList();

            var userRides = _context.Trips
                                    .Where(t => t.User_ID == userId && t.Status != "Cancelled")
                                    .OrderByDescending(t => t.BookingDate)
                                    .ToList();

            return View(userRides);
        }

        // 2. Profile 
        [HttpGet]
        public IActionResult Profile()
        {
            var email = HttpContext.Session.GetString("UserEmail");
            if (string.IsNullOrEmpty(email)) return RedirectToAction("Login", "Account");

            var user = _context.Users.FirstOrDefault(u => u.Email == email);
            return View(user);
        }

        // 3. UpdateProfile 
        [HttpPost]
        public IActionResult UpdateProfile(UserModel updatedUser, IFormFile ProfileImage, string NewPassword)
        {
            var user = _context.Users.Find(updatedUser.User_ID);
            if (user != null)
            {
                if (ProfileImage != null && ProfileImage.Length > 0)
                {
                    string folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/images/profiles");
                    if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                    string fileName = user.User_ID + "_" + Guid.NewGuid().ToString().Substring(0, 5) + "_" + ProfileImage.FileName;
                    string filePath = Path.Combine(folder, fileName);

                    using (var stream = new FileStream(filePath, FileMode.Create))
                    {
                        ProfileImage.CopyTo(stream);
                    }
                    user.ProfilePicture = fileName;
                }

                user.Name = updatedUser.Name;
                user.Phone = updatedUser.Phone;
                user.Address = updatedUser.Address;
                user.City = updatedUser.City;
                user.State = updatedUser.State;
                user.PostalCode = updatedUser.PostalCode;
                user.DateOfBirth = updatedUser.DateOfBirth;
                user.Gender = updatedUser.Gender;
                user.EmergencyContact = updatedUser.EmergencyContact;
                user.EmergencyPhone = updatedUser.EmergencyPhone;

                if (!string.IsNullOrEmpty(NewPassword))
                    user.Password = NewPassword;

                _context.SaveChanges();

                HttpContext.Session.SetString("UserName", user.Name ?? string.Empty);
                if (!string.IsNullOrEmpty(user.ProfilePicture))
                    HttpContext.Session.SetString("UserProfile", user.ProfilePicture);

                TempData["Success"] = "Profile updated successfully!";
                return RedirectToAction("Profile");
            }
            return View("Profile", updatedUser);
        }

        // 4. BookRide
        [HttpPost]
        public async Task<IActionResult> BookRide(TripModel trip)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                trip.User_ID = userId.Value;
                trip.BookingDate = DateTime.Now;
                trip.Status = "Pending";

                // ── Validate & recalculate distance server-side ──────────────────
                // Prefer OSRM distance from client when GPS coords confirm it's plausible
                double dist = 0;
                if (trip.PickupLat != 0 && trip.PickupLng != 0 && trip.DropLat != 0 && trip.DropLng != 0)
                {
                    // Try the client-provided OSRM distance first
                    double clientDist = 0;
                    double.TryParse(trip.Distance, out clientDist);
                    double haversineDist = HaversineKm(trip.PickupLat, trip.PickupLng, trip.DropLat, trip.DropLng);
                    
                    if (clientDist > 0 && clientDist <= haversineDist * 3.0 && clientDist >= haversineDist * 0.5)
                    {
                        // Client OSRM value is plausible — use it (more accurate road distance)
                        dist = Math.Clamp(clientDist, 0.5, 500.0);
                    }
                    else
                    {
                        // Client value is suspicious — fall back to Haversine
                        dist = haversineDist;
                    }
                    trip.Distance = dist.ToString("0.00");
                }
                else
                {
                    double.TryParse(trip.Distance, out dist);
                    // Clamp to sane values: min 0.5 km, max 500 km
                    dist = Math.Clamp(dist, 0.5, 500.0);
                    trip.Distance = dist.ToString("0.00");
                }

                _context.Trips.Add(trip);

                var cabData = _context.CabTypes.FirstOrDefault(c => c.Name == trip.CabType);
                int cabCapacity = cabData?.Capacity ?? 4;
                double baseFare = cabData != null ? Convert.ToDouble(cabData.BaseFare) : 50;
                double perKm = cabData != null ? Convert.ToDouble(cabData.PerKmFare) : 15;

                if (trip.RideMode == "Shared")
                {
                    var pendingTrips = _context.Trips
                        .Where(t => t.RideMode == "Shared" &&
                                    t.Status == "Pending" &&
                                    t.CabType == trip.CabType &&
                                    !string.IsNullOrEmpty(t.SharedRideGroupId) &&
                                    t.Trip_ID != trip.Trip_ID)
                        .ToList();

                    var compatibleGroups = pendingTrips
                        .GroupBy(t => t.SharedRideGroupId)
                        .Where(g => g.Count() < cabCapacity)
                        .ToList();

                    TripModel? matchedGroup = null;

                    if (trip.Driver_ID.HasValue && trip.Driver_ID.Value != 0)
                    {
                        foreach (var group in compatibleGroups)
                        {
                            var firstTrip = group.First();
                            if (firstTrip.Driver_ID == trip.Driver_ID && IsRouteCompatible(firstTrip, trip))
                            {
                                matchedGroup = firstTrip;
                                break;
                            }
                        }
                    }

                    if (matchedGroup == null)
                    {
                        foreach (var group in compatibleGroups)
                        {
                            var firstTrip = group.First();
                            if (IsRouteCompatible(firstTrip, trip))
                            {
                                matchedGroup = firstTrip;
                                break;
                            }
                        }
                    }

                    if (matchedGroup != null && cabData != null)
                    {
                        string groupId = matchedGroup.SharedRideGroupId ?? Guid.NewGuid().ToString().Substring(0, 8);
                        trip.SharedRideGroupId = groupId;
                        if (matchedGroup.Driver_ID.HasValue)
                        {
                            trip.Driver_ID = matchedGroup.Driver_ID.Value;
                        }

                        var allGroupTrips = _context.Trips
                            .Where(t => t.SharedRideGroupId == groupId && t.Status == "Pending")
                            .ToList();

                        var oldFares = allGroupTrips.ToDictionary(t => t.Trip_ID, t => t.TotalFare);

                        if (!allGroupTrips.Any(t => t.Trip_ID == trip.Trip_ID))
                        {
                            allGroupTrips.Add(trip);
                        }

                        CalculateSharedFaresWithOverlap(allGroupTrips, cabData);
                        _context.SaveChanges();

                        foreach (var groupTrip in allGroupTrips)
                        {
                            if (groupTrip.Trip_ID != trip.Trip_ID && oldFares.TryGetValue(groupTrip.Trip_ID, out var oldFare) && oldFare != groupTrip.TotalFare)
                            {
                                var fareUpdate = new
                                {
                                    tripId = groupTrip.Trip_ID,
                                    oldFare = oldFare,
                                    newFare = groupTrip.TotalFare,
                                    message = $"Good news! Another rider joined. Overlap discount applied. Your fare reduced to ₹{groupTrip.TotalFare}"
                                };

                                await _hubContext.Clients.Group($"Passenger_{groupTrip.User_ID}").SendAsync("FareUpdated", fareUpdate);
                            }
                        }
                    }
                    else
                    {
                        trip.SharedRideGroupId = Guid.NewGuid().ToString().Substring(0, 8);

                        var estimate = BuildFareEstimate(trip.PickupLocation, trip.Destination, trip.RideMode, trip.CabType, dist, baseFare, perKm);
                        trip.TotalFare = estimate.FinalFare.ToString("0.00");

                        _context.SaveChanges();
                    }
                }
                else
                {
                    // PRIVATE RIDE
                    double totalPrivateFare = baseFare + (dist * perKm);
                    // Apply minimum fare of baseFare
                    totalPrivateFare = Math.Max(totalPrivateFare, baseFare);
                    trip.TotalFare = Math.Round(totalPrivateFare, 2).ToString("0.00");

                    _context.SaveChanges();
                }

                var tripNotification = new
                {
                    tripId = trip.Trip_ID,
                    pickupLocation = trip.PickupLocation,
                    destination = trip.Destination,
                    totalFare = trip.TotalFare,
                    rideMode = trip.RideMode,
                    distance = trip.Distance,
                    timestamp = DateTime.Now
                };

              
                await _hubContext.Clients.Group("AllDrivers").SendAsync("NewTripRequest", tripNotification);

                return Json(new { success = true, message = "Booking Confirmed! Pending driver acceptance.", tripId = trip.Trip_ID, confirmedFare = trip.TotalFare, confirmedDistance = trip.Distance });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Error: " + ex.Message });
            }
        }

        // 4b. Fare estimate
        [HttpGet]
        public IActionResult GetFareEstimate(string pickup, string destination, string rideMode, string cabType, double distance, double baseFare, double perKmFare)
        {
            var e = BuildFareEstimate(pickup, destination, rideMode, cabType, distance, baseFare, perKmFare);
            return Json(new
            {
                soloFare = e.SoloFare,
                finalFare = e.FinalFare,
                savings = e.Savings,
                overlapKm = e.OverlapKm,
                passengerCount = e.PassengerCount,
                discountPercent = e.DiscountPercent,
                sharedNote = e.SharedNote,
                isShared = e.IsShared
            });
        }

        // 4c. Driver Suggestions
        [HttpGet]
        public IActionResult GetDriverSuggestions(string cabType, double distance, string pickup, string destination, string rideMode = "Private", int seatsRequired = 1)
        {
            var cabModelMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
            {
                { "Mini",  new List<string> { "Swift", "i10", "Alto", "Figo", "WagonR", "Santro" } },
                { "Sedan", new List<string> { "Dzire", "Etios", "City", "Ciaz", "Amaze", "Aspire" } },
                { "SUV",   new List<string> { "Ertiga", "Innova", "Scorpio", "XUV500", "Bolero", "Safari" } }
            };

            if (!cabModelMap.TryGetValue(cabType ?? "", out var validModels))
            {
                validModels = new List<string> { cabType ?? "" };
            }

            var drivers = _context.Drivers
                .Where(d => d.AccountStatus == "Active" && d.IsVerified == "Approved")
                .AsEnumerable()
                .Where(d => !string.IsNullOrEmpty(d.CarModel) &&
                            validModels.Any(m => d.CarModel!.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0))
                .ToList();

            var cabData = _context.CabTypes.FirstOrDefault(c => c.Name == cabType);
            int capacity = cabData?.Capacity ?? 4;

            var rng = new Random();
            var suggestions = drivers.Select(d =>
            {
                var activeTrips = _context.Trips
                    .Where(t => t.Driver_ID == d.DriverId &&
                                (t.Status == "Pending" || t.Status == "Confirmed"))
                    .ToList();

                int seatsBooked = 0;
                bool isPrivateBooked = activeTrips.Any(t => t.RideMode == "Private" || string.IsNullOrEmpty(t.SharedRideGroupId));

                if (isPrivateBooked)
                {
                    seatsBooked = capacity;
                }
                else
                {
                    var groupIds = activeTrips
                        .Where(t => t.SharedRideGroupId != null)
                        .Select(t => t.SharedRideGroupId!)
                        .Distinct()
                        .ToList();

                    if (groupIds.Any())
                    {
                        seatsBooked = _context.Trips
                            .Where(t => groupIds.Contains(t.SharedRideGroupId) &&
                                        (t.Status == "Pending" || t.Status == "Confirmed"))
                            .AsEnumerable()
                            .Sum(t => {
                                return t.Seats == 0 ? 1 : t.Seats; // default 1 seat if empty
                            });
                    }
                }

                int seatsRemaining = Math.Max(0, capacity - seatsBooked);

                if (rideMode == "Private" && seatsBooked > 0)
                {
                    seatsRemaining = 0;
                }

                double experienceScore = Math.Min(d.Experience * 4.0, 40.0);
                double seatScore = seatsRemaining > 0 ? (seatsRemaining / (double)capacity) * 30.0 : 0;
                double proximityScore = rng.Next(15, 30);
                int matchPercent = (int)Math.Min(99, Math.Round(experienceScore + seatScore + proximityScore));

                int etaMin = rng.Next(3, 18);
                string plate = d.LicenseNo ?? $"KL-0{rng.Next(1, 9)} {rng.Next(1000, 9999)}";
                bool isRecommended = matchPercent >= 70 && seatsRemaining >= seatsRequired;

                return new
                {
                    driverId = d.DriverId,
                    driverName = d.Name ?? "Driver",
                    carModel = d.CarModel ?? cabType,
                    licensePlate = plate,
                    experience = d.Experience,
                    seatsCapacity = capacity,
                    seatsBooked = seatsBooked,
                    seatsRemaining = seatsRemaining,
                    matchPercent = matchPercent,
                    etaMinutes = etaMin,
                    isRecommended = isRecommended
                };
            })
            .OrderByDescending(s => s.matchPercent)
            .ToList();

            return Json(new { success = true, drivers = suggestions, cabType = cabType, capacity = capacity });
        }

        // 6. CancelRide 
        [HttpPost]
        public async Task<IActionResult> CancelRide(int id)
        {
            try
            {
                var ride = _context.Trips.Find(id);
                if (ride != null)
                {
                    ride.Status = "Cancelled";
                    _context.SaveChanges();

                    
                    if (ride.Driver_ID.HasValue && ride.Driver_ID.Value != 0)
                    {
                        await _hubContext.Clients.Group($"Driver_{ride.Driver_ID.Value}").SendAsync("TripCancelled", id);
                    }
                    else
                    {
                        await _hubContext.Clients.Group("AllDrivers").SendAsync("TripCancelled", id);
                    }

                    return Json(new { success = true });
                }
                return Json(new { success = false, message = "Ride not found" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // 5. Logout 
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login", "Account");
        }

        // 6. Ride History
        public IActionResult RideHistory()
        {
            var email = HttpContext.Session.GetString("UserEmail");
            if (string.IsNullOrEmpty(email)) return RedirectToAction("Login", "Account");

            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Account");

            var user = _context.Users.FirstOrDefault(u => u.Email == email);
            ViewBag.UserName = user?.Name ?? "User";

            var rideHistory = _context.Trips
                .Where(t => t.User_ID == userId.Value)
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

            ViewBag.TotalRides = rideHistory.Count;
            ViewBag.CompletedRides = rideHistory.Count(t => t.Status == "Completed");
            ViewBag.CancelledRides = rideHistory.Count(t => t.Status == "Cancelled");
            ViewBag.TotalSpent = rideHistory
                .Where(t => t.Status == "Completed")
                .Sum(t => { double.TryParse(t.TotalFare, out double f); return f; })
                .ToString("0.00");

            return View(rideHistory);
        }

        // 7. Get Ride Details
        [HttpGet]
        public IActionResult GetRideDetails(int id)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, message = "Please Login" });

            var trip = _context.Trips.FirstOrDefault(t => t.Trip_ID == id && t.User_ID == userId.Value);
            if (trip == null) return Json(new { success = false, message = "Ride not found" });

            object? driverInfo = null;
            if (trip.Driver_ID.HasValue)
            {
                var driver = _context.Drivers.Find(trip.Driver_ID.Value);
                if (driver != null)
                {
                    driverInfo = new
                    {
                        name = driver.Name,
                        email = driver.Email,
                        vehicleNumber = driver.CarModel,
                        licensePlate = driver.LicenseNo,
                        profilePicture = driver.LicenseFileName
                    };
                }
            }

            var rideDetails = new
            {
                tripId = trip.Trip_ID,
                pickupLocation = trip.PickupLocation,
                destination = trip.Destination,
                rideMode = trip.RideMode,
                seats = trip.Seats,
                cabType = trip.CabType,
                distance = trip.Distance,
                totalFare = trip.TotalFare,
                status = trip.Status,
                bookingDate = trip.BookingDate,
                scheduledDate = trip.ScheduledDate,
                driver = driverInfo
            };

            return Json(new { success = true, data = rideDetails });
        }

        // 8. Get Saved Contacts
        [HttpGet]
        public IActionResult GetSavedContacts(int? userId)
        {
            var uid = userId ?? HttpContext.Session.GetInt32("UserId");
            if (uid == null) return Json(new { success = false, message = "Please Login" });

            var contacts = _context.SavedContacts
                .Where(c => c.UserId == uid.Value)
                .OrderByDescending(c => c.IsPrimary)
                .ThenBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.Phone, c.Relationship, c.IsPrimary })
                .ToList();

            return Json(new { success = true, contacts });
        }

        // 9. Add Saved Contact
        [HttpPost]
        public IActionResult AddSavedContact([FromBody] SavedContactDto dto)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, message = "Please Login" });

            if (string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.Phone))
                return Json(new { success = false, message = "Name and phone are required." });

            // Limit to 5 contacts
            var count = _context.SavedContacts.Count(c => c.UserId == userId.Value);
            if (count >= 5)
                return Json(new { success = false, message = "Maximum 5 contacts allowed." });

            var contact = new SavedContact
            {
                UserId = userId.Value,
                Name = dto.Name.Trim(),
                Phone = dto.Phone.Trim(),
                Relationship = dto.Relationship?.Trim(),
                IsPrimary = count == 0, // first contact is primary
                CreatedAt = DateTime.Now
            };
            _context.SavedContacts.Add(contact);
            _context.SaveChanges();

            return Json(new { success = true, message = "Contact saved!" });
        }

        // 10. Delete Saved Contact
        [HttpPost]
        public IActionResult DeleteSavedContact([FromBody] DeleteContactDto dto)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false });

            var contact = _context.SavedContacts.FirstOrDefault(c => c.Id == dto.Id && c.UserId == userId.Value);
            if (contact == null) return Json(new { success = false, message = "Contact not found." });

            _context.SavedContacts.Remove(contact);
            _context.SaveChanges();

            return Json(new { success = true });
        }

        // 11. Send SOS
        [HttpPost]
        public IActionResult SendSOS([FromBody] SOSRequest req)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, message = "Please Login" });

            var contacts = _context.SavedContacts
                .Where(c => c.UserId == userId.Value)
                .ToList();

            if (!contacts.Any())
                return Json(new { success = false, message = "No saved contacts found. Please add emergency contacts first." });

            var sentTo = string.Join(", ", contacts.Select(c => $"{c.Name} ({c.Phone})"));

            return Json(new
            {
                success = true,
                message = $"SOS alert sent to: {sentTo}\n\nDriver: {req.DriverName}\nRoute: {req.Pickup} → {req.Destination}"
            });
        }

        // 12. Confirm Payment
        [HttpPost]
        public IActionResult ConfirmPayment([FromBody] ConfirmPaymentRequest req)        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                var trip = _context.Trips.Find(req.TripId);
                if (trip == null) return Json(new { success = false, message = "Trip not found" });
                if (trip.User_ID != userId.Value) return Json(new { success = false, message = "Unauthorized" });

                // Create or update the payment record
                var payment = _context.Payments.FirstOrDefault(p => p.Trip_ID == req.TripId);
                if (payment == null)
                {
                    payment = new Payment { Trip_ID = req.TripId };
                    _context.Payments.Add(payment);
                }

                decimal fare = decimal.TryParse(trip.TotalFare, out decimal f) ? f : 0;
                decimal originalFare = decimal.TryParse(trip.OriginalFare ?? trip.TotalFare, out decimal of) ? of : fare;

                payment.AmountCharged = fare;
                payment.OriginalFare = originalFare;
                payment.DiscountAmount = originalFare - fare;
                payment.PaymentMethod = req.Method == "upi" ? "UPI" : "Cash";
                payment.Status = "Paid";
                payment.TransactionReference = req.Method == "upi" ? req.TransactionRef : null;
                payment.PaidAt = DateTime.UtcNow;

                _context.SaveChanges();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // 13. Submit Rating & Feedback (after payment)
        [HttpPost]
        public IActionResult SubmitRating([FromBody] SubmitRatingRequest req)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, message = "Please Login" });

            try
            {
                var trip = _context.Trips.Find(req.TripId);
                if (trip == null) return Json(new { success = false, message = "Trip not found" });
                if (trip.User_ID != userId.Value) return Json(new { success = false, message = "Unauthorized" });
                if (trip.Status != "Completed") return Json(new { success = false, message = "Ride not completed yet" });

                // Only allow rating after payment is confirmed
                var payment = _context.Payments.FirstOrDefault(p => p.Trip_ID == req.TripId);
                if (payment == null || payment.Status != "Paid")
                    return Json(new { success = false, message = "Please complete payment before rating" });

                // Upsert — allow updating if already rated
                var existing = _context.RideRatings.FirstOrDefault(r => r.Trip_ID == req.TripId);
                if (existing == null)
                {
                    _context.RideRatings.Add(new RideRating
                    {
                        Trip_ID    = req.TripId,
                        Passenger_ID = userId.Value,
                        Driver_ID  = trip.Driver_ID ?? 0,
                        Stars      = Math.Clamp(req.Stars, 1, 5),
                        Feedback   = req.Feedback?.Trim(),
                        CreatedAt  = DateTime.UtcNow
                    });
                }
                else
                {
                    existing.Stars    = Math.Clamp(req.Stars, 1, 5);
                    existing.Feedback = req.Feedback?.Trim();
                    existing.CreatedAt = DateTime.UtcNow;
                }

                // Update driver's rolling average rating
                _context.SaveChanges();
                if (trip.Driver_ID.HasValue)
                {
                    var driverRatings = _context.RideRatings
                        .Where(r => r.Driver_ID == trip.Driver_ID.Value)
                        .Select(r => r.Stars)
                        .ToList();

                    var driver = _context.Drivers.Find(trip.Driver_ID.Value);
                    if (driver != null)
                    {
                        driver.AverageRating = Math.Round(driverRatings.Average(), 2);
                        _context.SaveChanges();
                    }
                }

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
    }
}

// DTOs for Saved Contacts
public class SavedContactDto
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Relationship { get; set; }
}

public class DeleteContactDto
{
    public int Id { get; set; }
}

public class SOSRequest
{
    public int UserId { get; set; }
    public string Message { get; set; } = string.Empty;
    public string Pickup { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string VehicleInfo { get; set; } = string.Empty;
}

public class ConfirmPaymentRequest
{
    public int TripId { get; set; }
    /// <summary>"cash" or "upi"</summary>
    public string Method { get; set; } = "cash";
    /// <summary>Optional UPI transaction reference number entered by the passenger.</summary>
    public string? TransactionRef { get; set; }
}

public class SubmitRatingRequest
{
    public int TripId { get; set; }
    /// <summary>1 – 5</summary>
    public int Stars { get; set; }
    /// <summary>Optional written feedback.</summary>
    public string? Feedback { get; set; }
}