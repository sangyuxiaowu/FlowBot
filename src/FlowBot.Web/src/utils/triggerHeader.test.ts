import assert from 'node:assert/strict';
import test from 'node:test';
import type { FlowTrigger } from '../types';
import { updateTriggerHeader } from './triggerHeader';

const trigger: FlowTrigger = {
  enabled: true, repeat: true, recognitionMode: 2,
  region: { left: 10, top: 20, width: 30, height: 40 },
  expectedText: '', matchMode: 0, intervalMilliseconds: 500,
  similarityPercent: 95, templatePngBase64: 'AQID'
};

test('adds and replaces trigger without changing unsaved code or comments', () => {
  const source = '// name: 示例\r\n// Trigger: 保留\r\n\r\nflow main() {\r\n  tap(1, 2) // 草稿\r\n}';
  const added = updateTriggerHeader(source, trigger);
  assert.ok(added.includes('// Trigger: 保留\r\n'));
  assert.ok(added.endsWith('\r\n\r\nflow main() {\r\n  tap(1, 2) // 草稿\r\n}'));
  const replaced = updateTriggerHeader(added, { ...trigger, intervalMilliseconds: 700 });
  assert.equal((replaced.match(/\/\/ trigger:/g) || []).length, 1);
  assert.ok(replaced.includes('"intervalMilliseconds":700'));
  assert.equal(updateTriggerHeader(replaced, null), source);
});

test('inserts a header in a flow without existing metadata', () => {
  const source = 'flow main() {\n  // trigger: 这里是普通注释\n  tap(1, 2)\n}';
  assert.equal(updateTriggerHeader(updateTriggerHeader(source, trigger), null), source);
});
