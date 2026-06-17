// Passenger Dashboard SignalR Integration Example
// Add this script to your Passenger Dashboard view

document.addEventListener('DOMContentLoaded', async function() {
    // Get user ID from session or page data
    const userId = getUserIdFromSession();
    
    if (!userId) {
        console.error('User ID not found');
        return;
    }

    // Initialize SignalR
    const connected = await smartRideSignalR.initialize();
    
    if (connected) {
        // Join passenger group
        await smartRideSignalR.joinPassengerGroup(userId);
        console.log('Passenger SignalR connected and joined group');
    }

    // Override event handlers
    smartRideSignalR.onTripAccepted = function(tripData) {
        console.log('Trip accepted by driver:', tripData);
        document.dispatchEvent(new CustomEvent('tripAccepted', { detail: tripData }));
        handleTripAccepted(tripData);
    };

    smartRideSignalR.onTripDeclined = function(tripData) {
        console.log('Trip declined:', tripData);
        handleTripDeclined(tripData);
    };

    smartRideSignalR.onTripStatusUpdate = function(tripData) {
        console.log('Trip status updated:', tripData);
        document.dispatchEvent(new CustomEvent('tripStatusUpdate', { detail: tripData }));
        handleTripStatusUpdate(tripData);
    };

    smartRideSignalR.onDriverLocationUpdate = function(locationData) {
        console.log('Driver location updated:', locationData);
        handleDriverLocationUpdate(locationData);
    };

    smartRideSignalR.onFareUpdated = function(fareData) {
        console.log('Fare updated:', fareData);
        document.dispatchEvent(new CustomEvent('fareUpdated', { detail: fareData }));
        handleFareUpdated(fareData);
    };

    smartRideSignalR.onPaymentRequested = function(paymentData) {
        console.log('Payment requested:', paymentData);
        document.dispatchEvent(new CustomEvent('PaymentRequested', { detail: paymentData }));
    };

    // Helper function to get user ID from session
    function getUserIdFromSession() {
        // This should be implemented based on how you store user ID
        // For example, from a hidden field, data attribute, or cookie
        const userIdElement = document.getElementById('userId');
        if (userIdElement) {
            return parseInt(userIdElement.value);
        }
        
        // Or from session data passed to view
        const userIdData = document.querySelector('[data-user-id]');
        if (userIdData) {
            return parseInt(userIdData.getAttribute('data-user-id'));
        }
        
        return null;
    }

    // Handle trip accepted
    function handleTripAccepted(tripData) {
        // Hide loading spinner
        const loadingSpinner = document.getElementById('loadingSpinner');
        if (loadingSpinner) {
            loadingSpinner.style.display = 'none';
        }

        // Show success notification
        showNotification('Trip Accepted!', 'Your ride has been accepted by a driver. OTP displayed on screen.', 'success');
    }

    // Handle trip declined
    function handleTripDeclined(tripData) {
        // Show error notification
        showNotification('Trip Declined', tripData.reason || 'Driver declined the trip. Searching for another driver...', 'warning');

        // Optionally, you can re-submit the trip request or show a retry button
    }

    // Handle trip status update
    function handleTripStatusUpdate(tripData) {
        updateTripStatus(tripData.status);

        // Handle different statuses
        switch(tripData.status) {
            case 'Started':
                showNotification('Trip Started', 'You are on your way to your destination!', 'success');
                break;
            case 'Arrived':
                showNotification('Driver Arrived', 'Your driver has arrived at your pickup location.', 'success');
                break;
            case 'Completed':
                showNotification('Trip Completed', 'Thank you for riding with SmartRide!', 'success');
                break;
            case 'Cancelled':
                showNotification('Trip Cancelled', 'Your trip has been cancelled.', 'danger');
                break;
        }
    }

    // Handle driver location update
    function handleDriverLocationUpdate(locationData) {
        // Update driver location on map if you have a map integration
        if (typeof updateDriverOnMap === 'function') {
            updateDriverOnMap(locationData.latitude, locationData.longitude);
        }

        // Update ETA if you have that functionality
        if (typeof updateETA === 'function') {
            updateETA(locationData);
        }
    }

    // Handle fare update
    function handleFareUpdated(fareData) {
        showNotification('Fare Reduced!', fareData.message, 'success');
    }

    // Show driver information
    function showDriverInfo(driver) {
        const driverInfoContainer = document.getElementById('driverInfoContainer');
        if (!driverInfoContainer) return;

        driverInfoContainer.innerHTML = `
            <div class="card">
                <div class="card-body">
                    <h5 class="card-title">Your Driver</h5>
                    <div class="d-flex align-items-center mb-3">
                        <div class="me-3">
                            ${driver.profilePicture 
                                ? `<img src="/images/profiles/${driver.profilePicture}" class="rounded-circle" style="width: 60px; height: 60px; object-fit: cover;">`
                                : `<div class="rounded-circle bg-warning d-flex align-items-center justify-content-center" style="width: 60px; height: 60px;">
                                    <i class="bi bi-person-fill text-white fs-4"></i>
                                   </div>`
                            }
                        </div>
                        <div>
                            <h6 class="mb-0">${driver.name}</h6>
                            <small class="text-muted">${driver.vehicleNumber || 'Vehicle'}</small>
                        </div>
                    </div>
                    <div class="d-grid gap-2">
                        <a href="tel:${driver.phone}" class="btn btn-primary">
                            <i class="bi bi-telephone-fill me-2"></i>Call Driver
                        </a>
                    </div>
                </div>
            </div>
        `;
    }

    // Update trip status display
    function updateTripStatus(status) {
        const statusElement = document.getElementById('tripStatus');
        if (statusElement) {
            statusElement.textContent = status;
            
            // Update status badge color
            statusElement.className = 'badge';
            switch(status) {
                case 'Pending':
                    statusElement.classList.add('bg-warning');
                    break;
                case 'Accepted':
                    statusElement.classList.add('bg-success');
                    break;
                case 'Started':
                    statusElement.classList.add('bg-info');
                    break;
                case 'Arrived':
                    statusElement.classList.add('bg-primary');
                    break;
                case 'Completed':
                    statusElement.classList.add('bg-secondary');
                    break;
                case 'Cancelled':
                    statusElement.classList.add('bg-danger');
                    break;
                default:
                    statusElement.classList.add('bg-secondary');
            }
        }
    }

    // Show notification
    function showNotification(title, message, type = 'info') {
        const notification = document.createElement('div');
        notification.className = `alert alert-${type} alert-dismissible fade show position-fixed`;
        notification.style.cssText = 'top: 80px; right: 20px; z-index: 1050; max-width: 400px;';
        notification.innerHTML = `
            <strong>${title}</strong><br>
            ${message}
            <button type="button" class="btn-close" data-bs-dismiss="alert"></button>
        `;
        
        document.body.appendChild(notification);
        
        // Auto-remove after 5 seconds
        setTimeout(() => {
            if (notification.parentNode) {
                notification.remove();
            }
        }, 5000);
    }

    // Clean up on page unload
    window.addEventListener('beforeunload', async function() {
        if (userId) {
            await smartRideSignalR.leavePassengerGroup(userId);
            await smartRideSignalR.stop();
        }
    });
});
