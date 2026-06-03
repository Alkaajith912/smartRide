using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SmartRide.Hubs;
using SmartRide.Models;

namespace SmartRide.Controllers.Api
{
    [ApiController]
    [Route("api/[controller]")]
    public class TripsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly IHubContext<TripHub> _hubContext;

        public TripsController(ApplicationDbContext context, IHubContext<TripHub> hubContext)
        {
            _context = context;
            _hubContext = hubContext;
        }

        // POST /api/trips - Passenger creates a new trip request
        [HttpPost]
        public async Task<IActionResult> CreateTrip([FromBody] TripModel trip)
        {
            try
            {
                // Validate input
                if (trip == null)
                {
                    return BadRequest(new { success = false, message = "Trip data is required" });
                }

                // Set initial status
                trip.Status = "Pending";
                trip.BookingDate = DateTime.Now;

                // Save to database
                _context.Trips.Add(trip);
                await _context.SaveChangesAsync();

                // Prepare trip data for notification
                var tripNotification = new
                {
                    tripId = trip.Trip_ID,
                    userId = trip.User_ID,
                    pickupLocation = trip.PickupLocation,
                    destination = trip.Destination,
                    distance = trip.Distance,
                    totalFare = trip.TotalFare,
                    rideMode = trip.RideMode,
                    seats = trip.Seats,
                    cabType = trip.CabType,
                    scheduledDate = trip.ScheduledDate,
                    status = trip.Status,
                    bookingDate = trip.BookingDate
                };

                // Notify all drivers about new trip request
                await _hubContext.Clients.Group("AllDrivers").SendAsync("NewTripRequest", tripNotification);

                return Ok(new { success = true, tripId = trip.Trip_ID, message = "Trip created successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // PATCH /api/trips/{id}/accept - Driver accepts a trip
        [HttpPatch("{id}/accept")]
        public async Task<IActionResult> AcceptTrip(int id, [FromBody] DriverAcceptRequest request)
        {
            try
            {
                var trip = await _context.Trips.FindAsync(id);
                if (trip == null)
                {
                    return NotFound(new { success = false, message = "Trip not found" });
                }

                if (trip.Status != "Pending")
                {
                    return BadRequest(new { success = false, message = "Trip is no longer pending" });
                }

                // Update trip status and assign driver
                trip.Status = "Accepted";
                trip.Driver_ID = request.DriverId;

                await _context.SaveChangesAsync();

                // Get driver details
                var driver = await _context.Drivers.FindAsync(request.DriverId);
                
                // Prepare trip data for passenger notification
                var tripNotification = new
                {
                    tripId = trip.Trip_ID,
                    status = trip.Status,
                    driver = driver != null ? new
                    {
                        driverId = driver.DriverId,
                        name = driver.Name,
                        email = driver.Email,
                        vehicleNumber = driver.CarModel,
                        licensePlate = driver.LicenseNo,
                        profilePicture = driver.LicenseFileName
                    } : null
                };

                // Notify passenger about trip acceptance
                await _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("TripAccepted", tripNotification);

                return Ok(new { success = true, message = "Trip accepted successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // PATCH /api/trips/{id}/decline - Driver declines a trip
        [HttpPatch("{id}/decline")]
        public async Task<IActionResult> DeclineTrip(int id, [FromBody] DriverDeclineRequest request)
        {
            try
            {
                var trip = await _context.Trips.FindAsync(id);
                if (trip == null)
                {
                    return NotFound(new { success = false, message = "Trip not found" });
                }

                if (trip.Status != "Pending")
                {
                    return BadRequest(new { success = false, message = "Trip is no longer pending" });
                }

                // Notify passenger about trip decline
                var tripNotification = new
                {
                    tripId = trip.Trip_ID,
                    status = "Declined",
                    reason = request.Reason ?? "Driver declined the trip"
                };

                await _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("TripDeclined", tripNotification);

                return Ok(new { success = true, message = "Trip declined successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // PATCH /api/trips/{id}/status - Update trip status (Started, Arrived, Completed, Cancelled)
        [HttpPatch("{id}/status")]
        public async Task<IActionResult> UpdateTripStatus(int id, [FromBody] UpdateStatusRequest request)
        {
            try
            {
                var trip = await _context.Trips.FindAsync(id);
                if (trip == null)
                {
                    return NotFound(new { success = false, message = "Trip not found" });
                }

                trip.Status = request.Status;
                await _context.SaveChangesAsync();

                // Notify passenger about status update
                var tripNotification = new
                {
                    tripId = trip.Trip_ID,
                    status = trip.Status,
                    timestamp = DateTime.Now
                };

                await _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("TripStatusUpdate", tripNotification);

                return Ok(new { success = true, message = "Trip status updated successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // POST /api/trips/{id}/location - Driver sends location update
        [HttpPost("{id}/location")]
        public async Task<IActionResult> SendLocationUpdate(int id, [FromBody] LocationUpdateRequest request)
        {
            try
            {
                var trip = await _context.Trips.FindAsync(id);
                if (trip == null)
                {
                    return NotFound(new { success = false, message = "Trip not found" });
                }

                // Send location update to passenger
                var locationData = new
                {
                    tripId = trip.Trip_ID,
                    latitude = request.Latitude,
                    longitude = request.Longitude,
                    timestamp = DateTime.Now
                };

                await _hubContext.Clients.Group($"Passenger_{trip.User_ID}").SendAsync("DriverLocationUpdate", locationData);

                return Ok(new { success = true, message = "Location update sent successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
    }

    // Request models
    public class DriverAcceptRequest
    {
        public int DriverId { get; set; }
    }

    public class DriverDeclineRequest
    {
        public string? Reason { get; set; }
    }

    public class UpdateStatusRequest
    {
        public string Status { get; set; } = string.Empty;
    }

    public class LocationUpdateRequest
    {
        public decimal Latitude { get; set; }
        public decimal Longitude { get; set; }
    }
}
