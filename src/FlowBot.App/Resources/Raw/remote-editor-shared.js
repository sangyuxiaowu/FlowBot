export const state = {
  bootstrap: null,
  plans: [],
  current: null,
  currentSource: '',
  currentPlanId: '',
  editorMode: 'easy',
  selectedRef: null,
  dragState: null,
  shotVersion: Date.now(),
  renderedShotKey: '',
  ocrCanvasTarget: 'main',
  accessibilityNodes: [],
  sourceRevision: 0
};

export const $ = id => document.getElementById(id);
export const planFileExtension = '.fbot';
export const maxEditableDepth = 3;
export const stepKinds = { text: 0, repeat: 1, swipe: 2, tap: 3, delay: 4, tone: 5, vibrate: 6, findTap: 7, ocrSwitch: 8 };

let statusHideTimer = 0;

export async function api(path, options = {}) {
  const res = await fetch(path, { cache: 'no-store', headers: { 'Content-Type': 'application/json' }, ...options });
  const text = await res.text();
  const data = text ? JSON.parse(text) : null;
  if (!res.ok) throw new Error(data?.message || text || res.statusText);
  return data;
}

export function optionHtml(list, value) {
  return list.map(x => `<option value="${x.value}" ${x.value === value ? 'selected' : ''}>${escapeHtml(x.display)}</option>`).join('');
}

export function refreshStepKindOptions(step = null) {
  const options = (state.bootstrap?.stepKinds || []).map(item => {
    if (item.value === stepKinds.tap && step?.kind === stepKinds.tap && step.useLastOcrMatchPoint) {
      return { ...item, display: '点击命中' };
    }
    return item;
  });
  $('stepKind').innerHTML = optionHtml(options, step?.kind ?? 0);
}

export function defaultStep(name = '新步骤') {
  return { name, kind: stepKinds.tap, region: { left: 0, top: 0, width: 300, height: 120 }, matchMode: 0, recognitionMode: 0, expectedText: '', whenMatched: [], whenNotMatched: [], loopSteps: [], maxAttempts: 5, intervalMilliseconds: 800, startX: 0, startY: 0, endX: 0, endY: 0, x: 0, y: 0, durationMilliseconds: 300, useSystemTone: true, toneKind: 0, vibrationPattern: 0, findClassName: '', findText: '', findTimeoutMilliseconds: 3000, ocrBranches: [], defaultSteps: [], overlapThresholdPercent: 70, storeLastOcrMatchPoint: true, useOcrDetection: true, useLastOcrMatchPoint: false };
}

export function defaultOcrBranchCase(name = '新分支') {
  return { name, region: { left: 0, top: 0, width: 240, height: 120 }, matchMode: 0, expectedText: '', steps: [] };
}

export function editorPlan(plan) {
  if (!plan) return null;
  const clone = JSON.parse(JSON.stringify(plan));
  delete clone.id;
  return clone;
}

export function mergePlanId(plan) {
  if (!plan) return plan;
  const clone = JSON.parse(JSON.stringify(plan));
  clone.id = state.currentPlanId;
  return clone;
}

export function firstStepRef(steps, parentPath = 'steps') {
  if (!steps || !steps.length) return null;
  return { listPath: parentPath, index: 0 };
}

export function countSteps(steps) {
  return (steps || []).reduce((sum, step) => sum + 1 + countSteps(step.whenMatched) + countSteps(step.whenNotMatched) + countSteps(step.loopSteps) + countSteps(step.defaultSteps) + countOcrBranchSteps(step.ocrBranches), 0);
}

export function countOcrBranchSteps(branches) {
  return (branches || []).reduce((sum, branch) => sum + countSteps(branch.steps), 0);
}

export function parseRef(text) {
  const [listPath, index] = text.split('|');
  return { listPath, index: Number(index) };
}

export function getList(listPath) {
  const parts = listPath.split('.');
  let target = state.current;
  for (const part of parts) target = Number.isInteger(Number(part)) ? target[Number(part)] : target[part];
  return target;
}

export function getSelectedStep() {
  if (!state.selectedRef) return null;
  return getList(state.selectedRef.listPath)[state.selectedRef.index] || null;
}

export function stepDepth(listPath) {
  return String(listPath || 'steps').split('.').filter(part => ['whenMatched', 'whenNotMatched', 'loopSteps', 'defaultSteps', 'steps'].includes(part)).length + 1;
}

export function maxStepDepth(steps, depth = 1) {
  return (steps || []).reduce((maxDepth, step) => Math.max(maxDepth, depth, maxStepDepth(step.whenMatched, depth + 1), maxStepDepth(step.whenNotMatched, depth + 1), maxStepDepth(step.loopSteps, depth + 1), maxStepDepth(step.defaultSteps, depth + 1), maxOcrBranchDepth(step.ocrBranches, depth + 1)), 0);
}

export function maxOcrBranchDepth(branches, depth) {
  return (branches || []).reduce((maxDepth, branch) => Math.max(maxDepth, maxStepDepth(branch.steps, depth)), 0);
}

export function ensureChildArrays(step) {
  step.whenMatched = step.whenMatched || [];
  step.whenNotMatched = step.whenNotMatched || [];
  step.loopSteps = step.loopSteps || [];
  step.ocrBranches = step.ocrBranches || [];
  step.defaultSteps = step.defaultSteps || [];
}

export function num(id) { return Number($(id).value || 0); }
export function clamp(value, min, max) { return Math.max(min, Math.min(max, value)); }
export function kindName(kind) { return (state.bootstrap?.stepKinds || []).find(item => item.value === kind)?.display || kind; }
export function stepKindName(step) { return step?.kind === stepKinds.tap && step.useLastOcrMatchPoint ? '点击命中' : kindName(step?.kind); }
export function recognitionName(mode) { return (state.bootstrap?.recognitionModes || []).find(item => item.value === mode)?.display || mode; }

export function activeTool(step) {
  if (!step) return 'region';
  if (step.kind === stepKinds.tap) return 'tap';
  if (step.kind === stepKinds.swipe) return 'swipe';
  if (step.kind === stepKinds.findTap) return 'region';
  return 'region';
}

export function toolText(mode) {
  if (mode === 'tap') return '在截图上点击，写入当前步骤的 X/Y。';
  if (mode === 'swipe') return '在截图上按住拖拽，写入滑动起点和终点。';
  return state.ocrCanvasTarget === 'main'
    ? '在截图上拖拽框选，写入主候选区 Left/Top/Width/Height。'
    : `在截图上拖拽框选，写入 ${ocrCanvasTargetLabel()} 的 Left/Top/Width/Height。`;
}

export function ocrCanvasTargetLabel() {
  if (state.ocrCanvasTarget === 'main') return '主候选区';
  const match = /^branch:(\d+)$/.exec(String(state.ocrCanvasTarget));
  if (!match) return '当前区域';
  const step = getSelectedStep();
  const branchIndex = Number(match[1]);
  const branch = step?.ocrBranches?.[branchIndex];
  return branch?.name ? `分支 ${branch.name}` : `分支 ${branchIndex + 1}`;
}

export function describePath(listPath, index) {
  return `${listPath.replaceAll('.whenMatched', ' / 命中时').replaceAll('.whenNotMatched', ' / 未命中时').replaceAll('.loopSteps', ' / 循环体').replaceAll('.defaultSteps', ' / 默认分支').replace(/\.ocrBranches\.(\d+)\.steps/g, (_, branchIndex) => ` / OCR分支${Number(branchIndex) + 1}`)} #${index + 1}`;
}

export function unique(values) {
  return [...new Set(values.map(value => String(value).trim()).filter(Boolean))].sort((a, b) => a.localeCompare(b, 'zh-CN'));
}

export function nodeTitle(node) {
  const name = node.text || node.contentDescription || node.resourceId || node.className || '节点';
  const flags = [node.clickable ? '可点击' : '', node.scrollable ? '可滚动' : '', node.enabled === false ? '禁用' : ''].filter(Boolean).join(' · ');
  return `${escapeHtml(name)} <span class="mini">${escapeHtml(node.className || '')}${flags ? ' · ' + escapeHtml(flags) : ''}</span>`;
}

export function nodeProps(node) {
  const bounds = node.bounds || {};
  const rows = [
    ['文本', node.text],
    ['描述', node.contentDescription],
    ['资源ID', node.resourceId],
    ['类名', node.className],
    ['包名', node.packageName],
    ['坐标', `${bounds.left ?? 0},${bounds.top ?? 0},${bounds.width ?? 0},${bounds.height ?? 0}`],
    ['状态', `clickable=${!!node.clickable}, longClickable=${!!node.longClickable}, enabled=${!!node.enabled}, focusable=${!!node.focusable}, focused=${!!node.focused}, checkable=${!!node.checkable}, checked=${!!node.checked}, scrollable=${!!node.scrollable}, selected=${!!node.selected}`]
  ];
  return rows.filter(([, value]) => value !== undefined && value !== null && String(value) !== '').map(([label, value]) => `<div><b>${label}：</b>${escapeHtml(value)}</div>`).join('');
}

export function readFileBase64(file) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
    reader.onerror = () => reject(reader.error || new Error('读取截图失败'));
    reader.readAsDataURL(file);
  });
}

export function status(text) {
  const element = $('status');
  window.clearTimeout(statusHideTimer);

  if (!text) {
    element.textContent = '';
    element.classList.remove('show');
    return;
  }

  element.textContent = text;
  element.classList.add('show');
  statusHideTimer = window.setTimeout(() => {
    element.classList.remove('show');
  }, 3000);
}
export function escapeHtml(s) { return String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }
export function escapeAttr(s) { return escapeHtml(s).replace(/'/g, '&#39;'); }
export function openDrawer() { $('appShell').classList.add('drawerOpen'); }
export function closeDrawer() { $('appShell').classList.remove('drawerOpen'); }

export function exportFileName(name) {
  const baseName = String(name || 'flowbot-plan').replace(/\.[^.]+$/, '').replace(/[\\/:*?"<>|]/g, '_').trim() || 'flowbot-plan';
  return `${baseName}${planFileExtension}`;
}
