// Planner App/Controllers/HomeController.cs
// MVC request/page boundary for home, privacy and error pages. Calls the API through the registered
// client; Razor views and feature JavaScript handle the browser UI.

using Microsoft.AspNetCore.Mvc;
using Planner_App.Models;
using System.Diagnostics;

namespace Planner_App.Controllers
{
    /// <summary>
    /// Serves MVC pages and browser requests for home, privacy and error pages.
    /// </summary>
    public class HomeController : Controller
    {
        /// <summary>
        /// Renders the feature-entry home page.
        /// </summary>
        public IActionResult Index()
        {
            return View();
        }

        /// <summary>
        /// Renders the website privacy information.
        /// </summary>
        public IActionResult Privacy()
        {
            return View();
        }

        /// <summary>
        /// Renders an uncached error page with the current trace/request identifier.
        /// </summary>
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
