-- ============================================================================
-- SmartRide Database Verification Script
-- Purpose: Verify RideRatings table structure and data
-- Date: June 6, 2026
-- ============================================================================

-- Check if RideRatings table exists
IF OBJECT_ID('RideRatings', 'U') IS NOT NULL
    PRINT '✓ RideRatings table exists'
ELSE
    PRINT '✗ RideRatings table NOT found - Run migrations!'

GO

-- Display table structure
EXEC sp_help 'RideRatings'

GO

-- Display indexes
SELECT 
    i.name AS IndexName,
    i.type_desc AS IndexType,
    i.is_unique AS IsUnique,
    c.name AS ColumnName
FROM sys.indexes i
INNER JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id
INNER JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id
WHERE i.object_id = OBJECT_ID('RideRatings')
ORDER BY i.name, ic.key_ordinal

GO

-- Display foreign key constraints
SELECT 
    fk.name AS ForeignKeyName,
    OBJECT_NAME(fk.parent_object_id) AS TableName,
    COL_NAME(fkc.parent_object_id, fkc.parent_column_id) AS ColumnName,
    OBJECT_NAME(fk.referenced_object_id) AS ReferencedTable,
    COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id) AS ReferencedColumn,
    fk.delete_referential_action_desc AS DeleteAction
FROM sys.foreign_keys AS fk
INNER JOIN sys.foreign_key_columns AS fkc ON fk.object_id = fkc.constraint_object_id
WHERE fk.parent_object_id = OBJECT_ID('RideRatings')

GO

-- Count total ratings
SELECT COUNT(*) AS TotalRatings
FROM RideRatings

GO

-- Display rating statistics
SELECT 
    Stars,
    COUNT(*) AS Count,
    CAST(COUNT(*) * 100.0 / SUM(COUNT(*)) OVER() AS DECIMAL(5,2)) AS Percentage
FROM RideRatings
GROUP BY Stars
ORDER BY Stars DESC

GO

-- Display recent ratings with trip details
SELECT TOP 10
    r.Rating_ID,
    r.Trip_ID,
    r.Stars,
    LEFT(r.Feedback, 50) + CASE WHEN LEN(r.Feedback) > 50 THEN '...' ELSE '' END AS Feedback,
    r.CreatedAt,
    t.PickupLocation,
    t.Destination,
    t.TotalFare
FROM RideRatings r
INNER JOIN Trips t ON r.Trip_ID = t.Trip_ID
ORDER BY r.CreatedAt DESC

GO

-- Display driver ratings summary
SELECT 
    d.Driver_ID,
    d.Name AS DriverName,
    d.AverageRating AS CurrentAverage,
    COUNT(r.Rating_ID) AS TotalRatings,
    MIN(r.Stars) AS MinRating,
    MAX(r.Stars) AS MaxRating,
    AVG(CAST(r.Stars AS FLOAT)) AS CalculatedAverage
FROM Drivers d
LEFT JOIN RideRatings r ON d.Driver_ID = r.Driver_ID
GROUP BY d.Driver_ID, d.Name, d.AverageRating
ORDER BY TotalRatings DESC

GO

-- Check for trips that are completed and paid but not rated
SELECT 
    t.Trip_ID,
    t.User_ID AS PassengerID,
    t.Driver_ID,
    t.PickupLocation,
    t.Destination,
    t.Status,
    p.Status AS PaymentStatus,
    CASE 
        WHEN r.Rating_ID IS NULL THEN 'Not Rated'
        ELSE 'Rated'
    END AS RatingStatus
FROM Trips t
INNER JOIN Payments p ON t.Trip_ID = p.Trip_ID
LEFT JOIN RideRatings r ON t.Trip_ID = r.Trip_ID
WHERE t.Status = 'Completed' 
  AND p.Status = 'Paid'
ORDER BY t.BookingDate DESC

GO

-- Verify one-to-one relationship constraint
SELECT 
    Trip_ID,
    COUNT(*) AS RatingCount
FROM RideRatings
GROUP BY Trip_ID
HAVING COUNT(*) > 1

-- If no results, constraint is working correctly
GO

-- Display ratings that have feedback
SELECT 
    r.Rating_ID,
    r.Stars,
    r.Feedback,
    r.CreatedAt,
    u.Name AS PassengerName,
    d.Name AS DriverName
FROM RideRatings r
INNER JOIN Users u ON r.Passenger_ID = u.User_ID
INNER JOIN Drivers d ON r.Driver_ID = d.Driver_ID
WHERE r.Feedback IS NOT NULL AND LEN(r.Feedback) > 0
ORDER BY r.CreatedAt DESC

GO

-- Check for orphaned ratings (ratings without valid trips)
SELECT r.*
FROM RideRatings r
LEFT JOIN Trips t ON r.Trip_ID = t.Trip_ID
WHERE t.Trip_ID IS NULL

-- Should return no results
GO

-- Display migration history to confirm AddRideRatings was applied
SELECT 
    MigrationId,
    ProductVersion
FROM __EFMigrationsHistory
WHERE MigrationId LIKE '%AddRideRatings%'

GO

PRINT ''
PRINT '============================================================================'
PRINT 'Verification Complete!'
PRINT '============================================================================'
