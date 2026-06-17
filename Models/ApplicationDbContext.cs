using Microsoft.EntityFrameworkCore; 
using SmartRide.Models;

namespace SmartRide.Models
{

    public class ApplicationDbContext : DbContext
    {
      
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<UserModel> Users { get; set; }

        
        public DbSet<DriverViewModel> Drivers { get; set; }

        public DbSet<CabType> CabTypes { get; set; }
        public DbSet<TripModel> Trips { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<RideRating> RideRatings { get; set; }
        public DbSet<SavedContact> SavedContacts { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // One trip → one payment (optional until ride completes)
            modelBuilder.Entity<TripModel>()
                .HasOne(t => t.Payment)
                .WithOne(p => p.Trip)
                .HasForeignKey<Payment>(p => p.Trip_ID)
                .OnDelete(DeleteBehavior.Cascade);

            // One trip → one rating (optional, submitted after payment)
            modelBuilder.Entity<TripModel>()
                .HasOne(t => t.Rating)
                .WithOne(r => r.Trip)
                .HasForeignKey<RideRating>(r => r.Trip_ID)
                .OnDelete(DeleteBehavior.Cascade);

            // Seed default Admin user
            modelBuilder.Entity<UserModel>().HasData(new UserModel
            {
                User_ID = 1,
                Name = "System Admin",
                Email = "admin@smartride.com",
                Phone = "1234567890",
                Role = "Admin",
                Password = "admin", // Simple password for testing
                Address = "SmartRide HQ",
                ProfilePicture = ""
            });

            // Seed default Cab Types
            modelBuilder.Entity<CabType>().HasData(
                new CabType { Id = 1, Name = "Mini", BaseFare = 50, PerKmFare = 10, Capacity = 4, Status = "Active" },
                new CabType { Id = 2, Name = "Sedan", BaseFare = 80, PerKmFare = 15, Capacity = 4, Status = "Active" },
                new CabType { Id = 3, Name = "SUV", BaseFare = 120, PerKmFare = 20, Capacity = 6, Status = "Active" }
            );
        }
    }
}