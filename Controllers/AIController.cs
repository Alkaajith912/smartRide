using Microsoft.AspNetCore.Mvc;
using SmartRide.Models;
using SmartRide.Services;

namespace SmartRide.Controllers
{
    public class AIController : Controller
    {
        private readonly AIFareService _aiFareService;

        public AIController(AIFareService aiFareService)
        {
            _aiFareService = aiFareService;
        }

        [HttpPost]
        public async Task<IActionResult> CalculateFare([FromBody] FareRequest request)
        {
            try
            {
                var rideType = request.RideMode == "Shared" ? RideType.Shared : RideType.Private;
                
                var result = await _aiFareService.GetSmartFareAsync(
                    request.DistanceKm,
                    request.CabType,
                    request.BaseFarePerKm,
                    request.MinimumFare,
                    rideType,
                    request.SeatsRequired,
                    request.PickupLat,
                    request.PickupLng,
                    request.DropLat,
                    request.DropLng,
                    request.ActiveRidesInArea);

                return Json(new { success = true, data = result });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
    }

    public class FareRequest
    {
        public double DistanceKm { get; set; }
        public string CabType { get; set; } = "Mini";
        public decimal BaseFarePerKm { get; set; }
        public decimal MinimumFare { get; set; }
        public string RideMode { get; set; } = "Private";
        public int SeatsRequired { get; set; } = 1;
        public double PickupLat { get; set; }
        public double PickupLng { get; set; }
        public double DropLat { get; set; }
        public double DropLng { get; set; }
        public int ActiveRidesInArea { get; set; }
    }
}
