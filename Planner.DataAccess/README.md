# Planner.DataAccess

This project treats the public `[Planning]` stored procedures as the database API.
It does not query or mutate the tables directly, and it never calls procedures in
`[PlanningInternal]`.

## Project structure

```text
Abstractions/
  IPlannerConnectionFactory.cs
  Repositories/                 Repository interfaces
Contracts/
  Common/                       Shared procedure input/output records
  Routines/                     Read-result shapes for routine queries
Exceptions/
  PlannerDataException.cs       Provider-independent failure categories
Infrastructure/
  Connections/                  SQL connection creation
  Sql/                          Shared internal ADO.NET mechanics
Mappings/                       Stored-procedure result mapping
Repositories/                   SQL Server repository implementations
```

Suggested production interfaces and implementations are:

```text
IRoutineRepository             RoutineRepository
IStepRepository                StepRepository
IContainerRepository           ContainerRepository
IRoutineReferenceRepository    RoutineReferenceRepository
IGymRoutineItemRepository      GymRoutineItemRepository
IItemOrderRepository           ItemOrderRepository
```

Add contracts beside the operation that needs them. Contracts should represent
stored-procedure inputs and results; they do not have to mirror physical tables.
Business/domain models and MVC/API models belong in their own projects.

## Repository conventions

1. Interfaces expose only the operations required by the business layer.
2. Input and result contracts distinguish content IDs from placement IDs.
3. Repositories receive `IPlannerConnectionFactory` through constructor injection.
4. Each operation opens and disposes its own pooled SQL connection.
5. Commands use stored procedures, explicitly typed parameters, asynchronous
   execution, and cancellation tokens.
6. Query repositories map every returned column explicitly.
7. `SqlException` is translated before it crosses the DAL boundary.
8. Repository integration tests should run against a database deployed from
   `PlannerDb`.

Reusable ADO.NET mechanics belong in `Infrastructure/Sql`; they are not duplicated
inside repositories. Mapping that depends on a particular procedure's result-set
columns belongs in `Mappings`, rather than in a generic SQL helper.
