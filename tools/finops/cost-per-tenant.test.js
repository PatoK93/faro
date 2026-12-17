'use strict';
const test = require('node:test');
const assert = require('node:assert');
const { allocate, report } = require('./cost-per-tenant.js');
const usage = { note: 'x', tenants: [{ id: 'a', name: 'A', members: 1, bookings: 1, requests: 3, payments: 0, storageGb: 0, aiTokens: 0, monthlyRevenueUsd: 10 }, { id: 'b', name: 'B', members: 1, bookings: 1, requests: 1, payments: 0, storageGb: 0, aiTokens: 0, monthlyRevenueUsd: 10 }] };
const costs = { currency: 'USD', month: 'm', source: 's', expectedTotalRange: [1, 100], pools: [{ name: 'p1', monthly: 8, key: 'requests', kind: 'variable' }, { name: 'p2', monthly: 2, key: 'even', kind: 'fixed' }, { name: 'p3', monthly: 4, key: 'payments', kind: 'variable' }] };

test('variable pool follows usage, fixed pool is even', () => {
  const { rows } = allocate(costs, usage);
  assert.strictEqual(rows[0].byPool.p1.amount, 6);
  assert.strictEqual(rows[1].byPool.p1.amount, 2);
  assert.strictEqual(rows[0].byPool.p2.amount, 1);
});
test('a pool nobody uses is split evenly and the total always closes', () => {
  const { rows, total } = allocate(costs, usage);
  assert.strictEqual(rows[0].byPool.p3.amount, 2);
  assert.ok(Math.abs(rows.reduce((a, r) => a + r.total, 0) - total) < 1e-9);
});
test('a total outside the estimate range fails', () => {
  assert.throws(() => report({ ...costs, expectedTotalRange: [1, 5] }, usage), /outside/);
});
test('the report has the table and the total', () => {
  const md = report(costs, usage);
  assert.match(md, /\| \*\*Total\*\* \| \| \| \*\*14.00\*\*/);
});
