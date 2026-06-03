using Microsoft.AspNetCore.Mvc;
using SmartRide.Models;
using System.Linq;
using System.IO;
using Microsoft.AspNetCore.Hosting;
using System;
using Microsoft.AspNetCore.Http;

namespace SmartRide.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _environment;

        public AccountController(ApplicationDbContext context, IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
        }

        // --- PASSENGER REGISTER ---
        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        public IActionResult Register(UserModel user)
        {
            
            ModelState.Remove("Role");
            ModelState.Remove("ProfilePicture"); 

            if (ModelState.IsValid)
            {
                user.Role = "Passenger";

                if (string.IsNullOrEmpty(user.ProfilePicture))
                {
                    user.ProfilePicture = "default.jpg";
                }

                _context.Users.Add(user);
                _context.SaveChanges();
                return RedirectToAction("Login");
            }

            
            var errors = ModelState.Values.SelectMany(v => v.Errors);
            return View(user);
        }

        // --- DRIVER REGISTER ---
        [HttpGet]
        public IActionResult RegisterDriver()
        {
            return View("Register");
        }

        [HttpPost]
        public IActionResult RegisterDriver(DriverViewModel driver, IFormFile LicenseImage)
        {
           
            ModelState.Remove("LicenseFileName");
            ModelState.Remove("IsVerified");
            ModelState.Remove("AccountStatus");

            if (ModelState.IsValid)
            {
                try
                {
                    if (LicenseImage != null && LicenseImage.Length > 0)
                    {
                        string fileName = Guid.NewGuid().ToString() + Path.GetExtension(LicenseImage.FileName);
                        string uploadPath = Path.Combine(_environment.WebRootPath, "Uploads");

                        if (!Directory.Exists(uploadPath))
                        {
                            Directory.CreateDirectory(uploadPath);
                        }

                        string filePath = Path.Combine(uploadPath, fileName);

                        using (var stream = new FileStream(filePath, FileMode.Create))
                        {
                            LicenseImage.CopyTo(stream);
                        }

                        driver.LicenseFileName = fileName;
                    }

                    driver.IsVerified = "Pending";
                    driver.AccountStatus = "Active";

                    _context.Drivers.Add(driver);
                    _context.SaveChanges();

                    return RedirectToAction("Login");
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError("", "Database error: " + ex.Message);
                }
            }

            return View("Register", driver);
        }

        // --- LOGIN ---
        [HttpGet]
        public IActionResult Login()
        {
            return View();
        }

        [HttpPost]
        public IActionResult Login(LoginViewModel model)
        {
            if (ModelState.IsValid)
            {
                if (model.Role == "Passenger")
                {
                    var user = _context.Users.FirstOrDefault(u => u.Email == model.Email && u.Password == model.Password);

                    if (user != null)
                    {
                        HttpContext.Session.SetInt32("UserId", user.User_ID);
                        HttpContext.Session.SetString("UserEmail", user.Email!);
                        HttpContext.Session.SetString("UserName", user.Name!);

                        if (user.Role == "Admin")
                        {
                            return RedirectToAction("Dashboard", "Admin");
                        }
                        return RedirectToAction("Dashboard", "User");
                    }
                }
                else if (model.Role == "Driver")
                {
                    var driver = _context.Drivers.FirstOrDefault(d => d.Email == model.Email && d.Password == model.Password);

                    if (driver != null)
                    {
                        if (driver.IsVerified == "Pending")
                        {
                            ModelState.AddModelError("", "Your account is pending admin approval. Please wait.");
                            return View(model);
                        }
                        if (driver.IsVerified == "Rejected" || driver.AccountStatus == "Inactive")
                        {
                            ModelState.AddModelError("", "Your account has been rejected or deactivated. Contact support.");
                            return View(model);
                        }

                        HttpContext.Session.SetInt32("DriverId", driver.DriverId);
                        HttpContext.Session.SetString("DriverName", driver.Name!);
                        HttpContext.Session.SetString("UserEmail", driver.Email!);

                        return RedirectToAction("Dashboard", "Driver");
                    }
                }

                ModelState.AddModelError("", "Invalid Email or Password");
            }
            return View(model);
        }

        // --- LOGOUT ---
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login");
        }
    }
}