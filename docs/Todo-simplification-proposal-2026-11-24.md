# Simplified to-dos — approved implementation proposal

Kyle requested and authorised implementation on 24 November 2026 alongside K063, K073 and K002.

## Three user-facing choices

| Choice | Purpose | Scheduling |
| --- | --- | --- |
| Single to-do | One action with one completion per occurrence. | Once or recurring. |
| To-do list | A checklist for an occasion or repeated use. | Once, recurring, or kept unscheduled for later reuse. |
| Permanent list | An ongoing collection such as a bucket list. | The list stays available; individual day reminders do not create independent copies. |

Remove the separate Recurring tasks creation/management path. Offer recurrence inside Single to-do using the same day-category, weekday and interval controls as lists. To-dos search and management include both single and recurring occurrences. Appointments/events remain a separate calendar feature.

Existing recurring tasks become recurring single to-dos in the interface without changing their IDs, occurrence identity, attendance/completion outcomes, habit dependencies, exclusions or retained historical snapshots. Existing one-off/reusable list records similarly share the To-do list presentation. Retain the existing internal type codes as compatibility representations; dropping/reassigning them would risk destroying history and is unnecessary for three clear product choices. Do not expose those codes in product help.

Existing definition kinds remain stable during ordinary editing. Changing recurrence parameters on an already recurring item is supported. Converting an existing completed one-off into a recurring definition is not an implicit edit: preserve that completed record and create a new recurring to-do instead. Explain this where relevant. No automatic data deletion or rewriting of captured historical records is part of this change.

## Contextual help

Put a small question-mark control beside choices whose distinctions need explanation: regular/gym routines, the three to-do types, recurrence patterns, automatic habit conditions and workout layout options. Show help on hover and keyboard focus; support tap/click to reveal or dismiss on touch devices. Escape dismisses help. Controls have accessible names, never submit forms or trigger the surrounding option, and keep the text usable without colour or a mouse.

## Active workout removal

In an editable workout's Edit mode, offer Remove exercise for every exercise. Confirm removal of that exercise and its logged sets from this workout only; preserve the source routine, exercise catalogue entry and other workouts. Use the existing versioned snapshot-save flow and recovery handling. Locked workouts remain read-only. Verify removal survives a reload and does not affect unrelated exercises or records.

## Acceptance

Creation presents exactly three to-do choices; Single to-do exposes recurrence; legacy recurring records are discoverable in To-dos and keep their existing progress and habit links. Search, calendar, Day Plan, print labels and help use the same vocabulary. Existing legacy URLs continue to resolve usefully. Check desktop hover, keyboard focus/Escape and phone tap. Validate server constraints, persisted outcomes, ownership, retries and existing records as well as the browser presentation.
