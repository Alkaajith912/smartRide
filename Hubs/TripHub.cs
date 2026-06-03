using Microsoft.AspNetCore.SignalR;

namespace SmartRide.Hubs
{
    public class TripHub : Hub
    {
        // ── Group management ──────────────────────────────────────────────

        public async Task JoinDriverGroup(int driverId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"Driver_{driverId}");
            await Clients.Caller.SendAsync("JoinedDriverGroup", driverId);
        }

        public async Task LeaveDriverGroup(int driverId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Driver_{driverId}");
        }

        public async Task JoinPassengerGroup(int userId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"Passenger_{userId}");
            await Clients.Caller.SendAsync("JoinedPassengerGroup", userId);
        }

        public async Task LeavePassengerGroup(int userId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Passenger_{userId}");
        }

        public async Task JoinAllDriversGroup()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "AllDrivers");
            await Clients.Caller.SendAsync("JoinedAllDrivers");
        }

        public async Task LeaveAllDriversGroup()
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, "AllDrivers");
        }

        // Join a trip-specific chat room (both driver and passenger)
        public async Task JoinTripChat(int tripId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"TripChat_{tripId}");
            await Clients.Caller.SendAsync("JoinedTripChat", tripId);
        }

        public async Task LeaveTripChat(int tripId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"TripChat_{tripId}");
        }

        // ── Notifications (server → clients) ─────────────────────────────

        public async Task NotifyNewTripRequest(object tripData)
        {
            await Clients.Group("AllDrivers").SendAsync("NewTripRequest", tripData);
        }

        public async Task NotifyTripAccepted(int passengerId, object tripData)
        {
            await Clients.Group($"Passenger_{passengerId}").SendAsync("TripAccepted", tripData);
        }

        public async Task NotifyTripDeclined(int passengerId, object tripData)
        {
            await Clients.Group($"Passenger_{passengerId}").SendAsync("TripDeclined", tripData);
        }

        public async Task NotifyTripStatusUpdate(int passengerId, object tripData)
        {
            await Clients.Group($"Passenger_{passengerId}").SendAsync("TripStatusUpdate", tripData);
        }

        public async Task NotifyPaymentRequested(int passengerId, object paymentData)
        {
            await Clients.Group($"Passenger_{passengerId}").SendAsync("PaymentRequested", paymentData);
        }

        // ── Real-time location ────────────────────────────────────────────

        /// <summary>Driver streams GPS position to the passenger's group.</summary>
        public async Task SendLocationUpdate(int passengerId, object locationData)
        {
            await Clients.Group($"Passenger_{passengerId}").SendAsync("DriverLocationUpdate", locationData);
        }

        // ── Real-time chat ────────────────────────────────────────────────

        /// <summary>
        /// Send a chat message inside a trip.  
        /// Both driver and passenger call this; everyone in TripChat_{tripId} receives it.
        /// senderRole: "driver" | "passenger"
        /// </summary>
        public async Task SendTripMessage(int tripId, string senderRole, string senderName, string message)
        {
            var payload = new
            {
                tripId,
                senderRole,
                senderName,
                message,
                timestamp = DateTime.UtcNow.ToString("HH:mm")
            };
            await Clients.Group($"TripChat_{tripId}").SendAsync("ReceiveTripMessage", payload);
        }
    }
}
