import React from 'react';
import { Plus, ChevronDown, ChevronRight } from 'lucide-react';
import { Step, StepKind, BootstrapInfo } from '../types';

interface StepTreeProps {
  key?: string;
  steps: Step[];
  listPath: string;
  titleLabel: string;
  selectedRef: { listPath: string; index: number } | null;
  setSelectedRef: (ref: { listPath: string; index: number } | null) => void;
  handleDragStart: (e: React.DragEvent, refStr: string) => void;
  handleDrop: (e: React.DragEvent, refStr: string) => void;
  handleDragOver: (e: React.DragEvent) => void;
  handleAddChildStep: (listPath: string, idx: number, branchName: string) => void;
  bootstrap: BootstrapInfo | null;
}

// Calculate nested levels depth parts
function partsDepth(path: string): number {
  return path.split('.').filter(p => ['whenMatched', 'whenNotMatched', 'loopSteps', 'defaultSteps', 'steps'].includes(p)).length + 1;
}

// Helper custom step detail text lines
function getStepSummaryLabel(step: Step, bootstrap: BootstrapInfo | null): string {
  if (step.kind === StepKind.Tap) {
    return step.useLastOcrMatchPoint 
      ? '点击上次 OCR 命中的锚定点' 
      : `点击坐标: (${step.x || 0}, ${step.y || 0})`;
  }
  if (step.kind === StepKind.Swipe) {
    return `滑动: (${step.startX || 0},${step.startY || 0}) -> (${step.endX || 0},${step.endY || 0})`;
  }
  if (step.kind === StepKind.Text || step.kind === StepKind.Repeat) {
    return `期望文本: "${step.expectedText || ''}" (${step.region?.left || 0},${step.region?.top || 0},${step.region?.width || 0},${step.region?.height || 0})`;
  }
  if (step.kind === StepKind.FindTap) {
    return `页面无障碍查找: "${step.findText || '任何文本'}" / ${step.findClassName || '任何类'}`;
  }
  if (step.kind === StepKind.OcrSwitch) {
    return `智能多分支匹配 (${(step.ocrBranches || []).length} 规则, 阈值 ${step.overlapThresholdPercent || 70}%)`;
  }
  if (step.kind === StepKind.LaunchApp) {
    return `启动应用: ${step.packageName || '未填写包名'}${step.intentAction ? ` / ${step.intentAction}` : ''}`;
  }
  if (step.kind === StepKind.SystemKey) {
    const keyName = bootstrap?.systemKeyKinds.find(x => x.value === (step.systemKeyKind ?? 0))?.display || `键值 ${step.systemKeyKind ?? 0}`;
    return `系统按键: ${keyName}`;
  }
  if (step.kind === StepKind.MediaMute) {
    return step.mediaMuted !== false ? '静音媒体并保存原音量' : '恢复原媒体音量';
  }
  return `延时延迟时间: ${step.durationMilliseconds || 300} ms`;
}

export default function StepTree({
  steps,
  listPath,
  titleLabel,
  selectedRef,
  setSelectedRef,
  handleDragStart,
  handleDrop,
  handleDragOver,
  handleAddChildStep,
  bootstrap
}: StepTreeProps) {
  const [collapsedSteps, setCollapsedSteps] = React.useState<Record<number, boolean>>({});

  return (
    <div className="space-y-1">
      <div className="text-[10px] font-black text-slate-500 tracking-wider uppercase px-1 py-1 flex items-center justify-between font-mono">
        <span>{titleLabel}</span>
        <span className="text-[9px] bg-slate-900 text-slate-400 font-bold px-1.5 py-0.5 rounded-full font-mono">
          {steps.length} 步
        </span>
      </div>
      
      <div 
        onDragOver={handleDragOver}
        className="space-y-2.5 pl-2 border-l-2 border-slate-800 ml-1.5"
      >
        {steps.map((step, idx) => {
          const refStr = `${listPath}|${idx}`;
          const isActive = selectedRef && selectedRef.listPath === listPath && selectedRef.index === idx;
          
          // Recurse nesting layers triggers
          let nestedTrees: React.ReactNode[] = [];
          
          if (step.kind === StepKind.Text) {
            nestedTrees.push(
              <StepTree
                key="matched"
                steps={step.whenMatched || []}
                listPath={`${listPath}.${idx}.whenMatched`}
                titleLabel="命中分支 (MATCHED)"
                selectedRef={selectedRef}
                setSelectedRef={setSelectedRef}
                handleDragStart={handleDragStart}
                handleDrop={handleDrop}
                handleDragOver={handleDragOver}
                handleAddChildStep={handleAddChildStep}
                bootstrap={bootstrap}
              />
            );
            nestedTrees.push(
              <StepTree
                key="notMatched"
                steps={step.whenNotMatched || []}
                listPath={`${listPath}.${idx}.whenNotMatched`}
                titleLabel="未命中分支 (MISSED)"
                selectedRef={selectedRef}
                setSelectedRef={setSelectedRef}
                handleDragStart={handleDragStart}
                handleDrop={handleDrop}
                handleDragOver={handleDragOver}
                handleAddChildStep={handleAddChildStep}
                bootstrap={bootstrap}
              />
            );
          } else if (step.kind === StepKind.Repeat) {
            nestedTrees.push(
              <StepTree
                key="loop"
                steps={step.loopSteps || []}
                listPath={`${listPath}.${idx}.loopSteps`}
                titleLabel="循环体步骤 (LOOP)"
                selectedRef={selectedRef}
                setSelectedRef={setSelectedRef}
                handleDragStart={handleDragStart}
                handleDrop={handleDrop}
                handleDragOver={handleDragOver}
                handleAddChildStep={handleAddChildStep}
                bootstrap={bootstrap}
              />
            );
          } else if (step.kind === StepKind.OcrSwitch) {
            (step.ocrBranches || []).forEach((branch, bIdx) => {
              nestedTrees.push(
                <StepTree
                  key={`branch-${bIdx}`}
                  steps={branch.steps || []}
                  listPath={`${listPath}.${idx}.ocrBranches.${bIdx}.steps`}
                  titleLabel={`分支: ${branch.name || bIdx + 1}`}
                  selectedRef={selectedRef}
                  setSelectedRef={setSelectedRef}
                  handleDragStart={handleDragStart}
                  handleDrop={handleDrop}
                  handleDragOver={handleDragOver}
                  handleAddChildStep={handleAddChildStep}
                  bootstrap={bootstrap}
                />
              );
            });
            nestedTrees.push(
              <StepTree
                key="default"
                steps={step.defaultSteps || []}
                listPath={`${listPath}.${idx}.defaultSteps`}
                titleLabel="OCR 缺省分支 (DEFAULT)"
                selectedRef={selectedRef}
                setSelectedRef={setSelectedRef}
                handleDragStart={handleDragStart}
                handleDrop={handleDrop}
                handleDragOver={handleDragOver}
                handleAddChildStep={handleAddChildStep}
                bootstrap={bootstrap}
              />
            );
          }

          // Quick lookup of steps display labels
          const getTypeName = (k: number) => {
            if (k === StepKind.Tap && step.useLastOcrMatchPoint) return '点击命中';
            return bootstrap?.stepKinds.find(x => x.value === k)?.display || '未知类型';
          };

          // Check if step has children branches
          const hasChildren = 
            (step.kind === StepKind.Text && ((step.whenMatched && step.whenMatched.length > 0) || (step.whenNotMatched && step.whenNotMatched.length > 0))) ||
            (step.kind === StepKind.Repeat && step.loopSteps && step.loopSteps.length > 0) ||
            (step.kind === StepKind.OcrSwitch && (((step.ocrBranches && step.ocrBranches.length > 0)) || (step.defaultSteps && step.defaultSteps.length > 0)));

          return (
            <div key={idx} className="space-y-2">
              {/* Step card element draggable */}
              <div
                draggable
                onDragStart={(e) => handleDragStart(e, refStr)}
                onDrop={(e) => handleDrop(e, refStr)}
                onDragOver={handleDragOver}
                onClick={(e) => {
                  e.stopPropagation();
                  setSelectedRef({ listPath, index: idx });
                }}
                className={`
                  p-3 rounded-xl border select-none transition-all duration-200 cursor-pointer text-xs
                  ${isActive 
                    ? 'bg-sky-950/40 border-sky-500/40 text-sky-400 shadow-md ring-1 ring-sky-500/15' 
                    : 'bg-slate-900/50 border-slate-800 hover:border-slate-700 text-slate-400 hover:text-slate-200 shadow-sm'
                  }
                `}
              >
                <div className="flex justify-between items-center gap-2 mb-1.5 font-sans">
                  <span className="font-extrabold tracking-tight truncate flex items-center gap-1.5">
                    {hasChildren && (
                      <button
                        onClick={(e) => {
                          e.stopPropagation();
                          setCollapsedSteps(prev => ({ ...prev, [idx]: !prev[idx] }));
                        }}
                        className="p-0.5 hover:bg-slate-800 rounded transition text-slate-400 hover:text-slate-200 cursor-pointer flex items-center justify-center shrink-0"
                        title={collapsedSteps[idx] ? "展开子分支" : "折叠子分支"}
                      >
                        {collapsedSteps[idx] ? (
                          <ChevronRight className="h-3.5 w-3.5" />
                        ) : (
                          <ChevronDown className="h-3.5 w-3.5" />
                        )}
                      </button>
                    )}
                    <span className="text-[10px] text-slate-400 font-bold bg-slate-950 rounded w-4 h-4 inline-flex items-center justify-center font-mono shrink-0">
                      {idx + 1}
                    </span>
                    <span className="truncate">{step.name || '未命名步骤'}</span>
                  </span>
                  <span className="text-[10px] font-extrabold text-slate-400 bg-slate-950 px-1.5 py-0.5 rounded font-mono shrink-0">
                    {getTypeName(step.kind)}
                  </span>
                </div>

                <p className="text-[11px] text-slate-500 font-medium truncate mb-2 leading-none font-sans">
                  {getStepSummaryLabel(step, bootstrap)}
                </p>

                {collapsedSteps[idx] && hasChildren && (
                  <div className="mt-1.5 mb-2 text-[10px] text-sky-400/80 font-bold font-mono">
                    • 已折叠 {
                      (step.kind === StepKind.Text ? ((step.whenMatched?.length || 0) + (step.whenNotMatched?.length || 0)) :
                       step.kind === StepKind.Repeat ? (step.loopSteps?.length || 0) :
                       ((step.ocrBranches?.reduce((sum, b) => sum + (b.steps?.length || 0), 0) || 0) + (step.defaultSteps?.length || 0)))
                    } 个子步骤
                  </div>
                )}

                {/* Inline nested creation action overlays */}
                {partsDepth(listPath) < 4 && (
                  <div className="flex items-center gap-1.5 flex-wrap pt-2 border-t border-slate-800">
                    {step.kind === StepKind.Text && (
                      <>
                        <button
                          onClick={(e) => { e.stopPropagation(); handleAddChildStep(listPath, idx, 'whenMatched'); }}
                          className="inline-flex items-center gap-0.5 px-2 py-0.5 border border-slate-800 bg-[#0d1527] hover:bg-slate-900 text-[10px] font-bold rounded-md text-slate-400 hover:text-slate-200 transition cursor-pointer"
                        >
                          <Plus className="h-3 w-3" />
                          命中
                        </button>
                        <button
                          onClick={(e) => { e.stopPropagation(); handleAddChildStep(listPath, idx, 'whenNotMatched'); }}
                          className="inline-flex items-center gap-0.5 px-2 py-0.5 border border-slate-800 bg-[#0d1527] hover:bg-slate-900 text-[10px] font-bold rounded-md text-slate-400 hover:text-slate-200 transition cursor-pointer"
                        >
                          <Plus className="h-3 w-3" />
                          未命中
                        </button>
                      </>
                    )}
                    {step.kind === StepKind.Repeat && (
                      <button
                        onClick={(e) => { e.stopPropagation(); handleAddChildStep(listPath, idx, 'loopSteps'); }}
                        className="inline-flex items-center gap-0.5 px-2 py-0.5 border border-slate-800 bg-[#0d1527] hover:bg-slate-900 text-[10px] font-bold rounded-md text-slate-400 hover:text-slate-200 transition cursor-pointer"
                      >
                        <Plus className="h-3 w-3" />
                        循环体
                      </button>
                    )}
                    {step.kind === StepKind.OcrSwitch && (
                      <button
                        onClick={(e) => { e.stopPropagation(); handleAddChildStep(listPath, idx, 'defaultSteps'); }}
                        className="inline-flex items-center gap-0.5 px-2 py-0.5 border border-slate-800 bg-[#0d1527] hover:bg-slate-900 text-[10px] font-bold rounded-md text-slate-400 hover:text-slate-200 transition cursor-pointer"
                      >
                        <Plus className="h-3 w-3" />
                        默认分支
                      </button>
                    )}
                  </div>
                )}
              </div>

              {/* Sub nesting branches */}
              {nestedTrees.length > 0 && !collapsedSteps[idx] && (
                <div className="space-y-3 pl-3">
                  {nestedTrees}
                </div>
              )}
            </div>
          );
        })}
        {steps.length === 0 && (
          <div className="text-center p-3.5 bg-slate-950/10 rounded-xl text-slate-500 text-xs border border-dashed border-slate-800 font-mono">
            暂无分支步骤
          </div>
        )}
      </div>
    </div>
  );
}
