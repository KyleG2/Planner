// Shared month context for the calendar, daily view and daily planning editor. Store numeric month
// coordinates rather than arbitrary return URLs, including clicks on a neighbouring month's cell.
window.PlannerCalendarNavigation = (() => {
    "use strict";
    const monthOf = date => date.slice(0, 7) + "-01";
    function context(search, fallback, maxDate) {
        const query = new URLSearchParams(search), year = query.get("calendarYear"), month = query.get("calendarMonth");
        const selected = /^\d{4}$/.test(year || "") && Number(year) >= 1900 && Number(year) <= 9998 &&
            /^\d{1,2}$/.test(month || "") && Number(month) >= 1 && Number(month) <= 12
            ? `${year}-${month.padStart(2, "0")}-01` : monthOf(fallback);
        return maxDate && selected > monthOf(maxDate) ? monthOf(fallback) : selected;
    }
    const monthUrl = date => `/Schedule?year=${date.slice(0, 4)}&month=${Number(date.slice(5, 7))}`;
    function dayUrl(mode, date, month = monthOf(date)) {
        const query = new URLSearchParams({ date, calendarYear:month.slice(0, 4), calendarMonth:String(Number(month.slice(5, 7))) });
        return `${mode === "edit" ? "/Schedule/Day" : "/Plans/Day"}?${query}`;
    }
    // Both calendar passes retain classifications and bank holidays when plan counts change.
    function dayLabel(day, count) {
        const date = new Date(day.date + "T12:00:00Z").toLocaleDateString("en-GB",
            { timeZone: "UTC", weekday: "long", day: "numeric", month: "long", year: "numeric" });
        return [date, count + (count === 1 ? " plan" : " plans"),
            day.isHoliday ? "Holiday" : day.isWorkday ? "Workday" : "",
            day.bankHolidayName ? "Bank holiday: " + day.bankHolidayName : "",
            day.historyStatus === "Unavailable" ? "History unavailable" : day.historyStatus === "Estimated" ? "Estimated from current settings" : ""].filter(Boolean).join(", ");
    }
    // Both calendar passes share one limit: routines and other entries occupy the same three
    // slots. Rebuild the preview after entries load instead of appending a second allowance.
    function preview(day, entries = []) {
        const escape = value => String(value ?? "").replace(/[&<>"']/g, char =>
            ({ "&":"&amp;", "<":"&lt;", ">":"&gt;", '"':"&quot;", "'":"&#39;" }[char]));
        const plans = [
            ...(day.routines || []).map(routine => ({ ...routine, kind:"routine" })),
            ...entries.map(entry => ({ ...entry, kind:"entry" }))
        ];
        const hidden = Math.max(0, plans.length - 3);
        const html = plans.slice(0, 3).map(plan => plan.kind === "routine"
            ? `<span class="routine-chip ${plan.typeCode === "Gym" ? "gym" : "regular"}">${escape(plan.name)}</span>`
            : `<span class="calendar-entry-chip type-${escape(plan.type)} ${plan.isActive ? "" : "entry-inactive"}">${plan.time ? escape(plan.time.slice(0, 5)) + " " : ""}${escape(plan.title)}</span>`).join("")
            + (hidden ? `<span class="more-routines">+ ${hidden} more ${hidden === 1 ? "plan" : "plans"}</span>` : "");
        return { html, total:plans.length, hidden };
    }
    return Object.freeze({ monthOf, context, monthUrl, dayUrl, dayLabel, preview });
})();
