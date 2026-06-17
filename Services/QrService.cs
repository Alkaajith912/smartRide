using System;
using System.IO;
using System.Threading.Tasks;
using QRCoder;

namespace SmartRide.Services
{
    /// <summary>
    /// Generates a UPI QR code PNG locally using QRCoder.
    /// No external API — works completely offline.
    /// </summary>
    public class QrService
    {
        private readonly string _wwwRoot;

        public QrService(Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
        {
            _wwwRoot = env.WebRootPath;
        }

        /// <summary>
        /// Generates a unique UPI QR PNG for this driver under wwwroot/qr/.
        /// Returns the web-relative path e.g. "/qr/driver_42.png".
        /// </summary>
        public Task<string> GenerateUpiQrAsync(int driverId, string upiId, string payeeName)
        {
            // Standard UPI deep-link — works with GPay, PhonePe, Paytm, BHIM
            string upiUri = $"upi://pay?pa={Uri.EscapeDataString(upiId)}" +
                            $"&pn={Uri.EscapeDataString(payeeName)}" +
                            "&cu=INR";

            // Generate QR matrix
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(upiUri, QRCodeGenerator.ECCLevel.Q);
            using var qrCode = new PngByteQRCode(data);

            // 10 pixels per module → ~330×330 px output
            byte[] pngBytes = qrCode.GetGraphic(10);

            var dir = Path.Combine(_wwwRoot, "qr");
            Directory.CreateDirectory(dir);

            var fileName = $"driver_{driverId}.png";
            var filePath = Path.Combine(dir, fileName);

            File.WriteAllBytes(filePath, pngBytes);

            return Task.FromResult($"/qr/{fileName}");
        }
    }
}
