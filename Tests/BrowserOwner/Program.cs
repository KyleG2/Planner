// Verifies the actual API owner resolver ignores caller-supplied browser/query identifiers.
using System.Security.Claims;
using Planner.Api.Infrastructure;
var expected=Guid.NewGuid();var caller=Guid.NewGuid();
var context=new DefaultHttpContext();
context.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,expected.ToString())],"Test"));
context.Request.Headers["PlannerOwnerId"]=caller.ToString();
context.Request.QueryString=new QueryString("?ownerId="+caller);
context.Items["data-planner-owner"]=caller;
var owner=new AuthenticatedOwner(new HttpContextAccessor{HttpContext=context});
if(owner.Id!=expected)throw new Exception("Caller input selected the server owner.");
context.Items["data-planner-owner"]=Guid.NewGuid();
if(owner.Id!=expected)throw new Exception("Changing browser state changed the server owner.");
context.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,caller.ToString())]));
try{_=owner.Id;throw new Exception("Unauthenticated owner accepted.");}catch(UnauthorizedAccessException){}
context.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,Guid.Empty.ToString())],"Test"));
try{_=owner.Id;throw new Exception("Empty owner accepted.");}catch(UnauthorizedAccessException){}
Console.WriteLine("4 claim-derived owner checks passed.");
