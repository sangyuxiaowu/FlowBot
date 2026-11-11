import { BootstrapInfo, Plan, LogsData, AccessibilityNode, Step } from './types';

export async function apiFetch<T>(path: string, options: RequestInit = {}): Promise<T> {
  const res = await fetch(path, {
    cache: 'no-store',
    ...options,
    headers: {
      'Content-Type': 'application/json',
      ...options.headers,
    },
  });

  const text = await res.text();
  let data: any = null;
  if (text) {
    try {
      data = JSON.parse(text);
    } catch {
      data = text;
    }
  }

  if (!res.ok) {
    throw new Error(data?.message || (typeof data === 'string' ? data : res.statusText));
  }
  return data as T;
}

export const apiService = {
  getBootstrap: () => apiFetch<BootstrapInfo>('/api/bootstrap'),
  
  getPlans: () => apiFetch<{ plans: Plan[]; currentPlanId: string }>('/api/plans'),

  getExecutionState: () => apiFetch<{ isRunning: boolean; planId: string | null; planName: string | null }>('/api/execution'),

  runPlan: (id: string) => apiFetch<{ started: boolean; message: string }>(`/api/plans/${encodeURIComponent(id)}/run`, {
    method: 'POST',
    body: '{}',
  }),

  stopExecution: () => apiFetch<{ stopped: boolean; message: string }>('/api/execution/stop', {
    method: 'POST',
    body: '{}',
  }),
  
  getPlan: (id: string) => apiFetch<Plan>(`/api/plans/${encodeURIComponent(id)}`),
  
  createPlan: (name: string) => apiFetch<Plan>('/api/plans', {
    method: 'POST',
    body: JSON.stringify({ name }),
  }),
  
  updatePlan: (id: string, plan: Plan) => apiFetch<Plan>(`/api/plans/${encodeURIComponent(id)}`, {
    method: 'PUT',
    body: JSON.stringify(plan),
  }),
  
  uploadScreenshot: (id: string, fileName: string, contentBase64: string) => 
    apiFetch<void>(`/api/plans/${encodeURIComponent(id)}/screenshot`, {
      method: 'POST',
      body: JSON.stringify({ fileName, contentBase64 }),
    }),
    
  captureScreenshot: (id: string) =>
    apiFetch<void>(`/api/plans/${encodeURIComponent(id)}/capture-screenshot`, {
      method: 'POST',
      body: '{}',
    }),
    
  getAccessibilityTree: () => apiFetch<{ root: AccessibilityNode }>('/api/accessibility-tree'),
  
  testStep: (id: string, step: Step) =>
    apiFetch<{ messages: string[] }>(`/api/plans/${encodeURIComponent(id)}/test-step`, {
      method: 'POST',
      body: JSON.stringify(step),
    }),
    
  renderExchange: (plan: Plan) =>
    fetch('/api/plans/render-exchange', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(plan),
    }).then(async res => {
      const text = await res.text();
      if (!res.ok) {
        let msg = text;
        try { msg = JSON.parse(text)?.message || msg; } catch {}
        throw new Error(msg || res.statusText);
      }
      return text;
    }),
    
  parseExchange: (rawDsl: string) =>
    apiFetch<{
      plan: Plan;
      formattedSource: string;
      easySubset?: { isSupported: boolean; reasons: string[] };
    }>('/api/plans/parse-exchange', {
      method: 'POST',
      headers: { 'Content-Type': 'text/plain; charset=utf-8' },
      body: rawDsl,
    }),
    
  getLogs: () => apiFetch<LogsData>('/api/logs'),
};
