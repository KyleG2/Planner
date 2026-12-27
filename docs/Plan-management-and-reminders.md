# Plan management and Web Push

## Using reminders

In Settings, enable Plan reminders on each private browser where you want alerts. The browser must support Web Push in a secure context. Use HTTPS or localhost. On an iPhone or iPad, open the installed Home Screen web app. Browser permission is requested only when you choose Enable.

## Editing schedules

Enter dates directly or use **Select on schedule**. Change months freely, then choose **Use dates & return**. The calendar edits individual dates. **Cancel** leaves the previous list intact. Remove an individual date with × or use **Undo removal**. A date excluded from a repeat stays under **Excluded dates** until restored.

When turning on **Repeat**, a single entered date and its time seed the series. Multiple dates remain individual selections. Choose **Interval** for days, weeks, months or years. For weekday rules choose individual days or **Mon–Fri**. A category can apply on its own, together with the weekdays (**Both**) or in addition to them (**Either**).

**Time changes** supports a common start, different weekday times or a gradual change. A 15-minute change every two occurrences from 08:00 towards 07:40 gives 08:00, 08:00, 07:45, 07:45 and then 07:40. The rule dates at save time determine the steps. Extra dates and exceptions leave that cadence intact. The limit must be reachable within the planning calendar. Appointment durations follow the start.

**Done** returns to the editor. **Save changes** submits the schedule and any staged reminders in sequence. When editing a draft, publish the item in the same tab to apply its reminders. The schedule can succeed even if reminder saving fails. Review the error before retrying.

New plans support whole-plan reminders and, for lists and regular routines, every timed item. Choose **Set up reminders after saving this plan** to choose individual items once their identities exist. On existing plans, open **Reminders** and choose the occurrence, scope and mode. Changing the date or scope reloads saved preferences. **Preview reminders** uses the saved schedule and sends nothing. It shows UK notification times including earlier or overnight reminders.

| Mode | What triggers a reminder |
| --- | --- |
| Whole plan | The scheduled start, a chosen number of minutes before it, or a fixed UK clock time. Existing fixed-clock reminders keep their times. This is the only mode for single to-dos, appointments and gym sessions. |
| Every timed item | Each timed step or checklist item, including newly added items. Choose one advance in minutes for all of them. A quick sequence can have a timed first step. Untimed and immediately following items are skipped. |
| Selected items | Tick individual items or a group of current items. Each can use its own advance or fixed clock time. Untimed items need a clock time. Permanent lists share their checklist across dates and support fixed times for individual items. |

In either item mode you can also include the plan start when available. An advance can be 0–1,439 minutes. Relative reminders move with the schedule. A fixed clock stays on the item’s calendar day, or the plan’s starting day for an untimed item. A missing time suppresses a relative reminder. Removed items, completed items and hidden dates are skipped. Separate placements of a linked routine can have different reminders.

**All scheduled days** replaces the series settings. **This and future occurrences** starts a new rule on the selected day and replaces later series changes. **This occurrence only** creates a one-day exception that wins over either series choice. **Turn off** follows the same scope. **Use inherited reminders** removes the selected exception or series change. Scheduling an unscheduled plan again reuses its saved preferences.

Reminders for the same occurrence in the same minute share a notification, including any coinciding plan start. Different plans remain separate. A tap opens Day Plan and highlights the first matching card when available. Permanent lists open at their shared list card. Plan and item names can appear on the lock screen. Turn on **Hide plan details in notifications** in Settings to omit those fields from new push messages across this account. Already delivered alerts cannot be recalled. Browser registration survives sign-out. Disable it in Settings before sharing a device. Enabling a different Planner account on that browser reassigns the subscription.

**Send test notification** sends an immediate generic message to the current subscribed browser only, without changing any plan. Tapping the test opens reminder settings. Acceptance by the push service does not establish that the phone showed a banner. The expandable Android, iPhone and troubleshooting sections cover device permissions and silent delivery.

## Local configuration

The single API host runs the sender every 30 seconds. Development enables reminders by default outside demo mode. For a persistent installation, configure these API settings outside source control.

| Setting | Purpose |
| --- | --- |
| `PlannerPush__Enabled` | Set to `true` to opt in outside Development. Demo mode disables push. |
| `PlannerPush__Directory` | A private writable directory outside the app and web roots. Development defaults to the current user's local application data directory under Planner/Push. |
| `PlannerPush__Subject` | A real operator contact, such as a mailto URI. Development uses a placeholder. |

The API generates the VAPID key pair on first use. The protected file contains the keys, device subscriptions, date preferences and delivery receipts. Retain both this directory and the API's ASP.NET Data Protection key ring across restarts and upgrades. Restrict filesystem access to the API account. Use one API process per store. The store is independent of SQL backups.

The service worker only handles push and notification clicks. It does not cache or intercept website requests. Push delivery requires the running API and access to the browser's push service. Delivery time can vary. Eligible alerts retry for up to five minutes. A missed hour in spring moves to the first valid minute. During the repeated hour in autumn the earlier instant wins. Delivery is claimed before network I/O to avoid replay on restart. A crash in that interval can lose a notification.

## Database and verification

Existing databases need the nullable appointment end-time column and updated procedures. The SSDT project includes these changes. To generate a reviewable SQL batch from the same sources locally, run this from the repository root with an existing output directory.

```powershell
./PlannerDb/Scripts/BuildPlanManagementUpgrade.ps1 -OutputPath ./tmp/plan-management.sql
```

The generator makes no database connection. Verify the batch on a disposable database. The API does not upgrade databases on startup.

- `dotnet run --project Tests/Reminders` uses synthetic subscriptions and an in-memory HTTP handler. It makes no push service requests.
- `Tests/DayPlan` with `--manager-checks` exercises the configured disposable SQL fixture and creates synthetic accounts and entries. Use `--rules-only` for database-free checks.
- The approved changes browser suite covers simulated mobile permission states, privacy and test sending, short managers, reminder preference saving, library breakpoints and loading additional results. The printing browser suite covers card layout and text retention.
- For real device acceptance, use an isolated account, enable one device, choose a time a few minutes ahead, close the tab and verify one notification. Check the click destination, date override, skip, completion and device opt-out before release.
