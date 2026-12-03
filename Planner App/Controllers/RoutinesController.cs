// Planner App/Controllers/RoutinesController.cs
// MVC request/page boundary for reusable routines. Calls the API through the registered client;
// Razor views and feature JavaScript handle the browser UI.

using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients.Routines;
using Planner_App.Models.Routines;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for reusable routines.
/// </summary>
public sealed class RoutinesController : Controller
{
    private readonly IRoutineApiClient _routineApiClient;
    private readonly ILogger<RoutinesController> _logger;

    /// <summary>
    /// Receives the feature dependencies configured by this host for controller request handling.
    /// </summary>
    public RoutinesController(
        IRoutineApiClient routineApiClient,
        ILogger<RoutinesController> logger)
    {
        ArgumentNullException.ThrowIfNull(routineApiClient);
        ArgumentNullException.ThrowIfNull(logger);

        _routineApiClient = routineApiClient;
        _logger = logger;
    }

    /// <summary>
    /// Loads routine library results and pagination while retaining the current filters.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Search(
        string? name,
        string? typeCode,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            return BadRequest();
        }

        try
        {
            var result = await _routineApiClient.SearchAsync(
                name,
                typeCode,
                page,
                cancellationToken);

            return View(new RoutineSearchPageViewModel
            {
                Name = name,
                TypeCode = typeCode,
                Routines = result.Items
                    .Select(item => new RoutineCardViewModel(
                        item.Id,
                        item.Name,
                        item.TypeCode,
                        item.CreatedOnUtc,
                        item.ModifiedOnUtc)
                    { DetailsUrl = Url.Action("Details", new { id = item.Id, returnUrl = Request.Path + Request.QueryString })! })
                    .ToArray(),
                PageNumber = result.PageNumber,
                TotalCount = result.TotalCount,
                TotalPages = result.TotalPages
            });
        }
        catch (HttpRequestException exception)
        {
            _logger.LogError(
                exception,
                "The routine API could not complete a search request.");

            return View(new RoutineSearchPageViewModel
            {
                Name = name,
                TypeCode = typeCode,
                PageNumber = page,
                ErrorMessage =
                    "Routines could not be loaded. Please try again shortly."
            });
        }
    }

    /// <summary>
    /// Loads a routine and safe return destination for the nested details view.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Details(int id, string? returnUrl, CancellationToken cancellationToken = default)
    {
        if (id < 1) return NotFound();
        try
        {
            var routine = await _routineApiClient.GetByIdAsync(id, cancellationToken);
            return View(new RoutineDetailsViewModel(routine, SafeBackUrl(returnUrl)));
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Could not load routine {Id}", id);
            Response.StatusCode = exception.StatusCode == System.Net.HttpStatusCode.NotFound ? 404 : 503;
            ViewData["Message"] = Response.StatusCode == 404 ? "This routine no longer exists." : "The routine could not be loaded. Please try again shortly.";
            ViewData["BackUrl"] = SafeBackUrl(returnUrl);
            return View("Unavailable");
        }
    }

    /// <summary>
    /// Renders the routine creation form with validated name/type fields.
    /// </summary>
    [HttpGet]
    public IActionResult Create() => View(new CreateRoutineViewModel());

    /// <summary>
    /// Creates a routine and returns its acknowledged identity or opens the new routine in edit mode.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Create(CreateRoutineViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        return RedirectToAction("Edit","Drafts",new {kind="R",type=model.TypeCode,title=model.Name,returnUrl="/Routines/Search"});
    }

    /// <summary>
    /// Returns routine choices for reference insertion or calendar management dialogs.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Picker(string? name, string? typeCode, int page = 1, CancellationToken cancellationToken = default)
    {
        if (page < 1) return BadRequest(new { detail = "Choose a valid page." });
        try { return Json(await _routineApiClient.SearchAsync(name, typeCode, page, cancellationToken)); }
        catch (HttpRequestException exception) { return ApiFailure(exception); }
    }

    /// <summary>
    /// Applies a versioned editor command and acknowledges the result for the calling editor.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [FromBody] RoutineEditApiRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || request is null)
            return BadRequest(new { detail = "The edit is invalid. Reload and try again." });
        try { await _routineApiClient.ApplyEditAsync(id, request, cancellationToken); }
        catch (HttpRequestException exception) { return ApiFailure(exception); }

        // A failed refresh must not imply that the already committed edit failed.
        Response.Headers["X-Planner-Saved"] = "true";
        if (request.Action == "DeleteRoutine") return NoContent();
        try
        {
            var data = await _routineApiClient.GetByIdAsync(id, cancellationToken);
            return PartialView("_RoutineContent", new RoutineDetailsViewModel(data, SafeBackUrl(null)));
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Edit saved, but routine refresh failed");
            return StatusCode(exception.StatusCode==System.Net.HttpStatusCode.Unauthorized?401:503, new { saved = true, detail = exception.StatusCode==System.Net.HttpStatusCode.Unauthorized
                ? "Your change was saved. Sign in again, then reload to review it." : "Your change was saved, but the page could not refresh. Reload before editing again." });
        }
    }

    /// <summary>
    /// Preserves API status and known validation details while explaining uncertain connection
    /// failures.
    /// </summary>
    private IActionResult ApiFailure(HttpRequestException exception)
    {
        _logger.LogWarning(exception, "Routine API request failed");
        return StatusCode((int?)exception.StatusCode ?? 503, new
        {
            detail = exception is RoutineApiException ? exception.Message : "The service could not be reached. Reload to check the latest state before trying again."
        });
    }

    /// <summary>
    /// Allows only local planner navigation destinations and otherwise returns to routine search.
    /// </summary>
    private string SafeBackUrl(string? url) => Url.IsLocalUrl(url) &&
        (url!.StartsWith("/Plans/Day", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith("/Routines/Search", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith("/Routines/Details/", StringComparison.OrdinalIgnoreCase) ||
         url.Equals("/Schedule", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith("/Schedule?", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith("/Schedule/", StringComparison.OrdinalIgnoreCase))
        ? url : Url.Action(nameof(Search))!;
}
