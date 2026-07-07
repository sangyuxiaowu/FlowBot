import {
  state,
  $,
  api,
  optionHtml,
  refreshStepKindOptions,
  defaultStep,
  defaultOcrBranchCase,
  editorPlan,
  mergePlanId,
  firstStepRef,
  getList,
  getSelectedStep,
  stepDepth,
  maxStepDepth,
  ensureChildArrays,
  num,
  clamp,
  maxEditableDepth,
  stepKinds,
  activeTool,
  readFileBase64,
  unique,
  nodeTitle,
  nodeProps,
  planFileExtension,
  exportFileName,
  status,
  openDrawer,
  closeDrawer
} from './remote-editor-shared.js';
import { configureRenderer, render, renderTree, renderInspector, renderOverlay } from './remote-editor-render.js';

configureRenderer({
  maxEditableDepth,
  onSelectStep(listPath, index) {
    state.selectedRef = { listPath, index };
    render();
  },
  syncRaw,
  addChildStep,
  moveStep,
  addStepTo,
  addHitTapToOcrBranch,
  updateOcrBranchRegion
});

async function load(autoOpenPlan = true) {
  state.bootstrap = await api('/api/bootstrap');
  fillSelects();
  const list = await api('/api/plans');
  state.plans = list.plans;
  state.currentPlanId = state.currentPlanId || list.currentPlanId || state.plans[0]?.id || '';
  $('flowList').innerHTML = state.plans.map(p => `<div class="flow ${state.currentPlanId && state.currentPlanId === p.id ? 'active' : ''}" data-id="${encodeURIComponent(p.id)}"><b>${escapeHtml(p.name)}</b><span class="mini">${p.stepCount} 个步骤${p.hasScreenshot ? ' · 有截图' : ''}</span></div>`).join('');
  document.querySelectorAll('.flow').forEach(n => n.onclick = () => openPlan(decodeURIComponent(n.dataset.id)));
  if (autoOpenPlan && !state.current && state.currentPlanId) {
    await openPlan(state.currentPlanId, false);
    return;
  }
  status(state.current ? `列表已刷新，共 ${state.plans.length} 个流程。` : `列表已刷新，共 ${state.plans.length} 个流程。请选择一个流程。`);
}

function fillSelects() {
  refreshStepKindOptions();
  $('recognitionMode').innerHTML = optionHtml(state.bootstrap.recognitionModes, 0);
  $('findTapRecognitionMode').innerHTML = optionHtml(state.bootstrap.recognitionModes, 0);
  $('matchMode').innerHTML = optionHtml(state.bootstrap.matchModes, 0);
  $('toneKind').innerHTML = optionHtml(state.bootstrap.toneKinds, 0);
  $('vibrationPattern').innerHTML = optionHtml(state.bootstrap.vibrationPatterns, 0);
}

async function openPlan(planId, refreshList = true) {
  const plan = await api('/api/plans/' + encodeURIComponent(planId));
  state.currentPlanId = plan.id || planId;
  state.current = editorPlan(plan);
  state.currentSource = plan.sourceText || '';
  state.editorMode = plan.mode || 'easy';
  state.selectedRef = firstStepRef(state.current.steps || []);
  state.shotVersion = Date.now();
  closeDrawer();
  if (refreshList) await load(false);
  render();
}

function moveStep(from, to) {
  if (!from || !to || from.listPath !== to.listPath || from.index === to.index) return;
  const list = getList(from.listPath);
  const [item] = list.splice(from.index, 1);
  list.splice(to.index, 0, item);
  state.selectedRef = { listPath: to.listPath, index: to.index };
  render();
  status('步骤顺序已调整，记得保存流程。');
}

function wireInputs() {
  $('planName').oninput = () => { state.current.name = $('planName').value.trim(); syncRaw(); };
  $('description').oninput = () => { state.current.description = $('description').value; syncRaw(); };
  $('stepName').oninput = () => updateStep(step => step.name = $('stepName').value);
  $('stepKind').onchange = () => updateStep(step => {
    step.kind = Number($('stepKind').value);
    ensureChildArrays(step);
    if (step.kind === stepKinds.findTap) {
      step.region = { left: 0, top: 0, width: 0, height: 0 };
      step.findTimeoutMilliseconds = step.findTimeoutMilliseconds || 3000;
    }
    if (step.kind === stepKinds.ocrSwitch) {
      step.recognitionMode = step.recognitionMode ?? 1;
      step.overlapThresholdPercent = step.overlapThresholdPercent ?? 70;
      step.storeLastOcrMatchPoint = true;
      step.useOcrDetection = step.useOcrDetection !== false;
      step.ocrBranches = step.ocrBranches || [];
      step.defaultSteps = step.defaultSteps || [];
    }
  });
  $('recognitionMode').onchange = () => updateStep(step => step.recognitionMode = Number($('recognitionMode').value));
  $('findTapRecognitionMode').onchange = () => updateStep(step => step.recognitionMode = Number($('findTapRecognitionMode').value));
  $('matchMode').onchange = () => updateStep(step => step.matchMode = Number($('matchMode').value));
  $('expectedText').oninput = () => updateStep(step => step.expectedText = $('expectedText').value);
  $('overlapThresholdPercent').oninput = () => updateStep(step => step.overlapThresholdPercent = num('overlapThresholdPercent'));
  $('useOcrDetection').onchange = () => updateStep(step => step.useOcrDetection = $('useOcrDetection').checked);
  $('useSystemTone').onchange = () => updateStep(step => step.useSystemTone = $('useSystemTone').value === 'true');
  $('toneKind').onchange = () => updateStep(step => step.toneKind = Number($('toneKind').value));
  $('vibrationPattern').onchange = () => updateStep(step => step.vibrationPattern = Number($('vibrationPattern').value));
  $('findClassName').oninput = () => updateStep(step => step.findClassName = $('findClassName').value);
  $('findText').oninput = () => updateStep(step => step.findText = $('findText').value);
  ['regionLeft','regionTop','regionWidth','regionHeight','maxAttempts','intervalMilliseconds','tapX','tapY','startX','startY','endX','endY','durationMilliseconds','findTimeoutMilliseconds'].forEach(id => $(id).oninput = readNumericFields);
}

function readNumericFields() {
  updateStep(step => {
    step.region = step.region || {};
    step.region.left = num('regionLeft');
    step.region.top = num('regionTop');
    step.region.width = num('regionWidth');
    step.region.height = num('regionHeight');
    step.maxAttempts = num('maxAttempts');
    step.intervalMilliseconds = num('intervalMilliseconds');
    step.x = num('tapX');
    step.y = num('tapY');
    step.startX = num('startX');
    step.startY = num('startY');
    step.endX = num('endX');
    step.endY = num('endY');
    step.durationMilliseconds = num('durationMilliseconds');
    step.findTimeoutMilliseconds = num('findTimeoutMilliseconds');
  }, false);
  renderOverlay();
  syncRaw();
}

function updateStep(mutator, shouldRender = true) {
  const step = getSelectedStep();
  if (!step) return;
  mutator(step);
  syncRaw();
  if (shouldRender) render();
}

function syncRaw() {
  if (state.editorMode !== 'easy') {
    return;
  }

  const revision = ++state.sourceRevision;
  const payload = JSON.stringify(mergePlanId(state.current));
  fetch('/api/plans/render-exchange', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: payload
  })
    .then(async res => {
      const text = await res.text();
      if (!res.ok) {
        let message = text;
        try {
          message = JSON.parse(text)?.message || message;
        } catch {
        }
        throw new Error(message || res.statusText);
      }
      if (revision !== state.sourceRevision) return;
      state.currentSource = text;
    })
    .catch(e => {
      if (revision !== state.sourceRevision) return;
      state.currentSource = '';
      status(e.message);
    });
}

function syncInspectorToCurrent() {
  if (!state.current) return;
  state.current.name = $('planName').value.trim();
  state.current.description = $('description').value;
  const step = getSelectedStep();
  if (!step) {
    syncRaw();
    return;
  }

  step.name = $('stepName').value;
  step.kind = Number($('stepKind').value);
  ensureChildArrays(step);
  step.region = step.region || {};
  step.region.left = num('regionLeft');
  step.region.top = num('regionTop');
  step.region.width = num('regionWidth');
  step.region.height = num('regionHeight');
  step.recognitionMode = step.kind === stepKinds.findTap ? Number($('findTapRecognitionMode').value) : step.kind === stepKinds.ocrSwitch ? 1 : Number($('recognitionMode').value);
  step.matchMode = Number($('matchMode').value);
  step.expectedText = $('expectedText').value;
  step.overlapThresholdPercent = num('overlapThresholdPercent');
  step.storeLastOcrMatchPoint = true;
  step.useOcrDetection = $('useOcrDetection').checked;
  step.maxAttempts = num('maxAttempts');
  step.intervalMilliseconds = num('intervalMilliseconds');
  step.x = num('tapX');
  step.y = num('tapY');
  step.startX = num('startX');
  step.startY = num('startY');
  step.endX = num('endX');
  step.endY = num('endY');
  step.durationMilliseconds = num('durationMilliseconds');
  step.useSystemTone = $('useSystemTone').value === 'true';
  step.toneKind = Number($('toneKind').value);
  step.vibrationPattern = Number($('vibrationPattern').value);
  step.findClassName = $('findClassName').value;
  step.findText = $('findText').value;
  step.findTimeoutMilliseconds = num('findTimeoutMilliseconds');
  syncRaw();
}

async function save() {
  if (!state.current) return;
  if (state.editorMode === 'advanced') return saveAdvancedSource();
  syncInspectorToCurrent();
  if (maxStepDepth(state.current.steps || []) > maxEditableDepth) return status(`编辑器最多支持 ${maxEditableDepth} 层嵌套，请先调整步骤结构再保存。`);
  state.current.mode = 'easy';
  state.current.sourceText = '';
  const saved = await api('/api/plans/' + encodeURIComponent(state.currentPlanId), { method: 'PUT', body: JSON.stringify(mergePlanId(state.current)) });
  state.currentPlanId = saved.id || state.currentPlanId;
  state.current = editorPlan(saved);
  state.currentSource = saved.sourceText || state.currentSource;
  state.editorMode = saved.mode || 'easy';
  state.selectedRef = state.selectedRef && getSelectedStep() ? state.selectedRef : firstStepRef(state.current.steps || []);
  await load(false);
  render();
  status('已保存到手机：' + saved.name);
}

async function upload(file) {
  if (!file || !state.current) return;
  const base64 = await readFileBase64(file);
  await api('/api/plans/' + encodeURIComponent(state.currentPlanId) + '/screenshot', { method: 'POST', body: JSON.stringify({ fileName: file.name, contentBase64: base64 }) });
  state.current = editorPlan(await api('/api/plans/' + encodeURIComponent(state.currentPlanId)));
  state.shotVersion = Date.now();
  await load(false);
  render();
  status('截图已上传到手机，可开始点选或框选。');
}

async function captureScreenshot() {
  if (!state.current) return;
  status('正在让手机捕获当前屏幕...');
  await api('/api/plans/' + encodeURIComponent(state.currentPlanId) + '/capture-screenshot', { method: 'POST', body: '{}' });
  state.current = editorPlan(await api('/api/plans/' + encodeURIComponent(state.currentPlanId)));
  state.shotVersion = Date.now();
  await load(false);
  render();
  status('已捕获手机当前整屏作为流程截图。');
}

async function loadAccessibilityTree() {
  $('loadNodeTree').disabled = true;
  status('正在读取手机当前页面无障碍节点树...');
  try {
    const data = await api('/api/accessibility-tree');
    state.accessibilityNodes = flattenAccessibilityNodes(data.root);
    fillNodeOptions();
    $('accessibilityPanel').classList.remove('hide');
    $('accessibilityTree').innerHTML = renderAccessibilityNode(data.root, true);
    status('已读取当前页面无障碍节点树。');
  } finally {
    $('loadNodeTree').disabled = false;
  }
}

function renderAccessibilityNode(node, open = false) {
  if (!node) return '<div class="hint">没有节点。</div>';
  const title = nodeTitle(node);
  const children = (node.children || []).map(child => renderAccessibilityNode(child)).join('');
  return `<details ${open ? 'open' : ''}><summary>${title}</summary><div class="nodeProps">${nodeProps(node)}</div>${children}</details>`;
}

function flattenAccessibilityNodes(node) {
  if (!node) return [];
  return [node, ...(node.children || []).flatMap(flattenAccessibilityNodes)];
}

function fillNodeOptions() {
  const classes = unique(state.accessibilityNodes.map(node => node.className).filter(Boolean));
  const texts = unique(state.accessibilityNodes.flatMap(node => [node.text, node.contentDescription]).filter(Boolean));
  $('nodeClassOptions').innerHTML = classes.map(value => `<option value="${escapeAttr(value)}"></option>`).join('');
  $('nodeTextOptions').innerHTML = texts.map(value => `<option value="${escapeAttr(value)}"></option>`).join('');
}

async function testSelectedStep() {
  const step = getSelectedStep();
  if (!step) return;
  syncInspectorToCurrent();
  $('testStep').disabled = true;
  status('正在手机端测试当前步骤...');
  try {
    const result = await api('/api/plans/' + encodeURIComponent(state.currentPlanId) + '/test-step', { method: 'POST', body: JSON.stringify(step) });
    status(result.messages.join('\n'));
  } finally {
    $('testStep').disabled = false;
  }
}

function addStepTo(listPath) {
  if (stepDepth(listPath) > maxEditableDepth) return status(`编辑器最多支持 ${maxEditableDepth} 层嵌套。`);
  const list = getList(listPath);
  list.push(defaultStep(`步骤 ${list.length + 1}`));
  state.selectedRef = { listPath, index: list.length - 1 };
  render();
}

function addChildStep(ownerRef, branchName) {
  if (!ownerRef || !branchName) return;
  if (stepDepth(ownerRef.listPath) >= maxEditableDepth) return status(`编辑器最多支持 ${maxEditableDepth} 层嵌套。`);
  state.selectedRef = ownerRef;
  addBranchStep(branchName);
}

function addBranchStep(branchName) {
  const step = getSelectedStep();
  if (!step) return status('请先选择一个可添加子流程的步骤。');
  if (stepDepth(state.selectedRef.listPath) >= maxEditableDepth) return status(`编辑器最多支持 ${maxEditableDepth} 层嵌套。`);
  ensureChildArrays(step);
  if ((branchName === 'whenMatched' || branchName === 'whenNotMatched') && step.kind !== stepKinds.text) return status('只有文字条件判断支持命中/未命中分支。');
  if (branchName === 'loopSteps' && step.kind !== stepKinds.repeat) return status('只有重复直到文字出现支持循环体。');
  if (branchName === 'defaultSteps' && step.kind !== stepKinds.ocrSwitch) return status('只有 OCR 多分支判断支持默认分支。');
  addStepTo(`${state.selectedRef.listPath}.${state.selectedRef.index}.${branchName}`);
}

function addHitTapToOcrBranch(branchIndex) {
  const step = getSelectedStep();
  if (!step || step.kind !== stepKinds.ocrSwitch) return status('请先选择一个 OCR 多分支判断步骤。');
  ensureChildArrays(step);
  step.ocrBranches = step.ocrBranches || [];
  const branch = step.ocrBranches[branchIndex];
  if (!branch) return status('目标 OCR 分支不存在。');
  branch.steps = branch.steps || [];
  branch.steps.push({ ...defaultStep('点击命中'), kind: stepKinds.tap, useLastOcrMatchPoint: true });
  state.selectedRef = { listPath: `${state.selectedRef.listPath}.${state.selectedRef.index}.ocrBranches.${branchIndex}.steps`, index: branch.steps.length - 1 };
  render();
  status('已新增点击命中步骤，执行时会点击命中文字框中心点。');
}

function updateOcrBranchRegion(step, branchIndex, field, value) {
  const branch = step.ocrBranches[branchIndex];
  branch.region = branch.region || {};
  branch.region[field] = Number(value || 0);
  syncRaw();
  renderOverlay();
  renderTree();
}

function deleteSelectedStep() {
  if (!state.selectedRef) return;
  const list = getList(state.selectedRef.listPath);
  list.splice(state.selectedRef.index, 1);
  state.selectedRef = firstStepRef(state.current.steps || []);
  render();
  status('步骤已删除，记得保存流程。');
}

function duplicateSelectedStep() {
  const step = getSelectedStep();
  if (!step) return;
  const list = getList(state.selectedRef.listPath);
  const copy = JSON.parse(JSON.stringify(step));
  copy.name = `${copy.name || '步骤'} 副本`;
  list.splice(state.selectedRef.index + 1, 0, copy);
  state.selectedRef = { listPath: state.selectedRef.listPath, index: state.selectedRef.index + 1 };
  render();
  status('步骤已复制，记得保存流程。');
}

async function saveAdvancedSource() {
  const raw = $('rawSource').value;
  if (!raw.trim()) return status('请先填写 DSL 内容。');
  const parsed = await parseDslSource(raw);
  const data = parsed.plan;
  data.id = state.currentPlanId;
  data.mode = 'advanced';
  data.sourceText = parsed.formattedSource;
  data.screenshotImagePath = state.current?.screenshotImagePath || '';
  const saved = await api('/api/plans/' + encodeURIComponent(state.currentPlanId), { method: 'PUT', body: JSON.stringify(data) });
  state.current = editorPlan(saved);
  state.currentSource = saved.sourceText || parsed.formattedSource;
  state.editorMode = 'advanced';
  state.selectedRef = firstStepRef(state.current.steps || []);
  $('rawSource').value = state.currentSource;
  render();
  status('高级 DSL 已保存并完成编译。');
}

async function formatAdvancedSource() {
  const raw = $('rawSource').value;
  if (!raw.trim()) return status('请先填写 DSL 内容。');
  const parsed = await parseDslSource(raw);
  $('rawSource').value = parsed.formattedSource;
  state.currentSource = parsed.formattedSource;
  status('DSL 已格式化。');
}

async function toggleEditorMode() {
  if (!state.current) return;
  if (state.editorMode !== 'advanced') {
    syncInspectorToCurrent();
    await save();
    state.editorMode = 'advanced';
    state.current.mode = 'advanced';
    render();
    status('已切换到高级模式，可直接编辑 DSL。');
    return;
  }

  const raw = $('rawSource').value;
  if (!raw.trim()) return status('请先填写 DSL 内容。');
  const parsed = await parseDslSource(raw);
  if (!parsed.easySubset?.isSupported) {
    throw new Error(buildEasySubsetMessage(parsed.easySubset));
  }

  const data = parsed.plan;
  data.id = state.currentPlanId;
  data.mode = 'easy';
  data.sourceText = '';
  data.screenshotImagePath = state.current?.screenshotImagePath || '';
  const saved = await api('/api/plans/' + encodeURIComponent(state.currentPlanId), { method: 'PUT', body: JSON.stringify(data) });
  state.current = editorPlan(saved);
  state.currentSource = saved.sourceText || '';
  state.editorMode = 'easy';
  state.selectedRef = firstStepRef(state.current.steps || []);
  render();
  status('已切回普通模式。');
}

async function parseDslSource(raw) {
  const res = await fetch('/api/plans/parse-exchange', {
    method: 'POST',
    headers: { 'Content-Type': 'text/plain; charset=utf-8' },
    body: raw
  });
  const text = await res.text();
  const data = text ? JSON.parse(text) : null;
  if (!res.ok) throw new Error(formatDslError(data, text, res.statusText));
  return data;
}

function formatDslError(data, text, fallback) {
  const hasLocation = data?.line && data?.column && String(data?.message || '').includes(`第${data.line}行`);
  const location = !hasLocation && data?.line && data?.column ? `（第${data.line}行，第${data.column}列）` : '';
  return (data?.message || text || fallback) + location;
}

function buildEasySubsetMessage(easySubset) {
  const reasons = easySubset?.reasons || [];
  if (!reasons.length) {
    return '当前 DSL 不属于 Easy 可回编子集。';
  }

  return '当前 DSL 不属于 Easy 可回编子集：\n- ' + reasons.join('\n- ');
}

async function downloadJson() {
  if (!state.current || !state.currentPlanId) return status('请先选择一个流程。');
  syncInspectorToCurrent();
  const saved = await api('/api/plans/' + encodeURIComponent(state.currentPlanId), { method: 'PUT', body: JSON.stringify(mergePlanId(state.current)) });
  state.currentPlanId = saved.id || state.currentPlanId;
  state.current = editorPlan(saved);
  const res = await fetch('/api/plans/' + encodeURIComponent(state.currentPlanId) + '/exchange', { cache: 'no-store' });
  const text = await res.text();
  if (!res.ok) {
    let message = text;
    try {
      message = JSON.parse(text)?.message || message;
    } catch {
    }
    throw new Error(message || res.statusText);
  }

  const blob = new Blob([text], { type: 'application/vnd.flowbot.plan;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = exportFileName($('planName').value || state.current.name || 'flowbot-plan');
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
  status('已下载流程文件：' + link.download);
}

function wireRawJsonDrop() {
  const editor = $('rawSource');
  editor.ondragover = e => {
    e.preventDefault();
    editor.classList.add('dragOver');
  };
  editor.ondragleave = () => editor.classList.remove('dragOver');
  editor.ondrop = async e => {
    e.preventDefault();
    editor.classList.remove('dragOver');
    const file = e.dataTransfer.files?.[0];
    if (!file) return;
    if (!file.name.toLowerCase().endsWith(planFileExtension)) return status(`请拖入 ${planFileExtension} 流程文件。`);
    editor.value = await file.text();
    status(`已载入 ${file.name}，确认内容后点击“保存 DSL”或切回普通模式。`);
  };
}

function pointFromEvent(e) {
  const rect = $('shot').getBoundingClientRect();
  const x = Math.round((e.clientX - rect.left) * $('shot').naturalWidth / rect.width);
  const y = Math.round((e.clientY - rect.top) * $('shot').naturalHeight / rect.height);
  return { x: clamp(x, 0, $('shot').naturalWidth), y: clamp(y, 0, $('shot').naturalHeight) };
}

function wireCanvas() {
  $('shot').onload = renderOverlay;
  $('overlay').onpointerdown = e => {
    const step = getSelectedStep();
    if (!step) return status('请先选择一个步骤。');
    const mode = activeTool(step);
    const start = pointFromEvent(e);
    state.dragState = { mode, start, last: start };
    $('overlay').setPointerCapture(e.pointerId);
    if (mode === 'tap') applyCanvasEdit(start, start, true);
  };
  $('overlay').onpointermove = e => {
    if (!state.dragState) return;
    state.dragState.last = pointFromEvent(e);
    applyCanvasEdit(state.dragState.start, state.dragState.last, false);
  };
  $('overlay').onpointerup = e => {
    if (!state.dragState) return;
    state.dragState.last = pointFromEvent(e);
    applyCanvasEdit(state.dragState.start, state.dragState.last, true);
    state.dragState = null;
  };
}

function applyCanvasEdit(start, end, final) {
  const step = getSelectedStep();
  if (!step) return;
  const mode = state.dragState?.mode || activeTool(step);
  if (mode === 'tap') {
    step.x = end.x;
    step.y = end.y;
  } else if (mode === 'swipe') {
    step.startX = start.x;
    step.startY = start.y;
    step.endX = end.x;
    step.endY = end.y;
  } else {
    const region = { left: Math.min(start.x, end.x), top: Math.min(start.y, end.y), width: Math.abs(end.x - start.x), height: Math.abs(end.y - start.y) };
    if (step.kind === stepKinds.ocrSwitch && state.ocrCanvasTarget !== 'main') {
      const branchIndex = Number(String(state.ocrCanvasTarget).split(':')[1]);
      step.ocrBranches = step.ocrBranches || [];
      if (step.ocrBranches[branchIndex]) {
        step.ocrBranches[branchIndex].region = region;
      }
    } else {
      step.region = region;
    }
  }
  syncRaw();
  renderInspector();
  renderOverlay();
  if (final) status('已从截图写入当前步骤坐标，记得保存流程。');
}

function escapeHtml(s) { return String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }
function escapeAttr(s) { return escapeHtml(s).replace(/'/g, '&#39;'); }

$('drawerToggle').onclick = openDrawer;
$('drawerScrim').onclick = closeDrawer;
$('refreshBtn').onclick = () => load().catch(e => status(e.message));
$('viewLogsBtn').onclick = () => location.href = '/logs.html';
$('newBtn').onclick = async () => {
  const name = prompt('流程名称');
  if (!name) return;
  const plan = await api('/api/plans', { method: 'POST', body: JSON.stringify({ name }) });
  await load();
  await openPlan(plan.id);
};
$('savePlan').onclick = () => save().catch(e => status(e.message));
$('loadNodeTree').onclick = () => loadAccessibilityTree().catch(e => status(e.message));
$('captureShot').onclick = () => captureScreenshot().catch(e => status(e.message));
$('uploadShot').onclick = () => $('screenshot').click();
$('screenshot').onchange = e => upload(e.target.files[0]).catch(error => status(error.message));
$('addRootStep').onclick = () => addStepTo('steps');
$('deleteStep').onclick = deleteSelectedStep;
$('duplicateStep').onclick = duplicateSelectedStep;
$('testStep').onclick = () => testSelectedStep().catch(e => status(e.message));
$('downloadJson').onclick = () => downloadJson().catch(e => status(e.message));
$('saveSource').onclick = () => saveAdvancedSource().catch(e => status(e.message));
$('formatSource').onclick = () => formatAdvancedSource().catch(e => status(e.message));
$('modeBtn').onclick = () => toggleEditorMode().catch(e => status(e.message));
$('addOcrBranchCase').onclick = () => {
  const step = getSelectedStep();
  if (!step || step.kind !== stepKinds.ocrSwitch) return status('请先选择一个 OCR 多分支判断步骤。');
  step.ocrBranches = step.ocrBranches || [];
  step.ocrBranches.push(defaultOcrBranchCase(`分支 ${step.ocrBranches.length + 1}`));
  syncRaw();
  render();
};
$('addOcrDefaultStep').onclick = () => {
  const step = getSelectedStep();
  if (!step || step.kind !== stepKinds.ocrSwitch) return status('请先选择一个 OCR 多分支判断步骤。');
  addBranchStep('defaultSteps');
};

wireInputs();
wireCanvas();
wireRawJsonDrop();
load().catch(e => status(e.message));
