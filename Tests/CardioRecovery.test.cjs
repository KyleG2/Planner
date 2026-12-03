// Exercise the cardio page's real event handlers with controlled HTTP acknowledgements and time.
// Run with node --test Tests/CardioRecovery.test.cjs. Browser storage survives remounting the page.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { randomUUID } = require('node:crypto');

const script = fs.readFileSync(path.join(__dirname, '../Planner App/wwwroot/js/cardio.js'), 'utf8');
const tick = () => new Promise(resolve => setImmediate(resolve));
const reply = (body, status = 200) => new Response(JSON.stringify(body), { status });

function session(overrides = {}) {
    return {
        id: 42, title: 'Swim', activity: 'Swimming', localDate: '2026-11-18', timeZoneId: 'UTC',
        startedAtUtc: '2026-11-18T09:00:00Z', distanceKm: 1, durationSeconds: 900, notes: 'Saved',
        version: 'v1', serverNowUtc: '2026-11-18T09:10:00Z', locksAtUtc: '2026-11-19T09:00:00Z',
        isLocked: false, ...overrides
    };
}

async function mount({ id, storage, fetch }) {
    const elements = new Map();
    function element(selector) {
        if (!elements.has(selector)) {
            elements.set(selector, { value: '', textContent: '', dataset: {}, focus() {},
                reportValidity: () => true, checkValidity: () => true, querySelector: element,
                querySelectorAll: () => [], addEventListener() {},
                dispatchEvent(event) { if (event.type === 'input') element('#cardio-fields').oninput?.(); } });
        }
        return elements.get(selector);
    }
    element('#cardio-app').dataset = { mode: 'log', id: id ? String(id) : '' };
    element('.back-link').getAttribute = name => name === 'href' ? '/Cardio/Log' : null;
    const events = new Map();
    let now = Date.now();
    const location = { pathname:'/Cardio/Log',search:'',assign(url) { this.href = url; } };
    vm.runInNewContext(script, {
        document: { querySelector: element, hidden: false, addEventListener: (name, fn) => events.set(name, fn) },
        window: { addEventListener() {} }, fetch, Intl, URLSearchParams, Event, crypto: { randomUUID }, location,
        Date: class extends Date { static now() { return now; } },
        sessionStorage: { getItem: key => storage.get(key) ?? null, setItem: (k, v) => storage.set(k, v),
            removeItem: key => storage.delete(key) },
        // The tests explicitly submit edits and exercise the wake-up check after the deadline.
        setTimeout() {}, clearTimeout() {}
    });
    await tick();
    return {
        element, location,
        submit: selector => element(selector).onsubmit({ preventDefault() {} }),
        edit(name, value) {
            element('#cardio-' + name).value = value;
            element('#cardio-fields').oninput();
        },
        expire() { now += 86400000; events.get('visibilitychange')(); }
    };
}

test('a validation rejection permits a correction, and a lost acknowledgement retries that exact start', async () => {
    const storage = new Map(), attempts = [];
    async function fetch(url, options) {
        assert.equal(url, '/Cardio/Start');
        attempts.push(JSON.parse(options.body));
        if (attempts.length === 1) return reply({ detail: 'Enter an activity.' }, 400);
        if (attempts.length === 2) throw new Error('Connection lost after creating session');
        return reply({ id: 42 });
    }
    let page = await mount({ storage, fetch });
    page.element('#start-activity').value = ' ';
    await page.submit('#cardio-start');
    assert.equal(page.element('#start-activity').readOnly, false);
    page.element('#start-activity').value = 'Running';
    await page.submit('#cardio-start');
    assert.equal(page.element('#start-activity').readOnly, true);
    page = await mount({ storage, fetch });
    assert.match(page.element('#cardio-start-status').textContent, /unconfirmed/);
    await page.submit('#cardio-start');
    assert.deepEqual(attempts.map(x => x.activity), ['', 'Running', 'Running']);
    assert.deepEqual(attempts[2], attempts[1]);
    assert.equal(attempts[1].creationToken, attempts[0].creationToken);
    const destination = new URL(page.location.href,'https://planner.test');
    assert.equal(destination.pathname,'/Cardio/Log/42');
    assert.equal(destination.searchParams.get('returnUrl'),'/Cardio/Log');
    assert.equal(storage.has('planner.cardio.start'), false);
});

test('a late save acknowledges only its own snapshot and the newer locked draft survives reopening', async () => {
    const storage = new Map(), writes = [];
    let saved = session(), acknowledge;
    async function fetch(url, options) {
        if (url === '/Cardio/Data/42') return reply(saved);
        assert.equal(url, '/Cardio/Save/42');
        writes.push(JSON.parse(options.body));
        return new Promise(resolve => { acknowledge = resolve; });
    }
    let page = await mount({ id: 42, storage, fetch });
    page.edit('notes', 'First edit');
    page.submit('#cardio-fields');
    page.edit('notes', 'Second edit');
    page.expire();
    assert.equal(page.element('#cardio-discard').disabled, true);
    saved = session({ notes: 'First edit', version: 'v2', isLocked: true });
    acknowledge(reply(saved));
    await tick();
    page = await mount({ id: 42, storage, fetch });
    assert.equal(page.element('#cardio-notes').value, 'First edit');
    assert.match(page.element('#cardio-recovered-values').value, /Second edit/);
    assert.match(page.element('#cardio-status').textContent, /cannot be saved/);
    assert.equal(page.element('#cardio-use-draft').hidden, true);
    page.submit('#cardio-fields');
    assert.equal(writes.length, 1);
    page.element('#cardio-discard').onclick();
    assert.equal(storage.has('planner.cardio.draft.42'), false);
    assert.equal(page.element('#cardio-notes').readOnly, true);
    assert.equal(page.element('#cardio-notes').value, 'First edit');
});
