using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Drafts;
using Planner.DataAccess.Exceptions;
using Planner.DataAccess.Infrastructure.Sql;
using Planner.DataAccess.Repositories;

namespace Planner.DataAccess.EntityFramework;

/// <summary>Real EF draft reads/inserts/updates; the complex graph publish remains one verified SQL transaction.</summary>
public sealed class EfEditorDraftRepository(PlanningDbContext db,EditorDraftRepository publisher):IEditorDraftRepository
{
    /// <summary>Reads and changes private drafts through EF; routes publication to the atomic SQL boundary.</summary>
    public async Task<EditorDraft> RunAsync(string action,Guid id,string? kind,int? sourceId,string? version,string? original,string? working,
        byte[]? sourceVersion,byte[]? timingVersion,byte[]? calendarVersion,string? payload,CancellationToken token)
    {
        if(action=="Commit")return await publisher.RunAsync(action,id,kind,sourceId,version,original,working,sourceVersion,timingVersion,calendarVersion,payload,token);
        try
        {
            if(action=="Read")return View(await db.Drafts.AsNoTracking().SingleOrDefaultAsync(d=>d.Id==id,token)??throw Missing());
            await using var transaction=await db.Database.BeginTransactionAsync(token);
            await db.Database.ExecuteSqlRawAsync("EXEC [Planning].[LockPlanningGraph]",token);
            EditorDraftRow? row;
            if(action=="Begin")
            {
                row=await db.Drafts.SingleOrDefaultAsync(d=>d.Id==id,token);
                if(row is not null&&(row.Kind!=kind||row.SourceId!=sourceId))throw new ArgumentException("A creation identity belongs to its original draft source.");
                if(row is null&&sourceId.HasValue)row=await db.Drafts.SingleOrDefaultAsync(d=>d.Kind==kind&&d.SourceId==sourceId&&d.State=="Open",token);
                if(row is null)
                {
                    if(kind is not ("R" or "E")||original is null||working is null)throw new ArgumentException("Provide a valid draft.");
                    if(sourceId.HasValue){
                        var sources=await db.Database.SqlQuery<DraftSourceVersions>($"EXEC [Planning].[EditorDraftSource] @Kind={kind},@Id={sourceId}").ToListAsync(token);
                        var source=sources.Single();
                        if(source.SourceVersion is null)throw Missing();
                        if(sourceVersion is null||!sourceVersion.SequenceEqual(source.SourceVersion)||!Equal(timingVersion,source.TimingVersion))throw Stale();
                    }
                    row=new EditorDraftRow {Id=id,OwnerId=db.OwnerId,Kind=kind,SourceId=sourceId,Original=original,Working=working,
                        SourceVersion=sourceVersion,TimingVersion=timingVersion,CalendarVersion=calendarVersion,UpdatedOnUtc=DateTime.UtcNow};
                    db.Drafts.Add(row);await db.SaveChangesAsync(token);
                }
            }
            else
            {
                row=await db.Drafts.SingleOrDefaultAsync(d=>d.Id==id,token)??throw Missing();
                if(row.State!="Open")throw new ArgumentException("This draft is closed. Review its saved result before editing again.");
                if(version is null||!Convert.FromBase64String(version).SequenceEqual(row.Version))throw Stale();
                if(action=="Save")row.Working=working??throw new ArgumentException("Provide the working draft.");
                else if(action=="Discard")row.State="Discarded";
                else throw new ArgumentException("Choose a valid draft action.");
                row.UpdatedOnUtc=DateTime.UtcNow;await db.SaveChangesAsync(token);
            }
            await transaction.CommitAsync(token);return View(row);
        }
        catch(DbUpdateConcurrencyException){throw Stale();}
        catch(DbUpdateException exception)when(exception.InnerException is SqlException sql){throw SqlExceptionTranslator.Translate(sql);}
        catch(SqlException exception){throw SqlExceptionTranslator.Translate(exception);}
    }
    private static bool Equal(byte[]? a,byte[]? b)=>a is null?b is null:b is not null&&a.SequenceEqual(b);
    private static EditorDraft View(EditorDraftRow row)=>new(row.Id,row.Kind,row.SourceId,row.State,
        JsonSerializer.Deserialize<JsonElement>(row.Original),JsonSerializer.Deserialize<JsonElement>(row.Working),Convert.ToBase64String(row.Version),row.ResultId);
    private static PlannerDataException Stale()=>new(PlannerDataError.StaleState,51801,"The draft changed. Reload to review the latest version.");
    private static PlannerDataException Missing()=>new(PlannerDataError.NotFound,51803,"The draft or source is unavailable.");
}

/// <summary>Unmapped, owner-filtered procedure result used while opening a draft under the graph lock.</summary>
public sealed class DraftSourceVersions
{
    public byte[]? SourceVersion {get;set;}
    public byte[]? TimingVersion {get;set;}
}
