using System.Text.Json;
using Planner.DataAccess.Contracts.Plans;
namespace Planner.DataAccess.Abstractions.Repositories;
/// <summary>Owner-scoped persistence contract for timing, captured history and planned-session identity.</summary>
public interface IPlanRepository
{
 Task<PlanStateData> GetAsync(CancellationToken token=default);
 Task<int> SaveAsync(PlanTimingData data,string sourceVersion,IReadOnlyList<PlanOrderData> orders,CancellationToken token);
 Task<int> CheckAsync(string kind,int id,DateOnly origin,string path,bool selected,CancellationToken token);
 Task<int> OpenWorkoutAsync(int routineId,DateOnly date,string sessionKey,CancellationToken token);
 Task<JsonElement> FeatureAsync(string action,object payload,CancellationToken token);
}
