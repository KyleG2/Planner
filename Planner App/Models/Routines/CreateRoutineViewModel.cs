// Planner App/Models/Routines/CreateRoutineViewModel.cs
// MVC page/client shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

using System.ComponentModel.DataAnnotations;

namespace Planner_App.Models.Routines;

/// <summary>
/// Name and fixed routine kind supplied when creating a regular or gym routine.
/// </summary>
public sealed class CreateRoutineViewModel
{
    [Required, StringLength(150)]
    public string Name { get; set; } = "";

    [Required, RegularExpression("Regular|Gym")]
    [Display(Name = "Routine type")]
    public string TypeCode { get; set; } = "Regular";
}
