// The procedure owns draft concurrency and an atomic publish through existing planning primitives.
using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Drafts;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>Stores recoverable drafts and publishes a validated structural document exactly once.</summary>
public sealed class EditorDraftRepository(IPlannerConnectionFactory connections):IEditorDraftRepository
{
    /// <summary>Executes one owner-scoped draft operation; publishing is one SQL transaction.</summary>
    public async Task<EditorDraft> RunAsync(string action, Guid id, string? kind, int? sourceId, string? version,
        string? original, string? working, byte[]? sourceVersion, byte[]? timingVersion, byte[]? calendarVersion,
        string? payload, CancellationToken token)
    {
        try
        {
            await using var connection = await connections.OpenConnectionAsync(token);
            using var command = new SqlCommand("Planning.EditorDraft",connection) {CommandType=CommandType.StoredProcedure};
            command.Parameters.AddWithValue("@Action",action);command.Parameters.AddWithValue("@Id",id);
            command.Parameters.Add("@Kind",SqlDbType.Char,1).Value=(object?)kind??DBNull.Value;
            command.Parameters.Add("@SourceId",SqlDbType.Int).Value=(object?)sourceId??DBNull.Value;
            command.Parameters.Add("@ExpectedVersion",SqlDbType.Binary,8).Value=version is null?DBNull.Value:Convert.FromBase64String(version);
            command.Parameters.Add("@Original",SqlDbType.NVarChar,-1).Value=(object?)original??DBNull.Value;
            command.Parameters.Add("@Working",SqlDbType.NVarChar,-1).Value=(object?)working??DBNull.Value;
            command.Parameters.Add("@SourceVersion",SqlDbType.Binary,8).Value=(object?)sourceVersion??DBNull.Value;
            command.Parameters.Add("@TimingVersion",SqlDbType.Binary,8).Value=(object?)timingVersion??DBNull.Value;
            command.Parameters.Add("@CalendarVersion",SqlDbType.Binary,8).Value=(object?)calendarVersion??DBNull.Value;
            command.Parameters.Add("@Payload",SqlDbType.NVarChar,-1).Value=(object?)payload??DBNull.Value;
            return JsonSerializer.Deserialize<EditorDraft>((string)(await command.ExecuteScalarAsync(token))!,new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        }
        catch(SqlException exception){throw SqlExceptionTranslator.Translate(exception);}
    }
}
