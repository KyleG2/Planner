using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Planner.DataAccess.Abstractions;

namespace Planner.DataAccess.EntityFramework;

/// <summary>Owner-scoped planning persistence. Schema upgrades remain explicit SQL-project operations.</summary>
public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options,IPlannerOwner owner):DbContext(options)
{
    public Guid OwnerId=>owner.Id!=Guid.Empty?owner.Id:throw new UnauthorizedAccessException("Planning requires an owner.");
    public DbSet<EditorDraftRow> Drafts=>Set<EditorDraftRow>();
    public DbSet<RoutineRow> Routines=>Set<RoutineRow>();
    public DbSet<RoutineTypeRow> RoutineTypes=>Set<RoutineTypeRow>();
    public DbSet<RoutinePlacementRow> RoutineItems=>Set<RoutinePlacementRow>();
    public DbSet<ContainerPlacementRow> ContainerItems=>Set<ContainerPlacementRow>();
    public DbSet<ContainerRow> Containers=>Set<ContainerRow>();
    public DbSet<StepRow> Steps=>Set<StepRow>();
    public DbSet<GymItemRow> GymItems=>Set<GymItemRow>();
    public DbSet<ExerciseRow> Exercises=>Set<ExerciseRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Ignore<OwnedPlanningRow>();
        var utc=new ValueConverter<DateTime,DateTime>(value=>value,value=>DateTime.SpecifyKind(value,DateTimeKind.Utc));
        var draft=Owned<EditorDraftRow>(model,"EditorDrafts");draft.HasKey(d=>new {d.OwnerId,d.Id});draft.Property(d=>d.Id).ValueGeneratedNever();
        draft.Property(d=>d.Kind).HasColumnType("char(1)");draft.Property(d=>d.State).HasColumnType("varchar(10)");
        draft.Property(d=>d.Original).HasColumnType("nvarchar(max)");draft.Property(d=>d.Working).HasColumnType("nvarchar(max)");
        draft.Property(d=>d.Version).IsRowVersion();draft.Property(d=>d.SourceVersion).HasColumnType("binary(8)");
        draft.Property(d=>d.TimingVersion).HasColumnType("binary(8)");draft.Property(d=>d.CalendarVersion).HasColumnType("binary(8)");
        draft.Property(d=>d.UpdatedOnUtc).HasColumnType("datetime2(3)").HasConversion(utc);
        draft.HasIndex(d=>new {d.OwnerId,d.Kind,d.SourceId}).IsUnique().HasFilter("[State]='Open' AND [SourceId] IS NOT NULL");
        var routine=Owned<RoutineRow>(model,"Routines");routine.HasKey(r=>r.Id);routine.Property(r=>r.Version).IsRowVersion();
        routine.Property(r=>r.Name).HasMaxLength(150);routine.Property(r=>r.CreatedOn).HasColumnType("datetime2(0)").HasConversion(utc);routine.Property(r=>r.ModifiedOn).HasColumnType("datetime2(0)").HasConversion(utc);
        model.Entity<RoutineTypeRow>().ToTable("RoutineTypes","Planning");model.Entity<RoutineTypeRow>().HasKey(t=>t.Id);model.Entity<RoutineTypeRow>().Property(t=>t.Code).HasMaxLength(50);
        Owned<RoutinePlacementRow>(model,"RoutineItems").HasKey(i=>i.Id);
        Owned<ContainerPlacementRow>(model,"ContainerItems").HasKey(i=>i.Id);
        Owned<ContainerRow>(model,"Containers").HasKey(i=>i.Id);model.Entity<ContainerRow>().Property(i=>i.Name).HasMaxLength(75);
        Owned<StepRow>(model,"Steps").HasKey(i=>i.Id);model.Entity<StepRow>().Property(i=>i.Text).HasMaxLength(75);
        Owned<ExerciseRow>(model,"Exercises").HasKey(i=>i.Id);model.Entity<ExerciseRow>().Property(i=>i.Name).HasMaxLength(150);
        Owned<GymItemRow>(model,"GymRoutineItems").HasKey(i=>i.Id);model.Entity<GymItemRow>().Property(i=>i.Weight).HasPrecision(8,2);
    }
    private EntityTypeBuilder<T> Owned<T>(ModelBuilder model,string table)where T:OwnedPlanningRow
    {
        var entity=model.Entity<T>();entity.HasBaseType((Type?)null);entity.ToTable(table,"Planning");
        entity.HasQueryFilter(row=>row.OwnerId==OwnerId);return entity;
    }
    private void GuardWrites(){
        var id=OwnerId;
        foreach(var entry in ChangeTracker.Entries<OwnedPlanningRow>().Where(e=>e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)){
            if(entry.Entity is not EditorDraftRow)throw new InvalidOperationException("Routine graph changes use the verified atomic planning boundary.");
            if(entry.State==EntityState.Deleted)throw new InvalidOperationException("Draft receipts are retained for recovery and idempotent publication.");
            if(entry.State==EntityState.Added)entry.Entity.OwnerId=id;
            else if(entry.Entity.OwnerId!=id||entry.Property(nameof(OwnedPlanningRow.OwnerId)).IsModified)throw new UnauthorizedAccessException("Draft ownership cannot change.");
            else if(entry.Properties.Any(p=>p.IsModified&&p.Metadata.Name is not (nameof(EditorDraftRow.Working) or nameof(EditorDraftRow.State) or nameof(EditorDraftRow.UpdatedOnUtc))))
                throw new InvalidOperationException("A draft's baseline, source and publish receipt are immutable through EF updates.");
            if(entry.State==EntityState.Modified&&entry.Property(nameof(EditorDraftRow.State)).IsModified&&((EditorDraftRow)entry.Entity).State!="Discarded")
                throw new InvalidOperationException("EF may discard a draft; atomic publication owns committed receipts.");
        }
    }
    public override int SaveChanges(bool acceptAllChangesOnSuccess){GuardWrites();return base.SaveChanges(acceptAllChangesOnSuccess);}
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,CancellationToken token=default){GuardWrites();return base.SaveChangesAsync(acceptAllChangesOnSuccess,token);}
}
