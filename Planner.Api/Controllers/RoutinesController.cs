// Planner.Api/Controllers/RoutinesController.cs
// HTTP API routes for reusable routines. Binds transport values and delegates rules to
// Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Api.Contracts.Routines;
using Planner.Business.Abstractions;
using Planner.Business.Models.Routines;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for reusable routines.
/// </summary>
[ApiController]
[Route("api/routines")]
public sealed class RoutinesController : ControllerBase
{
    private const int PageSize = 10;
    private readonly IRoutineService _routineService;

    /// <summary>
    /// Creates a routine and returns its acknowledged identity or opens the new routine in edit mode.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateRoutineRequest request, CancellationToken cancellationToken)
    {
        var id = await _routineService.CreateAsync(request.Name, request.TypeCode, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id }, new { id });
    }

    /// <summary>
    /// Applies a versioned editor command and acknowledges the result for the calling editor.
    /// </summary>
    [HttpPost("{id:int}/edits")]
    public async Task<IActionResult> Edit(int id, RoutineEditRequest request, CancellationToken cancellationToken)
    {
        await _routineService.ApplyEditAsync(id, new RoutineEdit(request.Action, request.ExpectedVersion,
            request.ParentContainerId, request.ItemId, request.Kind, request.Value, request.Position,
            request.SourceId, request.Order, request.Weight, request.Sets, request.RestAfterSets), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Receives the feature dependencies configured by this host for controller request handling.
    /// </summary>
    public RoutinesController(IRoutineService routineService)
    {
        ArgumentNullException.ThrowIfNull(routineService);
        _routineService = routineService;
    }

    /// <summary>
    /// Returns ten routines per page, optionally filtered by name and type.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<RoutineSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RoutineSearchResponse>> Search(
        [FromQuery] string? name,
        [FromQuery(Name = "type")] string? typeCode,
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            ModelState.AddModelError(
                nameof(page),
                "The page number must be at least one.");

            return ValidationProblem(ModelState);
        }

        try
        {
            var result = await _routineService.SearchAsync(
                new RoutineSearchCriteria(name, typeCode, page, PageSize),
                cancellationToken);

            var response = new RoutineSearchResponse(
                result.Items
                    .Select(item => new RoutineSummaryResponse(
                        item.Id,
                        item.Name,
                        item.TypeCode,
                        item.CreatedOnUtc,
                        item.ModifiedOnUtc))
                    .ToArray(),
                result.PageNumber,
                result.PageSize,
                result.TotalCount,
                result.TotalPages);

            return Ok(response);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("search", exception.Message);
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>
    /// Returns a routine by its ID, including its items, container items, and gym items.
    /// Remember that we map the business model to the API response model,
    /// so the response may not be identical to the business model.
    /// </summary>
    /// <param name="id">The ID of the routine to retrieve.</param>
    /// <param name="cancellationToken"></param>
    /// <returns>A routine with the specified ID.</returns>
    [HttpGet("{id:int}")]
    [ProducesResponseType<RoutineGetByIdResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoutineGetByIdResponse>> GetById(
        int id,
        CancellationToken cancellationToken = default)
    {
        if (id < 1)
        {
            ModelState.AddModelError(
                nameof(id),
                "The routine ID must be at least one.");
            return ValidationProblem(ModelState);
        }
        var model = await _routineService.GetByIdAsync(id, cancellationToken);
        if (model is null)
        {
            return NotFound();
        }
        var response = new RoutineGetByIdResponse(
            new RoutineSummaryResponse(
                model.Routine.Id,
                model.Routine.Name,
                model.Routine.TypeCode,
                model.Routine.CreatedOnUtc,
                model.Routine.ModifiedOnUtc
            ),
            model.RoutineItems
                .Select(item => new RoutineItemResponse(
                    item.Id,
                    item.ParentRoutineId,
                    item.ContainerId,
                    item.ContainerName,
                    item.ReferencedRoutineId,
                    item.ReferencedRoutineName,
                    item.ReferencedRoutineTypeCode,
                    item.StepId,
                    item.StepText,
                    item.Position,
                    item.ReferencedRoutineCreatedOnUtc,
                    item.ReferencedRoutineModifiedOnUtc))
                .ToArray(),
            model.ContainerItems
                .Select(item => new ContainerItemResponse(
                    item.Id,
                    item.ParentContainerId,
                    item.ContainerId,
                    item.ContainerName,
                    item.ReferencedRoutineId,
                    item.ReferencedRoutineName,
                    item.ReferencedRoutineTypeCode,
                    item.StepId,
                    item.StepText,
                    item.Position,
                    item.ReferencedRoutineCreatedOnUtc,
                    item.ReferencedRoutineModifiedOnUtc))
                .ToArray(),
            model.GymItems
                .Select(item => new GymItemResponse(
                    item.Id,
                    item.RoutineId,
                    item.Exercise,
                    item.Weight,
                    item.Sets,
                    item.RestAfterSets,
                    item.Position))
                .ToArray(), model.Version
        );
        return Ok(response);
    }
}
