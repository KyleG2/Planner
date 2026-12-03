// Only genuine user input and document navigation extend inactivity. Status polling, visibility
// changes and background feature refreshes cannot keep an abandoned visitor planner alive.
(() => {
    const status = document.querySelector('#demo-session-status');
    if (!status) return;
    const bar = status.closest?.('.demo-session-bar');
    const actions = bar?.querySelector('.demo-session-actions');
    let lastSent = 0, pending = false, ended = false;
    const csrf = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    const setState = state => { if (bar) bar.dataset.state = state; };
    // Preserve the server-rendered message when a poll confirms the same status. This avoids
    // a navigation flash and repeated announcements of unchanged text to screen readers.
    const setMessage = text => { if (status.textContent !== text) status.textContent = text; };
    const expire = () => {
        if (ended) return;
        ended = true; setState('ended');
        status.replaceChildren(document.createTextNode('Your demo has ended. '));
        const link = document.createElement('a'); link.href = '/Demo?expired=true'; link.textContent = 'Start a fresh demo'; status.append(link);
        if (actions) actions.hidden = true;
        clearInterval(poll);
    };
    globalThis.PlannerDemoSession = { expire };
    const show = data => {
        const remaining = Math.max(0, Math.ceil((Date.parse(data.endsAtUtc) - Date.now()) / 60000));
        const absolute = Date.parse(data.expiresAtUtc) <= Date.parse(data.endsAtUtc);
        setState(remaining <= 5 ? 'warning' : 'active');
        setMessage(remaining <= 5
            ? absolute
                ? `Your demo reaches its time limit in about ${remaining} minute${remaining === 1 ? '' : 's'}. You can then start a fresh demo.`
                : `Your demo will end after about ${remaining} more minute${remaining === 1 ? '' : 's'} without activity.`
            : 'Your changes are private and temporary.');
    };
    const check = async (activity = false) => {
        if (ended) return false;
        try {
            const response = await fetch(activity ? '/Demo/Activity' : '/Demo/Status', {
                method: activity ? 'POST' : 'GET', headers: { Accept: 'application/json', ...(activity ? { RequestVerificationToken: csrf } : {}) }
            });
            if (ended) return false;
            if (response.status === 401) {
                expire(); return false;
            }
            if (response.ok) {
                const data = await response.json();
                if (ended) return false;
                show(data); return true;
            }
            setState('unavailable'); setMessage('The demo is temporarily unavailable. Keep this page open and try again shortly.');
        } catch {
            if (ended) return false;
            setState('unavailable'); setMessage('Unable to check the demo. Keep this page open and reconnect to continue.');
        }
        return false;
    };
    const activity = event => {
        if (!event.isTrusted || ended || pending || !csrf || Date.now() - lastSent < 30000) return;
        lastSent = Date.now(); pending = true;
        check(true).then(ok => { if (!ok) lastSent = 0; }).finally(() => { pending = false; });
    };
    document.addEventListener('pointerdown', activity, { passive: true });
    document.addEventListener('keydown', activity, { passive: true });
    const poll = setInterval(() => check(), 60000);
    check();
})();
