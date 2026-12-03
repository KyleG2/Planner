# Planner printing proposal

**Status:** historical proposal. K067-K069 source was implemented on 24 November 2026. The current rectangular-card dimensions, optional duplex pairing and remaining physical checks are documented in [the implementation notes](Printing-implementation-2026-11-24.md). Earlier square-card dimensions below are retained as design history.  
**Date:** 25 October 2026.  
**Recommendation:** add a dedicated print preview for a small to-do card and an A4 day plan, using an ordinary printer and ordinary A4 paper.

## Entry-point refinement - 19 November 2026

This paragraph records the 19 November state; the 24 November implementation linked above supersedes it. The original Calendar-button placement below is historical: Day Plan now has **Back to month** and **Edit day plan** in its toolbar. A future labelled Print action belongs in that toolbar without replacing either navigation link. It must use the selected date; list printing must use the opened list/occurrence. Historical snapshot work (K064/A011) is also pending, so a future print view must not claim legacy projected plans are exact recorded history. See [current behaviour and proposals](Current-behaviour-2026-11-19.md).

## What you would get

| Output | Proposed result | Default contents |
| --- | --- | --- |
| Small to-do list | A 76.2 x 76.2 mm square printed on A4, with light cut guides | The opened list's unfinished items, in their existing order |
| A4 day plan | A portrait sheet preserving the current panel arrangement | Timed on the left, Whenever on the right, Completed underneath |

The small list is approximately the size of a square sticky note. Cut it out after printing; ordinary paper will not be adhesive. Both outputs use dark text, white backgrounds and outlines, so they work in black and white without background printing. No special paper, label printer, printer connection inside Planner, or borderless printing is required.

Long content continues onto additional cards or sheets. A day plan fits on one A4 sheet when its content allows; preserving every item takes priority over forcing it onto one sheet.

The accompanying [printable layout samples](../output/pdf/planner-print-layout-samples.pdf) contain invented data: an A4 day plan, a single small card on A4, and a longer checklist distributed across six cards. These establish the proposed physical layout, not working browser pagination. Print the samples at **Actual size / 100%**, on A4, with one page per sheet.

## Why this is promising

The existing app already supplies most of the information needed:

- Day Plan loads dated items through `/Plans/Data`; its model includes titles, types, source paths, times, completion state and occurrence identity.
- The current desktop arrangement already matches the desired day-plan printout: two pending panels and a full-width Completed panel containing two columns.
- To-do details resolve the selected occurrence, its items, completion state, and the frozen contents of the latest completed reusable occurrence.
- Browser printing supports print-specific styles and page dimensions. A4 is 210 x 297 mm; a 10 mm design inset leaves 190 x 277 mm. See [W3C's paged-media specification](https://www.w3.org/TR/css-page-3/#page-size) and [MDN's printing guide](https://developer.mozilla.org/en-US/docs/Web/CSS/Guides/Media_queries/Printing).

**Feasibility assessment:** high for basic printing; moderate implementation effort overall because reliable overflow, saved-state handling and browser verification require care. No schema migration or new printer service is expected. This conclusion is based on source inspection and printing standards; the actual browser implementation and physical printer output still need validation.

## User experience

### Entry points

1. Add a labelled **Print** button beside Calendar on Day Plan. It uses the selected date, including a past or future date.
2. Add a labelled **Print** button to the to-do details toolbar. It uses the exact list/occurrence currently open.
3. The button opens a dedicated, same-tab preview. **Back to planner** returns to the same date or list. This avoids depending on pop-up permissions.
4. Show the output size, page/card count, a visual preview, and a short settings reminder. The primary **Print...** button opens the browser's print dialog; **Back to planner** is secondary.
5. Changes to print options update the preview and counts before printing. The preview is a frozen copy of the fetched data, with **Refresh preview** available if it has become old.

Do not auto-open the print dialog on page load. The preview must be ready before **Print...** is enabled. Print controls and settings reminders do not appear on the paper. Keyboard printing from the preview uses the same prepared output. Collapsed sections on the ordinary planner page do not hide content in the print preview.

### Options for the first version

| Option | To-do card | Day plan |
| --- | --- | --- |
| Include completed | Off initially; checked rows appear in a labelled Completed group when enabled | On initially; disabling it removes the Completed panel |
| Cut guides | On initially | Not applicable |
| Content identity | Show list title and occurrence date when one exists | Show selected date and all three section names |
| Layout | One card if it fits; continuation cards fill an A4 sheet automatically | Portrait, with the existing desktop panel positions |

Keep the first version focused. Selecting several unrelated lists, printing an entire week, choosing another card size, adding blank writing lines and printing multiple copies inside a sheet can follow later. Normal whole-document copies remain available in the browser dialog.

## Small to-do card specification

- **Physical size:** 76.2 x 76.2 mm, including its cut boundary; 4 mm inner padding. A single card starts at the top-left of the sheet's 10 mm inset. Remaining paper stays blank.
- **Appearance:** no solid fill, a subtle dashed cut boundary when guides are enabled, black text, and 3.5 mm outline checkboxes. The guide is ordinary HTML/CSS, rather than relying on the browser's support for professional crop marks.
- **Typography:** 11 pt bold title, 10.5 pt item text with approximately 4.5 mm line spacing, 8.5 pt date/continuation labels. Titles and item text wrap. A typical card should hold roughly 8-10 short items; actual capacity depends on text length and title wrapping.
- **Contents:** full title; occurrence date or `Unscheduled` / `Permanent list` / `Blank template`; ordered unfinished items; and `Card 1 of N` when more than one card is needed. Dates describe the occurrence, not when the Print button was pressed.
- **One-off single task:** print the task as the main checkbox row under a compact `To-do` heading, avoiding a duplicate copy of the same title.
- **Checkboxes:** unfinished rows have empty boxes. Included completed rows have printed ticks and remain legible. Paper marks do not update Planner.
- **Item times:** this version uses the normal to-do checklist presentation. It does not add per-item time columns; dated/timed daily execution belongs to the day-plan output.
- **Continuation:** measure the actual wrapped rows at the final width. Move a whole row to the next card if it will not fit. Repeat the title, date and card number. Never clip text or reduce it to tiny type.
- **Exceptionally long row/title:** if a single item cannot fit in a fresh card, split it at a text boundary and label subsequent fragments `continued`; show the checkbox only on the first fragment. Apply the same explicit continuation rule to a title that would consume the card. Break long unspaced text to prevent horizontal overflow.
- **Sheet packing:** up to two columns by three rows, read left to right then top to bottom. With 8 mm gaps, six cards occupy 160.4 x 244.6 mm, within the 190 x 277 mm inset. Fill only required slots; a seventh card starts another A4 sheet. Show both card and sheet counts before printing.

Do not feed a cut square or a sticky note into the printer as part of this workflow. Every print job uses a full A4 sheet.

## A4 day-plan specification

**Page:** A4 portrait; 10 mm outer inset; header containing `Day Plan` and the full selected date; small footer with preparation time in Europe/London and `Page X of Y`. Use approximately 10.5 pt task text, 8.5 pt metadata and 4 mm boxes suitable for pen marks.

**Panel arrangement:**

```text
+---------------------------------------------------+
| Day Plan                    Sunday, 25 October 2026 |
+-------------------------+-------------------------+
| Timed                   | Whenever                |
| 09:00  [ ] Item         | [ ] Item                |
| Then   [ ] Next step    | [ ] Item                |
| 11:30  [ ] Item         |                         |
+-------------------------+-------------------------+
| Completed                                         |
| [x] Item                 [x] Item                 |
+---------------------------------------------------+
| Prepared ...                          Page 1 of 1  |
+---------------------------------------------------+
```

- Preserve the same item membership and ordering as the screen. Timed is chronological, including `Then` quick sequences. Whenever keeps the returned order. Completed uses the current earliest-completion-first ordering and stable fallback.
- Print item title, type label and source routine/list path. Keep the existing semantics of workouts, appointments and inactive items; do not introduce an empty completion box on a workout that is completed through logging. Use `Workout` or `Inactive` labels where appropriate, and a tick for completed items.
- Use compact outlined cards. Type labels distinguish routine steps, to-dos, recurring tasks, events and workouts in monochrome. Full colour fills are unnecessary. Completed text remains dark enough to read; avoid the screen's faded appearance.
- Keep both pending headings even if empty, with `Nothing scheduled.` beneath an empty heading. An included empty Completed panel says `Nothing completed yet.`
- Keep the layout in two columns even when printing from a narrow screen. The print layout must not inherit phone breakpoints or details-panel collapse state.
- Do not add appointment locations, attendees, end times, habits or workout exercises in this version. These are not all part of the current Day Plan representation. Adding them would be a separate change to day-plan content.

### Day-plan overflow

Reserve header and footer space first, then paginate using rendered content heights at the final print width:

1. Place Timed and Whenever in their respective columns. When pending items need another page, continue each column on the next page, with its section heading and a `continued` label. Keep an exhausted column empty rather than mixing the other section into it.
2. After both pending columns finish, place Completed below the taller column on that page, across the page width. If there is insufficient room for its heading and first row, start it on the next page.
3. Lay out Completed in two columns, reading across each row, matching the current screen. Continue on further pages as needed with a repeated heading.
4. Keep each normal card intact. Only split a card that cannot fit on a fresh page; repeat enough title/context and label the continuation. Show the checkbox or completion mark once per item.
5. Repeat the day/date and page number on every sheet. Retain all selected items exactly once, apart from clearly identified continuation context.

This preserves the section arrangement for busy days too. It can leave unused space when one pending column is much longer, which is an accepted trade-off for keeping the layout familiar. Do not offer a misleading `Fit everything onto one page` option.

## Data and save behaviour

- **Saved state:** before leaving an editor to preview, flush pending valid autosaves and wait for any completion action. If saving is invalid, conflicting or uncertain, remain on the source page with its existing error and do not print a possibly stale copy. A not-yet-created list must be saved through the existing creation flow first.
- **Fresh snapshot:** fetch the saved data when opening preview. Pass the list ID plus the exact occurrence date and template mode, or the selected day-plan date. Never silently resolve a different occurrence because time passed while a page was open.
- **Stable preview:** suspend live polling in the preview. Re-layout its frozen snapshot when options change; **Refresh preview** explicitly fetches again. Keep the fetched timestamp distinct from the plan/occurrence date.
- **Reusable lists:** retain existing frozen-completed-occurrence rules. Printing a template is explicitly labelled `Blank template`; it does not reset an occurrence. If an older archived occurrence has no retained historical checkmarks, display and print `Past checkmarks unavailable` and do not imply its unchecked rows are a faithful history.
- **Overnight items:** reuse the service's actual-day filtering and origin identity. The day plan prints the chosen day's view; a list prints its whole resolved occurrence, including later-day items, just as the list details do.
- **Empty selections:** show `No unfinished items` or the relevant empty-section message, rather than a blank sheet. Offer Include completed when that would reveal items.
- **Failures:** loading or layout failure keeps **Print...** disabled, with Retry and Back available. An expired login uses the existing login flow and rechecks ownership on return.
- **No print side effects:** printing, cancelling and previewing must not mark anything complete, reset a list, record attendance, create a workout or alter schedules. Existing ordinary-read maintenance remains governed by the current service rules.
- **No false success:** closing the print dialog does not prove paper was printed. Return to the usable preview without a `Printed successfully` claim. The [HTML printing standard](https://html.spec.whatwg.org/multipage/timers-and-user-prompts.html#printing) permits the user to accept or decline before `afterprint`.

## Working with a regular printer

The preview reminds the user to choose **A4, portrait, 100% / Actual size, one page per sheet, single-sided, and browser headers/footers off**. For browser HTML printing, use the page's requested margins; if a browser adds margins, set custom margins to match the 10 mm design inset. For the supplied PDFs, their inset is already included in the page: use Actual size without adding another inset.

The preview and printed sheet use their own header/footer. Background graphics can remain off. A small 50 mm scale-check line on the unused area of a to-do sheet allows a ruler check on the first print. If it measures incorrectly, correct browser/printer scaling before judging the card size.

The app can request paper dimensions but cannot force the selected printer, tray, scaling, colour, duplex setting or successful delivery. These remain in the print dialog. [Microsoft's printing guidance](https://support.microsoft.com/en-us/edge/print-in-microsoft-edge) documents scaling, margins, headers/footers and background controls. The 10 mm inset is a starting design allowance, not a guarantee for every printer; a first physical test is required.

## Proposed implementation

Use dedicated authenticated MVC print views and a small shared browser layout module. Keep printing separate from the live editor DOM so collapsed panels, action buttons and phone styles cannot leak into the output.

| Area | Proposed change |
| --- | --- |
| Entry points | Add buttons to `Views/Plans/Day.cshtml` and `Views/Todos/Details.cshtml`; integrate save/busy checks into their existing scripts |
| Preview routes | Proposed `GET /Plans/Print?date=yyyy-MM-dd` and `GET /Todos/Print/{id}?date=yyyy-MM-dd&template=false`; validate query values and retain explicit occurrence/template context |
| Data | Reuse `PlannerJsonClient` / `PlannerEntryApiClient` and the existing API day/list models; keep existing ownership checks |
| Projection | Shared helpers derive pending/completed groups and ordering from the same rules as the live views, avoiding duplicated business scheduling rules |
| Layout | Proposed shared print layout, print views, `planner-print.css` and `planner-print.js`; external/local assets only |
| Pagination | Render an off-screen measurement surface at fixed physical widths, await fonts, measure actual wrapped content, construct explicit A4 pages and note cards, then display the same pages in preview |
| Browser handoff | `window.print()` on a direct click after layout completes; print CSS hides controls and uses explicit page breaks |
| Privacy | Keep existing authenticated access and `Cache-Control: no-store`; encode user text; do not send list contents to external print/PDF services |
| Persistence | No new tables, migrations, print history or saved print preferences in the first version |

For the proposed page structure, use `@page { size: A4 portrait; margin: 10mm; }` and explicit inner-page containers sized within 190 x 277 mm, with a small measured rounding reserve to avoid a blank final page. Define note widths/heights in millimetres with `box-sizing: border-box`; use print-specific typography and page breaks. Keep page counts and repeated headings in the generated page structure, avoiding dependence on advanced CSS margin-box features. Validate measurement against actual print output; CSS sizes alone are not a sufficient acceptance test.

**Alternatives considered:**

| Approach | Assessment |
| --- | --- |
| Print the current screen with a few CSS overrides | Smallest change, but weaker control of collapse state, autosave, note size and overflow. Not the recommended foundation. |
| Dedicated browser print preview | Recommended. Fits the current MVC app; supports installed printers and the browser's PDF destination without a new service. |
| Generate PDF on the server | More control over a separate document format, but adds rendering/deployment dependencies and a second rendering path. Reconsider only if browser verification fails. |
| Direct printer integration or a desktop helper | Unnecessary for these outputs; adds installation and printer-specific work. |

## Delivery and acceptance

Suggested order: (1) browser pagination spike with synthetic data and one physical scale check; (2) preview routes, saved-state integration and small-card output; (3) A4 day-plan pagination; (4) regression and printer checks. Do not give an effort estimate until the pagination spike has tested the hard cases.

The first release is acceptable when:

1. A short list prints a 76.2 mm square within approximately 1 mm on the target printer at 100%, with a 50 mm scale line measuring correctly.
2. The six-card layout fits one A4 sheet without clipping; a seventh card uses another sheet. No automatic small text or unintended blank final sheets occur.
3. Every selected item is accounted for exactly once across overflow, including the maximum supported list (200 items, up to 300 characters per item) and a 150-character title. Continuation fragments are clearly identified.
4. A typical day prints the Timed/Whenever/Completed arrangement on one page; a busy day preserves grouping, times, `Then`, source paths and completion ordering across pages.
5. Pending saves finish before preview; invalid/conflicting saves prevent navigation; printing and cancelling issue no completion, reset, attendance or workout-creation requests.
6. Past/future dates, overnight occurrences, frozen completed lists, templates, archived checkmarks, empty lists and inactive/workout cards follow the rules above.
7. Preview and printed output include all selected sections even if the source page was collapsed or viewed on a phone. Unicode, long unspaced text and wrapped metadata remain readable.
8. Windows Chrome and Edge print preview / Save as PDF pass visual checks, followed by a test on the user's ordinary A4 printer in monochrome. Phone-originated printing remains unverified until a device print test passes.
9. Access by another account, invalid IDs/dates and expired sessions is rejected by the existing authentication/ownership rules; user text is safely rendered.

Automate meaningful checks for item accounting, grouping/order, overflow boundaries, ownership and lack of print-side mutations. Use rendered browser/PDF checks and physical measurements for layout and scaling; unit checks alone cannot establish these.

## Review defaults

The proposal is ready to implement with these defaults: **76.2 mm square cards; portrait A4; monochrome styling; completed items hidden on small cards and included on day plans; automatic continuation; six cards per A4 sheet when needed; ordinary browser printing**. The key choice for review is whether this balance of compactness and readability feels right in the supplied physical samples.

### Source locations inspected

- `Planner App/Views/Plans/Day.cshtml`, `wwwroot/js/day-plan.js`, `wwwroot/css/day-plan.css`.
- `Planner App/Controllers/PlansController.cs`, `Clients/PlannerJsonClient.cs`.
- `Planner App/Views/Todos/Details.cshtml`, `wwwroot/js/todos.js`, `Controllers/TodosController.cs`, `Clients/Entries/PlannerEntryApiClient.cs`.
- `Planner.Business/Models/Plans/PlanModels.cs`, `Models/Entries/PlannerEntryModels.cs`, `Services/DayPlanService.cs`, `Services/PlannerEntryService.cs`.
- `Planner App/Program.cs` and [the existing Day Plan notes](Day-plan-2026-10-11.md).

### Validation performed for this proposal

Inspected current views, scripts, models and occurrence rules; checked current printing references; generated and visually reviewed the accompanying three-page PDF; verified its A4 page dimensions, card geometry and sample text. No application code, database or deployment was changed. No physical printing or browser pagination implementation has been tested in this proposal.
