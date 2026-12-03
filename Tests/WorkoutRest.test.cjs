const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const context = { window: {} }; vm.createContext(context);
vm.runInContext(fs.readFileSync(path.join(__dirname, '../Planner App/wwwroot/js/workout-rest.js'), 'utf8'), context);
const rest = context.window.PlannerRest;
assert.equal(rest.format(0), '0:00');
assert.equal(rest.format(90), '1:30');
assert.equal(rest.format(125), '2:05');
const deadline = 1000000;
assert.equal(rest.state(deadline, deadline - 90000).seconds, 90);
assert.equal(rest.state(deadline, deadline - 1).seconds, 1);
assert.equal(rest.state(deadline, deadline).phase, 'ready');
assert.equal(rest.state(deadline, deadline + 59999).phase, 'ready');
assert.equal(rest.state(deadline, deadline + 60000).phase, 'finished');
// A delayed callback after a sleeping phone immediately catches up.
assert.equal(rest.state(deadline, deadline + 300000).phase, 'finished');
console.log('PASS: rest formatting, countdown boundaries, one-minute expiry and delayed callbacks.');
