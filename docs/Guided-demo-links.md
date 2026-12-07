# Guided demo links

These paths are available on the **demo host** once this version has been deployed. They do not
change the existing live website until that deployment happens. Use the demo's configured base
URL; the public demo subdomain is still subject to the separate routing and release review.

| Destination | Path on the demo host |
| --- | --- |
| Day Plan | `/Demo?to=day` |
| Schedule | `/Demo?to=schedule` |
| Routines | `/Demo?to=routines` |
| To-dos | `/Demo?to=todos` |
| Habit tracker | `/Demo?to=habits` |
| Workouts | `/Demo?to=workouts` |
| Day Plan print preview | `/Demo?to=print` |
| Optional guide | `/Demo?to=guide` |

An anonymous visitor first sees the demo entry and explicitly starts a private temporary
planner. An active demo opens the chosen feature using the existing session and preserves its
work. These links do not restart or end a demo. A normal signed-in account is never silently
replaced. Only the named destinations above are accepted; arbitrary paths and external URLs
fall back to the Day Plan.

The guide and its progress are optional. Progress is stored in the visitor's browser for the
current demo, not shared with another browser. Sample content can be edited or removed; the
links therefore lead to stable feature pages rather than relying on fixed sample-record IDs.
