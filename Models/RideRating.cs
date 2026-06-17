using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartRide.Models
{
    /// <summary>
    /// Passenger's rating and optional feedback for a completed trip.
    /// One-to-one with TripModel (one rating per trip).
    /// </summary>
    public class RideRating
    {
        [Key]
        public int Rating_ID { get; set; }

        // FK → TripModel
        public int Trip_ID { get; set; }

        [ForeignKey(nameof(Trip_ID))]
        public TripModel? Trip { get; set; }

        /// <summary>Passenger who left the rating.</summary>
        public int Passenger_ID { get; set; }

        /// <summary>Driver who is being rated.</summary>
        public int Driver_ID { get; set; }

        /// <summary>1 – 5 star rating.</summary>
        [Range(1, 5)]
        public int Stars { get; set; }

        /// <summary>Optional written feedback from the passenger.</summary>
        [MaxLength(500)]
        public string? Feedback { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
