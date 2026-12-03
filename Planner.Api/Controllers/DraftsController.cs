using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Planner.Business.Models.Drafts;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Routines;

namespace Planner.Api.Controllers;

/// <summary>Authenticated private draft storage and coherent explicit publishing.</summary>
[ApiController,Authorize,Route("api/drafts")]
public sealed class DraftsController(StructuralDraftService drafts,IRoutineRepository routines):ControllerBase
{
    [HttpPost("begin")] public async Task<IActionResult> Begin(BeginStructuralDraft input,CancellationToken token)=>Ok(await drafts.BeginAsync(input,token));
    [HttpGet("{id:guid}")] public async Task<IActionResult> Get(Guid id,CancellationToken token)=>Ok(await drafts.GetAsync(id,token));
    [HttpPost("{id:guid}")] public async Task<IActionResult> Save(Guid id,ChangeStructuralDraft input,CancellationToken token)=>Ok(await drafts.SaveAsync(id,input,token));
    [HttpPost("{id:guid}/publish")] public async Task<IActionResult> Publish(Guid id,ChangeStructuralDraft input,CancellationToken token)=>Ok(await drafts.PublishAsync(id,input.Version,token));
    [HttpPost("{id:guid}/discard")] public async Task<IActionResult> Discard(Guid id,ChangeStructuralDraft input,CancellationToken token)=>Ok(await drafts.DiscardAsync(id,input.Version,token));
    [HttpGet("references")] public async Task<IActionResult> References(string? name,int page=1,CancellationToken token=default)=>Ok(await routines.SearchAsync(new RoutineSearchCriteriaData(name,"Regular",page,10),token));
}
