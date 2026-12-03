# Repeat-pattern database upgrade

The routine repeat editor now uses the same weekday/category and interval controls as lists, tasks and repeating appointments. This requires three nullable columns on Planning.RoutineSchedules, updated schedule procedures and the broader appointment interval constraint.

Run from the Planner folder before running the updated API.

```powershell
.\PlannerDb\Scripts\UpgradeRepeatPatterns.ps1
```

The defaults target (localdb)\MSSQLLocalDB and PlannerDb. Supply -Server and -Database when using another instance.

The script is repeatable and wraps all schema/procedure changes in one transaction. It retains existing weekday/category rules, individual-date choices and owner identifiers. New database installations can publish the updated PlannerDb.sqlproj instead.

Restart the API and MVC application after upgrading. This session could not connect to LocalDB, so applying the script and checking a real persisted routine interval remain outstanding. Code and browser checks use controlled data.
