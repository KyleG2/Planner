// Planner App/Models/ErrorViewModel.cs
// Shared MVC error-page model. HomeController supplies a trace/request identifier so the browser
// report can be correlated with server logs without exposing the exception.

namespace Planner_App.Models
{
    /// <summary>
    /// Carries the request identifier shown on the shared error page to correlate a browser failure
    /// with server logs.
    /// </summary>
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
