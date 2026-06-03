using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;

namespace SmartRide.Services
{
    /// <summary>
    /// Generates a UPI QR code PNG for a driver and saves it to wwwroot/qr/.
    /// Uses the Google Charts API to render the QR — no extra NuGet packages required.
    /// </summary>
    public class QrService
    {
        private readonly IHttpClientFactory _http;
        private readonly string _wwwRoot;

        public QrService(IHttpClientFactory http, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
        {
            _http = http;
            _wwwRoot = env.WebRootPath;
        }

        /// <summary>
        /// Generates (or regenerates) a UPI QR PNG for the given driver.
        /// Returns the web-relative path, e.g. "/qr/driver_42.png".
        /// </summary>
        public async Task<string> GenerateUpiQrAsync(int driverId, string upiId, string payeeName, decimal amount = 0)
        {
            // Standard UPI deep-link that any UPI app (GPay, PhonePe, Paytm…) can scan
            string upiUri = $"upi://pay?pa={Uri.EscapeDataString(upiId)}" +
                            $"&pn={Uri.EscapeDataString(payeeName)}" +
                            (amount > 0 ? $"&am={amount:F2}" : "") +
                            "&cu=INR";

            // Google Charts QR endpoint (free, no key required)
            string chartUrl = $"https://chart.googleapis.com/chart?chs=300x300&cht=qr&chl={Uri.EscapeDataString(upiUri)}&choe=UTF-8";

            var dir = Path.Combine(_wwwRoot, "qr");
            Directory.CreateDirectory(dir);
            var fileName = $"driver_{driverId}.png";
            var filePath = Path.Combine(dir, fileName);

            using var client = _http.CreateClient();
            var bytes = await client.GetByteArrayAsync(chartUrl);
            await File.WriteAllBytesAsync(filePath, bytes);

            return $"/qr/{fileName}";
        }
    }
}
