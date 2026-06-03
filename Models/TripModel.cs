using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartRide.Models
{
    public class TripModel
    {
        [Key]
        public int Trip_ID { get; set; }
        public int User_ID { get; set; }
        public string? PickupLocation { get; set; }
        public string? Destination { get; set; }
        public string? RideMode { get; set; }
        public int Seats { get; set; }
        public string? CabType { get; set; }
        public string Status { get; set; } = "Pending";
        public DateTime BookingDate { get; set; } = DateTime.Now;
        public DateTime? ScheduledDate { get; set; }
        public string? Distance { get; set; }
        public string? TotalFare { get; set; }
        public string? OriginalFare { get; set; }
        public int? Driver_ID { get; set; }
        public string? SharedRideGroupId { get; set; }

        // OTP is never stored in plain text.
        // Store a SHA-256 hash and an expiry so the raw code cannot be
        // recovered from the database.
        public string? OtpHash { get; set; }
        public DateTime? OtpExpiresAt { get; set; }

        // GPS coordinates for precise fare calculation and driver matching
        public double PickupLat { get; set; }
        public double PickupLng { get; set; }
        public double DropLat { get; set; }
        public double DropLng { get; set; }

        // Navigation property – one trip has one payment record
        public Payment? Payment { get; set; }
    }
}