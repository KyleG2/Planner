// Push only. Upgrade existing subscriptions without intercepting navigations or assets.
self.addEventListener("install", event => event.waitUntil(self.skipWaiting()));
self.addEventListener("push", event => {
    const message = event.data.json();
    const test = message.test === true;
    if (!test && !/^\d{4}-\d\d-\d\d$/.test(message.date)) return;
    const title = test ? "Planner test notification" : message.title || "Planner reminder";
    const body = test ? "Notifications are working on this device." :
        message.body || "Open your day plan to see what’s scheduled.";
    event.waitUntil(self.registration.showNotification(title, {
        body, tag: message.tag, data: test ? "test" : message.key ? {date:message.date,key:message.key} : message.date
    }));
});
self.addEventListener("notificationclick", event => {
    event.notification.close();
    const data = event.notification.data;
    const target = data === "test" ? "/Settings#plan-reminders" :
        "/Plans/Day?date=" + encodeURIComponent(data?.date || data) +
        (data?.key ? "&item=" + encodeURIComponent(data.key) : "");
    event.waitUntil(self.clients.openWindow(target));
});
