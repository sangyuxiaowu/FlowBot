import React, { useState, useEffect, useRef } from 'react';
import { motion, AnimatePresence } from 'motion/react';
import { 
  Folder, 
  Layers, 
  Cpu, 
  Camera, 
  Upload, 
  RefreshCw, 
  Play, 
  Plus, 
  Trash2, 
  Copy, 
  Download, 
  Save, 
  FileText, 
  ChevronRight, 
  ChevronDown, 
  Menu, 
  X, 
  Eye, 
  Settings, 
  HelpCircle,
  FileJson,
  Crosshair,
  MapPin,
  Compass,
  ArrowRight,
  Image as ImageIcon
} from 'lucide-react';
import { apiService } from '../apiService';
import { 
  Plan, 
  Step, 
  BootstrapInfo, 
  AccessibilityNode, 
  OcrBranchCase, 
  StepKind,
  Region
} from '../types';
import { 
  getListByPath, 
  setListByPath, 
  countSteps, 
  maxStepDepth, 
  describePath 
} from '../utils/pathHelper';

interface EditorViewProps {
  onNavigateToLogs: () => void;
  onShowMessage: (text: string) => void;
}

// Helpers to generate default entities
const createDefaultStep = (name = '新步骤'): Step => ({
  name,
  kind: StepKind.Tap,
  region: { left: 0, top: 0, width: 300, height: 120 },
  matchMode: 0,
  recognitionMode: 0,
  expectedText: '',
  whenMatched: [],
  whenNotMatched: [],
  loopSteps: [],
  maxAttempts: 5,
  intervalMilliseconds: 800,
  startX: 0,
  startY: 0,
  endX: 0,
  endY: 0,
  x: 0,
  y: 0,
  durationMilliseconds: 300,
  useSystemTone: true,
  toneKind: 0,
  vibrationPattern: 0,
  findClassName: '',
  findText: '',
  findTimeoutMilliseconds: 3000,
  ocrBranches: [],
  defaultSteps: [],
  overlapThresholdPercent: 70,
  storeLastOcrMatchPoint: true,
  useOcrDetection: true,
  useLastOcrMatchPoint: false
});

const createDefaultOcrBranchCase = (name = '新分支'): OcrBranchCase => ({
  name,
  region: { left: 0, top: 0, width: 240, height: 120 },
  matchMode: 0,
  expectedText: '',
  steps: []
});

export default function EditorView({ onNavigateToLogs, onShowMessage }: EditorViewProps) {
  // Application Data States
  const [bootstrap, setBootstrap] = useState<BootstrapInfo | null>(null);
  const [plans, setPlans] = useState<Plan[]>([]);
  const [currentPlanId, setCurrentPlanId] = useState<string>('');
  const [currentPlan, setCurrentPlan] = useState<Plan | null>(null);
  const [selectedRef, setSelectedRef] = useState<{ listPath: string; index: number } | null>(null);
  
  // Advanced Editor Text Value
  const [dslSource, setDslSource] = useState<string>('');
  
  // UI Configuration / Interaction States
  const [editorMode, setEditorMode] = useState<'easy' | 'advanced'>('easy');
  const [ocrCanvasTarget, setOcrCanvasTarget] = useState<string>('main'); // 'main' or 'branch:{idx}'
  const [shotVersion, setShotVersion] = useState<number>(Date.now());
  const [drawerOpen, setDrawerOpen] = useState<boolean>(false);
  const [showNodeTree, setShowNodeTree] = useState<boolean>(false);
  const [activeCanvasNode, setActiveCanvasNode] = useState<AccessibilityNode | null>(null);

  // Background Loading States
  const [loading, setLoading] = useState<boolean>(false);
  const [saving, setSaving] = useState<boolean>(false);
  const [capturing, setCapturing] = useState<boolean>(false);
  const [loadingNodeTree, setLoadingNodeTree] = useState<boolean>(false);
  const [testingStep, setTestingStep] = useState<boolean>(false);

  // Accessibility Tree Data
  const [accessibilityRoot, setAccessibilityRoot] = useState<AccessibilityNode | null>(null);
  const [flatNodes, setFlatNodes] = useState<AccessibilityNode[]>([]);

  // Canvas Drag & Draw Coord States
  const [dragState, setDragState] = useState<{
    mode: 'tap' | 'swipe' | 'region';
    start: { x: number; y: number };
    last: { x: number; y: number };
  } | null>(null);

  const shotImgRef = useRef<HTMLImageElement>(null);
  const overlayRef = useRef<HTMLDivElement>(null);
  const dslDebounceTimer = useRef<NodeJS.Timeout | null>(null);

  // Load bootstrap metadata and plans list on mount
  useEffect(() => {
    async function init() {
      setLoading(true);
      try {
        const bootData = await apiService.getBootstrap();
        setBootstrap(bootData);

        const plansData = await apiService.getPlans();
        setPlans(plansData.plans || []);
        
        const activeId = plansData.currentPlanId || plansData.plans?.[0]?.id || '';
        if (activeId) {
          setCurrentPlanId(activeId);
          await loadPlanDetails(activeId);
        }
      } catch (err: any) {
        console.error(err);
        onShowMessage('系统初始化失败: ' + (err.message || '网络错误'));
      } finally {
        setLoading(false);
      }
    }
    init();
  }, []);

  // Sync / compile change in easy mode to backend dsl state
  const syncRawDsl = async (targetPlan: Plan) => {
    if (!targetPlan || targetPlan.mode === 'advanced') return;
    
    // Quick local deep merge with current active ID
    const merged: Plan = {
      ...JSON.parse(JSON.stringify(targetPlan)),
      id: currentPlanId,
      mode: 'easy'
    };

    try {
      const compiled = await apiService.renderExchange(merged);
      setDslSource(compiled);
    } catch (err: any) {
      console.error(err);
    }
  };

  const loadPlanDetails = async (id: string) => {
    try {
      const plan = await apiService.getPlan(id);
      setCurrentPlanId(plan.id || id);
      
      // Clean and clone plan to local state
      const cleaned: Plan = {
        name: plan.name || '',
        description: plan.description || '',
        steps: plan.steps || [],
        mode: plan.mode || 'easy',
        sourceText: plan.sourceText || '',
        screenshotImagePath: plan.screenshotImagePath || ''
      };

      setCurrentPlan(cleaned);
      setDslSource(plan.sourceText || '');
      setEditorMode(plan.mode || 'easy');
      setShotVersion(Date.now());
      setOcrCanvasTarget('main');
      setShowNodeTree(false);
      setAccessibilityRoot(null);
      setFlatNodes([]);
      
      // Auto-select first step in active tree
      if (cleaned.steps && cleaned.steps.length > 0) {
        setSelectedRef({ listPath: 'steps', index: 0 });
      } else {
        setSelectedRef(null);
      }
    } catch (err: any) {
      console.error(err);
      onShowMessage('载入流程详情失败: ' + (err.message || ''));
    }
  };

  const handleSelectPlan = async (id: string) => {
    setDrawerOpen(false);
    setLoading(true);
    await loadPlanDetails(id);
    setLoading(false);
  };

  const handleRefresh = async () => {
    setLoading(true);
    try {
      const plansData = await apiService.getPlans();
      setPlans(plansData.plans || []);
      
      const activeId = currentPlanId || plansData.currentPlanId || plansData.plans?.[0]?.id || '';
      if (activeId) {
        await loadPlanDetails(activeId);
      }
      onShowMessage('流程列表已成功刷新');
    } catch (err: any) {
      console.error(err);
      onShowMessage('刷新失败: ' + (err.message || ''));
    } finally {
      setLoading(false);
    }
  };

  const handleCreatePlan = async () => {
    const name = prompt('请输入新流程名称:');
    if (!name || !name.trim()) return;
    
    setLoading(true);
    try {
      const newPlan = await apiService.createPlan(name.trim());
      onShowMessage(`已成功创建流程: ${newPlan.name}`);
      
      // Refresh list
      const plansData = await apiService.getPlans();
      setPlans(plansData.plans || []);
      
      if (newPlan.id) {
        await loadPlanDetails(newPlan.id);
      }
    } catch (err: any) {
      console.error(err);
      onShowMessage('创建流程失败: ' + (err.message || ''));
    } finally {
      setLoading(false);
    }
  };

  const handleSavePlan = async () => {
    if (!currentPlan) return;
    setSaving(true);

    try {
      // Validate nesting depth limits
      if (editorMode === 'easy' && maxStepDepth(currentPlan.steps || []) > 3) {
        onShowMessage('编辑器目前最多支持 3 层步骤嵌套嵌套，请先简化结构');
        setSaving(false);
        return;
      }

      let payload: Plan = { ...currentPlan };
      
      if (editorMode === 'advanced') {
        if (!dslSource.trim()) {
          onShowMessage('请先在编辑器中编写高级 DSL 内容');
          setSaving(false);
          return;
        }

        // Parse and validate DSL on backend
        const parsed = await apiService.parseExchange(dslSource);
        payload = parsed.plan;
        payload.id = currentPlanId;
        payload.mode = 'advanced';
        payload.sourceText = parsed.formattedSource;
        payload.screenshotImagePath = currentPlan.screenshotImagePath || '';
      } else {
        payload.id = currentPlanId;
        payload.mode = 'easy';
        payload.sourceText = ''; // Easy mode clears sourceText database cache
      }

      const saved = await apiService.updatePlan(currentPlanId, payload);
      onShowMessage(`流程已成功保存到设备: ${saved.name}`);
      
      // Reload matching updated specs
      const cleaned: Plan = {
        name: saved.name || '',
        description: saved.description || '',
        steps: saved.steps || [],
        mode: saved.mode || 'easy',
        sourceText: saved.sourceText || dslSource,
        screenshotImagePath: saved.screenshotImagePath || ''
      };

      setCurrentPlan(cleaned);
      setDslSource(saved.sourceText || dslSource);
      setEditorMode(saved.mode || 'easy');
      
      // Refresh matching lists counts
      const plansData = await apiService.getPlans();
      setPlans(plansData.plans || []);
    } catch (err: any) {
      console.error(err);
      onShowMessage('保存失败: ' + (err.message || ''));
    } finally {
      setSaving(false);
    }
  };

  // Switch between Easy drag-n-drop editor and Raw Advanced DSL source
  const handleToggleMode = async () => {
    if (!currentPlan) return;
    
    setLoading(true);
    try {
      if (editorMode === 'easy') {
        // Save first then transition
        let updatedPlan = { ...currentPlan };
        updatedPlan.mode = 'advanced';
        
        // Render current to raw DSL
        const compiled = await apiService.renderExchange(updatedPlan);
        setDslSource(compiled);
        setEditorMode('advanced');
        setCurrentPlan(prev => prev ? { ...prev, mode: 'advanced' } : null);
        onShowMessage('已切换为高级 DSL 编辑模式');
      } else {
        // Try parsing current code back to visual blocks
        if (!dslSource.trim()) {
          onShowMessage('无法将空的 DSL 代码反向编译');
          setLoading(false);
          return;
        }

        const parsed = await apiService.parseExchange(dslSource);
        if (parsed.easySubset && !parsed.easySubset.isSupported) {
          const reasons = parsed.easySubset.reasons || [];
          alert(`当前 DSL 无法直接转换回普通可视化编辑：\n- ${reasons.join('\n- ')}`);
          setLoading(false);
          return;
        }

        const restored = parsed.plan;
        restored.id = currentPlanId;
        restored.mode = 'easy';
        restored.sourceText = '';
        restored.screenshotImagePath = currentPlan.screenshotImagePath || '';

        const saved = await apiService.updatePlan(currentPlanId, restored);
        const cleaned: Plan = {
          name: saved.name || '',
          description: saved.description || '',
          steps: saved.steps || [],
          mode: 'easy',
          sourceText: '',
          screenshotImagePath: saved.screenshotImagePath || ''
        };

        setCurrentPlan(cleaned);
        setDslSource('');
        setEditorMode('easy');
        
        if (cleaned.steps && cleaned.steps.length > 0) {
          setSelectedRef({ listPath: 'steps', index: 0 });
        } else {
          setSelectedRef(null);
        }
        onShowMessage('已成功切回普通可视化编辑模式');
      }
    } catch (err: any) {
      console.error(err);
      onShowMessage('模式切换失败: ' + (err.message || ''));
    } finally {
      setLoading(false);
    }
  };

  const handleFormatDsl = async () => {
    if (!dslSource.trim()) return;
    setLoading(true);
    try {
      const parsed = await apiService.parseExchange(dslSource);
      setDslSource(parsed.formattedSource);
      onShowMessage('DSL 代码格式化完成');
    } catch (err: any) {
      console.error(err);
      onShowMessage('格式化失败: ' + (err.message || ''));
    } finally {
      setLoading(false);
    }
  };

  const handleDownloadFbot = () => {
    if (!currentPlan) return;
    const dataStr = "data:text/json;charset=utf-8," + encodeURIComponent(JSON.stringify(currentPlan, null, 2));
    const dlAnchorElem = document.createElement('a');
    dlAnchorElem.setAttribute("href", dataStr);
    
    // Format file name
    const sanitizedName = String(currentPlan.name || 'flowbot-plan')
      .replace(/\.[^.]+$/, '')
      .replace(/[\\/:*?"<>|]/g, '_')
      .trim() || 'flowbot-plan';

    dlAnchorElem.setAttribute("download", `${sanitizedName}.fbot`);
    dlAnchorElem.click();
    onShowMessage('流程导出下载完成');
  };

  // Hardware Remote Operations
  const handleCaptureScreen = async () => {
    if (!currentPlan) return;
    setCapturing(true);
    onShowMessage('正在让手机捕获当前屏幕，请稍候...');
    try {
      await apiService.captureScreenshot(currentPlanId);
      
      // Reload matching updated details
      const plan = await apiService.getPlan(currentPlanId);
      setCurrentPlan(prev => prev ? { ...prev, screenshotImagePath: plan.screenshotImagePath } : null);
      setShotVersion(Date.now());
      onShowMessage('已成功捕获手机整屏作为流程截图');
    } catch (err: any) {
      console.error(err);
      onShowMessage('手机捕获截图失败: ' + (err.message || ''));
    } finally {
      setCapturing(false);
    }
  };

  const handleUploadScreenshot = async (e: React.ChangeEvent<HTMLInputElement>) => {
    if (!currentPlan || !e.target.files?.[0]) return;
    const file = e.target.files[0];
    
    setCapturing(true);
    try {
      const base64 = await new Promise<string>((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
        reader.onerror = () => reject(reader.error || new Error('读取图片文件失败'));
        reader.readAsDataURL(file);
      });

      await apiService.uploadScreenshot(currentPlanId, file.name, base64);
      
      // Reload
      const plan = await apiService.getPlan(currentPlanId);
      setCurrentPlan(prev => prev ? { ...prev, screenshotImagePath: plan.screenshotImagePath } : null);
      setShotVersion(Date.now());
      onShowMessage('流程截图已成功上传，可开始进行点选与区域框选');
    } catch (err: any) {
      console.error(err);
      onShowMessage('上传截图失败: ' + (err.message || ''));
    } finally {
      setCapturing(false);
    }
  };

  const handleLoadAccessibilityTree = async () => {
    setLoadingNodeTree(true);
    onShowMessage('正在读取手机当前页面无障碍节点树...');
    try {
      const data = await apiService.getAccessibilityTree();
      setAccessibilityRoot(data.root);
      
      // Flatten nodes
      const flattened: AccessibilityNode[] = [];
      const traverse = (node: AccessibilityNode) => {
        if (!node) return;
        flattened.push(node);
        if (node.children) node.children.forEach(traverse);
      };
      traverse(data.root);
      
      setFlatNodes(flattened);
      setShowNodeTree(true);
      onShowMessage('手机端无障碍节点树读取成功');
    } catch (err: any) {
      console.error(err);
      onShowMessage('获取无障碍节点树失败: ' + (err.message || ''));
    } finally {
      setLoadingNodeTree(false);
    }
  };

  const handleTestStep = async () => {
    const step = getSelectedStep();
    if (!step || !currentPlan) return;
    
    setTestingStep(true);
    onShowMessage('正在向手机发送测试命令...');
    try {
      const res = await apiService.testStep(currentPlanId, step);
      onShowMessage(res.messages?.join('\n') || '测试执行成功');
    } catch (err: any) {
      console.error(err);
      onShowMessage('单步测试执行失败: ' + (err.message || ''));
    } finally {
      setTestingStep(false);
    }
  };

  // Visual drag/drawing triggers on canvas image
  const handleCanvasPointerDown = (e: React.PointerEvent<HTMLDivElement>) => {
    const step = getSelectedStep();
    if (!step || !shotImgRef.current) return;

    e.preventDefault();
    const img = shotImgRef.current;
    const rect = img.getBoundingClientRect();
    
    // Scale vectors conversion
    const scaleX = img.naturalWidth / rect.width;
    const scaleY = img.naturalHeight / rect.height;
    
    const x = Math.round((e.clientX - rect.left) * scaleX);
    const y = Math.round((e.clientY - rect.top) * scaleY);
    
    const point = {
      x: Math.max(0, Math.min(img.naturalWidth, x)),
      y: Math.max(0, Math.min(img.naturalHeight, y))
    };

    let mode: 'tap' | 'swipe' | 'region' = 'region';
    if (step.kind === StepKind.Tap) mode = 'tap';
    else if (step.kind === StepKind.Swipe) mode = 'swipe';

    setDragState({
      mode,
      start: point,
      last: point
    });

    if (overlayRef.current) {
      overlayRef.current.setPointerCapture(e.pointerId);
    }

    if (mode === 'tap') {
      applyCanvasCoordinates(point, point, true, step);
    }
  };

  const handleCanvasPointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!dragState || !shotImgRef.current) return;

    const img = shotImgRef.current;
    const rect = img.getBoundingClientRect();
    
    const scaleX = img.naturalWidth / rect.width;
    const scaleY = img.naturalHeight / rect.height;
    
    const x = Math.round((e.clientX - rect.left) * scaleX);
    const y = Math.round((e.clientY - rect.top) * scaleY);
    
    const point = {
      x: Math.max(0, Math.min(img.naturalWidth, x)),
      y: Math.max(0, Math.min(img.naturalHeight, y))
    };

    setDragState(prev => prev ? { ...prev, last: point } : null);
    
    const step = getSelectedStep();
    if (step) {
      applyCanvasCoordinates(dragState.start, point, false, step);
    }
  };

  const handleCanvasPointerUp = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!dragState) return;
    
    const step = getSelectedStep();
    if (step) {
      applyCanvasCoordinates(dragState.start, dragState.last, true, step);
    }
    setDragState(null);
  };

  const applyCanvasCoordinates = (
    start: { x: number; y: number },
    end: { x: number; y: number },
    isFinal: boolean,
    step: Step
  ) => {
    if (!currentPlan) return;
    
    const mode = dragState?.mode || (step.kind === StepKind.Tap ? 'tap' : step.kind === StepKind.Swipe ? 'swipe' : 'region');
    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef!.listPath);
    const targetStep = list[selectedRef!.index];

    if (!targetStep) return;

    if (mode === 'tap') {
      targetStep.x = end.x;
      targetStep.y = end.y;
    } else if (mode === 'swipe') {
      targetStep.startX = start.x;
      targetStep.startY = start.y;
      targetStep.endX = end.x;
      targetStep.endY = end.y;
    } else {
      const region: Region = {
        left: Math.min(start.x, end.x),
        top: Math.min(start.y, end.y),
        width: Math.abs(end.x - start.x),
        height: Math.abs(end.y - start.y)
      };

      if (targetStep.kind === StepKind.OcrSwitch && ocrCanvasTarget !== 'main') {
        const branchIndex = parseInt(ocrCanvasTarget.split(':')[1], 10);
        targetStep.ocrBranches = targetStep.ocrBranches || [];
        if (targetStep.ocrBranches[branchIndex]) {
          targetStep.ocrBranches[branchIndex].region = region;
        }
      } else {
        targetStep.region = region;
      }
    }

    setCurrentPlan(updatedPlan);
    if (isFinal) {
      onShowMessage('坐标区域数据已从截图写入当前步骤，请记得保存');
      syncRawDsl(updatedPlan);
    }
  };

  // Step Operations Mutators (Visual drag nodes tree / inspector fields)
  const getSelectedStep = (): Step | null => {
    if (!currentPlan || !selectedRef) return null;
    const list = getListByPath(currentPlan, selectedRef.listPath);
    return list[selectedRef.index] || null;
  };

  const handleUpdateStepField = (field: keyof Step | string, value: any) => {
    if (!currentPlan || !selectedRef) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const targetStep = list[selectedRef.index] as any;

    if (!targetStep) return;

    if (field.includes('.')) {
      // Handle nested values
      const parts = field.split('.');
      let ptr = targetStep;
      for (let i = 0; i < parts.length - 1; i++) {
        if (!ptr[parts[i]]) ptr[parts[i]] = {};
        ptr = ptr[parts[i]];
      }
      ptr[parts[parts.length - 1]] = value;
    } else {
      targetStep[field] = value;
    }

    // Special field triggers
    if (field === 'kind') {
      const k = parseInt(value, 10);
      targetStep.kind = k;
      
      // Auto initialize child fields
      targetStep.whenMatched = targetStep.whenMatched || [];
      targetStep.whenNotMatched = targetStep.whenNotMatched || [];
      targetStep.loopSteps = targetStep.loopSteps || [];
      targetStep.ocrBranches = targetStep.ocrBranches || [];
      targetStep.defaultSteps = targetStep.defaultSteps || [];

      if (k === StepKind.FindTap) {
        targetStep.region = { left: 0, top: 0, width: 0, height: 0 };
        targetStep.findTimeoutMilliseconds = targetStep.findTimeoutMilliseconds || 3000;
      } else if (k === StepKind.OcrSwitch) {
        targetStep.recognitionMode = targetStep.recognitionMode ?? 1;
        targetStep.overlapThresholdPercent = targetStep.overlapThresholdPercent ?? 70;
        targetStep.storeLastOcrMatchPoint = true;
        targetStep.useOcrDetection = targetStep.useOcrDetection !== false;
      }
    }

    setCurrentPlan(updatedPlan);
    syncRawDsl(updatedPlan);
  };

  const handleAddRootStep = () => {
    if (!currentPlan) return;
    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    updatedPlan.steps = updatedPlan.steps || [];
    
    const newStep = createDefaultStep(`步骤 ${updatedPlan.steps.length + 1}`);
    updatedPlan.steps.push(newStep);
    
    setCurrentPlan(updatedPlan);
    setSelectedRef({ listPath: 'steps', index: updatedPlan.steps.length - 1 });
    syncRawDsl(updatedPlan);
    onShowMessage('已在主流程末尾添加一个新步骤');
  };

  const handleAddChildStep = (parentPath: string, parentIndex: number, branchName: string) => {
    if (!currentPlan) return;
    
    const parts = parentPath.split('.');
    const nestDepth = parts.filter(p => ['whenMatched', 'whenNotMatched', 'loopSteps', 'defaultSteps', 'steps'].includes(p)).length + 1;
    if (nestDepth >= 3) {
      onShowMessage('编辑器目前最多支持 3 层步骤嵌套');
      return;
    }

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, parentPath);
    const step = list[parentIndex];

    if (!step) return;

    const childPath = `${parentPath}.${parentIndex}.${branchName}`;
    const childList = getListByPath(updatedPlan, childPath);
    
    const newStep = createDefaultStep(`步骤 ${childList.length + 1}`);
    
    // Make sure containers are arrays
    if (branchName === 'whenMatched') {
      step.whenMatched = step.whenMatched || [];
      step.whenMatched.push(newStep);
    } else if (branchName === 'whenNotMatched') {
      step.whenNotMatched = step.whenNotMatched || [];
      step.whenNotMatched.push(newStep);
    } else if (branchName === 'loopSteps') {
      step.loopSteps = step.loopSteps || [];
      step.loopSteps.push(newStep);
    } else if (branchName === 'defaultSteps') {
      step.defaultSteps = step.defaultSteps || [];
      step.defaultSteps.push(newStep);
    }

    const finalPlan = setListByPath(updatedPlan, parentPath, list);
    
    setCurrentPlan(finalPlan);
    setSelectedRef({ listPath: childPath, index: childList.length });
    syncRawDsl(finalPlan);
    onShowMessage(`已成功在 ${branchName === 'whenMatched' ? '命中' : branchName === 'whenNotMatched' ? '未命中' : '循环'} 分支下添加步骤`);
  };

  const handleDeleteStep = () => {
    if (!currentPlan || !selectedRef) return;
    if (!confirm('确认删除当前步骤吗？')) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    
    list.splice(selectedRef.index, 1);
    
    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    
    // Default select root
    if (finalPlan.steps && finalPlan.steps.length > 0) {
      setSelectedRef({ listPath: 'steps', index: 0 });
    } else {
      setSelectedRef(null);
    }

    syncRawDsl(finalPlan);
    onShowMessage('选中的步骤已成功删除');
  };

  const handleDuplicateStep = () => {
    if (!currentPlan || !selectedRef) return;
    
    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const source = list[selectedRef.index];

    if (!source) return;

    const copy = JSON.parse(JSON.stringify(source)) as Step;
    copy.name = `${copy.name || '步骤'} 副本`;
    
    list.splice(selectedRef.index + 1, 0, copy);

    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    setSelectedRef({ listPath: selectedRef.listPath, index: selectedRef.index + 1 });
    
    syncRawDsl(finalPlan);
    onShowMessage('步骤副本已成功复制到下方');
  };

  const handleMoveStep = (from: { listPath: string; index: number }, to: { listPath: string; index: number }) => {
    if (!currentPlan || !from || !to) return;
    if (from.listPath !== to.listPath || from.index === to.index) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, from.listPath);
    
    const [item] = list.splice(from.index, 1);
    list.splice(to.index, 0, item);

    const finalPlan = setListByPath(updatedPlan, from.listPath, list);
    setCurrentPlan(finalPlan);
    setSelectedRef({ listPath: to.listPath, index: to.index });
    
    syncRawDsl(finalPlan);
    onShowMessage('步骤顺序已更新');
  };

  // OCR Branch Cases Mutators
  const handleAddOcrBranch = () => {
    const step = getSelectedStep();
    if (!step || step.kind !== StepKind.OcrSwitch || !currentPlan || !selectedRef) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const target = list[selectedRef.index];

    target.ocrBranches = target.ocrBranches || [];
    target.ocrBranches.push(createDefaultOcrBranchCase(`分支 ${target.ocrBranches.length + 1}`));

    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    syncRawDsl(finalPlan);
    onShowMessage('已成功添加一个 OCR 文字判断分支');
  };

  const handleUpdateOcrBranchField = (branchIdx: number, field: string, value: any) => {
    const step = getSelectedStep();
    if (!step || step.kind !== StepKind.OcrSwitch || !currentPlan || !selectedRef) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const target = list[selectedRef.index];
    const branch = target.ocrBranches?.[branchIdx];

    if (!branch) return;

    if (field.startsWith('region.')) {
      const rKey = field.split('.')[1];
      branch.region = branch.region || { left: 0, top: 0, width: 0, height: 0 };
      (branch.region as any)[rKey] = parseInt(value, 10) || 0;
    } else {
      (branch as any)[field] = value;
    }

    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    syncRawDsl(finalPlan);
  };

  const handleDeleteOcrBranch = (branchIdx: number) => {
    const step = getSelectedStep();
    if (!step || step.kind !== StepKind.OcrSwitch || !currentPlan || !selectedRef) return;
    if (!confirm('确认删除此 OCR 文字判断分支吗？')) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const target = list[selectedRef.index];

    target.ocrBranches = target.ocrBranches || [];
    target.ocrBranches.splice(branchIdx, 1);

    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    syncRawDsl(finalPlan);
    
    if (ocrCanvasTarget === `branch:${branchIdx}`) {
      setOcrCanvasTarget('main');
    }
    onShowMessage('OCR 判断分支已删除');
  };

  const handleAddStepToOcrBranch = (branchIdx: number) => {
    const step = getSelectedStep();
    if (!step || step.kind !== StepKind.OcrSwitch || !currentPlan || !selectedRef) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const target = list[selectedRef.index];
    const branch = target.ocrBranches?.[branchIdx];

    if (!branch) return;

    branch.steps = branch.steps || [];
    const newStep = createDefaultStep(`步骤 ${branch.steps.length + 1}`);
    branch.steps.push(newStep);

    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    
    const childPath = `${selectedRef.listPath}.${selectedRef.index}.ocrBranches.${branchIdx}.steps`;
    setSelectedRef({ listPath: childPath, index: branch.steps.length - 1 });
    
    syncRawDsl(finalPlan);
    onShowMessage('已在选中的 OCR 分支添加子步骤');
  };

  const handleAddHitTapToOcrBranch = (branchIdx: number) => {
    const step = getSelectedStep();
    if (!step || step.kind !== StepKind.OcrSwitch || !currentPlan || !selectedRef) return;

    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const target = list[selectedRef.index];
    const branch = target.ocrBranches?.[branchIdx];

    if (!branch) return;

    branch.steps = branch.steps || [];
    // Hits useLastOcrMatchPoint to tap coordinate result
    const hitTap = {
      ...createDefaultStep('点击命中'),
      kind: StepKind.Tap,
      useLastOcrMatchPoint: true
    };
    branch.steps.push(hitTap);

    const finalPlan = setListByPath(updatedPlan, selectedRef.listPath, list);
    setCurrentPlan(finalPlan);
    
    const childPath = `${selectedRef.listPath}.${selectedRef.index}.ocrBranches.${branchIdx}.steps`;
    setSelectedRef({ childPath, index: branch.steps.length - 1 } as any);
    
    syncRawDsl(finalPlan);
    onShowMessage('已追加一键点击命中步骤 (使用 OCR 识别框的中心点)');
  };

  // Accessibility autofill action bounds helper
  const handleAutofillFromNode = (node: AccessibilityNode, targetType: 'region' | 'tap' | 'find') => {
    if (!currentPlan || !selectedRef || !node.bounds) return;

    const bounds = node.bounds;
    const updatedPlan = JSON.parse(JSON.stringify(currentPlan)) as Plan;
    const list = getListByPath(updatedPlan, selectedRef.listPath);
    const target = list[selectedRef.index];

    if (!target) return;

    if (targetType === 'region') {
      if (target.kind === StepKind.OcrSwitch && ocrCanvasTarget !== 'main') {
        const branchIndex = parseInt(ocrCanvasTarget.split(':')[1], 10);
        target.ocrBranches = target.ocrBranches || [];
        if (target.ocrBranches[branchIndex]) {
          target.ocrBranches[branchIndex].region = { ...bounds };
        }
      } else {
        target.region = { ...bounds };
      }
      onShowMessage('已从选中的节点自动填充范围边界');
    } else if (targetType === 'tap') {
      const centerX = Math.round(bounds.left + bounds.width / 2);
      const centerY = Math.round(bounds.top + bounds.height / 2);
      target.x = centerX;
      target.y = centerY;
      onShowMessage(`已计算并填充该节点中心点击点: (${centerX}, ${centerY})`);
    } else if (targetType === 'find') {
      target.findClassName = node.className || '';
      target.findText = node.text || node.contentDescription || '';
      onShowMessage('已自动将节点特征类名与标签属性写入条件');
    }

    setCurrentPlan(updatedPlan);
    syncRawDsl(updatedPlan);
  };

  // Drag & drop sorting details helper
  const handleDragStart = (e: React.DragEvent, refStr: string) => {
    e.dataTransfer.setData('text/plain', refStr);
  };

  const handleDrop = (e: React.DragEvent, toRefStr: string) => {
    e.preventDefault();
    const fromRefStr = e.dataTransfer.getData('text/plain');
    if (!fromRefStr || fromRefStr === toRefStr) return;

    const fromParts = fromRefStr.split('|');
    const toParts = toRefStr.split('|');

    const from = { listPath: fromParts[0], index: parseInt(fromParts[1], 10) };
    const to = { listPath: toParts[0], index: parseInt(toParts[1], 10) };

    handleMoveStep(from, to);
  };

  const handleDragOver = (e: React.DragEvent) => {
    e.preventDefault();
  };

  // Helper variables for coordinates scaling calculations
  const calculateImgScale = () => {
    if (!shotImgRef.current) return { x: 1, y: 1 };
    const img = shotImgRef.current;
    if (!img.naturalWidth || !img.clientWidth) return { x: 1, y: 1 };
    return {
      x: img.clientWidth / img.naturalWidth,
      y: img.clientHeight / img.naturalHeight
    };
  };

  const scale = calculateImgScale();

  // Selected step kind options lookup
  const currentStep = getSelectedStep();

  return (
    <div className="flex flex-col lg:flex-row h-screen overflow-hidden bg-[#020617] text-slate-200 font-sans">
      {/* Mobile Header Toolbar */}
      <div className="lg:hidden flex items-center justify-between px-4 py-3 bg-[#0f172a] border-b border-slate-800 shrink-0">
        <div className="flex items-center gap-2">
          <button
            onClick={() => setDrawerOpen(true)}
            className="p-1.5 hover:bg-slate-800 rounded-lg text-slate-300 active:bg-slate-700 transition"
          >
            <Menu className="h-5 w-5" />
          </button>
          <span className="font-bold text-slate-100 tracking-tight text-sm">FlowBot 远程编辑器</span>
        </div>
        <div className="flex items-center gap-2">
          <button 
            onClick={onNavigateToLogs} 
            className="px-2.5 py-1 text-xs font-semibold bg-slate-800 hover:bg-slate-700 text-slate-200 rounded-lg transition"
          >
            日志
          </button>
          <button
            disabled={saving || !currentPlan}
            onClick={handleSavePlan}
            className="px-2.5 py-1 text-xs font-semibold bg-sky-600 hover:bg-sky-500 disabled:opacity-50 text-slate-950 rounded-lg transition"
          >
            {saving ? '保存中...' : '保存'}
          </button>
        </div>
      </div>

      {/* Persistent Left Sidebar for Desktops / Slide drawer on Mobiles */}
      <AnimatePresence>
        {(drawerOpen || !false /* Always visible in desktop lg */) && (
          <div className={`
            fixed lg:static inset-y-0 left-0 z-40 w-80 lg:w-72 bg-[#0f172a] border-r border-slate-800 flex flex-col shadow-xl lg:shadow-none transition-transform duration-300 transform
            ${drawerOpen ? 'translate-x-0' : '-translate-x-full lg:translate-x-0'}
          `}>
            {/* Sidebar header */}
            <div className="p-4 border-b border-slate-800 flex items-center justify-between shrink-0 bg-[#0d1527]">
              <div className="flex items-center gap-2">
                <Compass className="text-sky-400 h-5 w-5 animate-pulse" />
                <h1 className="font-black text-slate-100 tracking-tight text-base">FlowBot <span className="text-sky-400 font-light">远程编辑</span></h1>
              </div>
              <button
                onClick={() => setDrawerOpen(false)}
                className="lg:hidden p-1 hover:bg-slate-800 rounded-lg text-slate-400 hover:text-slate-200"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            {/* Sidebar quick tools */}
            <div className="p-4 border-b border-slate-800 shrink-0 grid grid-cols-2 gap-2 bg-[#0f172a]">
              <button
                onClick={handleCreatePlan}
                className="inline-flex items-center justify-center gap-1.5 py-2 px-3 bg-sky-600 hover:bg-sky-500 text-slate-950 font-bold rounded-xl text-xs transition cursor-pointer"
              >
                <Plus className="h-3.5 w-3.5" />
                新建流程
              </button>
              <button
                onClick={handleRefresh}
                className="inline-flex items-center justify-center gap-1.5 py-2 px-3 border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 font-bold rounded-xl text-xs transition cursor-pointer"
              >
                <RefreshCw className="h-3.5 w-3.5" />
                刷新
              </button>
            </div>

            {/* Flows selection List scroll container */}
            <div className="flex-1 overflow-y-auto p-3 space-y-1">
              <span className="text-[10px] font-extrabold text-slate-500 tracking-wider uppercase block px-2 mb-2">我的自动化流程</span>
              {plans.map(p => {
                const isActive = p.id === currentPlanId;
                return (
                  <div
                    key={p.id}
                    onClick={() => handleSelectPlan(p.id!)}
                    className={`
                      group p-3 rounded-xl border cursor-pointer select-none transition-all duration-200 flex items-start gap-3
                      ${isActive 
                        ? 'bg-sky-950/30 border-sky-500/40 text-sky-400 shadow-sm' 
                        : 'bg-[#0f172a]/40 border-slate-800/80 hover:border-slate-700 text-slate-400 hover:text-slate-200'
                      }
                    `}
                  >
                    <Folder className={`h-4 w-4 shrink-0 mt-0.5 ${isActive ? 'text-sky-400' : 'text-slate-500 group-hover:text-slate-400'}`} />
                    <div className="min-w-0 flex-1">
                      <b className="text-xs font-extrabold tracking-tight block truncate mb-0.5">{p.name}</b>
                      <div className="flex items-center gap-1.5 text-[10px] text-slate-500 font-medium font-mono">
                        <span>{p.stepCount ?? 0} 个步骤</span>
                        {p.hasScreenshot && (
                          <>
                            <span>•</span>
                            <span className="text-sky-400 font-semibold">有截图</span>
                          </>
                        )}
                      </div>
                    </div>
                  </div>
                );
              })}
              {plans.length === 0 && !loading && (
                <div className="text-center p-6 bg-slate-900/40 border border-dashed border-slate-800 rounded-2xl">
                  <span className="text-xs text-slate-500 block mb-1">暂无流程数据</span>
                  <button onClick={handleCreatePlan} className="text-[11px] font-bold text-sky-400 hover:underline">点击新建</button>
                </div>
              )}
            </div>

            {/* Sidebar sticky footer */}
            <div className="p-4 border-t border-slate-800 bg-[#0d1527] shrink-0">
              <button
                onClick={onNavigateToLogs}
                className="w-full inline-flex items-center justify-center gap-1.5 py-2 px-3 border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 font-bold rounded-xl text-xs transition cursor-pointer"
              >
                <FileText className="h-3.5 w-3.5 text-slate-500" />
                查看历史执行日志
              </button>
            </div>
          </div>
        )}
      </AnimatePresence>

      {/* Main editor Stage view workspace */}
      <div className="flex-1 min-w-0 flex flex-col overflow-hidden bg-[#020617]">
        {!currentPlan ? (
          <div className="flex-1 flex flex-col items-center justify-center p-8 text-center bg-slate-950/20">
            <Layers className="text-slate-700 h-16 w-16 mb-4 animate-bounce" />
            <h2 className="text-lg font-bold text-slate-300">请选择或新建一个流程</h2>
            <p className="text-sm text-slate-500 max-w-sm mt-2 leading-relaxed">
              请从左侧列表点选目标流程开始远程编辑工作，或点击“新建流程”来开始。
            </p>
          </div>
        ) : (
          <>
            {/* Editor Active Header */}
            <div className="bg-[#0f172a] border-b border-slate-800 px-6 py-4 flex flex-col sm:flex-row sm:items-center justify-between gap-4 shrink-0 z-10">
              <div className="min-w-0">
                <div className="flex items-center gap-2 mb-1">
                  <h2 className="text-lg font-extrabold text-slate-100 tracking-tight truncate">
                    {currentPlan.name}
                  </h2>
                  <span className={`px-2 py-0.5 text-[10px] font-extrabold rounded-md ${
                    editorMode === 'advanced' 
                      ? 'bg-rose-950/40 text-rose-400 border border-rose-500/20' 
                      : 'bg-emerald-950/40 text-emerald-400 border border-emerald-500/20'
                  }`}>
                    {editorMode === 'advanced' ? '高级 DSL 模式' : '普通可视化模式'}
                  </span>
                </div>
                <div className="flex items-center gap-x-3 text-xs text-slate-500 font-mono">
                  <span className="font-semibold">{countSteps(currentPlan.steps || [])} 个步骤</span>
                  <span>•</span>
                  <span>{currentPlan.screenshotImagePath ? '有流程画布截图' : '无截图'}</span>
                </div>
              </div>

              <div className="flex flex-wrap items-center gap-2.5">
                <button
                  onClick={handleToggleMode}
                  className="inline-flex items-center gap-1.5 py-2 px-3 border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 font-bold rounded-xl text-xs transition cursor-pointer"
                  title="切换高级代码视图模式与可视化流程模式"
                >
                  {editorMode === 'easy' ? <Cpu className="h-3.5 w-3.5" /> : <Eye className="h-3.5 w-3.5" />}
                  {editorMode === 'easy' ? '切换高级模式' : '切回可视化'}
                </button>
                
                {/* Save button visible on desktop headers */}
                <button
                  disabled={saving}
                  onClick={handleSavePlan}
                  className="hidden sm:inline-flex items-center gap-1.5 py-2 px-4 bg-sky-600 hover:bg-sky-500 text-slate-950 font-bold rounded-xl text-xs transition cursor-pointer"
                >
                  <Save className={`h-3.5 w-3.5 ${saving ? 'animate-spin' : ''}`} />
                  {saving ? '保存中...' : '保存流程'}
                </button>
              </div>
            </div>

            {/* Workbench split-panel */}
            <div className="flex-1 overflow-hidden flex flex-col md:flex-row gap-4 p-4">
              
              {/* Easy Mode columns workspace */}
              {editorMode === 'easy' ? (
                <>
                  {/* Visual canvas Column */}
                  <div className="flex-1 bg-[#0f172a] border border-slate-800 rounded-2xl flex flex-col overflow-hidden shadow-sm">
                    {/* Panel Canvas control Header */}
                    <div className="px-5 py-3.5 border-b border-slate-800 flex flex-col sm:flex-row sm:items-center justify-between gap-3 bg-slate-950/40 shrink-0">
                      <div>
                        <h3 className="text-sm font-bold text-slate-200">页面捕获与定位</h3>
                        <p className="text-[11px] text-slate-500 leading-none mt-0.5 font-mono">点选或框选写入控件坐标数据</p>
                      </div>
                      
                      <div className="flex flex-wrap items-center gap-1.5">
                        <button
                          onClick={handleLoadAccessibilityTree}
                          disabled={loadingNodeTree}
                          className="inline-flex items-center gap-1 py-1.5 px-2.5 border border-slate-800 bg-slate-900 hover:bg-slate-800 disabled:opacity-50 text-slate-300 font-bold rounded-lg text-xs transition cursor-pointer"
                        >
                          <Layers className={`h-3 w-3 ${loadingNodeTree ? 'animate-pulse' : ''}`} />
                          {loadingNodeTree ? '正在获取...' : '节点树'}
                        </button>
                        <button
                          onClick={handleCaptureScreen}
                          disabled={capturing}
                          className="inline-flex items-center gap-1 py-1.5 px-2.5 border border-slate-800 bg-slate-900 hover:bg-slate-800 disabled:opacity-50 text-slate-300 font-bold rounded-lg text-xs transition cursor-pointer"
                        >
                          <Camera className={`h-3 w-3 ${capturing ? 'animate-spin' : ''}`} />
                          手机投屏
                        </button>
                        <label className="inline-flex items-center gap-1 py-1.5 px-2.5 border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 font-bold rounded-lg text-xs transition cursor-pointer">
                          <Upload className="h-3 w-3" />
                          上传
                          <input
                            type="file"
                            accept="image/*"
                            onChange={handleUploadScreenshot}
                            className="hidden"
                          />
                        </label>
                      </div>
                    </div>

                    {/* Target Selector Toolbar (visible only on OcrSwitch type steps) */}
                    <div className="px-5 py-2.5 border-b border-slate-850 bg-slate-950/20 shrink-0 flex items-center justify-between gap-4 text-xs font-semibold">
                      <span className="text-slate-400 font-medium truncate flex items-center gap-1">
                        <Crosshair className="h-3.5 w-3.5 text-sky-400 shrink-0" />
                        {currentStep ? (
                          currentStep.kind === StepKind.Tap 
                            ? '拖拽或点击截图修改点击中心点坐标' 
                            : currentStep.kind === StepKind.Swipe 
                              ? '拖拽按住滑动写入起点与终点矢量线' 
                              : `拖选写入 ${ocrCanvasTarget === 'main' ? '主候选区' : '判断分支'}`
                        ) : '请先在右侧选择任意步骤，然后操作本画布'}
                      </span>

                      {/* OCR Switches candidate target regions tags group */}
                      {currentStep && currentStep.kind === StepKind.OcrSwitch && (
                        <div className="flex p-0.5 bg-slate-950 border border-slate-850 rounded-lg shrink-0">
                          <button
                            onClick={() => setOcrCanvasTarget('main')}
                            className={`px-2.5 py-1 text-[11px] font-bold rounded-md transition ${
                              ocrCanvasTarget === 'main' 
                                ? 'bg-slate-800 text-sky-400 shadow-sm' 
                                : 'text-slate-400 hover:text-slate-200'
                            }`}
                          >
                            候选区
                          </button>
                          {(currentStep.ocrBranches || []).map((b, bIdx) => (
                            <button
                              key={bIdx}
                              onClick={() => setOcrCanvasTarget(`branch:${bIdx}`)}
                              className={`px-2.5 py-1 text-[11px] font-bold rounded-md transition ${
                                ocrCanvasTarget === `branch:${bIdx}`
                                  ? 'bg-sky-600 text-slate-950 shadow-sm font-extrabold' 
                                  : 'text-slate-400 hover:text-slate-200'
                              }`}
                            >
                              {b.name || `分支 ${bIdx + 1}`}
                            </button>
                          ))}
                        </div>
                      )}
                    </div>

                    {/* Canvas frame background checkered */}
                    <div className="flex-1 overflow-auto bg-[#020617] relative p-4 flex items-start justify-center min-h-[300px] selection:bg-transparent select-none">
                      
                      {/* Split view accessibility Node Tree Visualizer pane */}
                      {showNodeTree && accessibilityRoot && (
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
                          
                          {/* Flat list list scrolling */}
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
                      )}

                      {currentPlan.screenshotImagePath ? (
                        <div className="relative inline-block border-4 border-slate-800 shadow-2xl rounded-2xl overflow-hidden bg-slate-900/10">
                          {/* Background Screen Image */}
                          <img
                            ref={shotImgRef}
                            src={`/api/plans/${encodeURIComponent(currentPlanId)}/screenshot?v=${shotVersion}`}
                            alt="流程视图捕获图"
                            onLoad={() => setShotVersion(prev => prev + 0)} // triggers re-render coordinates calc on load
                            className="max-w-[360px] md:max-w-[420px] max-h-[640px] block pointer-events-none rounded-lg"
                          />

                          {/* SVG / Div Interaction overlay portal */}
                          <div
                            ref={overlayRef}
                            onPointerDown={handleCanvasPointerDown}
                            onPointerMove={handleCanvasPointerMove}
                            onPointerUp={handleCanvasPointerUp}
                            className="absolute inset-0 z-10 cursor-crosshair active:cursor-grabbing touch-none"
                          >
                            {/* SVG Shapes Canvas Overlay */}
                            <svg className="absolute inset-0 w-full h-full pointer-events-none">
                              {/* Draw active accessibility hovered node preview limits */}
                              {activeCanvasNode && activeCanvasNode.bounds && (
                                <rect
                                  x={activeCanvasNode.bounds.left * scale.x}
                                  y={activeCanvasNode.bounds.top * scale.y}
                                  width={activeCanvasNode.bounds.width * scale.x}
                                  height={activeCanvasNode.bounds.height * scale.y}
                                  fill="rgba(59, 130, 246, 0.1)"
                                  stroke="#3b82f6"
                                  strokeWidth="2"
                                  strokeDasharray="4 2"
                                />
                              )}

                              {/* Selected Step limits overlays */}
                              {currentStep && (
                                <>
                                  {/* Visual coordinates rectangles limits */}
                                  {(currentStep.kind === StepKind.Text || currentStep.kind === StepKind.Repeat) && currentStep.region && (
                                    <g>
                                      <rect
                                        x={currentStep.region.left * scale.x}
                                        y={currentStep.region.top * scale.y}
                                        width={currentStep.region.width * scale.x}
                                        height={currentStep.region.height * scale.y}
                                        fill="rgba(16, 185, 129, 0.12)"
                                        stroke="#10b981"
                                        strokeWidth="2"
                                      />
                                      <text
                                        x={currentStep.region.left * scale.x + 4}
                                        y={currentStep.region.top * scale.y + 14}
                                        fill="#065f46"
                                        fontSize="10"
                                        fontWeight="bold"
                                        className="bg-white"
                                      >
                                        候选区 ({currentStep.region.left},{currentStep.region.top})
                                      </text>
                                    </g>
                                  )}

                                  {/* OCR switches ranges visual limits */}
                                  {currentStep.kind === StepKind.OcrSwitch && (
                                    <g>
                                      {/* Main expected coordinates box bounds */}
                                      {currentStep.region && (
                                        <rect
                                          x={currentStep.region.left * scale.x}
                                          y={currentStep.region.top * scale.y}
                                          width={currentStep.region.width * scale.x}
                                          height={currentStep.region.height * scale.y}
                                          fill={ocrCanvasTarget === 'main' ? "rgba(245, 158, 11, 0.15)" : "rgba(100, 116, 139, 0.05)"}
                                          stroke={ocrCanvasTarget === 'main' ? "#f59e0b" : "#64748b"}
                                          strokeWidth={ocrCanvasTarget === 'main' ? "2.5" : "1"}
                                        />
                                      )}

                                      {/* Each branch visual coordinates bounds */}
                                      {(currentStep.ocrBranches || []).map((branch, bIdx) => {
                                        if (!branch.region) return null;
                                        const isTarget = ocrCanvasTarget === `branch:${bIdx}`;
                                        return (
                                          <g key={bIdx}>
                                            <rect
                                              x={branch.region.left * scale.x}
                                              y={branch.region.top * scale.y}
                                              width={branch.region.width * scale.x}
                                              height={branch.region.height * scale.y}
                                              fill={isTarget ? "rgba(37, 99, 235, 0.15)" : "rgba(100, 116, 139, 0.05)"}
                                              stroke={isTarget ? "#2563eb" : "#94a3b8"}
                                              strokeWidth={isTarget ? "2.5" : "1"}
                                            />
                                            <text
                                              x={branch.region.left * scale.x + 4}
                                              y={branch.region.top * scale.y + 14}
                                              fill={isTarget ? "#1e40af" : "#475569"}
                                              fontSize="9"
                                              fontWeight="bold"
                                            >
                                              分支 {branch.name || bIdx + 1}
                                            </text>
                                          </g>
                                        );
                                      })}
                                    </g>
                                  )}

                                  {/* Draw clicking target point markers */}
                                  {currentStep.kind === StepKind.Tap && (
                                    <g>
                                      <circle
                                        cx={(currentStep.x || 0) * scale.x}
                                        cy={(currentStep.y || 0) * scale.y}
                                        r="12"
                                        fill="rgba(244, 63, 94, 0.2)"
                                        stroke="#f43f5e"
                                        strokeWidth="2.5"
                                      />
                                      <circle
                                        cx={(currentStep.x || 0) * scale.x}
                                        cy={(currentStep.y || 0) * scale.y}
                                        r="2"
                                        fill="#f43f5e"
                                      />
                                      <text
                                        x={(currentStep.x || 0) * scale.x + 16}
                                        y={(currentStep.y || 0) * scale.y + 4}
                                        fill="#9f1239"
                                        fontSize="10"
                                        fontWeight="bold"
                                        className="bg-white/80 p-0.5 rounded px-1 shadow-sm"
                                      >
                                        点击点 ({currentStep.x || 0}, {currentStep.y || 0})
                                      </text>
                                    </g>
                                  )}

                                  {/* Draw swipe path visual vectors lines */}
                                  {currentStep.kind === StepKind.Swipe && (
                                    <g>
                                      {/* Start node */}
                                      <circle
                                        cx={(currentStep.startX || 0) * scale.x}
                                        cy={(currentStep.startY || 0) * scale.y}
                                        r="8"
                                        fill="rgba(185, 119, 20, 0.15)"
                                        stroke="#d97706"
                                        strokeWidth="2"
                                      />
                                      <text
                                        x={(currentStep.startX || 0) * scale.x + 10}
                                        y={(currentStep.startY || 0) * scale.y + 4}
                                        fill="#92400e"
                                        fontSize="9"
                                        fontWeight="bold"
                                      >
                                        起点 ({currentStep.startX || 0}, {currentStep.startY || 0})
                                      </text>

                                      {/* Path Vector line arrow */}
                                      <line
                                        x1={(currentStep.startX || 0) * scale.x}
                                        y1={(currentStep.startY || 0) * scale.y}
                                        x2={(currentStep.endX || 0) * scale.x}
                                        y2={(currentStep.endY || 0) * scale.y}
                                        stroke="#d97706"
                                        strokeWidth="3.5"
                                        strokeDasharray="4 2"
                                      />

                                      {/* End node */}
                                      <circle
                                        cx={(currentStep.endX || 0) * scale.x}
                                        cy={(currentStep.endY || 0) * scale.y}
                                        r="8"
                                        fill="rgba(185, 119, 20, 0.15)"
                                        stroke="#d97706"
                                        strokeWidth="2"
                                      />
                                      <text
                                        x={(currentStep.endX || 0) * scale.x + 10}
                                        y={(currentStep.endY || 0) * scale.y + 4}
                                        fill="#92400e"
                                        fontSize="9"
                                        fontWeight="bold"
                                      >
                                        终点 ({currentStep.endX || 0}, {currentStep.endY || 0})
                                      </text>
                                    </g>
                                  )}
                                </>
                              )}
                            </svg>
                          </div>
                        </div>
                      ) : (
                        <div className="text-center p-10 max-w-sm my-auto bg-[#0f172a] rounded-3xl border border-slate-800 shadow-md">
                          <ImageIcon className="text-slate-700 h-12 w-12 mx-auto mb-4 animate-pulse" />
                          <h4 className="font-extrabold text-slate-200 text-sm">流程画布无可用截图</h4>
                          <p className="text-xs text-slate-400 mt-2 leading-relaxed font-sans">
                            可通过上传本地图片或点击上方“手机投屏”来捕获真机当前界面，投屏功能需要 FlowBot 在移动端后台处于运行状态。
                          </p>
                        </div>
                      )}
                    </div>
                  </div>

                  {/* Visual Step Tree column */}
                  <div className="w-full md:w-80 lg:w-96 bg-[#0f172a] border border-slate-800 rounded-2xl flex flex-col overflow-hidden shadow-sm shrink-0">
                    <div className="px-5 py-4 border-b border-slate-800 flex items-center justify-between shrink-0 bg-slate-950/40">
                      <div>
                        <h3 className="text-sm font-bold text-slate-200">流程结构树</h3>
                        <p className="text-[11px] text-slate-500 leading-none mt-0.5 font-mono">支持拖拽改变执行次序</p>
                      </div>
                      <button
                        onClick={handleAddRootStep}
                        className="inline-flex items-center gap-1 py-1.5 px-3 bg-sky-600 hover:bg-sky-500 text-slate-950 font-bold rounded-xl text-xs transition cursor-pointer"
                      >
                        <Plus className="h-3.5 w-3.5" />
                        添加步骤
                      </button>
                    </div>

                    <div className="flex-1 overflow-y-auto p-4 space-y-4 bg-slate-950/20 select-none">
                      {/* Recursive Tree renderer root */}
                      <div className="space-y-4">
                        {renderReactStepTree(currentPlan.steps || [], 'steps', '主干工作流')}
                      </div>
                    </div>
                  </div>
                </>
              ) : (
                /* Advanced DSL source text area editor workspace */
                <div className="flex-1 bg-[#0f172a] border border-slate-800 rounded-2xl flex flex-col overflow-hidden shadow-sm">
                  <div className="px-5 py-3.5 border-b border-slate-800 flex flex-col sm:flex-row sm:items-center justify-between gap-3 bg-slate-950/40 shrink-0">
                    <div>
                      <h3 className="text-sm font-bold text-slate-200">Advanced FlowBot DSL Code</h3>
                      <p className="text-[11px] text-slate-500 leading-none mt-0.5 font-mono">面向高级开发者，直接维护设备运行脚本源码</p>
                    </div>
                    
                    <div className="flex items-center gap-1.5">
                      <button
                        onClick={handleFormatDsl}
                        className="inline-flex items-center gap-1 py-1.5 px-3 border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 font-bold rounded-lg text-xs transition cursor-pointer"
                      >
                        <FileText className="h-3 w-3" />
                        格式化
                      </button>
                      <button
                        onClick={handleDownloadFbot}
                        className="inline-flex items-center gap-1 py-1.5 px-3 border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 font-bold rounded-lg text-xs transition cursor-pointer"
                      >
                        <Download className="h-3 w-3" />
                        导出 .fbot
                      </button>
                    </div>
                  </div>

                  <div className="flex-1 relative">
                    <textarea
                      value={dslSource}
                      onChange={(e) => setDslSource(e.target.value)}
                      placeholder="# 编写 FlowBot 高级运行脚本..."
                      className="absolute inset-0 w-full h-full p-5 font-mono text-xs bg-slate-950 text-slate-200 border-none resize-none focus:outline-none leading-relaxed"
                    />
                  </div>
                  
                  <div className="p-3 bg-[#0d1527] border-t border-slate-800 flex items-center justify-between text-xs text-slate-500 font-medium px-5 font-mono">
                    <span>支持拖入 .fbot 后缀的文件到此处载入代码</span>
                    <span>切回普通可视化时会对当前代码进行保存编译</span>
                  </div>
                </div>
              )}

            </div>
          </>
        )}
      </div>

      {/* Persistent Inspector Properties sidebar Panel */}
      {currentPlan && editorMode === 'easy' && (
        <aside className="w-full lg:w-96 bg-[#0f172a] border-t lg:border-t-0 lg:border-l border-slate-800 flex flex-col overflow-hidden shrink-0 h-[48vh] lg:h-screen">
          <div className="px-5 py-4 border-b border-slate-800 flex items-center justify-between bg-slate-950/40 shrink-0">
            <div className="flex items-center gap-2">
              <Settings className="text-sky-400 h-5 w-5" />
              <h2 className="font-extrabold text-slate-200 tracking-tight text-sm">参数属性控制</h2>
            </div>
            {currentStep && (
              <button
                onClick={handleDeleteStep}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 text-xs text-rose-400 bg-rose-950/30 hover:bg-rose-900/40 border border-rose-900/50 rounded-lg font-bold transition cursor-pointer"
              >
                <Trash2 className="h-3.5 w-3.5" />
                删除
              </button>
            )}
          </div>

          <div className="flex-1 overflow-y-auto p-5 space-y-5">
            {/* Display plan configurations general details when no step selected */}
            {!currentStep ? (
              <div className="space-y-4">
                <div className="bg-[#0d1527] p-4 border border-slate-850 rounded-2xl text-xs font-semibold text-slate-400 leading-relaxed font-mono">
                  提示: 可以在左侧步骤树中点击任意步骤卡片，来配置详细的点按/查找/多分支智能分支控制属性。
                </div>

                <span className="text-[10px] font-extrabold text-slate-500 tracking-wider uppercase block">流程基础元数据</span>
                <div className="space-y-4 bg-slate-950/30 p-4 rounded-2xl border border-slate-850">
                  <div className="space-y-1">
                    <label className="text-xs font-extrabold text-slate-500">流程名称</label>
                    <input
                      value={currentPlan.name || ''}
                      onChange={(e) => {
                        const val = e.target.value;
                        setCurrentPlan(prev => prev ? { ...prev, name: val } : null);
                        setPlans(prev => prev.map(p => p.id === currentPlanId ? { ...p, name: val } : p));
                      }}
                      className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3.5 py-2.5 focus:border-sky-500 focus:outline-none"
                    />
                  </div>

                  <div className="space-y-1">
                    <label className="text-xs font-extrabold text-slate-500">描述备注</label>
                    <textarea
                      value={currentPlan.description || ''}
                      onChange={(e) => {
                        const val = e.target.value;
                        setCurrentPlan(prev => prev ? { ...prev, description: val } : null);
                      }}
                      className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl p-3.5 focus:border-sky-500 focus:outline-none min-h-[100px]"
                    />
                  </div>
                </div>
              </div>
            ) : (
              /* Display selected step detailed fields form */
              <div className="space-y-5">
                <div className="space-y-1">
                  <label className="text-xs font-extrabold text-slate-500">步骤层级路径</label>
                  <input
                    readOnly
                    value={describePath(selectedRef!.listPath, selectedRef!.index)}
                    className="w-full text-[11px] font-mono text-slate-400 bg-slate-950 border border-slate-800 rounded-xl px-3.5 py-2.5 select-all focus:outline-none"
                  />
                </div>

                <div className="space-y-1">
                  <label className="text-xs font-extrabold text-slate-500">步骤名称</label>
                  <input
                    value={currentStep.name || ''}
                    onChange={(e) => handleUpdateStepField('name', e.target.value)}
                    className="w-full text-xs font-extrabold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3.5 py-2.5 focus:border-sky-500 focus:outline-none"
                  />
                </div>

                <div className="space-y-1">
                  <label className="text-xs font-extrabold text-slate-500">执行动作类型</label>
                  <select
                    value={currentStep.kind}
                    onChange={(e) => handleUpdateStepField('kind', parseInt(e.target.value, 10))}
                    className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-2.5 focus:border-sky-500 focus:outline-none cursor-pointer"
                  >
                    {bootstrap?.stepKinds.map(opt => {
                      // Custom override displays for ocr points matched clicks
                      let disp = opt.display;
                      if (opt.value === StepKind.Tap && currentStep.useLastOcrMatchPoint) {
                        disp = '点击命中 (智能)';
                      }
                      return (
                        <option key={opt.value} value={opt.value}>{disp}</option>
                      );
                    })}
                  </select>
                </div>

                {/* Coordinates Limits fields based on selected step kind type */}
                {/* 1. Region limit coordinate selectors for Text/Repeat/Ocr/Find */}
                {(currentStep.kind === StepKind.Text || 
                  currentStep.kind === StepKind.Repeat || 
                  currentStep.kind === StepKind.FindTap || 
                  currentStep.kind === StepKind.OcrSwitch) && (
                  <div className="space-y-3 bg-slate-950/40 p-4 border border-slate-850 rounded-2xl">
                    <span className="text-[10px] font-black text-slate-500 tracking-wider uppercase block mb-1">
                      识别候选区域框
                    </span>
                    <div className="grid grid-cols-2 gap-3">
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">Left</label>
                        <input
                          type="number"
                          value={currentStep.region?.left ?? 0}
                          onChange={(e) => handleUpdateStepField('region.left', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">Top</label>
                        <input
                          type="number"
                          value={currentStep.region?.top ?? 0}
                          onChange={(e) => handleUpdateStepField('region.top', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">Width</label>
                        <input
                          type="number"
                          value={currentStep.region?.width ?? 0}
                          onChange={(e) => handleUpdateStepField('region.width', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">Height</label>
                        <input
                          type="number"
                          value={currentStep.region?.height ?? 0}
                          onChange={(e) => handleUpdateStepField('region.height', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none"
                        />
                      </div>
                    </div>
                  </div>
                )}

                {/* 2. Text expectation filters for Text / Repeat kinds */}
                {(currentStep.kind === StepKind.Text || currentStep.kind === StepKind.Repeat) && (
                  <div className="space-y-3">
                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">识别期望文本内容</label>
                      <input
                        value={currentStep.expectedText || ''}
                        onChange={(e) => handleUpdateStepField('expectedText', e.target.value)}
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3.5 py-2.5 focus:border-sky-500 focus:outline-none"
                      />
                    </div>
                    
                    <div className="grid grid-cols-2 gap-3">
                      <div className="space-y-1">
                        <label className="text-xs font-extrabold text-slate-500">获取文本方式</label>
                        <select
                          value={currentStep.recognitionMode ?? 0}
                          onChange={(e) => handleUpdateStepField('recognitionMode', parseInt(e.target.value, 10))}
                          className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-2.5 focus:border-sky-500 focus:outline-none cursor-pointer"
                        >
                          {bootstrap?.recognitionModes.map(opt => (
                            <option key={opt.value} value={opt.value}>{opt.display}</option>
                          ))}
                        </select>
                      </div>

                      <div className="space-y-1">
                        <label className="text-xs font-extrabold text-slate-500">匹配校验方式</label>
                        <select
                          value={currentStep.matchMode ?? 0}
                          onChange={(e) => handleUpdateStepField('matchMode', parseInt(e.target.value, 10))}
                          className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-2.5 focus:border-sky-500 focus:outline-none cursor-pointer"
                        >
                          {bootstrap?.matchModes.map(opt => (
                            <option key={opt.value} value={opt.value}>{opt.display}</option>
                          ))}
                        </select>
                      </div>
                    </div>
                  </div>
                )}

                {/* 3. Tap kind coordinates details */}
                {currentStep.kind === StepKind.Tap && (
                  <div className="grid grid-cols-2 gap-3 bg-slate-950/40 p-4 border border-slate-850 rounded-2xl">
                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">点击 X 坐标</label>
                      <input
                        type="number"
                        disabled={currentStep.useLastOcrMatchPoint}
                        value={currentStep.x ?? 0}
                        onChange={(e) => handleUpdateStepField('x', parseInt(e.target.value, 10) || 0)}
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none disabled:opacity-50 font-mono"
                      />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">点击 Y 坐标</label>
                      <input
                        type="number"
                        disabled={currentStep.useLastOcrMatchPoint}
                        value={currentStep.y ?? 0}
                        onChange={(e) => handleUpdateStepField('y', parseInt(e.target.value, 10) || 0)}
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none disabled:opacity-50 font-mono"
                      />
                    </div>
                    {currentStep.useLastOcrMatchPoint && (
                      <div className="col-span-2 text-[10px] text-amber-500 font-semibold mt-1 font-mono">
                        智能模式: 执行时会自动点击上一步 OCR 文字命中的锚定中心位置。
                      </div>
                    )}
                  </div>
                )}

                {/* 4. Swipe vector controls fields */}
                {currentStep.kind === StepKind.Swipe && (
                  <div className="bg-slate-950/40 p-4 border border-slate-850 rounded-2xl space-y-3">
                    <span className="text-[10px] font-black text-slate-500 tracking-wider uppercase block">
                      滑动路线控制矢量
                    </span>
                    <div className="grid grid-cols-2 gap-3">
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">StartX 起点</label>
                        <input
                          type="number"
                          value={currentStep.startX ?? 0}
                          onChange={(e) => handleUpdateStepField('startX', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none font-mono"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">StartY 起点</label>
                        <input
                          type="number"
                          value={currentStep.startY ?? 0}
                          onChange={(e) => handleUpdateStepField('startY', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none font-mono"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">EndX 终点</label>
                        <input
                          type="number"
                          value={currentStep.endX ?? 0}
                          onChange={(e) => handleUpdateStepField('endX', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none font-mono"
                        />
                      </div>
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">EndY 终点</label>
                        <input
                          type="number"
                          value={currentStep.endY ?? 0}
                          onChange={(e) => handleUpdateStepField('endY', parseInt(e.target.value, 10) || 0)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none font-mono"
                        />
                      </div>
                    </div>
                  </div>
                )}

                {/* 5. Repeat limits controls */}
                {currentStep.kind === StepKind.Repeat && (
                  <div className="grid grid-cols-2 gap-3 bg-slate-950/40 p-4 border border-slate-850 rounded-2xl">
                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">最大循环次数</label>
                      <input
                        type="number"
                        value={currentStep.maxAttempts ?? 5}
                        onChange={(e) => handleUpdateStepField('maxAttempts', parseInt(e.target.value, 10) || 1)}
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none font-mono"
                      />
                    </div>
                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">检测间隔 (ms)</label>
                      <input
                        type="number"
                        value={currentStep.intervalMilliseconds ?? 800}
                        onChange={(e) => handleUpdateStepField('intervalMilliseconds', parseInt(e.target.value, 10) || 100)}
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:border-sky-500 focus:outline-none font-mono"
                      />
                    </div>
                  </div>
                )}

                {/* 6. FindTap custom properties fields */}
                {currentStep.kind === StepKind.FindTap && (
                  <div className="space-y-3 bg-slate-950/40 p-4 border border-slate-850 rounded-2xl">
                    <span className="text-[10px] font-black text-slate-500 tracking-wider uppercase block">
                      页面节点查找器特征
                    </span>
                    
                    <div className="space-y-1">
                      <label className="text-[10px] font-bold text-slate-500">查找文本获取源</label>
                      <select
                        value={currentStep.recognitionMode ?? 0}
                        onChange={(e) => handleUpdateStepField('recognitionMode', parseInt(e.target.value, 10))}
                        className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2 py-1.5 focus:outline-none"
                      >
                        {bootstrap?.recognitionModes.map(opt => (
                          <option key={opt.value} value={opt.value}>{opt.display}</option>
                        ))}
                      </select>
                    </div>

                    <div className="space-y-1">
                      <label className="text-[10px] font-bold text-slate-500">无障碍类名 (ClassName)</label>
                      <input
                        value={currentStep.findClassName || ''}
                        onChange={(e) => handleUpdateStepField('findClassName', e.target.value)}
                        placeholder="例如: android.widget.TextView (可选)"
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:outline-none placeholder:text-slate-700"
                      />
                    </div>

                    <div className="space-y-1">
                      <label className="text-[10px] font-bold text-slate-500">标签文本/描述内容</label>
                      <input
                        value={currentStep.findText || ''}
                        onChange={(e) => handleUpdateStepField('findText', e.target.value)}
                        placeholder="例如: 确认提交按钮 (可选)"
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:outline-none placeholder:text-slate-700"
                      />
                    </div>

                    <div className="space-y-1">
                      <label className="text-[10px] font-bold text-slate-500">查找最大超时 (ms)</label>
                      <input
                        type="number"
                        value={currentStep.findTimeoutMilliseconds ?? 3000}
                        onChange={(e) => handleUpdateStepField('findTimeoutMilliseconds', parseInt(e.target.value, 10) || 500)}
                        className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2.5 py-1.5 focus:outline-none font-mono"
                      />
                    </div>
                  </div>
                )}

                {/* 7. OCR Switch multi-branch options sub-editors */}
                {currentStep.kind === StepKind.OcrSwitch && (
                  <div className="space-y-4">
                    <div className="p-3 bg-sky-950/20 border border-sky-900/40 rounded-xl text-[11px] font-medium text-sky-400 leading-normal font-mono">
                      根据顺序检查分支。文字一旦命中且边界与该分支设定的选定区域重叠率达阈值，就会触发对应分支步骤。
                    </div>

                    <div className="grid grid-cols-2 gap-3 bg-slate-950/40 p-3 border border-slate-850 rounded-xl">
                      <div className="space-y-1">
                        <label className="text-[10px] font-bold text-slate-500">重叠占比阈值(%)</label>
                        <input
                          type="number"
                          value={currentStep.overlapThresholdPercent ?? 70}
                          onChange={(e) => handleUpdateStepField('overlapThresholdPercent', parseInt(e.target.value, 10) || 10)}
                          className="w-full text-xs font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2 py-1 focus:outline-none font-mono"
                        />
                      </div>
                      <div className="flex items-center gap-1.5 pt-4">
                        <input
                          type="checkbox"
                          id="chkOcrDet"
                          checked={currentStep.useOcrDetection !== false}
                          onChange={(e) => handleUpdateStepField('useOcrDetection', e.target.checked)}
                          className="h-3.5 w-3.5 text-sky-400 border-slate-800 bg-slate-950 rounded cursor-pointer"
                        />
                        <label htmlFor="chkOcrDet" className="text-[10px] font-bold text-slate-400 cursor-pointer select-none">
                          启用文本 DET 分解
                        </label>
                      </div>
                    </div>

                    <div className="flex items-center justify-between gap-2">
                      <span className="text-[10px] font-extrabold text-slate-500 uppercase">
                        判断分支设置 ({(currentStep.ocrBranches || []).length})
                      </span>
                      <button
                        onClick={handleAddOcrBranch}
                        className="px-2 py-1 border border-slate-800 text-sky-400 hover:bg-slate-900 text-[10px] font-bold rounded-lg transition cursor-pointer"
                      >
                        + 增加分支
                      </button>
                    </div>

                    <div className="space-y-3">
                      {(currentStep.ocrBranches || []).map((branch, bIdx) => (
                        <div key={bIdx} className="p-3 bg-slate-950/30 border border-slate-850 rounded-2xl relative space-y-3">
                          <button
                            onClick={() => handleDeleteOcrBranch(bIdx)}
                            className="absolute top-2.5 right-2.5 text-slate-500 hover:text-rose-400 transition"
                            title="删除此分支"
                          >
                            <Trash2 className="h-3.5 w-3.5" />
                          </button>
                          
                          <div className="grid grid-cols-2 gap-2 pr-6">
                            <div className="space-y-1">
                              <label className="text-[9px] font-bold text-slate-500">分支命名</label>
                              <input
                                value={branch.name || ''}
                                onChange={(e) => handleUpdateOcrBranchField(bIdx, 'name', e.target.value)}
                                className="w-full text-[11px] font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded px-1.5 py-1"
                              />
                            </div>
                            <div className="space-y-1">
                              <label className="text-[9px] font-bold text-slate-500">匹配校验</label>
                              <select
                                value={branch.matchMode ?? 0}
                                onChange={(e) => handleUpdateOcrBranchField(bIdx, 'matchMode', parseInt(e.target.value, 10))}
                                className="w-full text-[11px] bg-slate-950 border border-slate-800 text-slate-200 rounded px-1 py-1"
                              >
                                {bootstrap?.matchModes.map(opt => (
                                  <option key={opt.value} value={opt.value}>{opt.display}</option>
                                ))}
                              </select>
                            </div>
                          </div>

                          <div className="space-y-1">
                            <label className="text-[9px] font-bold text-slate-500">匹配期望文本内容</label>
                            <input
                              value={branch.expectedText || ''}
                              onChange={(e) => handleUpdateOcrBranchField(bIdx, 'expectedText', e.target.value)}
                              className="w-full text-[11px] font-extrabold bg-slate-950 border border-slate-800 text-slate-200 rounded px-1.5 py-1"
                            />
                          </div>

                          <div className="grid grid-cols-4 gap-1.5">
                            <div className="space-y-1">
                              <label className="text-[9px] font-bold text-slate-500 text-center block">L</label>
                              <input
                                type="number"
                                value={branch.region?.left ?? 0}
                                onChange={(e) => handleUpdateOcrBranchField(bIdx, 'region.left', e.target.value)}
                                className="w-full text-[10px] font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded px-1 py-0.5 text-center font-mono"
                              />
                            </div>
                            <div className="space-y-1">
                              <label className="text-[9px] font-bold text-slate-500 text-center block">T</label>
                              <input
                                type="number"
                                value={branch.region?.top ?? 0}
                                onChange={(e) => handleUpdateOcrBranchField(bIdx, 'region.top', e.target.value)}
                                className="w-full text-[10px] font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded px-1 py-0.5 text-center font-mono"
                              />
                            </div>
                            <div className="space-y-1">
                              <label className="text-[9px] font-bold text-slate-500 text-center block">W</label>
                              <input
                                type="number"
                                value={branch.region?.width ?? 0}
                                onChange={(e) => handleUpdateOcrBranchField(bIdx, 'region.width', e.target.value)}
                                className="w-full text-[10px] font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded px-1 py-0.5 text-center font-mono"
                              />
                            </div>
                            <div className="space-y-1">
                              <label className="text-[9px] font-bold text-slate-500 text-center block">H</label>
                              <input
                                type="number"
                                value={branch.region?.height ?? 0}
                                onChange={(e) => handleUpdateOcrBranchField(bIdx, 'region.height', e.target.value)}
                                className="w-full text-[10px] font-bold bg-slate-950 border border-slate-800 text-slate-200 rounded px-1 py-0.5 text-center font-mono"
                              />
                            </div>
                          </div>

                          <div className="flex gap-1.5 flex-wrap pt-1.5 border-t border-slate-800">
                            <button
                              onClick={() => handleAddStepToOcrBranch(bIdx)}
                              className="px-1.5 py-1 text-[10px] font-bold bg-slate-800 hover:bg-slate-700 text-slate-300 rounded transition cursor-pointer"
                            >
                              + 分支步骤
                            </button>
                            <button
                              onClick={() => handleAddHitTapToOcrBranch(bIdx)}
                              className="px-1.5 py-1 text-[10px] font-bold bg-sky-950/40 hover:bg-sky-900/50 text-sky-400 rounded border border-sky-900/50 transition cursor-pointer"
                              title="在此分支下添加一个智能点击上一步命中坐标的Tap动作"
                            >
                              + 点击命中
                            </button>
                          </div>
                        </div>
                      ))}
                    </div>
                  </div>
                )}

                {/* 8. Sound (Tone) settings */}
                {currentStep.kind === StepKind.Tone && (
                  <div className="grid grid-cols-2 gap-3 bg-slate-950/40 p-4 border border-slate-850 rounded-2xl">
                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">系统提示音类型</label>
                      <select
                        value={currentStep.toneKind ?? 0}
                        onChange={(e) => handleUpdateStepField('toneKind', parseInt(e.target.value, 10))}
                        className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2 py-1.5 focus:outline-none"
                      >
                        {bootstrap?.toneKinds.map(opt => (
                          <option key={opt.value} value={opt.value}>{opt.display}</option>
                        ))}
                      </select>
                    </div>

                    <div className="space-y-1">
                      <label className="text-xs font-extrabold text-slate-500">是否使用扬声器</label>
                      <select
                        value={String(currentStep.useSystemTone ?? true)}
                        onChange={(e) => handleUpdateStepField('useSystemTone', e.target.value === 'true')}
                        className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2 py-1.5 focus:outline-none"
                      >
                        <option value="true">使用</option>
                        <option value="false">静音</option>
                      </select>
                    </div>
                  </div>
                )}

                {/* 9. Vibrate vibrators settings */}
                {currentStep.kind === StepKind.Vibrate && (
                  <div className="space-y-1 bg-slate-950/40 p-4 border border-slate-850 rounded-2xl">
                    <label className="text-xs font-extrabold text-slate-500">设备震动节奏方式</label>
                    <select
                      value={currentStep.vibrationPattern ?? 0}
                      onChange={(e) => handleUpdateStepField('vibrationPattern', parseInt(e.target.value, 10))}
                      className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-lg px-2 py-1.5 focus:outline-none"
                    >
                      {bootstrap?.vibrationPatterns.map(opt => (
                        <option key={opt.value} value={opt.value}>{opt.display}</option>
                      ))}
                    </select>
                  </div>
                )}

                {/* Common parameters duration speed */}
                <div className="space-y-1">
                  <label className="text-xs font-extrabold text-slate-500">
                    当前动作耗时 / 延时时间 (ms)
                  </label>
                  <input
                    type="number"
                    value={currentStep.durationMilliseconds ?? 300}
                    onChange={(e) => handleUpdateStepField('durationMilliseconds', parseInt(e.target.value, 10) || 100)}
                    className="w-full text-xs font-extrabold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3.5 py-2.5 focus:border-sky-500 focus:outline-none font-mono"
                  />
                </div>

                {/* Step Action bottom row panel */}
                <div className="grid grid-cols-2 gap-3 pt-4 border-t border-slate-800">
                  <button
                    disabled={testingStep}
                    onClick={handleTestStep}
                    className="inline-flex items-center justify-center gap-1.5 py-2.5 px-3 bg-sky-600 hover:bg-sky-500 disabled:opacity-50 text-slate-950 font-extrabold rounded-xl text-xs shadow-md shadow-sky-600/10 cursor-pointer"
                    title="在手机真机上立即测试运行当前步骤"
                  >
                    <Play className="h-3.5 w-3.5" />
                    手机单步测试
                  </button>

                  <button
                    onClick={handleDuplicateStep}
                    className="inline-flex items-center justify-center gap-1.5 py-2.5 px-3 border border-slate-850 bg-slate-900 hover:bg-slate-800 text-slate-300 font-extrabold rounded-xl text-xs shadow-sm cursor-pointer"
                  >
                    <Copy className="h-3.5 w-3.5" />
                    复制本步骤
                  </button>
                </div>
              </div>
            )}
          </div>
        </aside>
      )}
    </div>
  );

  // Helper custom step detail text lines
  function getStepSummaryLabel(step: Step): string {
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
    return `延时延迟时间: ${step.durationMilliseconds || 300} ms`;
  }

  // Recursive visualization elements renderer
  function renderReactStepTree(steps: Step[], listPath: string, titleLabel: string): React.ReactNode {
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
          className="space-y-2.5 pl-2 border-l-2 border-slate-850 ml-1.5"
        >
          {steps.map((step, idx) => {
            const refStr = `${listPath}|${idx}`;
            const isActive = selectedRef && selectedRef.listPath === listPath && selectedRef.index === idx;
            
            // Recurse nesting layers triggers
            let nestedTrees: React.ReactNode[] = [];
            
            if (step.kind === StepKind.Text) {
              nestedTrees.push(renderReactStepTree(step.whenMatched || [], `${listPath}.${idx}.whenMatched`, '命中分支 (MATCHED)'));
              nestedTrees.push(renderReactStepTree(step.whenNotMatched || [], `${listPath}.${idx}.whenNotMatched`, '未命中分支 (MISSED)'));
            } else if (step.kind === StepKind.Repeat) {
              nestedTrees.push(renderReactStepTree(step.loopSteps || [], `${listPath}.${idx}.loopSteps`, '循环体步骤 (LOOP)'));
            } else if (step.kind === StepKind.OcrSwitch) {
              (step.ocrBranches || []).forEach((branch, bIdx) => {
                nestedTrees.push(renderReactStepTree(branch.steps || [], `${listPath}.${idx}.ocrBranches.${bIdx}.steps`, `分支: ${branch.name || bIdx + 1}`));
              });
              nestedTrees.push(renderReactStepTree(step.defaultSteps || [], `${listPath}.${idx}.defaultSteps`, 'OCR 缺省分支 (DEFAULT)'));
            }

            // Quick lookup of steps display labels
            const getTypeName = (k: number) => {
              if (k === StepKind.Tap && step.useLastOcrMatchPoint) return '点击命中';
              return bootstrap?.stepKinds.find(x => x.value === k)?.display || '未知类型';
            };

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
                      : 'bg-slate-900/50 border-slate-850 hover:border-slate-750 text-slate-400 hover:text-slate-200 shadow-sm'
                    }
                  `}
                >
                  <div className="flex justify-between items-center gap-2 mb-1.5 font-sans">
                    <span className="font-extrabold tracking-tight truncate flex items-center gap-1">
                      <span className="text-[10px] text-slate-400 font-bold bg-slate-950 rounded w-4 h-4 inline-flex items-center justify-center font-mono">
                        {idx + 1}
                      </span>
                      {step.name || '未命名步骤'}
                    </span>
                    <span className="text-[10px] font-extrabold text-slate-400 bg-slate-950 px-1.5 py-0.5 rounded font-mono">
                      {getTypeName(step.kind)}
                    </span>
                  </div>

                  <p className="text-[11px] text-slate-500 font-medium truncate mb-2 leading-none font-sans">
                    {getStepSummaryLabel(step)}
                  </p>

                  {/* Inline nested creation action overlays */}
                  {partsDepth(listPath) < 3 && (
                    <div className="flex items-center gap-1.5 flex-wrap pt-2 border-t border-slate-850">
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
                {nestedTrees.length > 0 && (
                  <div className="space-y-3 pl-3">
                    {nestedTrees}
                  </div>
                )}
              </div>
            );
          })}
          {steps.length === 0 && (
            <div className="text-center p-3.5 bg-slate-950/10 rounded-xl text-slate-500 text-xs border border-dashed border-slate-850 font-mono">
              暂无分支步骤
            </div>
          )}
        </div>
      </div>
    );
  }

  // Calculate nested levels depth parts
  function partsDepth(path: string): number {
    return path.split('.').filter(p => ['whenMatched', 'whenNotMatched', 'loopSteps', 'defaultSteps', 'steps'].includes(p)).length + 1;
  }
}
