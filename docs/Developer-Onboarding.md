# Planner developer onboarding

Source review: 15 November 2026. Start here to locate a bug and follow one change across the app. This guide describes the checked-in source and configuration, not an inspected production deployment.

## 1. The first things to understand

You do not need to understand every table before making a small fix. First understand the request path, how dependencies are supplied, which data shape crosses each boundary, and the state rules that can reject a change.

| Priority | Concept | Why it matters while debugging |
| --- | --- | --- |
| 1 | Two running web applications | The browser calls MVC. MVC calls the API over HTTP. Attach the debugger to both processes to step through the whole operation. |
| 2 | Razor plus JavaScript | MVC renders `.cshtml` into HTML. Feature JavaScript handles dialogs, fetch requests, autosave and DOM updates. This is not a single-page application framework. |
| 3 | Controllers, services and repositories | Controllers handle HTTP; services apply rules and coordinate work; repositories handle SQL communication. SQL procedures also enforce important rules and transactions. |
| 4 | Dependency injection | Constructors request interfaces or services. Each host's `Program.cs` registers their implementations and lifetimes. A missing registration can fail before your business method executes. |
| 5 | Two database-access approaches | Accounts use Identity and EF Core. Planning records use ADO.NET and stored procedures. MVC and API both access account storage. |
| 6 | Ownership and authentication | A valid cookie establishes the account. Its GUID becomes the SQL session's `PlannerOwnerId`; row-level security restricts private planning rows. |
| 7 | Concurrency and uncertain saves | `ExpectedVersion` usually carries an eight-byte SQL rowversion as Base64. A stale version is rejected. A failed page refresh can occur after a successful commit. |
| 8 | Definitions versus occurrences | A reusable routine/list/task is a definition. A dated calendar occurrence, completion or workout snapshot has separate rules and state. |
| 9 | Time and side effects | Calendar rules use Europe/London; workout/cardio logs retain their chosen time zone. Some reads perform cleanup, and a worker can refresh habits without a browser request. |

Useful C# vocabulary: a `record` is a data-carrying type; an interface describes an implementation's contract; `partial` splits one class across source files; constructor parameters are often supplied by dependency injection. `async` methods return tasks; `await` suspends while I/O completes. A `CancellationToken` can follow the HTTP request into the SQL call. These features do not add separate running services.

The [current behaviour reference](Current-behaviour-2026-11-19.md) records implemented save modes, monthly habit setup and the distinction between shipped features and backlog proposals.

## 2. The runtime architecture

Only the MVC website and API are normal web processes. Business, DataAccess and Identity are libraries loaded into them. SQL Server is the database service. The account and planning schemas normally share a database, although account storage has a separate optional connection setting.

```mermaid
flowchart TB
    B["Browser: HTML, CSS and JavaScript"]
    subgraph W["Process 1: MVC website"]
        M["MVC controllers and Razor views"]
        C["HTTP API clients and cookie forwarding"]
        WI["Identity and EF Core"]
        M --> C
        M --> WI
    end
    subgraph P["Process 2: API"]
        A["API controllers and filters"]
        S["Business services and rules"]
        R["Repositories and ADO.NET"]
        AI["Identity and EF Core"]
        A --> S --> R
        A --> AI
    end
    subgraph DB["SQL Server storage"]
        I["Identity account tables"]
        T["Planning procedures and tables"]
    end
    B -->|"HTTP requests"| M
    C -->|"HTTP and JSON"| A
    WI --> I
    AI --> I
    R -->|"Stored procedure calls"| T
```

Login presentation and safe return navigation are in MVC; credential validation now goes through API AccountController using Identity and EF Core. MVC relays the API-issued account cookie. Both hosts still validate cookie identity/security stamps; submitted password verification moved behind the API. Ordinary feature operations follow the MVC-to-API path. Both hosts validate authenticated requests using the shared Identity configuration and key ring.

## 3. Project references are different from runtime calls

An arrow below is a `.csproj` reference. It lets one project use another project's C# types. The HTTP call from MVC to API is a separate runtime connection: MVC does not reference the API project.

```mermaid
flowchart TB
    M["Planner App"] --> I["Planner.Identity"]
    A["Planner.Api"] --> I
    A --> B["Planner.Business"]
    A --> D["Planner.DataAccess"]
    B --> D
    C["Planner.Accounts"] --> I
    U["Planner.Deployment"] --> I
    Q["PlannerDb: separate SQL project"]
```

| Project | What belongs there | When to open it |
| --- | --- | --- |
| `Planner App` | MVC controllers, views, browser assets, view models and HTTP clients | A page, button, browser request, display or API-forwarding problem |
| `Planner.Api` | API routes, dependency registrations, HTTP errors, filters and workers | An endpoint, authentication boundary, status code or background refresh problem |
| `Planner.Business` | Validation, recurrence, timing, state calculations and use-case orchestration | Data arrives correctly but the resulting behaviour is wrong |
| `Planner.DataAccess` | SQL connections, typed parameters, result mapping, repository contracts and translated database exceptions | A parameter, result column, SQL call or owner context is wrong |
| `PlannerDb` | Table/index definitions, functions, procedures, security policies and explicit upgrades | Persistence, transaction, constraint, ownership or database-rule failures |
| `Planner.Identity` | Shared Identity model, cookies, key storage and production configuration helpers | Login, account state, shared keys, HTTPS or private configuration |
| `Planner.Accounts` | Local administrator console: initialize accounts, create users, reset passwords, disable/enable users | Account administration; not a normal web request |
| `Planner.Deployment` | Administrator database provisioning, backup, restore and verification console | Deployment and database operations; follow `deploy/README.md` |

The solution file currently lists the two web projects, Business, DataAccess, Identity, Accounts and PlannerDb. `Planner.Deployment` and the executable projects under `Tests` are outside that solution list. Building the solution does not run those tests or automatically build every utility.

## 4. What each file type or folder does

| File or location | Role and practical consequence |
| --- | --- |
| `Program.cs` in each web host | Startup and composition root: configuration, DI registrations, HTTP clients, middleware and routes. Read both first. |
| `Controllers/*.cs` in MVC | Bind browser inputs, call API clients, choose views or return JSON/HTML fragments. The URL normally follows the controller/action convention. |
| `Controllers/*.cs` in API | Attribute routes such as `api/routines/{id}/edits`, HTTP input/output and service calls. The similarly named MVC controller is a different class in a different process. |
| `Views/*.cshtml` | Razor templates executed on the server. `@model` specifies the view model; generated `data-*` attributes often form a contract with browser JavaScript. |
| `_Layout.cshtml` | Shared page shell, navigation, shared assets and account-dependent markup. |
| `_ViewImports.cshtml` / `_ViewStart.cshtml` | Shared Razor imports/tag helpers and default layout setup. |
| `_RoutineContent.cshtml` and other `_*.cshtml` partials | Reusable fragments. A save can return one fragment rather than a whole page. A leading underscore is a convention, not automatic behaviour. |
| `wwwroot/js/*.js` | Runs in the browser: events, requests, edit state, rendering, drafts, timers. Check the page's script includes to find which modules are active. |
| `wwwroot/css/*.css` | Shared and feature styling. Check mobile-specific rules if desktop works but a phone does not. |
| `wwwroot/lib`, icons and manifest | Supplied browser libraries and install/display assets. Home-screen installation still opens the live online app. |
| MVC `Models` | View models: the shape needed by a page. They need not mirror a table or API response. |
| API `Contracts` / client request and response records | JSON transport shapes. Changing a field can require matching changes on both sides of the HTTP boundary. |
| Business `Models` | Values used by business operations and rules. Some newer features reuse DAL contracts instead of defining a separate model at each boundary. |
| Business `Services` | Validation, rules and coordination. `RoutineService.cs` and `RoutineService.Editing.cs` are parts of the same partial class. |
| `Abstractions` and `I*.cs` | Interfaces for DI and contracts. Follow the host registrations to find the implementation actually used. |
| DAL `Contracts` | Procedure input/output shapes and snapshots; not a second EF entity model. |
| DAL `Mappings` and `Infrastructure/Sql` | SQL result conversion, typed parameter helpers, table-valued parameters and error translation. |
| `PlannerDb/Tables/*.sql` | Desired table definitions, defaults, keys and checks. Updating a source file does not update an existing database. |
| `PlannerDb/Indexes`, `Functions`, `Types` | Indexes, SQL date/occurrence helpers, and table-valued parameter types used to send lists/orders into procedures. |
| `Stored Procedures` | Public `Planning` operations plus `PlanningInternal` helpers. Read the public entry point, then the helpers it calls. |
| `Security` | Row-level filtering/blocking, database roles and permissions. These are different from Identity application roles. |
| `Scripts` / `Migrations` | Explicit installation/upgrade operations. Some preserve or backfill data that a simple schema publish cannot infer. |
| `.csproj` / `.sqlproj` / `.slnx` | Build dependencies/settings, SQL build/deployment inputs, and solution membership. |
| `appsettings*.json` | Application configuration defaults. The MVC API URL and SQL connection settings affect different connections. |
| `Properties/launchSettings.json` | Local run profiles, URLs and development environment settings. These are not production deployment settings. |
| `ACCOUNT-SETUP.md`, `deploy`, dated `docs` | Account setup, operational instructions and feature specifications. Older notes can describe an earlier release. |
| `Tests` and `PlannerDb/Tests` | Console rule/integration harnesses, HTTP scripts and SQL checks. Their setup requirements differ; see the testing section. |
| `output` and build/deployment artifacts | Generated deliverables. Change their source instead of treating generated copies as the implementation. |

The root source directory for these paths is `C:\CODING PROJECTS\MVC web app\Planner`.

## 5. A real edit to trace: rename a routine

Start with a small operation on a disposable test routine. You can follow one value from the browser through to SQL and back. This is more useful than reading entire projects in order.

```mermaid
flowchart TB
    J["routine-editor.js: apply command"] --> M["MVC RoutinesController.Edit"]
    M --> C["RoutineApiClient.ApplyEditAsync"]
    C --> A["API RoutinesController.Edit"]
    A --> B["RoutineService.ApplyEditAsync"]
    B --> R["RoutineEditorRepository.ApplyAsync"]
    R --> Q["Planning.ApplyRoutineEdit: transaction and version check"]
    Q --> V{"Version current and command valid?"}
    V -->|"Yes"| U["UpdateRoutine; commit"]
    V -->|"No"| E["Rollback and return translated error"]
    U --> F["MVC reloads data and renders _RoutineContent"]
    F --> H["Browser replaces fragment and takes new version"]
    F -.->|"Refresh can fail after commit"| X["Saved flag plus reload message"]
```

| Stop | Exact source path | Inspect |
| --- | --- | --- |
| Browser command | `Planner App/wwwroot/js/routine-editor.js`, function `apply` | `command.action`, `command.value`, `content().dataset.version`, target URL and antiforgery header |
| Browser route and fragment response | `Planner App/Controllers/RoutinesController.cs`, `Edit` | Bound request, API call outcome, `X-Planner-Saved`, follow-up read and partial rendering |
| Server-to-server call | `Planner App/Clients/Routines/RoutineApiClient.cs`, `ApplyEditAsync` | `api/routines/{id}/edits`, serialized request and API ProblemDetails |
| API route | `Planner.Api/Controllers/RoutinesController.cs`, `Edit` | Route ID, request body and mapping to `RoutineEdit` |
| Business validation | `Planner.Business/Services/RoutineService.Editing.cs`, `ApplyEditAsync` | Allowed action, trimmed text, positive IDs, Base64 decoding and eight-byte version |
| SQL boundary | `Planner.DataAccess/Repositories/RoutineEditorRepository.cs`, `ApplyAsync` | Typed parameters, expected version bytes, TVP order and connection owner |
| Atomic operation | `PlannerDb/Stored Procedures/Routines/ApplyRoutineEdit.sql` | Graph lock, current rowversion, parent checks, action dispatch and rollback |
| Actual rename | `PlannerDb/Stored Procedures/Routines/UpdateRoutine.sql` | Name and modification write |
| Response markup | `Planner App/Views/Routines/_RoutineContent.cshtml` | New title, `data-version` and item markup consumed by JavaScript |

The same command has several C# representations: MVC's `RoutineEditApiRequest`, API's `RoutineEditRequest`, Business's `RoutineEdit`, and DAL's `RoutineEditData`. They are separate types. The business layer turns the Base64 string into `byte[]` for SQL. If a new field disappears, compare the explicit mapping at each boundary.

Routine editing returns HTML fragments; other features, including habits, commonly return JSON and update their UI in JavaScript. Check the expected response format before applying the routine editor's pattern elsewhere.

## 6. The state rules that cause surprising bugs

### Content IDs, placement IDs and references

`Steps` and `Containers` hold content. `RoutineItems` and `ContainerItems` hold ordered placements. A placement targets exactly one container, step or referenced routine. `ItemId` in an edit generally identifies the placement, not the underlying `StepId` or `ContainerId`. A copy creates owned content; a routine reference points to an independent routine. Reordering uses one-based sibling positions, and changing a parent can require cycle and ownership checks.

### Definitions, occurrences and snapshots

Routine schedules and date overrides decide when a definition appears. Recurring entry progress belongs to a particular date, with cutoff/snapshot rules for completed occurrences. A workout copies template content into its own log. Habit definitions live in `HabitBooks.Definitions` JSON; `HabitRecords.HabitId` selects a definition inside that JSON. No standalone Habits table exists.

Correction to the earlier ER commentary: `Planning.DeleteRoutine` currently clears `Workouts.LinkedRoutineId` and `LinkedRoutineName`, including on locked logs, while preserving the workout and its recorded exercises/sets. The absence of a foreign key does not mean the procedure leaves those fields unchanged. The old table comment contradicted this procedure and has been corrected.

### Versions and transactions

SQL `rowversion` is an automatically changing binary value, not a date/time. The UI round-trips it as Base64 and SQL compares it inside the transaction. Calendar settings can also have a version that must match. Do not substitute `ModifiedOn` for this check or automatically reuse a newer version to force an old edit through.

Graph mutations use a transaction-owned, database-scoped application lock named `Planning.GraphMutation`, with a ten-second acquisition timeout. The lock is database-wide rather than per account. Reordering, cycle checks and the write occur together. It is normal to find important invariants enforced in both business code and SQL.

The routine MVC controller marks a confirmed save with `X-Planner-Saved: true`, then performs a separate read to refresh the fragment. If that read fails, the save is already committed. A network failure or cancellation also does not, by itself, establish whether a write committed. Inspect the returned saved indication and reload state before retrying an uncertain write. Creation tokens provide idempotency for the features that implement them, such as workout and entry creation; do not assume every create endpoint has one.

### Dates and locking

Read `ScheduleRules` and `EntryRules` for recurrence and effective calendar days. Workdays, holidays, explicit date overrides, interval anchors and daylight-saving boundaries all matter. A hidden occurrence is not necessarily a deleted definition. Workouts/cardio have a 24-hour edit window; habits have an editable correction window. A 423 response can represent an intended lock, not a broken save.

### Reads and background effects

Some reads perform maintenance: `GetPlannerData` prunes old occurrence progress, and `GetWorkout` can trim expired unfinished logs. Habit tracker reads also evaluate current results. A result changing without a visible browser edit can therefore have a legitimate source.

```mermaid
flowchart TB
    P["Successful non-habit source POST"] --> F["RefreshHabitResultsFilter"]
    T["API startup and one-minute timer"] --> W["HabitRefreshWorker: enabled owners"]
    O["Open or refresh habit tracker"] --> H["HabitService evaluation"]
    F --> H
    W -->|"Explicit trusted worker owner"| H
    H --> R["HabitRepository transaction and owner context"]
    R --> D["Update editable habit results"]
    F -.->|"Refresh fails after source saved"| L["Log error; mark habits pending"]
```

The worker's owner comes from its trusted enumeration of enabled accounts, not an HTTP cookie. This is a deliberate exception to the ordinary request-based owner resolver. `BankHolidayRefresh` is another side path: it refreshes a shared GOV.UK calendar cache, retains the last good data on failure and throttles retries.

## 7. Authentication and owner context: the debugging minimum

Both hosts call `AddPlannerIdentity`, which registers EF account storage, cookie validation and a fallback policy requiring authentication. MVC and API login/antiforgery bootstrap endpoints are allowed anonymously. The `Planner.Account` cookie contains a protected ticket; it is not stored in `AspNetUserTokens`. The server key ring must be compatible between MVC and API.

`PlannerAuthenticationHandler` forwards the current request's account/antiforgery cookies to the API and supplies a verification header for writes. `AuthenticatedOwner` reads the validated account-ID claim. `PlannerConnectionFactory` sets that GUID as SQL `SESSION_CONTEXT('PlannerOwnerId')` on each opened planning connection. Private table rows persist the same GUID in `OwnerId`; row-level security filters reads and blocks invalid writes.

The user does not get a separate SQL login. The application uses its configured database connection identity and establishes the logical owner context. A raw SQL query in a fresh administrator session may return no private rows until an explicit owner context is supplied. Use a disposable database and a known test owner when investigating this; do not remove the policy to make a query work.

Source anchors: `Planner.Identity/IdentitySetup.cs`, `Planner App/Infrastructure/PlannerAuthenticationHandler.cs`, `Planner.Api/Infrastructure/AuthenticatedOwner.cs`, `Planner.DataAccess/Infrastructure/Connections/PlannerConnectionFactory.cs`, and `PlannerDb/Security/OwnerPolicy.sql`.

## 8. Start a debugging session

From the solution directory, use matching profiles in two terminals:

```powershell
dotnet run --project Planner.Api --launch-profile https
dotnet run --project 'Planner App' --launch-profile https
```

| Profile | Website | API | Website API target |
| --- | --- | --- | --- |
| `http` | `http://localhost:5035` | `http://localhost:5280` | Verify `PlannerApi:BaseUrl` points directly to the HTTP API |
| `https` | `https://localhost:7106` | `https://localhost:7280` | MVC launch profile sets `PlannerApi__BaseUrl=https://localhost:7280/` |

These are source defaults, not proof of what is running on a particular machine. Both hosts also expose `/health/live`; it shows the process is responding, not that schema, accounts or business operations are healthy. Sign in before exercising protected endpoints.

Read `ACCOUNT-SETUP.md` before initializing or upgrading accounts. The normal application start does not automatically upgrade the planning database. For a new database, deploy the SQL project and initialize Identity/accounts; for an existing database, follow the applicable data-preserving upgrade path. Do not run setup scripts simply because a page cannot load.

Check these settings when source defaults and behaviour differ:

- `ConnectionStrings:PlannerDb`: planning SQL target, and account fallback when no separate Identity connection is supplied.
- `ConnectionStrings:PlannerIdentity`: optional separate account target; both hosts need the intended account store.
- `PlannerApi:BaseUrl`: server-side MVC-to-API address. A wrong HTTP/HTTPS target can produce a forwarding failure.
- `PlannerIdentity:KeyRingPath` and production certificate settings: shared ticket protection.
- `PLANNER_CONFIG_FILE`: a private JSON file loaded by `AddPrivateConfiguration`. It is added after the default configuration sources and can override them.
- `Schedule:BankHolidaySyncEnabled` and `Habits:BackgroundRefreshEnabled`: relevant when external refresh or timer behaviour differs in a test environment.

For the first debugging pass, reproduce one action, inspect the browser Network request and response, then follow the actual route into the matching MVC and API controllers. Inspect the API terminal's original exception before changing UI error text. In Visual Studio, use two startup projects or attach to both web processes; browser JavaScript needs browser developer tools.

## 9. Find the right layer by symptom

```mermaid
flowchart TB
    S{"Did the browser send the expected request?"}
    S -->|"No"| J["Inspect JavaScript, DOM selectors and event wiring"]
    S -->|"Yes"| R{"Inspect response and both server logs"}
    R --> A["401/403 or login HTML: identity and forwarding"]
    R --> B["400: binding, antiforgery or validation"]
    R --> C["409/423: concurrency, ordering or locking rules"]
    R --> D["5xx: API connection, SQL or refresh failure"]
    R --> E["Success but wrong UI: contract, partial and browser state"]
```

| Symptom | First places to inspect |
| --- | --- |
| Button does nothing; no Network request | Feature JS, active page scripts, selector/data attributes and browser console |
| MVC action is never reached | Browser URL/method, MVC route, authentication redirect, model binding and antiforgery filter |
| MVC runs but API breakpoint is never reached | API client URL, matching launch profiles, API process, forwarding handler and MVC log |
| API returns 401 | Account cookie absent/invalid, mismatched key ring/scheme/account database, disabled account or changed security stamp |
| API returns 400 | Response detail: malformed contract, validation or antiforgery failure; code is not enough to distinguish them |
| API returns 409 | Expected version, stale calendar version, duplicate reference, cycle or changed sibling order |
| API returns 423 | Entry/workout read-only or occurrence rules; inspect clock/date state before changing validation |
| Browser receives 200 but cannot parse JSON | Inspect actual body and content type; it may be a login page or an HTML partial |
| 503 after an edit | Check `X-Planner-Saved` / `saved` first; also check API reachability, SQL lock timeout and original logs |
| Save reaches SQL but values disappear | Boundary mappings, named SQL parameters, procedure input, owner defaults and result mapper |
| SQL query returns no private rows | Connection database and owner session context; account ID is separate from the SQL login |
| Build works but SQL complains about missing columns/procedures | Deployed schema is behind the source; identify the required upgrade instead of just rebuilding C# |
| Data is correct but rendered nesting/order is wrong | Routine tree construction in MVC models, placements versus content IDs, partials and DOM update |
| Date issue only near midnight or daylight saving | `EntryRules`, `ScheduleRules`, source time zone and UTC conversion; compare the server clock used by tests |
| Habit results change later or seem stale | Source outcomes, filter, worker, tracker evaluation, frozen dates and pending-refresh log |

Database errors follow `SqlException` -> `SqlExceptionTranslator` -> `PlannerDataException` -> `PlannerExceptionHandler` -> HTTP `ProblemDetails` -> client exception/UI message. An API controller can also return a validation response directly. A generic browser message is the end of that path, not necessarily the original cause.

## 10. Feature map

| Feature | Browser/MVC entry points | API/business path | Main persistence |
| --- | --- | --- | --- |
| Routines/editor | `Views/Routines`, `routine-editor.js`, `RoutinesController`, `RoutineApiClient` | API `RoutinesController`, `RoutineService` and `.Editing` | `RoutineRepository`, `RoutineEditorRepository`, routine/container/step procedures |
| Calendar/settings | `schedule.js`, `schedule-entries.js`, MVC `ScheduleController`/`SettingsController` | API `ScheduleController`, `ScheduleService`, `ScheduleRules`, entry rules | `ScheduleRepository`, settings, schedules and date overrides |
| To-dos/tasks/events | `todos.js`, `planner-entries.js`, MVC `TodosController`/`EntriesController` | API `EntriesController`, `PlannerEntryService`, `EntryRules` | `PlannerEntryRepository`, planner-entry definitions/items/progress/dates/times |
| Day plan/timing | `day-plan.js`, `plan-timing.js`, MVC `PlansController` | API `PlansController`, `DayPlanService`, `PlanTreeService`, `PlanTiming` | `PlanRepository`, routines/entries plus plan timing/completion state |
| Strength workouts | `workouts.js`, `workout-rest.js`, MVC `WorkoutsController`, `WorkoutApiClient` | API `WorkoutsController`, `WorkoutService` | `WorkoutRepository`, exercise/workout/item/set procedures |
| Cardio | `cardio.js`, MVC `CardioController`, shared `PlannerJsonClient` | API `CardioController`, `CardioService` | `CardioRepository`, cardio sessions |
| Habits | `habits.js`, MVC `HabitsController`, `PlannerJsonClient` | API `HabitsController`, `HabitService`, filter and worker | `HabitRepository`, books with JSON definitions and daily records |
| Accounts | Login view and MVC `AccountController`; administrator console separately | Shared `Planner.Identity`; EF stores | `Identity.AspNet*` tables and server key ring |

The controller names in this table are always qualified by their project. Browser asset paths are under `Planner App/wwwroot/js`; browser views are under `Planner App/Views`.

## 11. Testing without surprises

The projects under `Tests` are executable console programs with their own assertions, not a conventional xUnit/MSTest suite. Run their programs explicitly; do not assume `dotnet test` or a solution build executes their checks.

The rule projects below exercise calculations without a database or running web hosts:

```powershell
dotnet run --project Tests/EntryRules/EntryRules.csproj
dotnet run --project Tests/ScheduleRules/ScheduleRules.csproj
dotnet run --project Tests/WorkoutRules/WorkoutRules.csproj
```

`Tests/ProductionHosting` is a separate database-free configuration/key-protection executable. It creates temporary test keys/certificates; its source is the authority for the exact checks.

`Tests/DayPlan`, `Tests/IdentityIsolation` and `Tests/UiRefinements` require a prepared disposable account-aware LocalDB database; some also require running web hosts. They contain explicit fixture connection strings and different ports from normal development. Read their startup/setup first. They are not safe substitutes for a database-free test command.

The older `EditorSmokeTest.ps1`, `EntrySmokeTest.ps1`, `ScheduleSmokeTest.ps1`, `WorkoutSmokeTest.ps1` and `ScheduleRefinementsSmokeTest.ps1` start protected calls without establishing an authenticated cookie session. Under the current fallback policy, their initial calls will be rejected unless the harness is adapted. This conclusion comes from reading their startup calls, not from executing them against your database. The newer account-aware executable tests show the login/antiforgery pattern to use. Do not disable application authentication to make old scripts pass.

Build the web projects individually with the .NET SDK. The SQL project uses Visual Studio/MSBuild with SSDT; a web-project build does not deploy it. In this review, ordinary parallel MSBuild returned an uninformative failure; serial builds with build servers disabled succeeded. If that occurs locally:

```powershell
dotnet build Planner.Api/Planner.Api.csproj --no-restore --disable-build-servers -m:1
dotnet build 'Planner App/Planner App.csproj' --no-restore --disable-build-servers -m:1
```

Omit `--no-restore` when dependencies have not yet been restored. Choose the smallest rule test relevant to a fix, then the relevant account-aware integration/SQL/browser check on a disposable fixture. Do not treat a database-free rule pass as proof of the full authenticated HTTP path.

## 12. Are the existing comments and docs adequate?

Assessment: there is enough material to navigate a small UI or validation change, but the previous documentation was not a reliable, complete onboarding path. More comments everywhere would not solve the main gaps. A trustworthy current map, examples of state transitions and clearly runnable test instructions have more value.

| Area | What helps | What needs attention |
| --- | --- | --- |
| Naming and layers | Recognizable controller/service/repository split; routines provide a clear reference implementation | Similar controller names exist in two processes; newcomers need the boundary map |
| Core routine/DAL code | Purpose headers, XML summaries and typed SQL helpers | Some comments narrate obvious assignments rather than explaining an invariant |
| Business and SQL rules | Procedures explain transactions, placement ownership and cycle prevention; rule tests encode edge cases | Later services contain dense multi-operation lines; complex habit/timing transitions need worked examples |
| README/setup | Extensive feature behaviour, upgrade and deployment notes | Root README was long and chronological, with false pre-Identity statements; key architecture claims are corrected in this change |
| Table comments | Useful explanations of polymorphism and content/placement separation | Workout historical-link comment contradicted `DeleteRoutine`; now corrected without changing SQL behaviour |
| Boundary discipline | Routine-specific models and mapping make responsibilities visible | Some later API/service methods directly use DAL contracts or concrete repositories; conventions are not uniform |
| Tests | Useful rule, security, database and UI harnesses exist | No single runner/fixture guide; older HTTP scripts lack current authentication setup; some executables are outside the solution |
| Background effects | Worker/filter comments explain why refresh occurs and when source saves already committed | This interaction was not consolidated in one developer map before this guide |

Recommended follow-up documentation work, in order: provide an authenticated disposable test-fixture runner; document one worked recurrence/completion example and one habit dependency example; add concise invariant comments to dense services; document each JSON contract's version/error shape; keep the root README an entry point rather than duplicating every historic feature note.

This review changed documentation and comments only. It did not redesign architecture, remove security checks, run schema upgrades or mutate user planning records.

## 13. Verification for this guide

The following checks were actually run on 15 November 2026. Paths, project-reference arrows, trace anchors and diagram rendering were also checked against the current workspace.

| Check | Result |
| --- | --- |
| API build, serial with build servers disabled | Passed; zero warnings and errors |
| MVC build, serial with build servers disabled | Passed; zero warnings and errors |
| Rebuilt and ran EntryRules | 44 checks passed |
| Rebuilt and ran ScheduleRules | 35 checks passed |
| Rebuilt and ran WorkoutRules | 29 checks passed |
| Authenticated HTTP/integration and SQL suites | Not run; reviewed their setup and source only |
| Live database schema or user records | Not queried or modified |

The three rule executables passed 108 checks in total. That verifies their covered calculations, not the complete deployed app. The HTML guide itself was rendered and checked separately for diagram display, navigation and source-code controls.

For an initial code-reading session, use this order: both web `Program.cs` files; MVC routine `Edit`; its API client; API routine `Edit`; `RoutineService.Editing`; `RoutineEditorRepository`; `ApplyRoutineEdit.sql`; then the browser `apply` function and returned partial. Read the broader feature rules after you can explain that one round trip.
