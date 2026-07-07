import { Plan, Step } from '../types';

/**
 * Resolves a step list from a string path like "steps" or "steps.0.whenMatched"
 */
export function getListByPath(plan: Plan, path: string): Step[] {
  if (!plan) return [];
  if (path === 'steps') return plan.steps || [];
  
  const parts = path.split('.');
  let current: any = plan;
  
  for (const part of parts) {
    if (current === undefined || current === null) return [];
    if (/^\d+$/.test(part)) {
      current = current[parseInt(part, 10)];
    } else {
      current = current[part];
    }
  }
  return Array.isArray(current) ? current : [];
}

/**
 * Updates a step list at a given path in the Plan, returning a brand new deep-copied Plan.
 */
export function setListByPath(plan: Plan, path: string, newList: Step[]): Plan {
  const clone = JSON.parse(JSON.stringify(plan)) as Plan;
  if (path === 'steps') {
    clone.steps = newList;
    return clone;
  }
  
  const parts = path.split('.');
  let current: any = clone;
  
  for (let i = 0; i < parts.length - 1; i++) {
    const part = parts[i];
    const nextPart = parts[i + 1];
    const isNextNumeric = /^\d+$/.test(nextPart);
    
    if (/^\d+$/.test(part)) {
      const idx = parseInt(part, 10);
      current = current[idx];
    } else {
      if (current[part] === undefined) {
        current[part] = isNextNumeric ? [] : {};
      }
      current = current[part];
    }
  }
  
  const lastPart = parts[parts.length - 1];
  if (/^\d+$/.test(lastPart)) {
    current[parseInt(lastPart, 10)] = newList;
  } else {
    current[lastPart] = newList;
  }
  
  return clone;
}

/**
 * Helper to count total steps recursively in a step array.
 */
export function countSteps(steps: Step[]): number {
  if (!steps) return 0;
  return steps.reduce((sum, step) => {
    let childCount = 0;
    if (step.whenMatched) childCount += countSteps(step.whenMatched);
    if (step.whenNotMatched) childCount += countSteps(step.whenNotMatched);
    if (step.loopSteps) childCount += countSteps(step.loopSteps);
    if (step.defaultSteps) childCount += countSteps(step.defaultSteps);
    if (step.ocrBranches) {
      childCount += step.ocrBranches.reduce((s, branch) => s + countSteps(branch.steps), 0);
    }
    return sum + 1 + childCount;
  }, 0);
}

/**
 * Helper to calculate maximum depth of nested step list.
 */
export function maxStepDepth(steps: Step[], depth = 1): number {
  if (!steps || steps.length === 0) return 0;
  return steps.reduce((maxDepth, step) => {
    const depths = [
      depth,
      step.whenMatched ? maxStepDepth(step.whenMatched, depth + 1) : 0,
      step.whenNotMatched ? maxStepDepth(step.whenNotMatched, depth + 1) : 0,
      step.loopSteps ? maxStepDepth(step.loopSteps, depth + 1) : 0,
      step.defaultSteps ? maxStepDepth(step.defaultSteps, depth + 1) : 0,
      step.ocrBranches ? step.ocrBranches.reduce((maxB, b) => Math.max(maxB, maxStepDepth(b.steps, depth + 1)), 0) : 0
    ];
    return Math.max(maxDepth, ...depths);
  }, 0);
}

/**
 * Returns a human-friendly description of the nested step path
 */
export function describePath(path: string, index: number): string {
  const friendly = path
    .replace('steps', '主流程')
    .replaceAll('.whenMatched', ' / 命中时')
    .replaceAll('.whenNotMatched', ' / 未命中时')
    .replaceAll('.loopSteps', ' / 循环体')
    .replaceAll('.defaultSteps', ' / 默认分支')
    .replace(/\.ocrBranches\.(\d+)\.steps/g, (_, bIdx) => ` / OCR分支${parseInt(bIdx, 10) + 1}`);
  
  return `${friendly} 第 ${index + 1} 步`;
}
