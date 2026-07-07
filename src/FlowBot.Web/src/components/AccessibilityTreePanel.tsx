import React from 'react';
import { X } from 'lucide-react';
import { AccessibilityNode, Step, StepKind } from '../types';

interface AccessibilityTreePanelProps {
  showNodeTree: boolean;
  setShowNodeTree: (val: boolean) => void;
  accessibilityRoot: AccessibilityNode | null;
  flatNodes: AccessibilityNode[];
  currentStep: Step | null;
  setActiveCanvasNode: (node: AccessibilityNode | null) => void;
  handleAutofillFromNode: (node: AccessibilityNode, type: 'region' | 'tap' | 'find') => void;
}

export default function AccessibilityTreePanel({
  showNodeTree,
  setShowNodeTree,
  accessibilityRoot,
  flatNodes,
  currentStep,
  setActiveCanvasNode,
  handleAutofillFromNode
}: AccessibilityTreePanelProps) {
  if (!showNodeTree || !accessibilityRoot) return null;

  return (
    <div className="absolute inset-y-0 left-0 w-80 bg-[#0f172a] border-r border-slate-800 flex flex-col z-20 shadow-lg">
      <div className="p-3 bg-[#0d1527] border-b border-slate-800 flex items-center justify-between shrink-0">
        <span className="text-xs font-bold text-slate-200">活动层级无障碍树</span>
        <button 
          onClick={() => setShowNodeTree(false)}
          className="p-1 hover:bg-slate-800 rounded text-slate-400 hover:text-slate-200"
        >
          <X className="h-4 w-4" />
        </button>
      </div>
      
      {/* Flat list scrolling */}
      <div className="flex-1 overflow-y-auto p-3 space-y-3">
        <p className="text-[11px] text-slate-500 leading-relaxed mb-3 font-mono">
          点击任意无障碍属性节点，可以进行范围边界自动对齐/坐标对齐
        </p>

        <div className="space-y-3">
          {flatNodes.map((node, nIdx) => {
            const tag = node.text || node.contentDescription || node.resourceId || node.className || '页面布局';
            const bounds = node.bounds;
            return (
              <div 
                key={nIdx}
                onMouseEnter={() => bounds && setActiveCanvasNode(node)}
                onMouseLeave={() => setActiveCanvasNode(null)}
                className="p-2 border border-slate-850 hover:border-slate-700 bg-slate-950/20 hover:bg-slate-900/30 rounded-xl text-xs transition"
              >
                <div className="font-extrabold text-slate-200 break-all mb-1">{tag}</div>
                {node.className && (
                  <div className="text-[10px] text-slate-500 break-all font-mono">{node.className}</div>
                )}
                {bounds && (
                  <div className="flex flex-wrap gap-1 mt-2 text-[10px] font-medium text-slate-500 mb-2 font-mono">
                    <span>X: {bounds.left}</span>
                    <span>Y: {bounds.top}</span>
                    <span>W: {bounds.width}</span>
                    <span>H: {bounds.height}</span>
                  </div>
                )}

                {bounds && currentStep && (
                  <div className="flex items-center gap-1.5 mt-2 pt-2 border-t border-slate-850 flex-wrap">
                    <button
                      onClick={() => handleAutofillFromNode(node, 'region')}
                      className="px-1.5 py-0.5 bg-slate-800 border border-slate-750 hover:border-sky-500/40 hover:text-sky-400 text-[10px] font-bold rounded text-slate-300 cursor-pointer transition"
                    >
                      对齐边界
                    </button>
                    <button
                      onClick={() => handleAutofillFromNode(node, 'tap')}
                      className="px-1.5 py-0.5 bg-slate-800 border border-slate-750 hover:border-sky-500/40 hover:text-sky-400 text-[10px] font-bold rounded text-slate-300 cursor-pointer transition"
                    >
                      填充点击
                    </button>
                    {currentStep.kind === StepKind.FindTap && (
                      <button
                        onClick={() => handleAutofillFromNode(node, 'find')}
                        className="px-1.5 py-0.5 bg-slate-800 border border-slate-750 hover:border-sky-500/40 hover:text-sky-400 text-[10px] font-bold rounded text-slate-300 cursor-pointer transition"
                      >
                        对准特征
                      </button>
                    )}
                  </div>
                )}
              </div>
            );
          })}
        </div>
      </div>
    </div>
  );
}
