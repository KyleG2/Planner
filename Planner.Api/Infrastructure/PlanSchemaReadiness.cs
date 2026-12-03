// A missing additive upgrade produces an actionable 503 before any feature mutation is attempted.
using Planner.DataAccess.Abstractions;
namespace Planner.Api.Infrastructure;
/// <summary>Caches successful schema readiness for this API host's fixed database target.</summary>
public sealed class PlanSchemaReadiness
{
    private bool ready;
    /// <summary>Checks only public procedure metadata using the normal restricted, owner-scoped connection.</summary>
    public async Task<bool> CheckAsync(IPlannerConnectionFactory factory,CancellationToken token)
    {
        if(Volatile.Read(ref ready))return true;
        await using var connection=await factory.OpenConnectionAsync(token);
        using var command=connection.CreateCommand();
        command.CommandText="SELECT CASE WHEN OBJECT_ID(N'Planning.PlanFeatures',N'P') IS NOT NULL AND OBJECT_ID(N'Planning.EditorDraft',N'P') IS NOT NULL AND OBJECT_ID(N'Planning.EditorDraftSource',N'P') IS NOT NULL AND OBJECT_ID(N'Planning.LockPlanningGraph',N'P') IS NOT NULL AND EXISTS(SELECT 1 FROM sys.parameters WHERE object_id=OBJECT_ID(N'Planning.OpenPlanWorkout',N'P') AND name=N'@SessionKey') THEN 1 ELSE 0 END";
        command.CommandTimeout=10;
        var exists=Convert.ToInt32(await command.ExecuteScalarAsync(token))==1;
        if(exists)Volatile.Write(ref ready,true);
        return exists;
    }
}
