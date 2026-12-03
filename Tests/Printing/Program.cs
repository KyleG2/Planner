// Read-only print boundary checks with controlled API responses. No SQL or personal account data.
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Planner_App.Clients;
using Planner_App.Clients.Entries;
using Planner_App.Controllers;
using Planner_App.Models.Printing;

var checks=0;
void Check(bool value,string message) {if(!value)throw new Exception(message);checks++;}
var handler=new Responses();
var http=new HttpClient(handler){BaseAddress=new Uri("https://api.fixture/")};
var services=new ServiceCollection().AddLogging().AddControllersWithViews().Services.BuildServiceProvider();
PrintController Controller() {
 var context=new DefaultHttpContext {RequestServices=services};
 var controller=new PrintController(new PlannerJsonClient(http),new PlannerEntryApiClient(http),NullLogger<PrintController>.Instance) {
  ControllerContext=new ControllerContext {HttpContext=context}
 };
 controller.Url=new UrlHelper(new ActionContext(context,new RouteData(),new ActionDescriptor()));
 return controller;
}
handler.Body="""{"date":"2026-11-24","historyStatus":"Live","items":[]}""";
var c=Controller();
var day=(PrintPreviewPage)((ViewResult)await c.Day(new(2026,11,24),"/Plans/Day?date=2026-11-24&calendarMonth=10",default)).Model!;
Check(day.BackUrl.Contains("calendarMonth=10"),"Day calendar context preserved");
Check(day.Snapshot.GetProperty("date").GetString()=="2026-11-24","Selected saved planning date retained");
Check(handler.Paths.Last()=="/api/plans/day?date=2026-11-24","Read uses the selected backend date");
foreach(var bad in new[]{"https://outside.test/","//outside.test/","/Todos/Details/1","/Plans/DayExtra"}){
 var p=(PrintPreviewPage)((ViewResult)await Controller().Day(new(2026,11,24),bad,default)).Model!;
 Check(p.BackUrl=="/Plans/Day?date=2026-11-24","Unrelated/external return is rejected");
}
handler.Body="""{"date":"2026-11-20","historyStatus":"Unavailable","items":[]}""";
var missingHistory=Controller();
Check(await missingHistory.Day(new(2026,11,20),null,default) is ViewResult {Model:PrintFailurePage} && missingHistory.Response.StatusCode==409,"Unknown history cannot masquerade as a printable record");
handler.Body="""{"entry":{"id":1,"type":"R","title":"Saved list"},"isTemplate":true,"items":[]}""";
var todo=(PrintPreviewPage)((ViewResult)await Controller().Todo(1,new(2026,11,24),true,"/Todos/Details/1?template=true&returnUrl=%2FPlans%2FDay",default)).Model!;
Check(todo.Kind=="todo"&&todo.Title=="Saved list","Saved list projection selected");
Check(todo.BackUrl.Contains("returnUrl="),"Nested source context is retained");
Check(handler.Paths.Last()=="/api/entries/1?date=2026-11-24&template=true","Exact occurrence and template identity forwarded");
var invalid=Controller();invalid.ModelState.AddModelError("date","Invalid date");
var before=handler.Paths.Count;
Check(await invalid.Day(null,null,default) is BadRequestObjectResult,"Invalid date rejected");
Check(await invalid.Todo(1,null,false,null,default) is BadRequestObjectResult,"Invalid list date rejected");
Check(await Controller().Todo(0,null,false,null,default) is BadRequestObjectResult,"Invalid ID rejected");
Check(handler.Paths.Count==before,"Invalid selections never call the API");
foreach(var type in new[]{"S","T","O","R","P"}) {
 handler.Body=JsonSerializer.Serialize(new {entry=new {id=1,type,title="Saved"},items=Array.Empty<object>()});
 Check(await Controller().Todo(1,null,false,null,default)is ViewResult,"To-do type is printable: "+type);
}
foreach(var type in new[]{"A","X"}) {
 handler.Body=JsonSerializer.Serialize(new {entry=new {id=1,type,title="Not a to-do"}});
 Check(await Controller().Todo(1,null,false,null,default)is BadRequestObjectResult,"Other entry types cannot enter card printing");
}
foreach(var status in new[]{HttpStatusCode.Unauthorized,HttpStatusCode.Forbidden,HttpStatusCode.NotFound,HttpStatusCode.ServiceUnavailable}) {
 handler.Code=status;handler.Body="""{"detail":"Owned content unavailable"}""";
 var listFailure=Controller();var dayFailure=Controller();
 Check(await listFailure.Todo(1,null,false,null,default)is ViewResult {Model:PrintFailurePage} && listFailure.Response.StatusCode==(int)status,"API ownership/expiry/failure status is preserved in a friendly page");
 Check(await dayFailure.Day(null,null,default)is ViewResult {Model:PrintFailurePage} && dayFailure.Response.StatusCode==(int)status,"Day API failure is preserved without a stale snapshot");
}
Check(handler.Methods.All(m=>m==HttpMethod.Get),"Print controller issues no writes");
Check(typeof(PrintController).GetCustomAttribute<AuthorizeAttribute>()is not null,"Preview requires authentication");
Check(typeof(PrintController).GetCustomAttribute<ResponseCacheAttribute>()is {NoStore:true,Location:ResponseCacheLocation.None},"Preview explicitly disables caching");
handler.Code=HttpStatusCode.OK;
handler.Body="""{"entry":{"id":1,"type":"R","title":"Saved list"},"occurrenceDate":"2026-11-24","isTemplate":false,"isArchived":false,"items":[]}""";
var batch=(PrintPreviewPage)((ViewResult)await Controller().Prepare("todo",null,["1|2026-11-24|false","2||true"],"/Todos/Search?name=milk",default)).Model!;
Check(batch.Snapshot.GetArrayLength()==2,"Every selected list is retained");
Check(handler.Paths.TakeLast(2).SequenceEqual(new[]{"/api/entries/1?date=2026-11-24&template=false","/api/entries/2?date=&template=true"}),"Batch keeps selection order and exact occurrence/template parameters");
Check(batch.BackUrl=="/Todos/Search?name=milk"&&batch.SelectionUrl!.Contains("pick="),"Batch source and editable selection retained");
before=handler.Paths.Count;
foreach(var picks in new[]{Array.Empty<string>(),new[]{"1||false","1||false"},new[]{"-1||false"},new[]{"1|invalid|false"},new[]{"1|2026-11-24|true"},Enumerable.Range(1,51).Select(i=>i+"||false").ToArray()})
 Check(await Controller().Prepare("todo",null,picks,null,default)is BadRequestObjectResult,"Malformed or duplicate selections rejected");
Check(handler.Paths.Count==before,"All keys validated before any batch reads");
var same=Controller();
Check(await same.Prepare("todo",null,["1||false","1|2026-11-24|false"],null,default)is ViewResult {Model:PrintFailurePage}&&same.Response.StatusCode==409,"Resolved duplicate occurrences cannot print twice accidentally");
handler.Body="""{"entry":{"id":1,"type":"R","title":"Archived list"},"isArchived":true,"items":[]}""";
Check(await Controller().Prepare("todo",null,["1||false"],null,default)is ViewResult {Model:PrintFailurePage},"Unavailable historical checkmarks require explicit resolution");
handler.Body="""{"date":"2026-11-24","historyStatus":"Live","items":[]}""";
before=handler.Paths.Count;
var week=(PrintPreviewPage)((ViewResult)await Controller().Prepare("day",new(2026,11,23),null,"/Plans/Day?date=2026-11-24",default)).Model!;
Check(week.Snapshot.GetArrayLength()==7,"Whole week loaded in one snapshot");
Check(handler.Paths.Skip(before).SequenceEqual(Enumerable.Range(23,7).Select(d=>$"/api/plans/day?date=2026-11-{d}")),"Exactly seven consecutive selected dates requested");
handler.Body="""{"date":"2026-11-20","historyStatus":"Unavailable","items":[]}""";
Check(await Controller().Prepare("day",new(2026,11,20),null,null,default)is ViewResult {Model:PrintFailurePage},"A missing historical day blocks the full week rather than omitting a date");
foreach(var code in new[]{HttpStatusCode.NotFound,HttpStatusCode.Forbidden,HttpStatusCode.Unauthorized}){
 handler.Code=code;handler.Body="""{"detail":"Selected content unavailable"}""";
 var failed=Controller();
 Check(await failed.Prepare("todo",null,["1||false","2||false"],null,default)is ViewResult {Model:PrintFailurePage}&&failed.Response.StatusCode==(int)code,"Batch account failures return no partial printable snapshot");
}
Check(handler.Methods.All(m=>m==HttpMethod.Get),"Batch selection and preparation issue only GETs");
Console.WriteLine(checks+" printing boundary checks passed.");

sealed class Responses:HttpMessageHandler {
 public string Body="{}";public HttpStatusCode Code=HttpStatusCode.OK;public List<string> Paths=[];public List<HttpMethod> Methods=[];
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken token) {
  Paths.Add(r.RequestUri!.PathAndQuery);Methods.Add(r.Method);
  return Task.FromResult(new HttpResponseMessage(Code){Content=new StringContent(Body,Encoding.UTF8,"application/json")});
 }
}
