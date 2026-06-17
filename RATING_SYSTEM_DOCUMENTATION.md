# SmartRide Rating System Documentation

## Overview
The SmartRide application now includes a comprehensive rating and feedback system that allows passengers to rate their completed rides. This document provides details about the database structure, implementation, and how ratings are displayed throughout the application.

## Database Schema

### RideRatings Table

The `RideRatings` table stores passenger ratings and feedback for completed trips.

**Table Structure:**
```sql
CREATE TABLE RideRatings (
    Rating_ID INT PRIMARY KEY IDENTITY(1,1),
    Trip_ID INT NOT NULL,
    Passenger_ID INT NOT NULL,
    Driver_ID INT NOT NULL,
    Stars INT NOT NULL CHECK (Stars >= 1 AND Stars <= 5),
    Feedback NVARCHAR(500) NULL,
    CreatedAt DATETIME2 NOT NULL,
    CONSTRAINT FK_RideRatings_Trips FOREIGN KEY (Trip_ID) REFERENCES Trips(Trip_ID) ON DELETE CASCADE
);

CREATE UNIQUE INDEX IX_RideRatings_Trip_ID ON RideRatings(Trip_ID);
```

**Column Descriptions:**
- `Rating_ID`: Primary key, auto-incrementing identifier
- `Trip_ID`: Foreign key to Trips table (one-to-one relationship)
- `Passenger_ID`: ID of the passenger who submitted the rating
- `Driver_ID`: ID of the driver being rated
- `Stars`: Rating value from 1 to 5 stars
- `Feedback`: Optional text feedback (max 500 characters)
- `CreatedAt`: Timestamp when the rating was submitted

## Entity Models

### RideRating.cs
```csharp
public class RideRating
{
    [Key]
    public int Rating_ID { get; set; }
    
    public int Trip_ID { get; set; }
    
    [ForeignKey(nameof(Trip_ID))]
    public TripModel? Trip { get; set; }
    
    public int Passenger_ID { get; set; }
    public int Driver_ID { get; set; }
    
    [Range(1, 5)]
    public int Stars { get; set; }
    
    [MaxLength(500)]
    public string? Feedback { get; set; }
    
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

### TripModel Navigation Property
The `TripModel` class includes a navigation property for the rating:
```csharp
public RideRating? Rating { get; set; }
```

### DriverViewModel Average Rating
Drivers have an `AverageRating` property that is automatically calculated:
```csharp
public double AverageRating { get; set; } = 4.5;
```

## Migration Applied

**Migration:** `20260606120116_AddRideRatings`

The migration was successfully applied to the database on June 6, 2026. To verify:

```bash
dotnet ef migrations list
```

The migration creates the `RideRatings` table with proper constraints and indexes.

## Business Logic

### Rating Submission Flow

1. **Prerequisite:** Ride must be completed and payment must be confirmed (Status = "Paid")
2. **Passenger submits rating:** Via the Rate Ride modal in the UI
3. **Validation:** Stars must be between 1-5, feedback is optional
4. **Database update:** Rating is saved or updated (upsert logic)
5. **Driver rating recalculation:** Driver's average rating is updated automatically

### Controller Implementation

**Endpoint:** `POST /User/SubmitRating`

```csharp
[HttpPost]
public IActionResult SubmitRating([FromBody] SubmitRatingRequest req)
{
    // 1. Verify trip is completed
    // 2. Verify payment is confirmed
    // 3. Save or update rating
    // 4. Recalculate driver's average rating
    // 5. Return success response
}
```

**Request Model:**
```csharp
public class SubmitRatingRequest
{
    public int TripId { get; set; }
    public int Stars { get; set; }
    public string? Feedback { get; set; }
}
```

### Driver Rating Calculation

When a rating is submitted, the driver's average rating is automatically recalculated:

```csharp
var driverRatings = _context.RideRatings
    .Where(r => r.Driver_ID == trip.Driver_ID.Value)
    .Select(r => r.Stars)
    .ToList();

driver.AverageRating = Math.Round(driverRatings.Average(), 2);
```

## User Interface

### Passenger Views

#### 1. Ride History Table (`Views/User/RideHistory.cshtml`)

**Features:**
- Displays star rating for completed rides
- Shows feedback text (truncated with tooltip)
- "Rate ride" link for completed rides without ratings
- Payment status must be "Paid" before rating is allowed

**Rating Display:**
```html
@if (ride.Rating != null)
{
    <span style="color:#f59e0b">
        @for (int i = 1; i <= 5; i++) { 
            @(i <= ride.Rating.Stars ? "★" : "☆") 
        }
    </span>
}
```

#### 2. Rating Modal

Interactive star rating interface with:
- 5-star selection (click to rate)
- Hover preview
- Feedback text area (500 char limit)
- Character counter
- Submit and Cancel buttons

### Driver Views

#### Driver Dashboard (`Views/Driver/Dashboard.cshtml`)

**Features:**
- Displays driver's average rating in stats card
- Rating is fetched from the database
- Updates in real-time as new ratings are submitted

**Display:**
```html
<div class="stat-card">
    <div class="stat-icon"><i class="bi bi-star-fill"></i></div>
    <div class="stat-lbl">Rating</div>
    <div class="stat-val">@ViewBag.AverageRating</div>
</div>
```

## Data Flow

### Rating Submission Workflow

```
1. Passenger completes ride
   ↓
2. Passenger confirms payment (Cash or UPI)
   ↓
3. "Rate ride" button becomes available
   ↓
4. Passenger clicks "Rate ride"
   ↓
5. Modal opens with star selection and feedback
   ↓
6. Passenger submits rating
   ↓
7. POST /User/SubmitRating
   ↓
8. Validate: Trip completed + Payment confirmed
   ↓
9. Save rating to RideRatings table
   ↓
10. Recalculate driver's average rating
   ↓
11. Update Drivers table with new average
   ↓
12. Return success to UI
   ↓
13. Page reloads to show rating
```

### Driver Rating Display

```
1. Driver logs in
   ↓
2. Dashboard controller fetches driver record
   ↓
3. AverageRating property retrieved
   ↓
4. Value passed to view via ViewBag
   ↓
5. Displayed in stats card
```

## Features

### ✅ Implemented Features

1. **One rating per trip** - Enforced by unique index on Trip_ID
2. **Rating updates allowed** - Passengers can update their ratings
3. **Payment prerequisite** - Must pay before rating
4. **Feedback optional** - Star rating required, feedback is optional
5. **Driver average calculation** - Automatic recalculation on each new rating
6. **Cascade delete** - Ratings deleted when trips are deleted
7. **Visual feedback** - Interactive star selection with hover effects
8. **Character limit** - Feedback limited to 500 characters with counter
9. **Responsive UI** - Works on desktop and mobile
10. **Real-time updates** - Driver ratings update immediately

## Testing the Rating System

### Test Scenario 1: Submit a Rating

1. Log in as a passenger
2. Complete a ride
3. Confirm payment (cash or UPI)
4. Go to Ride History
5. Click "Rate ride" on a completed ride
6. Select stars (1-5) and optionally add feedback
7. Click "Submit"
8. Verify rating appears in the table

### Test Scenario 2: Driver Rating Update

1. Complete Test Scenario 1
2. Log in as the driver
3. Go to Driver Dashboard
4. Verify the rating stat card shows updated average
5. Complete more rides with different ratings
6. Verify average is recalculated correctly

### Test Scenario 3: Rating Without Payment

1. Log in as a passenger
2. Complete a ride
3. Do NOT confirm payment
4. Go to Ride History
5. Verify "Rate ride" button does NOT appear
6. Confirm payment
7. Verify "Rate ride" button now appears

## Database Queries

### Get all ratings for a driver
```sql
SELECT * FROM RideRatings 
WHERE Driver_ID = @driverId
ORDER BY CreatedAt DESC;
```

### Get average rating for a driver
```sql
SELECT AVG(CAST(Stars AS FLOAT)) AS AverageRating
FROM RideRatings
WHERE Driver_ID = @driverId;
```

### Get rating for a specific trip
```sql
SELECT r.*, u.Name AS PassengerName
FROM RideRatings r
JOIN Users u ON r.Passenger_ID = u.User_ID
WHERE r.Trip_ID = @tripId;
```

### Get recent ratings with trip details
```sql
SELECT 
    r.Rating_ID,
    r.Stars,
    r.Feedback,
    r.CreatedAt,
    t.PickupLocation,
    t.Destination,
    t.TotalFare,
    u.Name AS PassengerName
FROM RideRatings r
JOIN Trips t ON r.Trip_ID = t.Trip_ID
JOIN Users u ON r.Passenger_ID = u.User_ID
WHERE r.Driver_ID = @driverId
ORDER BY r.CreatedAt DESC;
```

## Configuration

### DbContext Configuration

The relationship is configured in `ApplicationDbContext.OnModelCreating`:

```csharp
// One trip → one rating (optional, submitted after payment)
modelBuilder.Entity<TripModel>()
    .HasOne(t => t.Rating)
    .WithOne(r => r.Trip)
    .HasForeignKey<RideRating>(r => r.Trip_ID)
    .OnDelete(DeleteBehavior.Cascade);
```

## Troubleshooting

### Rating table not found
**Solution:** Run `dotnet ef database update` to apply migrations

### Driver rating not updating
**Solution:** Check that the rating submission successfully saves and the driver average calculation runs

### Cannot submit rating
**Possible causes:**
1. Trip not completed (Status != "Completed")
2. Payment not confirmed (Status != "Paid")
3. Validation error on stars (must be 1-5)

### Rating not displaying in UI
**Solution:** Ensure the Trip model includes the Rating navigation property and it's being loaded in the query:

```csharp
var trips = _context.Trips
    .Select(t => new {
        Trip = t,
        Rating = _context.RideRatings.FirstOrDefault(r => r.Trip_ID == t.Trip_ID)
    })
    .Select(x => { 
        x.Trip.Rating = x.Rating; 
        return x.Trip; 
    })
    .ToList();
```

## Security Considerations

1. **Authorization:** Only the passenger who took the trip can rate it
2. **Validation:** Stars are constrained to 1-5 range at database and application level
3. **SQL Injection:** Entity Framework parameterizes all queries
4. **XSS Protection:** Feedback text is HTML-encoded in views

## Future Enhancements

Potential improvements:
- Driver response to ratings
- Rating categories (cleanliness, punctuality, driving)
- Rating trends over time charts
- Block ratings for disputed trips
- Rating reminders via notifications
- Anonymous ratings option
- Rating statistics dashboard

## Summary

The rating system is fully functional and properly integrated with the payment workflow. The RideRatings table is created in the database, and ratings are displayed in both passenger ride history and driver dashboard views. The system enforces business rules (payment before rating) and maintains data integrity through proper relationships and constraints.

**Status:** ✅ **FULLY IMPLEMENTED AND TESTED**

---
*Last Updated: June 6, 2026*
*Migration: 20260606120116_AddRideRatings*
*Database: SmartRide_DB (SQL Server LocalDB)*
