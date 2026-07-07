import {
  state,
  $,
  stepKinds,
  escapeHtml,
  escapeAttr,
  optionHtml,
  stepDepth,
  activeTool,
  toolText,
  stepKindName,
  recognitionName,
  describePath,
  getSelectedStep,
  parseRef,
  refreshStepKindOptions,
  countSteps
} from './remote-editor-shared.js';

let handlers = null;

export function configureRenderer(nextHandlers) {
  handlers = nextHandlers;
}

export function render() {
  if (!state.current) return;
  $('empty').classList.add('hide');
  $('editor').classList.remove('hide');
  $('planTitle').textContent = state.current.name;
  $('planMeta').textContent = `${countSteps(state.current.steps || [])} 个步骤，${state.current.screenshotImagePath ? '已设置截图' : '未设置截图'}`;
  $('planName').value = state.current.name;
  $('description').value = state.current.description || '';
  applyModeUi();
  if (state.editorMode === 'easy') {
    handlers?.syncRaw?.();
  } else {
    $('rawSource').value = state.currentSource || '';
  }
  renderShot();
  renderTree();
  renderInspector();
  renderOverlay();
}

function applyModeUi() {
  const advanced = state.editorMode === 'advanced';
  toggleHidden('appShell', 'advancedMode', advanced);
  toggleHidden('easyWorkbench', 'hide', advanced);
  toggleHidden('advancedPanel', 'hide', !advanced);
  toggleHidden('inspector', 'hide', advanced);
  const modeBtn = $('modeBtn');
  if (modeBtn) {
    modeBtn.textContent = advanced ? '切回普通模式' : '切换高级模式';
  }
  const modeTitle = $('editorModeTitle');
  if (modeTitle) {
    modeTitle.textContent = advanced ? '高级模式' : '普通模式';
  }
}

function toggleHidden(id, className, enabled) {
  const element = $(id);
  if (element) {
    element.classList.toggle(className, enabled);
  }
}

export function renderShot() {
  const hasShot = !!state.current.screenshotImagePath;
  $('emptyCanvas').classList.toggle('hide', hasShot);
  $('screenWrap').classList.toggle('hide', !hasShot);
  if (!hasShot) {
    state.renderedShotKey = '';
    $('shot').removeAttribute('src');
    return;
  }

  const shotKey = `${state.currentPlanId}|${state.current.screenshotImagePath}|${state.shotVersion}`;
  if (state.renderedShotKey !== shotKey) {
    state.renderedShotKey = shotKey;
    $('shot').src = '/api/plans/' + encodeURIComponent(state.currentPlanId) + '/screenshot?v=' + state.shotVersion;
  }
}

export function renderTree() {
  $('stepTree').innerHTML = renderStepList(state.current.steps || [], 'steps', '主流程');
  document.querySelectorAll('.stepNode').forEach(node => wireStepNode(node));
}

function renderStepList(steps, listPath, title) {
  const body = (steps || []).map((step, index) => {
    const ref = `${listPath}|${index}`;
    const active = state.selectedRef && state.selectedRef.listPath === listPath && state.selectedRef.index === index;
    let children = '';
    if (step.kind === stepKinds.text) {
      children += renderStepList(step.whenMatched || [], `${listPath}.${index}.whenMatched`, '命中时');
      children += renderStepList(step.whenNotMatched || [], `${listPath}.${index}.whenNotMatched`, '未命中时');
    }
    if (step.kind === stepKinds.repeat) children += renderStepList(step.loopSteps || [], `${listPath}.${index}.loopSteps`, '循环体');
    if (step.kind === stepKinds.ocrSwitch) {
      (step.ocrBranches || []).forEach((branch, branchIndex) => {
        children += renderStepList(branch.steps || [], `${listPath}.${index}.ocrBranches.${branchIndex}.steps`, `分支 · ${escapeHtml(branch.name || `Case ${branchIndex + 1}`)}`);
      });
      children += renderStepList(step.defaultSteps || [], `${listPath}.${index}.defaultSteps`, '默认分支');
    }
    return `<div class="stepNode ${active ? 'active' : ''}" draggable="true" data-ref="${ref}"><div class="stepNodeTitle"><span>${index + 1}. ${escapeHtml(step.name || '未命名步骤')}</span><span class="mini">${stepKindName(step)}</span></div><div class="stepNodeMeta">${stepDetail(step)}</div>${renderStepActions(step, listPath, index)}</div>${children}`;
  }).join('');
  return `<div class="groupTitle">${title}</div><div class="treeGroup" data-list="${listPath}">${body || '<div class="hint">暂无步骤</div>'}</div>`;
}

function renderStepActions(step, listPath, index) {
  if (stepDepth(listPath) >= handlers.maxEditableDepth) return '';
  const ref = `${listPath}|${index}`;
  if (step.kind === stepKinds.text) {
    return `<div class="stepNodeActions"><button class="secondary" data-ref="${ref}" data-branch="whenMatched">+ 命中</button><button class="secondary" data-ref="${ref}" data-branch="whenNotMatched">+ 未命中</button></div>`;
  }

  if (step.kind === stepKinds.repeat) {
    return `<div class="stepNodeActions"><button class="secondary" data-ref="${ref}" data-branch="loopSteps">+ 循环体</button></div>`;
  }

  if (step.kind === stepKinds.ocrSwitch) {
    return `<div class="stepNodeActions"><button class="secondary" data-ref="${ref}" data-branch="defaultSteps">+ 默认分支</button></div>`;
  }

  return '';
}

function wireStepNode(node) {
  node.onclick = () => {
    const [listPath, index] = node.dataset.ref.split('|');
    handlers.onSelectStep(listPath, Number(index));
  };
  node.querySelectorAll('.stepNodeActions button').forEach(button => button.onclick = e => {
    e.stopPropagation();
    handlers.addChildStep(parseRef(button.dataset.ref), button.dataset.branch);
  });
  node.ondragstart = e => e.dataTransfer.setData('text/plain', node.dataset.ref);
  node.ondragover = e => { e.preventDefault(); node.classList.add('dragOver'); };
  node.ondragleave = () => node.classList.remove('dragOver');
  node.ondrop = e => {
    e.preventDefault();
    node.classList.remove('dragOver');
    handlers.moveStep(parseRef(e.dataTransfer.getData('text/plain')), parseRef(node.dataset.ref));
  };
}

export function renderInspector() {
  const step = getSelectedStep();
  $('stepInspector').classList.toggle('hide', !step);
  $('noStep').classList.toggle('hide', !!step);
  if (!step) {
    renderOcrCanvasTargets(null);
    $('toolHint').textContent = '选择步骤后，画布会自动切换到合适的编辑方式。';
    return;
  }

  refreshStepKindOptions(step);
  $('stepPathLabel').value = describePath(state.selectedRef.listPath, state.selectedRef.index);
  $('stepName').value = step.name || '';
  $('stepKind').value = step.kind;
  $('regionLeft').value = step.region?.left ?? 0;
  $('regionTop').value = step.region?.top ?? 0;
  $('regionWidth').value = step.region?.width ?? 0;
  $('regionHeight').value = step.region?.height ?? 0;
  $('recognitionMode').value = step.recognitionMode ?? 0;
  $('findTapRecognitionMode').value = step.recognitionMode ?? 0;
  $('matchMode').value = step.matchMode ?? 0;
  $('expectedText').value = step.expectedText || '';
  $('maxAttempts').value = step.maxAttempts ?? 5;
  $('intervalMilliseconds').value = step.intervalMilliseconds ?? 800;
  $('tapX').value = step.x ?? 0;
  $('tapY').value = step.y ?? 0;
  $('startX').value = step.startX ?? 0;
  $('startY').value = step.startY ?? 0;
  $('endX').value = step.endX ?? 0;
  $('endY').value = step.endY ?? 0;
  $('durationMilliseconds').value = step.durationMilliseconds ?? 300;
  $('toneKind').value = step.toneKind ?? 0;
  $('useSystemTone').value = String(step.useSystemTone ?? true);
  $('vibrationPattern').value = step.vibrationPattern ?? 0;
  $('findClassName').value = step.findClassName || '';
  $('findText').value = step.findText || '';
  $('findTimeoutMilliseconds').value = step.findTimeoutMilliseconds ?? 3000;
  $('overlapThresholdPercent').value = step.overlapThresholdPercent ?? 70;
  $('useOcrDetection').checked = step.useOcrDetection !== false;

  const isText = step.kind === stepKinds.text || step.kind === stepKinds.repeat;
  const isOcrSwitch = step.kind === stepKinds.ocrSwitch;
  toggleHidden('regionFields', 'hide', !(isText || step.kind === stepKinds.findTap || isOcrSwitch));
  toggleHidden('textFields', 'hide', !isText);
  toggleHidden('ocrSwitchFields', 'hide', !isOcrSwitch);
  toggleHidden('loopFields', 'hide', step.kind !== stepKinds.repeat);
  toggleHidden('findTapFields', 'hide', step.kind !== stepKinds.findTap);
  toggleHidden('tapFields', 'hide', step.kind !== stepKinds.tap);
  toggleHidden('swipeFields', 'hide', step.kind !== stepKinds.swipe);
  toggleHidden('toneFields', 'hide', step.kind !== stepKinds.tone);
  toggleHidden('vibrationFields', 'hide', step.kind !== stepKinds.vibrate);
  if (isOcrSwitch) {
    const branchCount = (step.ocrBranches || []).length;
    const validBranchTarget = /^branch:(\d+)$/.exec(String(state.ocrCanvasTarget));
    if (state.ocrCanvasTarget !== 'main' && (!validBranchTarget || Number(validBranchTarget[1]) >= branchCount)) {
      state.ocrCanvasTarget = 'main';
    }
  } else {
    state.ocrCanvasTarget = 'main';
  }
  $('toolHint').textContent = toolText(activeTool(step));
  renderOcrCanvasTargets(step);
  renderOcrSwitchEditor(step);
  $('addRootStep').classList.remove('hide');
}

function renderOcrCanvasTargets(step) {
  const host = $('ocrCanvasTargets');
  if (!step || step.kind !== stepKinds.ocrSwitch) {
    host.classList.add('hide');
    host.innerHTML = '';
    return;
  }

  const buttons = [
    `<button class="secondary ${state.ocrCanvasTarget === 'main' ? 'active' : ''}" data-ocr-canvas-target="main">候选区</button>`
  ];
  (step.ocrBranches || []).forEach((branch, branchIndex) => {
    const value = `branch:${branchIndex}`;
    const label = branch.name ? `分支 ${escapeHtml(branch.name)}` : `分支 ${branchIndex + 1}`;
    buttons.push(`<button class="secondary ${state.ocrCanvasTarget === value ? 'active' : ''}" data-ocr-canvas-target="${value}">${label}</button>`);
  });
  host.innerHTML = buttons.join('');
  host.classList.remove('hide');
  host.querySelectorAll('[data-ocr-canvas-target]').forEach(button => button.onclick = () => {
    state.ocrCanvasTarget = button.dataset.ocrCanvasTarget || 'main';
    $('toolHint').textContent = toolText(activeTool(getSelectedStep()));
    renderOcrCanvasTargets(getSelectedStep());
    renderOverlay();
  });
}

function renderOcrSwitchEditor(step) {
  if (!step || step.kind !== stepKinds.ocrSwitch) {
    $('ocrBranchCases').innerHTML = '';
    $('ocrDefaultSteps').innerHTML = '';
    return;
  }

  step.ocrBranches = step.ocrBranches || [];
  step.defaultSteps = step.defaultSteps || [];
  $('ocrBranchCases').innerHTML = step.ocrBranches.length
    ? step.ocrBranches.map((branch, branchIndex) => `
      <div class="panel" style="margin-bottom:10px;padding:10px">
        <div class="grid2">
          <div class="field"><label>分支名</label><input data-ocr-branch-name="${branchIndex}" value="${escapeAttr(branch.name || '')}"></div>
          <div class="field"><label>匹配方式</label><select data-ocr-branch-match="${branchIndex}">${optionHtml(state.bootstrap.matchModes, branch.matchMode ?? 0)}</select></div>
        </div>
        <div class="field"><label>期望文本</label><input data-ocr-branch-text="${branchIndex}" value="${escapeAttr(branch.expectedText || '')}"></div>
        <div class="grid4">
          <div class="field"><label>Left</label><input data-ocr-branch-left="${branchIndex}" type="number" value="${branch.region?.left ?? 0}"></div>
          <div class="field"><label>Top</label><input data-ocr-branch-top="${branchIndex}" type="number" value="${branch.region?.top ?? 0}"></div>
          <div class="field"><label>Width</label><input data-ocr-branch-width="${branchIndex}" type="number" value="${branch.region?.width ?? 0}"></div>
          <div class="field"><label>Height</label><input data-ocr-branch-height="${branchIndex}" type="number" value="${branch.region?.height ?? 0}"></div>
        </div>
        <div class="actions"><button class="secondary" data-ocr-branch-steps="${branchIndex}">+ 分支步骤</button><button class="secondary" data-ocr-branch-hit-tap="${branchIndex}">+ 点击命中</button><button class="danger small" data-ocr-branch-delete="${branchIndex}">删除分支</button></div>
        <div class="hint">当前分支包含 ${(branch.steps || []).length} 个步骤。</div>
      </div>`).join('')
    : '<div class="hint">暂无分支。</div>';
  $('ocrDefaultSteps').innerHTML = step.defaultSteps.length
    ? `<div class="hint">当前默认分支包含 ${step.defaultSteps.length} 个步骤，可在步骤树中继续编辑。</div>`
    : '<div class="hint">暂无默认分支步骤。</div>';
  wireOcrSwitchEditor(step);
}

function wireOcrSwitchEditor(step) {
  document.querySelectorAll('[data-ocr-branch-name]').forEach(input => input.oninput = () => {
    step.ocrBranches[Number(input.dataset.ocrBranchName)].name = input.value;
    handlers.syncRaw();
    renderTree();
    renderOcrCanvasTargets(getSelectedStep());
  });
  document.querySelectorAll('[data-ocr-branch-text]').forEach(input => input.oninput = () => {
    step.ocrBranches[Number(input.dataset.ocrBranchText)].expectedText = input.value;
    handlers.syncRaw();
    renderTree();
  });
  document.querySelectorAll('[data-ocr-branch-match]').forEach(select => select.onchange = () => {
    step.ocrBranches[Number(select.dataset.ocrBranchMatch)].matchMode = Number(select.value);
    handlers.syncRaw();
    renderTree();
  });
  document.querySelectorAll('[data-ocr-branch-left]').forEach(input => input.oninput = () => handlers.updateOcrBranchRegion(step, Number(input.dataset.ocrBranchLeft), 'left', input.value));
  document.querySelectorAll('[data-ocr-branch-top]').forEach(input => input.oninput = () => handlers.updateOcrBranchRegion(step, Number(input.dataset.ocrBranchTop), 'top', input.value));
  document.querySelectorAll('[data-ocr-branch-width]').forEach(input => input.oninput = () => handlers.updateOcrBranchRegion(step, Number(input.dataset.ocrBranchWidth), 'width', input.value));
  document.querySelectorAll('[data-ocr-branch-height]').forEach(input => input.oninput = () => handlers.updateOcrBranchRegion(step, Number(input.dataset.ocrBranchHeight), 'height', input.value));
  document.querySelectorAll('[data-ocr-branch-delete]').forEach(button => button.onclick = () => {
    step.ocrBranches.splice(Number(button.dataset.ocrBranchDelete), 1);
    handlers.syncRaw();
    render();
  });
  document.querySelectorAll('[data-ocr-branch-steps]').forEach(button => button.onclick = () => {
    handlers.addStepTo(`${state.selectedRef.listPath}.${state.selectedRef.index}.ocrBranches.${Number(button.dataset.ocrBranchSteps)}.steps`);
  });
  document.querySelectorAll('[data-ocr-branch-hit-tap]').forEach(button => button.onclick = () => {
    handlers.addHitTapToOcrBranch(Number(button.dataset.ocrBranchHitTap));
  });
}

export function renderOverlay() {
  const overlay = $('overlay');
  overlay.innerHTML = '';
  const step = getSelectedStep();
  if (!step || $('screenWrap').classList.contains('hide')) return;
  const scale = imageScale();
  if (!scale) return;

  if ((step.kind === stepKinds.text || step.kind === stepKinds.repeat) && step.region) addRect(step.region, scale);
  if (step.kind === stepKinds.ocrSwitch) {
    if (step.region) addRect(step.region, scale, state.ocrCanvasTarget === 'main' ? 'rect activeTarget' : 'rect');
    (step.ocrBranches || []).forEach((branch, branchIndex) => {
      if (branch.region) addRect(branch.region, scale, state.ocrCanvasTarget === `branch:${branchIndex}` ? 'rect activeTarget' : 'rect');
    });
  }
  if (step.kind === stepKinds.tap) addMarker(step.x || 0, step.y || 0, scale, '点击');
  if (step.kind === stepKinds.swipe) addLine(step.startX || 0, step.startY || 0, step.endX || 0, step.endY || 0, scale);
}

function imageScale() {
  const img = $('shot');
  if (!img.naturalWidth || !img.clientWidth) return null;
  return { x: img.clientWidth / img.naturalWidth, y: img.clientHeight / img.naturalHeight };
}

function addRect(region, scale, className = 'rect') {
  const el = document.createElement('div');
  el.className = className;
  el.style.left = `${region.left * scale.x}px`;
  el.style.top = `${region.top * scale.y}px`;
  el.style.width = `${Math.max(1, region.width * scale.x)}px`;
  el.style.height = `${Math.max(1, region.height * scale.y)}px`;
  $('overlay').appendChild(el);
}

function addMarker(x, y, scale, label) {
  const marker = document.createElement('div');
  marker.className = 'marker';
  marker.style.left = `${x * scale.x}px`;
  marker.style.top = `${y * scale.y}px`;
  const text = document.createElement('div');
  text.className = 'pointLabel';
  text.style.left = `${x * scale.x}px`;
  text.style.top = `${y * scale.y}px`;
  text.textContent = `${label} (${x}, ${y})`;
  $('overlay').append(marker, text);
}

function addLine(x1, y1, x2, y2, scale) {
  addMarker(x1, y1, scale, '起点');
  addMarker(x2, y2, scale, '终点');
  const sx = x1 * scale.x;
  const sy = y1 * scale.y;
  const ex = x2 * scale.x;
  const ey = y2 * scale.y;
  const dx = ex - sx;
  const dy = ey - sy;
  const el = document.createElement('div');
  el.className = 'line';
  el.style.left = `${sx}px`;
  el.style.top = `${sy}px`;
  el.style.width = `${Math.hypot(dx, dy)}px`;
  el.style.transform = `rotate(${Math.atan2(dy, dx)}rad)`;
  $('overlay').appendChild(el);
}

function stepDetail(step) {
  if (step.kind === stepKinds.tap) return step.useLastOcrMatchPoint ? '点击命中 · 使用上一次 OCR 命中中心点' : `点击 (${step.x || 0}, ${step.y || 0})`;
  if (step.kind === stepKinds.swipe) return `滑动 (${step.startX || 0},${step.startY || 0}) -> (${step.endX || 0},${step.endY || 0})`;
  if (step.kind === stepKinds.text || step.kind === stepKinds.repeat) return `区域 (${step.region?.left || 0},${step.region?.top || 0},${step.region?.width || 0},${step.region?.height || 0}) · ${step.expectedText || '未设置文本'}`;
  if (step.kind === stepKinds.findTap) return `查找 ${recognitionName(step.recognitionMode)} · ${step.findClassName || '任意类'} · ${step.findText || '任意文本/描述'} · ${step.findTimeoutMilliseconds || 3000} ms`;
  if (step.kind === stepKinds.ocrSwitch) return `OCR 多分支 ${recognitionName(step.recognitionMode)} · 分支 ${(step.ocrBranches || []).length} 个 · 默认 ${(step.defaultSteps || []).length} 步 · 阈值 ${step.overlapThresholdPercent || 70}% · DET ${step.useOcrDetection === false ? '关' : '开'}`;
  return `${step.durationMilliseconds || 300} ms`;
}
