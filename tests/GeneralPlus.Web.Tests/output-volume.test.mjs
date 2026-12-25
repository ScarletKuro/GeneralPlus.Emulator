// SPDX-License-Identifier: GPL-2.0-or-later
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../src/GeneralPlus.Web/wwwroot/js/output-volume.js', import.meta.url), 'utf8');
const { setOutputGain } = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

function change(state) {
    const calls = [];
    const record = name => (...values) => calls.push([name, ...values]);
    const gain = { cancelScheduledValues: record('cancel'), setTargetAtTime: record('fade'), setValueAtTime: record('set') };
    setOutputGain({ state, currentTime: 2 }, gain, 0);
    return calls;
}

test('a playing context fades to the new amplitude', () => {
    assert.deepEqual(change('running'), [['cancel', 2], ['fade', 0, 2, 0.015]]);
});

test('a suspended context has the new amplitude before its clock runs again', () => {
    assert.deepEqual(change('suspended'), [['cancel', 2], ['set', 0, 2]]);
});
