using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients;

namespace Planner_App.Controllers;

/// <summary>Draft editor shell and authenticated API forwarding; publishing remains behind the API.</summary>
[Authorize,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class DraftsController(PlannerJsonClient client):Controller
{
    [HttpGet] public IActionResult Edit(Guid? id,string? kind,int? sourceId,string? type,string? title,string? returnUrl)
    {
        if(!ModelState.IsValid||id is null&&kind is not ("R" or "E")||sourceId is <1)return BadRequest("Choose a valid draft source.");
        var fallback=sourceId is int source?(kind=="R"?"/Routines/Details/":"/Todos/Details/")+source:kind=="R"?"/Routines/Search":"/Todos/Create";
        var path=returnUrl?.Split('?', '#')[0];
        ViewData["Back"]=Url.IsLocalUrl(returnUrl)&&(path==fallback||path is "/Routines/Search" or "/Todos/Search" or "/Schedule" or "/Schedule/Day" or "/Plans/Day")?returnUrl:fallback;
        return View(new {id,kind,sourceId,type,title});
    }
    [HttpPost] public Task<IActionResult> Begin([FromBody]JsonElement body,CancellationToken token)=>Forward("api/drafts/begin",body,token);
    [HttpGet] public Task<IActionResult> Data(Guid id,CancellationToken token)=>Forward("api/drafts/"+id,null,token);
    [HttpPost] public Task<IActionResult> Save(Guid id,[FromBody]JsonElement body,CancellationToken token)=>Forward("api/drafts/"+id,body,token);
    [HttpPost] public Task<IActionResult> Publish(Guid id,[FromBody]JsonElement body,CancellationToken token)=>Forward("api/drafts/"+id+"/publish",body,token);
    [HttpPost] public Task<IActionResult> Discard(Guid id,[FromBody]JsonElement body,CancellationToken token)=>Forward("api/drafts/"+id+"/discard",body,token);
    [HttpGet] public Task<IActionResult> References(string? name,int page=1,CancellationToken token=default)=>Forward("api/drafts/references?name="+Uri.EscapeDataString(name??"")+"&page="+page,null,token);
    private async Task<IActionResult> Forward(string path,JsonElement? body,CancellationToken token)
    {
        if(!ModelState.IsValid)return BadRequest(new {detail="Check the draft options."});
        try{return Json(await client.SendAsync(path,body,token));}
        catch(Exception exception)when(exception is HttpRequestException or TaskCanceledException){return StatusCode(exception is HttpRequestException {StatusCode: {} code}?(int)code:503,new {detail=exception is HttpRequestException {StatusCode:not null}?exception.Message:"The draft outcome could not be confirmed. Keep this page open and check its status before retrying."});}
    }
}
