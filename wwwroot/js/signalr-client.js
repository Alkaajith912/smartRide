// SignalR Client for SmartRide
class SmartRideSignalR {
    constructor() {
        this.connection = null;
        this.userId = null;
        this.driverId = null;
    }

    // Initialize SignalR connection
    async initialize() {
        this.connection = new signalR.HubConnectionBuilder()
            .withUrl("/tripHub")
            .withAutomaticReconnect()
            .configureLogging(signalR.LogLevel.Information)
            .build();

        // Set up event handlers
        this.setupEventHandlers();

        // Start connection
        try {
            await this.connection.start();
            console.log("SignalR Connected");
            return true;
        } catch (err) {
            console.error("SignalR Connection Error:", err);
            return false;
        }
    }

    // Set up event handlers for incoming messages
    setupEventHandlers() {
        // Driver events
        this.connection.on("NewTripRequest", (tripData) => {
            console.log("New Trip Request:", tripData);
            this.onNewTripRequest(tripData);
        });

        this.connection.on("JoinedDriverGroup", (driverId) => {
            console.log("Joined Driver Group:", driverId);
        });

        this.connection.on("JoinedAllDrivers", () => {
            console.log("Joined All Drivers Group");
        });

        // Passenger events
        this.connection.on("TripAccepted", (tripData) => {
            console.log("Trip Accepted:", tripData);
            this.onTripAccepted(tripData);
        });

        this.connection.on("TripDeclined", (tripData) => {
            console.log("Trip Declined:", tripData);
            this.onTripDeclined(tripData);
        });

        this.connection.on("TripStatusUpdate", (tripData) => {
            console.log("Trip Status Update:", tripData);
            this.onTripStatusUpdate(tripData);
        });

        this.connection.on("DriverLocationUpdate", (locationData) => {
            console.log("Driver Location Update:", locationData);
            this.onDriverLocationUpdate(locationData);
        });

        this.connection.on("FareUpdated", (fareData) => {
            console.log("Fare Updated:", fareData);
            this.onFareUpdated(fareData);
        });

        this.connection.on("PaymentRequested", (paymentData) => {
            console.log("Payment Requested:", paymentData);
            document.dispatchEvent(new CustomEvent('PaymentRequested', { detail: paymentData }));
            this.onPaymentRequested(paymentData);
        });

        this.connection.on("JoinedPassengerGroup", (userId) => {
            console.log("Joined Passenger Group:", userId);
        });

        // Connection events
        this.connection.onreconnecting((error) => {
            console.log("SignalR Reconnecting...", error);
        });

        this.connection.onreconnected((connectionId) => {
            console.log("SignalR Reconnected:", connectionId);
            // Re-join groups after reconnection
            if (this.userId) this.joinPassengerGroup(this.userId);
            if (this.driverId) {
                this.joinDriverGroup(this.driverId);
                this.joinAllDrivers();
            }
        });

        this.connection.onclose((error) => {
            console.log("SignalR Connection Closed:", error);
        });
    }

    // Driver methods
    async joinDriverGroup(driverId) {
        this.driverId = driverId;
        try {
            await this.connection.invoke("JoinDriverGroup", driverId);
        } catch (err) {
            console.error("Error joining driver group:", err);
        }
    }

    async leaveDriverGroup(driverId) {
        try {
            await this.connection.invoke("LeaveDriverGroup", driverId);
        } catch (err) {
            console.error("Error leaving driver group:", err);
        }
    }

    async joinAllDrivers() {
        try {
            await this.connection.invoke("JoinAllDriversGroup");
        } catch (err) {
            console.error("Error joining all drivers group:", err);
        }
    }

    async leaveAllDrivers() {
        try {
            await this.connection.invoke("LeaveAllDriversGroup");
        } catch (err) {
            console.error("Error leaving all drivers group:", err);
        }
    }

    // Passenger methods
    async joinPassengerGroup(userId) {
        this.userId = userId;
        try {
            await this.connection.invoke("JoinPassengerGroup", userId);
        } catch (err) {
            console.error("Error joining passenger group:", err);
        }
    }

    async leavePassengerGroup(userId) {
        try {
            await this.connection.invoke("LeavePassengerGroup", userId);
        } catch (err) {
            console.error("Error leaving passenger group:", err);
        }
    }

    // Driver sends location update
    async sendLocationUpdate(passengerId, latitude, longitude) {
        try {
            await this.connection.invoke("SendLocationUpdate", passengerId, { latitude, longitude });
        } catch (err) {
            console.error("Error sending location update:", err);
        }
    }

    // Event handler callbacks (to be overridden by implementing code)
    onNewTripRequest(tripData) {
        // Override this in your implementation
        console.log("Override onNewTripRequest to handle new trip requests");
    }

    onTripAccepted(tripData) {
        // Override this in your implementation
        console.log("Override onTripAccepted to handle trip acceptance");
    }

    onTripDeclined(tripData) {
        // Override this in your implementation
        console.log("Override onTripDeclined to handle trip decline");
    }

    onTripStatusUpdate(tripData) {
        // Override this in your implementation
        console.log("Override onTripStatusUpdate to handle status updates");
    }

    onDriverLocationUpdate(locationData) {
        // Override this in your implementation
        console.log("Override onDriverLocationUpdate to handle location updates");
    }

    onFareUpdated(fareData) {
        // Override this in your implementation
        console.log("Override onFareUpdated to handle fare updates");
    }

    onPaymentRequested(paymentData) {
        // Override this in your implementation
        console.log("Override onPaymentRequested to handle payment requests");
    }

    // Stop connection
    async stop() {
        if (this.connection) {
            try {
                await this.connection.stop();
                console.log("SignalR Connection Stopped");
            } catch (err) {
                console.error("Error stopping SignalR connection:", err);
            }
        }
    }
}

// Create global instance
const smartRideSignalR = new SmartRideSignalR();
