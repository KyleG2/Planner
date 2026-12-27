// Draft-only autosave preserves an immutable server baseline. Publishing validates the complete
// working tree and delegates one owner-scoped transaction to the existing planning SQL primitives.
using System.Text.Json;
using Planner.Business.Models.Drafts;
using Planner.Business.Models.Plans;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Drafts;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Repositories;

namespace Planner.Business.Services;

/// <summary>Creates, recovers, validates and atomically publishes private routine/list drafts.</summary>
public sealed class StructuralDraftService(IEditorDraftRepository drafts,IRoutineRepository routines,
    IPlannerEntryRepository entries,PlannerEntryService entryService,PlanTreeService trees, IPlanRepository? plans = null)
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static string Encode<T>(T value)=>JsonSerializer.Serialize(value,Json);
    private static T Decode<T>(JsonElement value)=>value.Deserialize<T>(Json)!;

    /// <summary>Loads an exact owner-authorised draft or its immutable commit/discard receipt.</summary>
    public Task<EditorDraft> GetAsync(Guid id,CancellationToken token)=>Run("Read",id,null,null,null,null,null,token);

    /// <summary>Starts or resumes one draft for a source; no active definition is created here.</summary>
    public async Task<EditorDraft> BeginAsync(BeginStructuralDraft input,CancellationToken token)
    {
        if(input.Id==Guid.Empty||input.Kind is not ("R" or "E")||input.SourceId is <1)throw new ArgumentException("Choose a valid draft and source.");
        var doc=new StructuralDraft {Title=input.Title??"",Type=input.Type??(input.Kind=="R"?"Regular":"S")};
        string? version=null,timingVersion=null;var context=await entryService.ContextAsync(token);
        if(input.Kind=="R")
        {
            if(input.SourceId is int id)
            {
                var data=await routines.GetByIdAsync(id,token)??throw new ArgumentException("This routine no longer exists.");
                doc.Title=data.Routine.Name;doc.Type=data.Routine.TypeCode;version=data.Version;
                var timing=await trees.GetAsync("R",id,token);timingVersion=timing.Version;doc.Start=timing.Root.Start;
                var starts=PlanTiming.All(timing.Root).Where(n=>!n.ReadOnly).ToDictionary(n=>n.Key,n=>n.Start);
                DraftNode Node(string key,int? container,string? name,int? reference,string? text)=>new() {
                    Key=key,Kind=container.HasValue?"Container":reference.HasValue?"Reference":"Step",ContainerId=container,
                    ReferenceId=reference,Title=name??text??"Linked routine",Start=starts.GetValueOrDefault(key),
                    Children=container is int parent?data.ContainerItems.Where(c=>c.ParentContainerId==parent).OrderBy(c=>c.Position)
                        .Select(c=>Node("c"+c.ContainerItemId,c.ContainerId,c.ContainerName,c.ReferencedRoutineId,c.StepText)).ToList():[] };
                doc.Nodes=doc.Type=="Gym"?data.GymItems.OrderBy(g=>g.Position).Select(g=>new DraftNode {
                    Key="g"+g.Id,Kind="Exercise",Title=g.Exercise,Weight=g.Weight,Sets=g.Sets,Rest=g.RestAfterSets }).ToList()
                    :data.RoutineItems.OrderBy(r=>r.Position).Select(r=>Node("r"+r.RoutineItemId,r.ContainerId,r.ContainerName,r.ReferencedRoutineId,r.StepText)).ToList();
            }
            if(doc.Type is not ("Regular" or "Gym"))throw new ArgumentException("Choose a regular or gym routine.");
        }
        else
        {
            if(input.SourceId is int id)
            {
                var data=(await entries.GetAsync(id,token)).Entries.Single();
                if(data.Type=="A")throw new ArgumentException("Appointments use their own editor.");
                if(data.CompletedAtUtc.HasValue&&data.Type is "S" or "O")throw new ArgumentException("Completed one-off to-dos remain read-only.");
                doc.SavedEntry=data;version=data.Version;doc.Entry=JsonSerializer.Deserialize<EntryDefinition>(Encode(data),Json)!;
                doc.Title=data.Title;doc.Type=data.Type;
                var starts=new Dictionary<string,int?>();
                if(data.Type is "O" or "R" or "P") {
                    var timing=await trees.GetAsync("E",id,token);timingVersion=timing.Version;doc.Start=timing.Root.Start;
                    starts=PlanTiming.All(timing.Root).ToDictionary(n=>n.Key,n=>n.Start);
                }
                doc.Nodes=data.Items.OrderBy(i=>i.Position).Select(i=>new DraftNode {Key="i"+i.Id.ToString("D"),Kind="To-do",Title=i.Text,Start=starts.GetValueOrDefault("i"+i.Id.ToString("D"))}).ToList();
            }
            else
            {
                if(doc.Type is not ("S" or "T" or "O" or "R" or "P"))throw new ArgumentException("Choose a to-do type.");
                doc.Entry=new EntryDefinition {Type=doc.Type,Title=doc.Title,Date=doc.Type is "S" or "O"?context.Today:null,
                    IsRecurring=doc.Type is "T" or "R",IsScheduled=false};
            }
        }
        if (input.SourceId is int source && plans is not null)
        {
            var snapshot = await plans.FeatureAsync("ReadAssignment",new { kind=input.Kind,id=source },token);
            if (snapshot.GetProperty("version").GetString()!=version || snapshot.GetProperty("calendarVersion").GetString()!=context.CalendarVersion)
                throw new ArgumentException("The schedule changed while opening this draft. Reopen it to see the saved values.");
            doc.Schedule=Decode<AssignmentSchedule>(snapshot.GetProperty("schedule"));
        }
        await CaptureReferences(doc,new(),input.SourceId,token);
        return await drafts.RunAsync("Begin",input.Id,input.Kind,input.SourceId,null,Encode(doc),Encode(doc),
            version is null?null:PlannerEntryService.Version(version),timingVersion is null?null:PlannerEntryService.Version(timingVersion),
            PlannerEntryService.Version(context.CalendarVersion),null,token);
    }

    /// <summary>Autosaves only the working document, preserving trusted identity/reference metadata.</summary>
    public async Task<EditorDraft> SaveAsync(Guid id,ChangeStructuralDraft input,CancellationToken token)
    {
        PlannerEntryService.Version(input.Version);
        var row=await GetAsync(id,token);var original=Decode<StructuralDraft>(row.Original);
        var previous=Decode<StructuralDraft>(row.Working);var doc=input.Document??throw new ArgumentException("Provide the draft document.");
        ValidateShape(original,doc,row.Kind,row.SourceId);
        var references=new Dictionary<int,DraftReference>(previous.References);
        doc.CopySources=[];
        foreach(var copy in OwnedNodes(doc.Nodes).Where(n=>n.CopiedFromDraftId.HasValue).GroupBy(n=>n.CopiedFromDraftId!.Value)){
            if(copy.Key==id)continue;
            var requested=copy.First().CopiedFromVersion??throw new ArgumentException("Reload the copied source.");
            PlannerEntryService.Version(requested);
            var source=await GetAsync(copy.Key,token);
            if(source.Version!=requested||copy.Any(n=>n.CopiedFromVersion!=requested))throw new ArgumentException("The copied source draft changed. Copy it again before saving.");
            var sourceDoc=Decode<StructuralDraft>(source.Working);
            if(source.Kind!=row.Kind||row.Kind=="R"&&sourceDoc.Type!=doc.Type)throw new ArgumentException("Copy from a compatible definition.");
            doc.CopySources.Add(new(source.Id,source.Version));
            doc.CopySources.AddRange(sourceDoc.CopySources.Where(c=>c.DraftId!=id));
            foreach(var reference in sourceDoc.References)references.TryAdd(reference.Key,reference.Value);
        }
        doc.CopySources=doc.CopySources.Distinct().ToList();
        if(doc.CopySources.Count>512)throw new ArgumentException("This draft has too many copied sources. Publish a smaller batch first.");
        await CaptureReferences(doc,references,row.SourceId,token);
        return await Run("Save",id,row.Kind,row.SourceId,input.Version,null,Encode(doc),token);
    }

    /// <summary>Publishes one exact acknowledged draft version; a committed draft returns the same receipt.</summary>
    public async Task<EditorDraft> PublishAsync(Guid id,string version,CancellationToken token)
    {
        PlannerEntryService.Version(version);var row=await GetAsync(id,token);
        if(row.State=="Committed")return row;
        var original=Decode<StructuralDraft>(row.Original);var doc=Decode<StructuralDraft>(row.Working);
        ValidateShape(original,doc,row.Kind,row.SourceId);ValidateComplete(doc,row.Kind);
        EntryDefinition? definition=null;
        if(row.Kind=="E")
        {
            definition=doc.Entry??throw new ArgumentException("Provide the to-do definition.");
            definition.Title=doc.Title;definition.Items=doc.Nodes.Select(n=>new EntryItemInput(Guid.Parse(n.Key[1..]),n.Title.Trim())).ToList();
            if(!row.SourceId.HasValue && doc.Schedule is null && doc.Type is ("O" or "R") && definition.SameTimeEveryDay && doc.Start is int minute)
                definition.Time=TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minute%1440)).ToString("HH:mm:ss");
            PlannerEntryService.Validate(definition,original.SavedEntry,await entryService.ContextAsync(token));
        }
        var schedule = Encode(doc.Schedule)==Encode(original.Schedule) ? null : doc.Schedule;
        if (schedule is not null) {
            var calendar=await entryService.ContextAsync(token);
            schedule.Validate(calendar.Today,calendar.MaxDate);
            if(row.Kind=="R") PlanTiming.ValidateSchedule(TimingTree(doc),schedule,calendar.Today);
        }
        var payload=Encode(new {schedule,title=doc.Title.Trim(),type=doc.Type,rootStart=doc.Start,nodes=Flatten(doc),oldNodes=Flatten(original),definition,
            copies=doc.CopySources.Select(c=>new {draftId=c.DraftId,version=Hex(c.Version)}),
            references=doc.References.Select(r=>new {id=r.Key,version=Hex(r.Value.Version),timingVersion=r.Value.TimingVersion is null?null:Hex(r.Value.TimingVersion)})});
        return await Run("Commit",id,row.Kind,row.SourceId,version,null,null,token,payload);
    }

    /// <summary>Discards only an open draft; a completed publish is never undone.</summary>
    public Task<EditorDraft> DiscardAsync(Guid id,string version,CancellationToken token)
    {PlannerEntryService.Version(version);return Run("Discard",id,null,null,version,null,null,token);}

    /// <summary>Checks provisional identities, original ownership and tree bounds without requiring complete text.</summary>
    public static void ValidateShape(StructuralDraft original,StructuralDraft doc,string kind,int? sourceId)
    {
        if(doc.Title is null||doc.Title.Length>150||doc.Nodes is null)throw new ArgumentException("Use a title up to 150 characters.");
        if(kind=="R"&&doc.Type is not ("Regular" or "Gym")||kind=="E"&&(doc.Entry is null||doc.Entry.Type is not ("S" or "T" or "O" or "R" or "P")))throw new ArgumentException("Choose a valid routine or to-do type.");
        if(sourceId.HasValue&&doc.Type!=original.Type)throw new ArgumentException("A saved definition keeps its type.");
        var old=Flatten(original).ToDictionary(n=>n.Key);var flat=Flatten(doc);
        if(flat.Count>2000||flat.Select(n=>n.Key).Distinct().Count()!=flat.Count)throw new ArgumentException("Use distinct placement identities and at most 2000 items.");
        foreach(var n in flat)
        {
            if(n.Key.Length>80||n.Title is null||n.Title.Length>300||n.Start is <0 or >=44640||n.Kind is not ("Step" or "Container" or "Reference" or "Exercise" or "To-do"))throw new ArgumentException("Check the draft item and planned time.");
            if(old.TryGetValue(n.Key,out var prior)) {
                if(n.ParentKey!=prior.ParentKey||n.Kind!=prior.Kind||n.ReferenceId!=prior.ReferenceId)throw new ArgumentException("Existing placements retain their kind and parent. Copy/remove to use a new placement.");
            } else if(kind=="E" ? n.Key.Length!=37||n.Key[0]!='i'||!Guid.TryParse(n.Key[1..],out _) : n.Key.Length!=37||n.Key[0]!='n'||!Guid.TryParse(n.Key[1..],out _))throw new ArgumentException("New items need provisional identities.");
            if(kind=="E"&&(n.Kind!="To-do"||n.ParentKey!="root")||kind=="R"&&doc.Type=="Gym"&&(n.Kind!="Exercise"||n.ParentKey!="root")||kind=="R"&&doc.Type=="Regular"&&n.Kind is "Exercise" or "To-do")throw new ArgumentException("This item does not belong to this definition type.");
        }
        // Never accept client changes to source record state or existing scheduling fields.
        doc.SavedEntry=original.SavedEntry;
        if(sourceId.HasValue&&kind=="E")doc.Entry=JsonSerializer.Deserialize<EntryDefinition>(Encode(original.Entry),Json);
        if(doc.Entry is not null){doc.Entry.Title=doc.Title;doc.Type=doc.Entry.Type;}
        if(doc.Start is <0 or >=44640)throw new ArgumentException("A plan must fit within 31 days.");
    }

    /// <summary>Checks the final editable values and coherent times before the publish transaction.</summary>
    private static PlanNode TimingTree(StructuralDraft doc) => new() {Key="root",Title=doc.Title,Start=doc.Start,
        Children=doc.Type=="Gym"?[]:doc.Nodes.Select(n=>Timing(n,doc.References)).ToList()};

    public static void ValidateComplete(StructuralDraft doc,string kind)
    {
        if(string.IsNullOrWhiteSpace(doc.Title))throw new ArgumentException("Enter a definition title.");
        if(kind=="E"&&doc.Start>=1440)throw new ArgumentException("A list starts on Day 1. Individual to-dos can continue on later days.");
        if(Flatten(doc).Where(n=>n.Kind=="Reference").GroupBy(n=>n.ParentKey).Any(g=>g.Select(n=>n.ReferenceId).Distinct().Count()!=g.Count()))
            throw new ArgumentException("Each parent can link to the same routine once. Use a separate container for another placement.");
        foreach(var n in Flatten(doc)) {
            if(string.IsNullOrWhiteSpace(n.Title)||n.Title.Length>(n.Kind is "Step" or "Container"?75:n.Kind=="To-do"?300:150))throw new ArgumentException("Enter a valid name or text for every item.");
            if(n.Kind=="Exercise"&&(n.Weight is <0 or >999999.99m||decimal.Round(n.Weight,2)!=n.Weight||n.Sets<1||n.Rest<0))throw new ArgumentException("Check exercise weight, sets and rest.");
        }
        var tree=TimingTree(doc);
        if (!PlanTiming.Align(tree, false, out var conflict,kind=="R")) throw new ArgumentException(conflict);
        if (PlanTiming.All(tree).Any(n => n.Start is <0 or >=44640)) throw new ArgumentException("Planned times must fit within 31 days.");
        if(doc.Type=="P"&&(doc.Start.HasValue||doc.Nodes.Any(n=>n.Start.HasValue)))throw new ArgumentException("Permanent lists do not have individual planned times.");
    }

    private async Task CaptureReferences(StructuralDraft doc,Dictionary<int,DraftReference> previous,int? sourceId,CancellationToken token)
    {
        doc.References=new();
        foreach(var id in Flatten(doc).Where(n=>n.Kind=="Reference").Select(n=>n.ReferenceId??0).Distinct())
        {
            if(id<1||id==sourceId)throw new ArgumentException("Choose another regular routine to reference.");
            if(previous.TryGetValue(id,out var retained)){doc.References[id]=retained;continue;}
            var timing=await trees.GetAsync("R",id,token);
            if(timing.Root.Type!="Routine")throw new ArgumentException("Only regular routines can be linked here.");
            if(sourceId.HasValue && PlanTiming.All(timing.Root).Any(n=>n.RoutineId==sourceId))throw new ArgumentException("This reference would create a cycle.");
            doc.References[id]=new(timing.SourceVersion,timing.Version,timing.Root);
        }
        // Include nested source versions so unchanged outer links cannot conceal an inner edit.
        foreach(var nested in doc.References.Values.SelectMany(r=>PlanTiming.All(r.Root)).Where(n=>n.RoutineId.HasValue).GroupBy(n=>n.RoutineId!.Value).ToArray())
        {
            var captured=nested.First();
            if(nested.Any(n=>n.SourceVersion!=captured.SourceVersion||n.TimingVersion!=captured.TimingVersion))throw new ArgumentException("A nested source changed while opening the draft. Reload to review a consistent version.");
            if(!doc.References.ContainsKey(nested.Key)){
                var timing=await trees.GetAsync("R",nested.Key,token);
                doc.References[nested.Key]=previous.GetValueOrDefault(nested.Key)??new(captured.SourceVersion??throw new ArgumentException("Reload the linked source."),captured.TimingVersion,timing.Root);
            }
        }
    }

    private static PlanNode Timing(DraftNode n,Dictionary<int,DraftReference> references)
    {
        if(n.Kind=="Reference") {
            if(n.ReferenceId is not int id||!references.TryGetValue(id,out var source))throw new ArgumentException("Reload the linked routine before saving.");
            var linked=JsonSerializer.Deserialize<PlanNode>(Encode(source.Root),Json)!;
            var offset=n.Start.HasValue?n.Start.Value-(PlanTiming.Anchor(linked) ?? 0):0;PlanTiming.Shift(linked,offset);linked.Key=n.Key;return linked;
        }
        return new PlanNode {Key=n.Key,Title=n.Title,Type=n.Kind,Start=n.Start,Children=n.Children.Select(c=>Timing(c,references)).ToList()};
    }

    /// <summary>Flattens owned nodes in parent-first order while bounding depth and total work.</summary>
    public static List<FlatDraftNode> Flatten(StructuralDraft doc)
    {
        var result=new List<FlatDraftNode>();
        void Walk(List<DraftNode> nodes,string parent,int depth){
            if(depth>31||nodes is null)throw new ArgumentException("Split overly deep definitions into smaller routines.");
            for(var index=0;index<nodes.Count;index++){
                var n=nodes[index]??throw new ArgumentException("Choose valid draft items.");
                if(result.Count>=2001)throw new ArgumentException("This definition has too many items.");
                result.Add(new(n.Key,parent,index+1,depth,n.Kind,n.Title,n.ContainerId,n.ReferenceId,n.Start,n.Weight,n.Sets,n.Rest));
                if(n.Key is null||n.Children is null)throw new ArgumentException("Provide a draft identity and child collection.");
                if(n.Children.Count>0&&n.Kind!="Container")throw new ArgumentException("Only owned containers can contain draft children.");
                Walk(n.Children,n.Key,depth+1);
            }
        }
        Walk(doc.Nodes,"root",0);return result;
    }

    private Task<EditorDraft> Run(string action,Guid id,string? kind,int? sourceId,string? version,string? original,string? working,CancellationToken token,string? payload=null)
        =>drafts.RunAsync(action,id,kind,sourceId,version,original,working,null,null,null,payload,token);
    private static string Hex(string version)=>"0x"+Convert.ToHexString(PlannerEntryService.Version(version));
    private static IEnumerable<DraftNode> OwnedNodes(IEnumerable<DraftNode> nodes)=>nodes.SelectMany(n=>new[]{n}.Concat(OwnedNodes(n.Children)));
}

/// <summary>Validated parent-first SQL publish input; keys map provisional placements to committed IDs.</summary>
public sealed record FlatDraftNode(string Key,string ParentKey,int Position,int Depth,string Kind,string Title,int? ContainerId,
    int? ReferenceId,int? Start,decimal Weight,int Sets,int Rest);
