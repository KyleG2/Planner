using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Planner.DataAccess.Abstractions;

namespace Planner.DataAccess.EntityFramework;

/// <summary>Restamps authenticated ownership after every EF connection open, including pooled reuse.</summary>
public sealed class PlanningOwnerInterceptor(IPlannerOwner owner):DbConnectionInterceptor
{
    private Guid RequireOwner()=>owner.Id is var id&&id!=Guid.Empty?id:throw new UnauthorizedAccessException("Planning requires an authenticated owner.");
    public override InterceptionResult ConnectionOpening(DbConnection connection,ConnectionEventData eventData,InterceptionResult result){RequireOwner();return result;}
    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection,ConnectionEventData eventData,InterceptionResult result,CancellationToken token=default){RequireOwner();return ValueTask.FromResult(result);}
    public override void ConnectionOpened(DbConnection connection,ConnectionEndEventData eventData){using var command=Command(connection);command.ExecuteNonQuery();}
    public override async Task ConnectionOpenedAsync(DbConnection connection,ConnectionEndEventData eventData,CancellationToken token=default){await using var command=Command(connection);await command.ExecuteNonQueryAsync(token);}
    private DbCommand Command(DbConnection connection){
        var command=connection.CreateCommand();command.CommandText="EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=@OwnerId;";
        var parameter=command.CreateParameter();parameter.ParameterName="@OwnerId";parameter.DbType=DbType.Guid;parameter.Value=RequireOwner();command.Parameters.Add(parameter);return command;
    }
}
