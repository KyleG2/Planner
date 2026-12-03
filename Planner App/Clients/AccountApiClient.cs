// MVC supplies presentation and safe local return navigation; the API validates credentials.
using System.Net;
namespace Planner_App.Clients;

/// <summary>Relays only the API's account-cookie responses to this browser, without a pooled cookie jar.</summary>
public sealed class AccountApiClient(HttpClient client,IHttpContextAccessor accessor)
{
    /// <summary>Posts credentials through the shared antiforgery/cookie forwarding handler.</summary>
    public Task<bool> LoginAsync(string username,string password,CancellationToken token) =>
        SendAsync("login",new {username,password},token);
    /// <summary>Expires the backend-issued session at both client and API boundaries.</summary>
    public Task<bool> LogoutAsync(CancellationToken token)=>SendAsync("logout",new {},token);
    /// <summary>Starts or ends a demo while relaying only the backend-issued account cookie.</summary>
    public Task<bool> DemoAsync(string action,Guid creationToken,CancellationToken token)=>
        SendAsync(action,new {creationToken},token,demo:true);
    private async Task<bool> SendAsync(string action,object input,CancellationToken token,bool demo=false)
    {
        using var response=await client.PostAsJsonAsync((demo?"api/demo/":"api/account/")+action,input,token);
        if(response.StatusCode==HttpStatusCode.Unauthorized || response.StatusCode==HttpStatusCode.TooManyRequests)return false;
        response.EnsureSuccessStatusCode();
        if(response.Headers.TryGetValues("Set-Cookie",out var cookies))
            foreach(var cookie in cookies)
                if(cookie.StartsWith("Planner.Account=",StringComparison.Ordinal) ||
                   System.Text.RegularExpressions.Regex.IsMatch(cookie,@"^Planner\.AccountC\d+="))
                    accessor.HttpContext!.Response.Headers.Append("Set-Cookie",cookie);
        return true;
    }
}
