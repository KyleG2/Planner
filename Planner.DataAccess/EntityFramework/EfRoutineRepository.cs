using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Routines;
using Planner.DataAccess.Infrastructure.Sql;
using Planner.DataAccess.Repositories;

namespace Planner.DataAccess.EntityFramework;

/// <summary>EF routine queries with the same owner scope and graph consistency as the SQL reader.
/// Graph mutations retain their existing transactional procedures during the staged migration.</summary>
public sealed class EfRoutineRepository(PlanningDbContext db,RoutineRepository commands):IRoutineRepository
{
    /// <summary>Filters and pages in SQL, preserving literal substring matching and creation order.</summary>
    public async Task<RoutineSearchResultData> SearchAsync(RoutineSearchCriteriaData criteria,CancellationToken token=default)
    {
        if(criteria.PageNumber<1||criteria.PageSize is <1 or >100)throw new ArgumentException("Choose a valid routine search page.");
        try {
            var name=criteria.Name?.Trim();var type=criteria.TypeCode?.Trim();
            var query=from r in db.Routines.AsNoTracking() join t in db.RoutineTypes on r.TypeId equals t.Id
                where (string.IsNullOrEmpty(name)||r.Name.Contains(name))&&(string.IsNullOrEmpty(type)||t.Code==type)
                select new {Routine=r,Code=t.Code};
            await using var transaction=await db.Database.BeginTransactionAsync(token);
            await db.Database.ExecuteSqlRawAsync("EXEC [Planning].[LockPlanningGraph]",token);
            var count=await query.CountAsync(token);var offset=((long)criteria.PageNumber-1)*criteria.PageSize;
            var rows=offset>int.MaxValue?[]:await query.OrderByDescending(r=>r.Routine.CreatedOn).ThenByDescending(r=>r.Routine.Id)
                .Skip((int)offset).Take(criteria.PageSize).ToListAsync(token);
            await transaction.CommitAsync(token);
            return new(rows.Select(r=>Summary(r.Routine,r.Code)).ToList(),count);
        }catch(SqlException exception){throw SqlExceptionTranslator.Translate(exception);}
    }

    /// <summary>Loads only this routine's owned placements and display targets under the shared graph lock.</summary>
    public async Task<RoutineAggregateData?> GetByIdAsync(int routineId,CancellationToken token=default)
    {
        try {
            await using var transaction=await db.Database.BeginTransactionAsync(token);
            await db.Database.ExecuteSqlRawAsync("EXEC [Planning].[LockPlanningGraph]",token);
            var routine=await db.Routines.AsNoTracking().SingleOrDefaultAsync(r=>r.Id==routineId,token);
            if(routine is null){await transaction.CommitAsync(token);return null;}
            var types=await db.RoutineTypes.AsNoTracking().ToDictionaryAsync(t=>t.Id,t=>t.Code,token);
            var roots=await db.RoutineItems.AsNoTracking().Where(i=>i.ParentRoutineId==routineId).OrderBy(i=>i.Position).ToListAsync(token);
            var descendants=new List<ContainerPlacementRow>();
            var frontier=roots.Where(i=>i.ContainerId.HasValue).Select(i=>i.ContainerId!.Value).ToArray();
            var visited=new HashSet<int>();var depth=0;
            // Query only owned descendants, in bounded batches. The shared SQL graph lock keeps all
            // these reads at one definition version while other instances publish or edit the graph.
            while(frontier.Length>0){
                if(frontier.Any(id=>!visited.Add(id))||++depth>32767)throw new InvalidDataException("The stored container graph is cyclic or too large.");
                var batch=await db.ContainerItems.AsNoTracking().Where(i=>frontier.Contains(i.ParentContainerId)).ToListAsync(token);
                descendants.AddRange(batch);
                frontier=batch.Where(i=>i.ContainerId.HasValue).Select(i=>i.ContainerId!.Value).ToArray();
            }
            var containerIds=roots.Select(i=>i.ContainerId).Concat(descendants.Select(i=>i.ContainerId)).OfType<int>().Distinct().ToArray();
            var stepIds=roots.Select(i=>i.StepId).Concat(descendants.Select(i=>i.StepId)).OfType<int>().Distinct().ToArray();
            var referenceIds=roots.Select(i=>i.ReferencedRoutineId).Concat(descendants.Select(i=>i.ReferencedRoutineId)).OfType<int>().Distinct().ToArray();
            var containers=await db.Containers.AsNoTracking().Where(i=>containerIds.Contains(i.Id)).ToDictionaryAsync(i=>i.Id,i=>i.Name,token);
            var steps=await db.Steps.AsNoTracking().Where(i=>stepIds.Contains(i.Id)).ToDictionaryAsync(i=>i.Id,i=>i.Text,token);
            var references=await db.Routines.AsNoTracking().Where(i=>referenceIds.Contains(i.Id)).ToDictionaryAsync(i=>i.Id,token);
            var gym=await (from i in db.GymItems.AsNoTracking() join e in db.Exercises on i.ExerciseId equals e.Id
                where i.RoutineId==routineId orderby i.Position select new GymRoutineItemData(i.Id,i.RoutineId,e.Name,i.Weight,i.Sets,i.RestAfterSets,i.Position)).ToListAsync(token);
            RoutineRow? Ref(int? id)=>id.HasValue?references.GetValueOrDefault(id.Value):null;
            string? Container(int? id)=>id.HasValue?containers.GetValueOrDefault(id.Value):null;
            string? Step(int? id)=>id.HasValue?steps.GetValueOrDefault(id.Value):null;
            string? Type(int? id)=>Ref(id) is {} r?types.GetValueOrDefault(r.TypeId):null;
            var items=roots.Select(i=>new RoutineItemData(i.Id,i.ParentRoutineId,i.ContainerId,Container(i.ContainerId),i.ReferencedRoutineId,
                Ref(i.ReferencedRoutineId)?.Name,Type(i.ReferencedRoutineId),i.StepId,Step(i.StepId),i.Position,Ref(i.ReferencedRoutineId)?.CreatedOn,Ref(i.ReferencedRoutineId)?.ModifiedOn)).ToList();
            var nested=descendants.OrderBy(i=>i.ParentContainerId).ThenBy(i=>i.Position).Select(i=>new ContainerItemData(i.Id,i.ParentContainerId,i.ContainerId,
                Container(i.ContainerId),i.ReferencedRoutineId,Ref(i.ReferencedRoutineId)?.Name,Type(i.ReferencedRoutineId),i.StepId,Step(i.StepId),i.Position,
                Ref(i.ReferencedRoutineId)?.CreatedOn,Ref(i.ReferencedRoutineId)?.ModifiedOn)).ToList();
            await transaction.CommitAsync(token);
            return new(Summary(routine,types[routine.TypeId]),items,nested,gym,Convert.ToBase64String(routine.Version));
        }catch(SqlException exception){throw SqlExceptionTranslator.Translate(exception);}
    }
    private static RoutineSummaryData Summary(RoutineRow r,string code)=>new(r.Id,r.Name,r.CreatedOn,r.ModifiedOn,r.TypeId,code);
    /// <summary>Retains the existing creation command during the staged graph migration.</summary>
    public Task<int> CreateAsync(string name,string typeCode,CancellationToken token=default)=>commands.CreateAsync(name,typeCode,token);
    /// <summary>Retains the existing versioned graph/name mutation boundary.</summary>
    public Task UpdateAsync(int routineId,string name,CancellationToken token=default)=>commands.UpdateAsync(routineId,name,token);
    /// <summary>Retains source retirement, incoming-link cleanup and workout-association rules.</summary>
    public Task DeleteAsync(int routineId,CancellationToken token=default)=>commands.DeleteAsync(routineId,token);
}
