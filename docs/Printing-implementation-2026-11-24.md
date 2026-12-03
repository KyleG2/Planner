# Printing implementation — 24 November 2026

K067/K068/K069 were authorised by Kyle on 24 November, with rectangular cards preferred over the earlier square proposal. Compact output and continued content take priority over forcing a fixed page count. Double-sided pairing is a nice-to-have.

## Using the feature

Rebuild/restart the MVC website. This change adds no database tables, stored procedures, migrations, PDF service or printer installation. Existing API/data features still need their previously documented upgrades.

- Day Plan: select a date, then Print. The action waits for the day to load and for any completion write to finish.
- To-do details: Print retains the opened occurrence/template and return context. Existing definition autosaves finish first; failed/unknown writes and explicit time/title drafts prevent leaving the editor.
- The same-tab preview provides Print / Save as PDF, Refresh preview and Back to planner.
- Preview options use one fixed saved snapshot. Only Refresh preview fetches a new snapshot.
- Include completed defaults on for Day Plan and off for cards. Cutting guides default on.
- Printing controls never appear on paper, and paper checkmarks do not change app progress.

## Compact physical layouts

A4 portrait with 10 mm margins and a small rounding reserve avoids accidental blank final sheets. Text is dark on white; background printing is unnecessary.

Day Plan uses Timed/Whenever columns when both have pending content, and expands the remaining stream when only one is left. Completed follows in available space. Empty groups are omitted. Long rows normally remain intact; an item larger than a fresh page continues with labels. Date, timing/Then meaning, source context, actual checks and late-completion context survive. A historical view must use a captured snapshot; unavailable history cannot be presented as a factual printout. Permanent-list reminders remain compact.

Cards are **90 × 130 mm**, with 4 mm internal padding, arranged **two across and two down (up to four per A4 sheet)**. This supersedes the earlier 76.2 mm square / six-per-sheet draft following Kyle's request. Short lists print only the cards they need. Long lists retain their identity and Card N of M labels across continuation cards. Single tasks are not duplicated as a title and row. Empty selections are explicit. Archived occurrences explain unavailable old checkmarks rather than claiming reconstructed historical progress.

## Optional paired fronts/backs

Pair front and back assigns successive content cards to the two sides of one cut-out rectangle. Front pages are followed by their matching back pages. Back slots mirror the front horizontally around the paper centre; blank slots carry no content and a wholly empty back page is not generated.

Choose **two-sided printing / flip on the long edge** in the browser/printer dialog. Planner cannot select or verify that hardware setting. Test one sheet before a larger job; printer registration may require later refinement. The preview reports content sides, cut-out cards, pages and physical sheets separately.

The default remains single-sided. K071/K072 now add batch selection, alternate dimensions, ruled notes and copies as described below.

## First physical test

1. Use A4, 100% / Actual size, one page per sheet, and turn browser headers/footers off. Avoid Fit to printable area when checking dimensions.
2. Print a short list. Check the 50 mm footer line with a ruler and verify the card is approximately 90 × 130 mm. A target tolerance of about 1 mm depends on correct printer scaling.
3. Print a longer list and verify continuation labels, checkboxes and page packing. Inspect text legibility in black and white.
4. For paired cards, print one front/back sheet with long-edge duplex enabled. Hold it to light and compare the card boundaries before cutting. Confirm the right continuation is on each back.
5. Print a typical Day Plan, then a busy day. Check that the selected content appears exactly once apart from labelled continuation context.
6. Repeat browser Print / Save as PDF in Edge. Chrome-generated PDF and virtual placement checks passed here; physical printer and Edge output require this acceptance review.

K067's preview/source guards are verified. K068/K069 source is implemented, with physical print validation still open. K070's expanded controlled checks are implemented; Edge and real-printer acceptance remain open.

## Implementation boundaries

- PrintController performs GETs through existing owner-scoped API clients and rejects unrelated/external return targets.
- Authorize and no-store/no-cache apply to previews; shared account-change and bfcache handling is retained.
- API expiry/ownership/connection errors produce a friendly unavailable page, without a stale private snapshot.
- The standalone Razor view loads no mutation workflows. The renderer uses text nodes for user content.
- planner-print-model.js handles saved-view filtering/order and duplex slot assignment without side effects.
- planner-print.js measures actual wrapped content with fonts loaded at physical print widths. The same generated elements are displayed and printed; phone breakpoints cannot hide content.
- Overflow splits only oversized rows at grapheme boundaries and labels fragments. Item accounting checks reassemble the exact original text.
- There is no print-history write, completion toggle, attendance record, workout creation or automatic print dialog.

## Verification and limits

Tests/Printing contains read-only controller/client boundary checks. Tests/PrintingModel.test.cjs covers filtering, identity, completed ordering, templates, single tasks and mirrored duplex packing. Browser checks use actual MVC-rendered views with controlled API responses, including a 200-item list, long title, newline-heavy oversized entries, Unicode and literal HTML/script characters. PDF page counts are reconciled with generated page counts; geometry and text accounting are checked before printing.

These checks do not claim live SQL acceptance for the older nine open items, physical printer scale/registration or completed Edge testing. The existing dependency-audit warnings for System.Security.Cryptography.Pkcs 9.0.4 are unrelated to this feature; no dependency versions were changed.

## Approved follow-on: K070–K072

Kyle authorised the follow-on draft on 24 November 2026. Rebuild/restart the MVC site to use these changes; the API and database contracts are unchanged.

- From a Day Plan print preview, choose **Print a week of Day Plans**. The initial Monday–Sunday selection contains the opened day. Change the start to review any seven consecutive days. Compact dated sections share pages by default; **Start each day on a new page** offers separate daily sheets. Continuations repeat their date and section context.
- From To-dos search, choose **Print selected to-dos and lists**, or add more lists from an existing card preview. Search saved content, choose occurrences or reusable templates explicitly, and review/reorder the numbered selection before preparing. Selections survive failed reads. A failed/archived selection blocks preparation until resolved or explicitly removed; preparation also checks every selection again and never returns a partial printable job.
- **Small** cards are 90 × 80 mm (six per A4 side), **Standard** stays 90 × 130 mm (four), and **Tall** is 90 × 260 mm (two). Internal padding and text size stay readable; text is continued rather than shrunk.
- **Notes on final card** offers none, three or six ruled lines. Notes are paper writing space. An extra labelled continuation card is added when the final content card has insufficient room. **Copies of each set** accepts 1–10; counters restart per selection/copy, with explicit selection/copy labels when needed.
- Different selections and copies share unused sheet slots. Duplex pairs remain inside the same occurrence/template and copy; an odd final side never pairs with another list. Counts distinguish content sides, physical cut-out cards, pages and sheets. An interior sheet with no populated backs receives an explicitly labelled alignment back so subsequent sheets stay in phase. No unused terminal back is emitted. These alignment pages are intentional; omitting them would put a later list on the wrong reverse side.
- Options reflow the fixed snapshot. Refresh reloads the complete original selection and retains all print options. Back returns to the original source context. No print preferences or paper marks are saved to planner records.

## Expanded validation evidence

`Tests/Printing` now passes **52 boundary checks**, and `Tests/PrintingModel.test.cjs` passes four groups, covering all slot capacities, filtering, exact occurrence/template requests, ordered batch reads, duplicate prevention, unavailable history and account/error responses. Preview endpoints remain authenticated and uncached; all requests issued by this feature are GETs.

`Tests/PrintingBrowser` renders actual MVC views with controlled API responses, then uses a local Chrome/Edge executable and synthetic data. Chrome passed **36 combinations** (three sizes × three notes choices × duplex on/off × one/two copies). Checks reassemble every text fragment, reject clipping, verify dimensions and mirrored same-set placement, reconcile generated/PDF page counts, and verify the picker blocks failed selections and unapplied edits. Additional cases cover 200 items, Unicode/grapheme continuations, literal HTML/script strings, empty selections, invalid copy counts, print invocation, busy weeks, separate daily pages and phone-width origins. No live account data is used.

Controlled Chrome PDF examples: Small batch 4 pages, Standard batch 3, Tall batch 5, 200-item list 6, compact busy week 5, separate-day version 10. These counts belong to the synthetic fixtures, not a promise of fixed page counts for real plans.

Edge's automated launch failed in this environment before the debugging connection became usable (named-pipe/crash reporter errors). This is **unverified**, not an Edge pagination failure. Run the same browser harness in an ordinary developer session or repeat Print / Save as PDF manually in Edge. Physical scale (50 mm guide and all three card sizes, target ±1 mm), duplex registration, printer cancellation and paper legibility still need a real A4 print. K070–K072 therefore remain **Awaiting print validation**. Live SQL account-isolation acceptance was not rerun; these changes continue to use the existing owner-scoped API clients.

To reproduce from the `Planner` directory with .NET and Node on PATH:

```powershell
dotnet run --project Tests/Printing
node --test Tests/PrintingModel.test.cjs
dotnet run --project Tests/PrintingBrowser -- "$env:TEMP/planner-print-fixture"
node Tests/PrintingBrowser/verify.cjs "$env:TEMP/planner-print-fixture" "C:/Program Files/Google/Chrome/Application/chrome.exe"
node Tests/PrintingBrowser/verify.cjs "$env:TEMP/planner-print-fixture" "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
```
