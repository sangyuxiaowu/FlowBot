import React, { useState } from 'react';
import { motion, AnimatePresence } from 'motion/react';
import { 
  X, Plus, Code, HelpCircle, Pointer, RefreshCw, ArrowLeftRight, Play, 
  Volume2, Activity, Search, FileText, Settings, Compass, ChevronRight, Layers,
  Crosshair, Scan, Smartphone, CornerDownLeft, VolumeX
} from 'lucide-react';
import { Step, StepKind, BootstrapInfo, OcrBranchCase } from '../types';
import { apiService } from '../apiService';

interface InsertStepModalProps {
  isOpen: boolean;
  onClose: () => void;
  onInsert: (code: string) => void;
  bootstrap: BootstrapInfo | null;
  currentPlanId?: string;
  shotVersion?: number;
  onCaptureScreenshot?: () => Promise<void>;
}

export function InsertStepModal({ 
  isOpen, onClose, onInsert, bootstrap, currentPlanId, shotVersion, onCaptureScreenshot 
}: InsertStepModalProps) {
  const [selectedKind, setSelectedKind] = useState<StepKind>(StepKind.Tap);
  const [name, setName] = useState('点击操作');
  const [isGenerating, setIsGenerating] = useState(false);

  // Common fields state
  const [x, setX] = useState<number>(400);
  const [y, setY] = useState<number>(800);
  const [useLastOcrMatchPoint, setUseLastOcrMatchPoint] = useState(false);

  const [startX, setStartX] = useState<number>(500);
  const [startY, setStartY] = useState<number>(1500);
  const [endX, setEndX] = useState<number>(500);
  const [endY, setEndY] = useState<number>(500);
  const [duration, setDuration] = useState<number>(300);

  const [expectedText, setExpectedText] = useState('');
  const [matchMode, setMatchMode] = useState<number>(0);
  const [recognitionMode, setRecognitionMode] = useState<number>(0);
  const [regionLeft, setRegionLeft] = useState<number>(0);
  const [regionTop, setRegionTop] = useState<number>(0);
  const [regionWidth, setRegionWidth] = useState<number>(300);
  const [regionHeight, setRegionHeight] = useState<number>(120);

  const [maxAttempts, setMaxAttempts] = useState<number>(5);
  const [intervalMs, setIntervalMs] = useState<number>(800);

  const [findClassName, setFindClassName] = useState('');
  const [findText, setFindText] = useState('');
  const [findTimeout, setFindTimeout] = useState<number>(3000);

  const [useSystemTone, setUseSystemTone] = useState(true);
  const [toneKind, setToneKind] = useState<number>(0);
  const [vibrationPattern, setVibrationPattern] = useState<number>(0);
  const [packageName, setPackageName] = useState('com.android.settings');
  const [intentAction, setIntentAction] = useState('');
  const [intentDataUri, setIntentDataUri] = useState('');
  const [systemKeyKind, setSystemKeyKind] = useState<number>(0);
  const [mediaMuted, setMediaMuted] = useState(true);

  // OcrSwitch branch lists
  const [ocrBranches, setOcrBranches] = useState<OcrBranchCase[]>([
    {
      name: '命中分支1',
      expectedText: '确定',
      matchMode: 0,
      region: { left: 100, top: 200, width: 200, height: 80 },
      steps: []
    }
  ]);

  // OcrSwitch default steps states
  const [enableDefaultStep, setEnableDefaultStep] = useState<boolean>(true);
  const [defaultStepKind, setDefaultStepKind] = useState<number>(StepKind.Delay);
  const [defaultStepDelay, setDefaultStepDelay] = useState<number>(500);
  const [defaultStepTapX, setDefaultStepTapX] = useState<number>(400);
  const [defaultStepTapY, setDefaultStepTapY] = useState<number>(800);
  const [defaultStepTapUseOcr, setDefaultStepTapUseOcr] = useState<boolean>(false);

  const addOcrBranch = () => {
    setOcrBranches([
      ...ocrBranches,
      {
        name: `命中分支${ocrBranches.length + 1}`,
        expectedText: '',
        matchMode: 0,
        region: { left: 0, top: 0, width: 200, height: 80 },
        steps: []
      }
    ]);
  };

  const removeOcrBranch = (index: number) => {
    setOcrBranches(ocrBranches.filter((_, i) => i !== index));
  };

  const updateOcrBranch = (index: number, fields: Partial<OcrBranchCase>) => {
    setOcrBranches(ocrBranches.map((b, i) => i === index ? { ...b, ...fields } : b));
  };

  const updateOcrBranchRegion = (index: number, fields: { left?: number; top?: number; width?: number; height?: number }) => {
    setOcrBranches(ocrBranches.map((b, i) => i === index ? {
      ...b,
      region: { ...b.region, ...fields }
    } : b));
  };

  // Interactive coordinate/region picker states
  const [pickerMode, setPickerMode] = useState<{
    type: 'point' | 'region' | 'swipe';
    title: string;
    onSelect: (data: { x?: number; y?: number; startX?: number; startY?: number; endX?: number; endY?: number; left?: number; top?: number; width?: number; height?: number }) => void;
  } | null>(null);

  const [pickerDragState, setPickerDragState] = useState<{
    start: { x: number; y: number };
    last: { x: number; y: number };
  } | null>(null);

  const [pickerRefreshKey, setPickerRefreshKey] = useState<number>(0);
  const pickerImgRef = React.useRef<HTMLImageElement>(null);

  const [localShotVersion, setLocalShotVersion] = useState<number>(shotVersion || Date.now());
  const [isRefreshingScreenshot, setIsRefreshingScreenshot] = useState<boolean>(false);

  React.useEffect(() => {
    if (shotVersion) {
      setLocalShotVersion(shotVersion);
    }
  }, [shotVersion]);

  const handlePickerRefreshScreenshot = async () => {
    if (!currentPlanId) return;
    setIsRefreshingScreenshot(true);
    try {
      if (onCaptureScreenshot) {
        await onCaptureScreenshot();
      } else {
        await apiService.captureScreenshot(currentPlanId);
      }
      setLocalShotVersion(Date.now());
    } catch (err) {
      console.error('Failed to capture screenshot in picker:', err);
    } finally {
      setIsRefreshingScreenshot(false);
    }
  };

  const handleStartPointPicker = (title: string, onSelect: (data: { x?: number; y?: number }) => void) => {
    setPickerMode({
      type: 'point',
      title,
      onSelect: (res) => onSelect({ x: res.x, y: res.y })
    });
    setPickerDragState(null);
  };

  const handleStartSwipePicker = (title: string, onSelect: (data: { startX?: number; startY?: number; endX?: number; endY?: number }) => void) => {
    setPickerMode({
      type: 'swipe',
      title,
      onSelect: (res) => onSelect({ startX: res.startX, startY: res.startY, endX: res.endX, endY: res.endY })
    });
    setPickerDragState(null);
  };

  const handleStartRegionPicker = (title: string, onSelect: (data: { left?: number; top?: number; width?: number; height?: number }) => void) => {
    setPickerMode({
      type: 'region',
      title,
      onSelect: (res) => onSelect({ left: res.left, top: res.top, width: res.width, height: res.height })
    });
    setPickerDragState(null);
  };

  const handlePickerPointerDown = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!pickerImgRef.current || !pickerMode) return;
    e.preventDefault();
    const img = pickerImgRef.current;
    const rect = img.getBoundingClientRect();
    
    const scaleX = img.naturalWidth / rect.width;
    const scaleY = img.naturalHeight / rect.height;
    
    const clickX = Math.round((e.clientX - rect.left) * scaleX);
    const clickY = Math.round((e.clientY - rect.top) * scaleY);
    
    const point = {
      x: Math.max(0, Math.min(img.naturalWidth, clickX)),
      y: Math.max(0, Math.min(img.naturalHeight, clickY))
    };

    setPickerDragState({
      start: point,
      last: point
    });

    if (e.currentTarget) {
      e.currentTarget.setPointerCapture(e.pointerId);
    }
  };

  const handlePickerPointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!pickerDragState || !pickerImgRef.current || !pickerMode) return;
    
    const img = pickerImgRef.current;
    const rect = img.getBoundingClientRect();
    
    const scaleX = img.naturalWidth / rect.width;
    const scaleY = img.naturalHeight / rect.height;
    
    const clickX = Math.round((e.clientX - rect.left) * scaleX);
    const clickY = Math.round((e.clientY - rect.top) * scaleY);
    
    const point = {
      x: Math.max(0, Math.min(img.naturalWidth, clickX)),
      y: Math.max(0, Math.min(img.naturalHeight, clickY))
    };

    setPickerDragState(prev => prev ? { ...prev, last: point } : null);
  };

  const handlePickerPointerUp = (e: React.PointerEvent<HTMLDivElement>) => {
    if (!pickerDragState || !pickerMode) return;
    
    const { start, last } = pickerDragState;
    setPickerDragState(null);

    if (pickerMode.type === 'point') {
      pickerMode.onSelect({ x: start.x, y: start.y });
      setPickerMode(null);
    } else if (pickerMode.type === 'swipe') {
      pickerMode.onSelect({ startX: start.x, startY: start.y, endX: last.x, endY: last.y });
      setPickerMode(null);
    } else {
      const left = Math.min(start.x, last.x);
      const top = Math.min(start.y, last.y);
      const width = Math.abs(start.x - last.x);
      const height = Math.abs(start.y - last.y);

      if (width > 5 && height > 5) {
        pickerMode.onSelect({ left, top, width, height });
        setPickerMode(null);
      }
    }
  };

  const getPickerScale = () => {
    if (!pickerImgRef.current) return { x: 1, y: 1 };
    const img = pickerImgRef.current;
    const rect = img.getBoundingClientRect();
    if (!img.naturalWidth || !rect.width) return { x: 1, y: 1 };
    return {
      x: rect.width / img.naturalWidth,
      y: rect.height / img.naturalHeight
    };
  };

  const pickerScale = getPickerScale();

  const handleKindSelect = (kind: StepKind) => {
    setSelectedKind(kind);
    switch (kind) {
      case StepKind.Tap:
        setName('点击操作');
        break;
      case StepKind.Swipe:
        setName('滑动操作');
        break;
      case StepKind.Delay:
        setName('延时等待');
        break;
      case StepKind.FindTap:
        setName('查找控件并点击');
        break;
      case StepKind.Text:
        setName('文字识别分支判定');
        break;
      case StepKind.Repeat:
        setName('循环执行');
        break;
      case StepKind.Tone:
        setName('播放音效');
        break;
      case StepKind.Vibrate:
        setName('设备振动');
        break;
      case StepKind.OcrSwitch:
        setName('OCR多分支判断');
        break;
      case StepKind.LaunchApp:
        setName('启动应用');
        break;
      case StepKind.SystemKey:
        setName('发送系统按键');
        break;
      case StepKind.MediaMute:
        setName('系统媒体静音');
        break;
    }
  };

  const generateAndInsert = async () => {
    setIsGenerating(true);
    try {
      // 1. Construct the step object based on selected step kind
      const step: Step = {
        name,
        kind: selectedKind,
      };

      if (selectedKind === StepKind.Tap) {
        step.x = x;
        step.y = y;
        step.useLastOcrMatchPoint = useLastOcrMatchPoint;
      } else if (selectedKind === StepKind.Swipe) {
        step.startX = startX;
        step.startY = startY;
        step.endX = endX;
        step.endY = endY;
        step.durationMilliseconds = duration;
      } else if (selectedKind === StepKind.Delay) {
        step.durationMilliseconds = duration;
      } else if (selectedKind === StepKind.FindTap) {
        step.findClassName = findClassName || undefined;
        step.findText = findText || undefined;
        step.findTimeoutMilliseconds = findTimeout;
      } else if (selectedKind === StepKind.Text) {
        step.expectedText = expectedText;
        step.matchMode = matchMode;
        step.recognitionMode = recognitionMode;
        step.region = { left: regionLeft, top: regionTop, width: regionWidth, height: regionHeight };
        // Add a placeholder inner tap step inside branches so generated code is fully functional
        step.whenMatched = [
          {
            name: '点击命中点',
            kind: StepKind.Tap,
            x: 0,
            y: 0,
            useLastOcrMatchPoint: true
          }
        ];
        step.whenNotMatched = [
          {
            name: '延时备用',
            kind: StepKind.Delay,
            durationMilliseconds: 1000
          }
        ];
      } else if (selectedKind === StepKind.Repeat) {
        step.maxAttempts = maxAttempts;
        step.intervalMilliseconds = intervalMs;
        // Add placeholder sub step
        step.loopSteps = [
          {
            name: '循环操作',
            kind: StepKind.Tap,
            x: 500,
            y: 1000
          }
        ];
      } else if (selectedKind === StepKind.Tone) {
        step.useSystemTone = useSystemTone;
        step.toneKind = toneKind;
      } else if (selectedKind === StepKind.Vibrate) {
        step.vibrationPattern = vibrationPattern;
      } else if (selectedKind === StepKind.OcrSwitch) {
        step.region = { left: regionLeft, top: regionTop, width: regionWidth, height: regionHeight };
        step.overlapThresholdPercent = 70;
        step.useOcrDetection = true;
        // Set configured branches, add a simple placeholder step inside branches
        step.ocrBranches = ocrBranches.map(b => ({
          ...b,
          steps: [
            {
              name: '命中处理',
              kind: StepKind.Tap,
              x: 0,
              y: 0,
              useLastOcrMatchPoint: true
            }
          ]
        }));
        if (enableDefaultStep) {
          if (defaultStepKind === StepKind.Delay) {
            step.defaultSteps = [
              {
                name: '无一命中默认延迟处理',
                kind: StepKind.Delay,
                durationMilliseconds: defaultStepDelay
              }
            ];
          } else if (defaultStepKind === StepKind.Tap) {
            step.defaultSteps = [
              {
                name: '无一命中默认点击处理',
                kind: StepKind.Tap,
                x: defaultStepTapX,
                y: defaultStepTapY,
                useLastOcrMatchPoint: defaultStepTapUseOcr
              }
            ];
          } else {
            step.defaultSteps = [];
          }
        } else {
          step.defaultSteps = [];
        }
      } else if (selectedKind === StepKind.LaunchApp) {
        step.packageName = packageName;
        step.intentAction = intentAction || undefined;
        step.intentDataUri = intentDataUri || undefined;
      } else if (selectedKind === StepKind.SystemKey) {
        step.systemKeyKind = systemKeyKind;
      } else if (selectedKind === StepKind.MediaMute) {
        step.mediaMuted = mediaMuted;
      }

      // 2. Render plan DSL on the server
      const fullDsl = await apiService.renderExchange({
        name: 'temp_visual_plan',
        steps: [step]
      });

      // 3. Extract the inner step DSL code block
      const lines = fullDsl.split('\n');
      const codeLines: string[] = [];
      let insideFlow = false;
      let braceCount = 0;

      for (let line of lines) {
        const trimmed = line.trim();
        if (trimmed.startsWith('//')) continue;
        
        if (!insideFlow) {
          if (trimmed.startsWith('flow main(') || trimmed.startsWith('flow main {') || trimmed.includes('flow main')) {
            insideFlow = true;
          }
          continue;
        }

        // Robustly count open and close braces
        const openBraces = (line.match(/\{/g) || []).length;
        const closeBraces = (line.match(/\}/g) || []).length;
        braceCount += openBraces - closeBraces;
        if (braceCount < 0) {
          break;
        }

        // De-indent by 2 spaces/1 tab
        let processedLine = line;
        if (line.startsWith('  ')) {
          processedLine = line.substring(2);
        } else if (line.startsWith('\t')) {
          processedLine = line.substring(1);
        }
        codeLines.push(processedLine);
      }

      let stepCode = codeLines.join('\n').trim();
      if (!stepCode) {
        // Fallback generator in case of parsing mishap
        stepCode = `// 无法从服务器渲染，使用基础 fallback\n${JSON.stringify(step, null, 2)}`;
      }

      onInsert(stepCode);
      onClose();
    } catch (err: any) {
      console.error(err);
      alert('渲染步骤 DSL 失败: ' + (err.message || err));
    } finally {
      setIsGenerating(false);
    }
  };

  const stepKindsMeta = [
    { kind: StepKind.Tap, label: '点击坐标 (Tap)', icon: Pointer, desc: '点击屏幕指定坐标或最后OCR匹配位置' },
    { kind: StepKind.Swipe, label: '滑动屏幕 (Swipe)', icon: ArrowLeftRight, desc: '模拟屏幕滑动手势' },
    { kind: StepKind.Delay, label: '等待延时 (Delay)', icon: Play, desc: '流程暂停等待指定的毫秒数' },
    { kind: StepKind.FindTap, label: '控件查找 (FindTap)', icon: Search, desc: '通过文本或类名查找节点并执行点击' },
    { kind: StepKind.Text, label: 'OCR 单文字判定 (Text)', icon: FileText, desc: '对屏幕特定区域进行识别和条件匹配' },
    { kind: StepKind.OcrSwitch, label: 'OCR 多分支多判定 (OcrSwitch)', icon: Layers, desc: '识别多个区域文本或同一区域多个文本分支' },
    { kind: StepKind.Repeat, label: '循环结构 (Repeat)', icon: RefreshCw, desc: '重复执行子步骤直至达到条件或最大上限' },
    { kind: StepKind.Tone, label: '播音效 (Tone)', icon: Volume2, desc: '通过蜂鸣器播放设备提示音' },
    { kind: StepKind.Vibrate, label: '震动器 (Vibrate)', icon: Activity, desc: '触发设备马达按特定节奏振动' },
    { kind: StepKind.LaunchApp, label: '启动应用 (LaunchApp)', icon: Smartphone, desc: '根据包名拉起应用，并可附带 Intent 参数' },
    { kind: StepKind.SystemKey, label: '系统按键 (SystemKey)', icon: CornerDownLeft, desc: '发送返回、桌面、最近任务、菜单等系统按键' },
    { kind: StepKind.MediaMute, label: '系统媒体静音 (MediaMute)', icon: VolumeX, desc: '媒体音量' }
  ];

  return (
    <AnimatePresence>
      {isOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          {/* Backdrop Overlay */}
          <motion.div
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            onClick={onClose}
            className="absolute inset-0 bg-slate-950/85 backdrop-blur-sm"
          />

          {/* Modal Container */}
          <motion.div
            initial={{ scale: 0.95, opacity: 0, y: 15 }}
            animate={{ scale: 1, opacity: 1, y: 0 }}
            exit={{ scale: 0.95, opacity: 0, y: 15 }}
            transition={{ type: 'spring', duration: 0.35 }}
            className="relative bg-[#0b1120] border border-slate-800/80 shadow-2xl rounded-3xl w-full max-w-4xl max-h-[85vh] flex flex-col overflow-hidden text-slate-200 z-10"
          >
            {/* Header */}
            <div className="px-6 py-4 border-b border-slate-800/60 flex items-center justify-between bg-slate-950/40">
              <div className="flex items-center gap-3">
                <div className="p-2.5 rounded-xl bg-sky-500/10 border border-sky-500/20 text-sky-400">
                  <Code className="h-5 w-5" />
                </div>
                <div>
                  <h3 className="font-extrabold text-slate-100 tracking-tight text-base">
                    可视化步骤插入向导
                  </h3>
                  <p className="text-[11px] text-slate-500 leading-none mt-0.5">
                    在当前编辑器光标位置插入可视配置的 DSL 代码片段
                  </p>
                </div>
              </div>
              <button
                onClick={onClose}
                className="p-1.5 hover:bg-slate-800/60 rounded-xl transition text-slate-400 hover:text-slate-200 cursor-pointer"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            {/* Split content body */}
            <div className="flex-1 flex overflow-hidden min-h-0">
              
              {/* Left sidebar: Step Kind selector */}
              <div className="w-1/3 border-r border-slate-800/60 overflow-y-auto p-4 space-y-2 bg-slate-950/20">
                <div className="text-[10px] font-black text-slate-500 tracking-wider uppercase px-2 py-1 font-mono">
                  选择步骤类型
                </div>
                {stepKindsMeta.map((item) => {
                  const IconComponent = item.icon;
                  const isSelected = selectedKind === item.kind;
                  return (
                    <button
                      key={item.kind}
                      onClick={() => handleKindSelect(item.kind)}
                      className={`w-full text-left p-3 rounded-2xl border transition flex items-start gap-3 cursor-pointer ${
                        isSelected 
                          ? 'bg-sky-600/10 border-sky-500/50 text-sky-200' 
                          : 'border-slate-800/40 hover:border-slate-700/60 bg-slate-900/20 text-slate-400 hover:text-slate-200'
                      }`}
                    >
                      <div className={`p-1.5 rounded-lg ${isSelected ? 'bg-sky-500/20 text-sky-400' : 'bg-slate-950/40'}`}>
                        <IconComponent className="h-4 w-4" />
                      </div>
                      <div className="min-w-0">
                        <div className="text-xs font-bold leading-tight">{item.label}</div>
                        <div className="text-[10px] opacity-70 leading-normal mt-1 truncate">{item.desc}</div>
                      </div>
                    </button>
                  );
                })}
              </div>

              {/* Right content: step properties form */}
              <div className="flex-1 overflow-y-auto p-6 space-y-5">
                <div className="text-[10px] font-black text-slate-500 tracking-wider uppercase font-mono">
                  配置参数 ({stepKindsMeta.find(x => x.kind === selectedKind)?.label})
                </div>

                {/* Step Name */}
                <div className="grid grid-cols-1 gap-1.5">
                  <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">步骤备注名称</label>
                  <input
                    type="text"
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                    placeholder="如: 点击同意协议"
                  />
                </div>

                <div className="border-t border-slate-800/50 my-4" />

                {/* DYNAMIC FIELDS BASED ON SELECTED STEP KIND */}
                
                {/* 1. TAP STEP */}
                {selectedKind === StepKind.Tap && (
                  <div className="space-y-4">
                    {currentPlanId && (
                      <div className="flex items-center justify-between bg-sky-950/20 border border-sky-900/40 rounded-xl px-3.5 py-2">
                        <span className="text-[11px] font-bold text-sky-400 font-mono">可视化定位辅助</span>
                        <button
                          type="button"
                          disabled={useLastOcrMatchPoint}
                          onClick={() => handleStartPointPicker('点击位置', (res) => {
                            if (res.x !== undefined) setX(res.x);
                            if (res.y !== undefined) setY(res.y);
                          })}
                          className="inline-flex items-center gap-1.5 py-1 px-2.5 border border-sky-800/40 bg-sky-950/40 hover:bg-sky-900/30 text-sky-400 font-bold rounded-lg text-[10px] transition cursor-pointer disabled:opacity-40"
                        >
                          <Crosshair className="h-3.5 w-3.5" />
                          在截图上点击拾取
                        </button>
                      </div>
                    )}
                    <div className="grid grid-cols-2 gap-4">
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">点击坐标 X (像素)</label>
                        <input
                          type="number"
                          value={x}
                          disabled={useLastOcrMatchPoint}
                          onChange={(e) => setX(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all disabled:opacity-40"
                        />
                      </div>
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">点击坐标 Y (像素)</label>
                        <input
                          type="number"
                          value={y}
                          disabled={useLastOcrMatchPoint}
                          onChange={(e) => setY(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all disabled:opacity-40"
                        />
                      </div>
                    </div>
                    <label className="flex items-center gap-2.5 bg-slate-950/30 border border-slate-800/60 p-3 rounded-2xl cursor-pointer hover:bg-slate-950/50 transition">
                      <input
                        type="checkbox"
                        checked={useLastOcrMatchPoint}
                        onChange={(e) => setUseLastOcrMatchPoint(e.target.checked)}
                        className="rounded bg-slate-900 border-slate-700 text-sky-500 focus:ring-0 cursor-pointer h-4 w-4"
                      />
                      <div>
                        <div className="text-xs font-bold text-slate-300">使用上一次 OCR 识别匹配的位置作为坐标</div>
                        <div className="text-[10px] text-slate-500 mt-0.5">常用于OCR条件匹配后直接点击识别出的文字中心点</div>
                      </div>
                    </label>
                  </div>
                )}

                {/* 2. SWIPE STEP */}
                {selectedKind === StepKind.Swipe && (
                  <div className="space-y-4">
                    {currentPlanId && (
                      <div className="flex flex-col gap-2 bg-sky-950/20 border border-sky-900/40 rounded-2xl p-3">
                        <div className="flex items-center justify-between">
                          <span className="text-[11px] font-black text-sky-400 font-mono tracking-wider">可视化定位辅助</span>
                          <span className="text-[10px] text-sky-500 font-mono">在截图上拖拽即可一次性完成</span>
                        </div>
                        <div className="flex flex-wrap gap-2 pt-1.5 border-t border-sky-900/20">
                          <button
                            type="button"
                            onClick={() => handleStartSwipePicker('拖拽划线拾取滑动轨迹', (res) => {
                              if (res.startX !== undefined) setStartX(res.startX);
                              if (res.startY !== undefined) setStartY(res.startY);
                              if (res.endX !== undefined) setEndX(res.endX);
                              if (res.endY !== undefined) setEndY(res.endY);
                            })}
                            className="flex-1 inline-flex items-center justify-center gap-1.5 py-1.5 px-3 border border-emerald-800/50 bg-emerald-950/40 hover:bg-emerald-900/40 text-emerald-400 font-bold rounded-xl text-xs transition cursor-pointer shadow-lg"
                          >
                            <ArrowLeftRight className="h-4 w-4" />
                            拖拽划线拾取轨迹 (一次性)
                          </button>
                        </div>
                        <div className="grid grid-cols-2 gap-2 mt-1">
                          <button
                            type="button"
                            onClick={() => handleStartPointPicker('滑动起点', (res) => {
                              if (res.x !== undefined) setStartX(res.x);
                              if (res.y !== undefined) setStartY(res.y);
                            })}
                            className="inline-flex items-center justify-center gap-1.5 py-1 px-2.5 border border-sky-800/30 bg-sky-950/20 hover:bg-sky-900/20 text-sky-400 font-medium rounded-lg text-[10px] transition cursor-pointer"
                          >
                            <Crosshair className="h-3 w-3" />
                            单独拾取起点
                          </button>
                          <button
                            type="button"
                            onClick={() => handleStartPointPicker('滑动终点', (res) => {
                              if (res.x !== undefined) setEndX(res.x);
                              if (res.y !== undefined) setEndY(res.y);
                            })}
                            className="inline-flex items-center justify-center gap-1.5 py-1 px-2.5 border border-sky-800/30 bg-sky-950/20 hover:bg-sky-900/20 text-sky-400 font-medium rounded-lg text-[10px] transition cursor-pointer"
                          >
                            <Crosshair className="h-3 w-3" />
                            单独拾取终点
                          </button>
                        </div>
                      </div>
                    )}
                    <div className="grid grid-cols-2 gap-4">
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">起点坐标 X</label>
                        <input
                          type="number"
                          value={startX}
                          onChange={(e) => setStartX(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        />
                      </div>
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">起点坐标 Y</label>
                        <input
                          type="number"
                          value={startY}
                          onChange={(e) => setStartY(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        />
                      </div>
                    </div>
                    <div className="grid grid-cols-2 gap-4">
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">终点坐标 X</label>
                        <input
                          type="number"
                          value={endX}
                          onChange={(e) => setEndX(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        />
                      </div>
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">终点坐标 Y</label>
                        <input
                          type="number"
                          value={endY}
                          onChange={(e) => setEndY(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        />
                      </div>
                    </div>
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">滑动持续时间 (毫秒)</label>
                      <input
                        type="number"
                        value={duration}
                        onChange={(e) => setDuration(Number(e.target.value))}
                        className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        placeholder="如: 300"
                      />
                    </div>
                  </div>
                )}

                {/* 3. DELAY STEP */}
                {selectedKind === StepKind.Delay && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">延迟等待时间 (毫秒)</label>
                      <input
                        type="number"
                        value={duration}
                        onChange={(e) => setDuration(Number(e.target.value))}
                        className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        placeholder="1000 = 1秒"
                      />
                    </div>
                  </div>
                )}

                {/* 4. FINDTAP STEP */}
                {selectedKind === StepKind.FindTap && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-2 gap-4">
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">控件文本查找 (findText)</label>
                        <input
                          type="text"
                          value={findText}
                          onChange={(e) => setFindText(e.target.value)}
                          className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                          placeholder="例如: 登录 / 确定"
                        />
                      </div>
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">控件类名查找 (findClassName)</label>
                        <input
                          type="text"
                          value={findClassName}
                          onChange={(e) => setFindClassName(e.target.value)}
                          className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                          placeholder="例如: android.widget.Button"
                        />
                      </div>
                    </div>
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">检索超时时间 (毫秒)</label>
                      <input
                        type="number"
                        value={findTimeout}
                        onChange={(e) => setFindTimeout(Number(e.target.value))}
                        className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                      />
                    </div>
                  </div>
                )}

                {/* 5. TEXT (OCR Single) STEP */}
                {selectedKind === StepKind.Text && (
                  <div className="space-y-4">
                    <div className="space-y-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">预期识别文字</label>
                      <input
                        type="text"
                        value={expectedText}
                        onChange={(e) => setExpectedText(e.target.value)}
                        className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        placeholder="请输入期望匹配文字"
                      />
                    </div>
                    
                    <div className="grid grid-cols-2 gap-4">
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">匹配模式</label>
                        <select
                          value={matchMode}
                          onChange={(e) => setMatchMode(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        >
                          {bootstrap?.matchModes.map(m => (
                            <option key={m.value} value={m.value}>{m.display}</option>
                          )) || (
                            <>
                              <option value={0}>包含匹配 (Contains)</option>
                              <option value={1}>精确匹配 (Equals)</option>
                              <option value={2}>正则匹配 (Regex)</option>
                            </>
                          )}
                        </select>
                      </div>
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">识别技术模式</label>
                        <select
                          value={recognitionMode}
                          onChange={(e) => setRecognitionMode(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        >
                          {bootstrap?.recognitionModes.map(rm => (
                            <option key={rm.value} value={rm.value}>{rm.display}</option>
                          )) || (
                            <>
                              <option value={0}>高精度单字 (High Accuracy)</option>
                              <option value={1}>快速行模式 (Fast Row)</option>
                            </>
                          )}
                        </select>
                      </div>
                    </div>

                    <div className="bg-slate-950/30 border border-slate-800/60 p-4 rounded-2xl space-y-3">
                      <div className="flex items-center justify-between">
                        <div className="text-[11px] font-black text-slate-300 tracking-wider font-mono">OCR 识别识别区域 (Region)</div>
                        {currentPlanId && (
                          <button
                            type="button"
                            onClick={() => handleStartRegionPicker('识别区域', (res) => {
                              if (res.left !== undefined) setRegionLeft(res.left);
                              if (res.top !== undefined) setRegionTop(res.top);
                              if (res.width !== undefined) setRegionWidth(res.width);
                              if (res.height !== undefined) setRegionHeight(res.height);
                            })}
                            className="inline-flex items-center gap-1 py-1 px-2 border border-sky-800/40 bg-sky-950/40 hover:bg-sky-900/30 text-sky-400 font-bold rounded-lg text-[10px] transition cursor-pointer"
                          >
                            <Scan className="h-3 w-3" />
                            在截图上框选
                          </button>
                        )}
                      </div>
                      <div className="grid grid-cols-4 gap-2">
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">左 Left (X)</label>
                          <input type="number" value={regionLeft} onChange={e => setRegionLeft(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">顶 Top (Y)</label>
                          <input type="number" value={regionTop} onChange={e => setRegionTop(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">宽 Width</label>
                          <input type="number" value={regionWidth} onChange={e => setRegionWidth(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">高 Height</label>
                          <input type="number" value={regionHeight} onChange={e => setRegionHeight(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                      </div>
                    </div>
                  </div>
                )}

                {/* 6. REPEAT STEP */}
                {selectedKind === StepKind.Repeat && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-2 gap-4">
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">最大重试次数 (次数)</label>
                        <input
                          type="number"
                          value={maxAttempts}
                          onChange={(e) => setMaxAttempts(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        />
                      </div>
                      <div className="space-y-1.5">
                        <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">重试间隔时间 (毫秒)</label>
                        <input
                          type="number"
                          value={intervalMs}
                          onChange={(e) => setIntervalMs(Number(e.target.value))}
                          className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        />
                      </div>
                    </div>
                  </div>
                )}

                {/* 7. TONE STEP */}
                {selectedKind === StepKind.Tone && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">提示音效类型</label>
                      <select
                        value={toneKind}
                        onChange={(e) => setToneKind(Number(e.target.value))}
                        className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                      >
                        {bootstrap?.toneKinds.map(tk => (
                          <option key={tk.value} value={tk.value}>{tk.display}</option>
                        )) || (
                          <>
                            <option value={0}>设备哔哔声 (Beep)</option>
                            <option value={1}>双击蜂鸣 (Double Beep)</option>
                            <option value={2}>警告警报声 (Alert Alarm)</option>
                          </>
                        )}
                      </select>
                    </div>
                  </div>
                )}

                {/* 8. VIBRATE STEP */}
                {selectedKind === StepKind.Vibrate && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">震动器模式强度</label>
                      <select
                        value={vibrationPattern}
                        onChange={(e) => setVibrationPattern(Number(e.target.value))}
                        className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                      >
                        {bootstrap?.vibrationPatterns.map(vp => (
                          <option key={vp.value} value={vp.value}>{vp.display}</option>
                        )) || (
                          <>
                            <option value={0}>轻微触感震动 (Short Tick)</option>
                            <option value={1}>中度短促警告 (Medium Warning)</option>
                            <option value={2}>持续长震动 (Continuous Long)</option>
                          </>
                        )}
                      </select>
                    </div>
                  </div>
                )}

                {selectedKind === StepKind.LaunchApp && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">应用包名</label>
                      <input
                        type="text"
                        value={packageName}
                        onChange={(e) => setPackageName(e.target.value)}
                        className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        placeholder="例如: com.android.settings"
                      />
                    </div>
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">Intent Action</label>
                      <input
                        type="text"
                        value={intentAction}
                        onChange={(e) => setIntentAction(e.target.value)}
                        className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        placeholder="可选，例如: android.intent.action.VIEW"
                      />
                    </div>
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">Intent Data Uri</label>
                      <input
                        type="text"
                        value={intentDataUri}
                        onChange={(e) => setIntentDataUri(e.target.value)}
                        className="w-full text-xs font-semibold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                        placeholder="可选，例如: package:com.android.settings"
                      />
                    </div>
                  </div>
                )}

                {selectedKind === StepKind.SystemKey && (
                  <div className="space-y-4">
                    <div className="grid grid-cols-1 gap-1.5">
                      <label className="text-[11px] font-black text-slate-400 tracking-wider font-mono">系统按键类型</label>
                      <select
                        value={systemKeyKind}
                        onChange={(e) => setSystemKeyKind(Number(e.target.value))}
                        className="w-full text-xs font-bold bg-slate-950/50 border border-slate-800 focus:border-sky-500/80 text-slate-200 rounded-xl px-3.5 py-2.5 focus:outline-none transition-all"
                      >
                        {bootstrap?.systemKeyKinds.map(sk => (
                          <option key={sk.value} value={sk.value}>{sk.display}</option>
                        ))}
                      </select>
                    </div>
                  </div>
                )}

                {selectedKind === StepKind.MediaMute && (
                  <label className="flex items-center justify-between gap-3 py-3 text-xs font-bold text-slate-300">
                    <span>{mediaMuted ? '静音媒体并保存原音量' : '恢复原媒体音量'}</span>
                    <input
                      type="checkbox"
                      role="switch"
                      aria-label="系统媒体静音"
                      checked={mediaMuted}
                      onChange={(e) => setMediaMuted(e.target.checked)}
                      className="h-4 w-4 accent-sky-500"
                    />
                  </label>
                )}

                {/* 9. OCR SWITCH (Multi OCR) STEP */}
                {selectedKind === StepKind.OcrSwitch && (
                  <div className="space-y-4">
                    <div className="bg-slate-950/30 border border-slate-800/60 p-4 rounded-2xl space-y-3">
                      <div className="flex items-center justify-between">
                        <div className="text-[11px] font-black text-slate-300 tracking-wider font-mono">公共识别大区域 (Region)</div>
                        {currentPlanId && (
                          <button
                            type="button"
                            onClick={() => handleStartRegionPicker('公共识别大区域', (res) => {
                              if (res.left !== undefined) setRegionLeft(res.left);
                              if (res.top !== undefined) setRegionTop(res.top);
                              if (res.width !== undefined) setRegionWidth(res.width);
                              if (res.height !== undefined) setRegionHeight(res.height);
                            })}
                            className="inline-flex items-center gap-1 py-1 px-2 border border-sky-800/40 bg-sky-950/40 hover:bg-sky-900/30 text-sky-400 font-bold rounded-lg text-[10px] transition cursor-pointer"
                          >
                            <Scan className="h-3 w-3" />
                            在截图上框选
                          </button>
                        )}
                      </div>
                      <div className="grid grid-cols-4 gap-2">
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">左 Left</label>
                          <input type="number" value={regionLeft} onChange={e => setRegionLeft(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">顶 Top</label>
                          <input type="number" value={regionTop} onChange={e => setRegionTop(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">宽 Width</label>
                          <input type="number" value={regionWidth} onChange={e => setRegionWidth(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                        <div>
                          <label className="text-[10px] text-slate-500 font-mono block mb-1">高 Height</label>
                          <input type="number" value={regionHeight} onChange={e => setRegionHeight(Number(e.target.value))} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2.5 py-1.5 focus:outline-none" />
                        </div>
                      </div>
                    </div>

                    <div className="space-y-3">
                      <div className="flex items-center justify-between">
                        <span className="text-[11px] font-black text-slate-400 tracking-wider font-mono">OCR 条件判断分支列表 (cases)</span>
                        <button
                          type="button"
                          onClick={addOcrBranch}
                          className="inline-flex items-center gap-1 text-[10px] bg-slate-950 border border-slate-800 hover:bg-slate-900 text-sky-400 font-bold px-2 py-1 rounded-lg transition"
                        >
                          <Plus className="h-3 w-3" />
                          添加分支条件
                        </button>
                      </div>

                      <div className="space-y-3 max-h-[300px] overflow-y-auto pr-1">
                        {ocrBranches.map((branch, idx) => (
                          <div key={idx} className="bg-slate-950/20 border border-slate-800/80 p-3.5 rounded-2xl relative space-y-2.5">
                            <div className="flex items-center justify-between">
                              <span className="text-xs font-extrabold text-slate-300">#分支 {idx + 1}</span>
                              {ocrBranches.length > 1 && (
                                <button
                                  type="button"
                                  onClick={() => removeOcrBranch(idx)}
                                  className="text-[10px] text-rose-400 hover:text-rose-300 font-bold"
                                >
                                  删除
                                </button>
                              )}
                            </div>

                            <div className="grid grid-cols-2 gap-3">
                              <div className="space-y-1">
                                <label className="text-[10px] text-slate-500 font-mono">分支别名</label>
                                <input
                                  type="text"
                                  value={branch.name}
                                  onChange={(e) => updateOcrBranch(idx, { name: e.target.value })}
                                  className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-1.5 focus:outline-none"
                                />
                              </div>
                              <div className="space-y-1">
                                <label className="text-[10px] text-slate-500 font-mono">匹配模式</label>
                                <select
                                  value={branch.matchMode}
                                  onChange={(e) => updateOcrBranch(idx, { matchMode: Number(e.target.value) })}
                                  className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-2.5 py-1.5 focus:outline-none"
                                >
                                  {bootstrap?.matchModes.map(m => (
                                    <option key={m.value} value={m.value}>{m.display}</option>
                                  )) || (
                                    <>
                                      <option value={0}>包含 (Contains)</option>
                                      <option value={1}>完全相等 (Equals)</option>
                                    </>
                                  )}
                                </select>
                              </div>
                            </div>

                            <div className="space-y-1">
                              <label className="text-[10px] text-slate-500 font-mono">期待匹配文本</label>
                              <input
                                type="text"
                                value={branch.expectedText}
                                onChange={(e) => updateOcrBranch(idx, { expectedText: e.target.value })}
                                className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-1.5 focus:outline-none"
                                placeholder="识别到该内容时执行此分支"
                              />
                            </div>

                            <div className="pt-2 border-t border-slate-800/40">
                              <div className="flex items-center justify-between mb-1.5">
                                <span className="text-[10px] text-slate-500 font-mono">识别子区域 (Region)</span>
                                {currentPlanId && (
                                  <button
                                    type="button"
                                    onClick={() => handleStartRegionPicker(`分支 ${idx + 1} 识别区域`, (res) => {
                                      if (res.left !== undefined) {
                                        updateOcrBranchRegion(idx, {
                                          left: res.left,
                                          top: res.top,
                                          width: res.width,
                                          height: res.height
                                        });
                                      }
                                    })}
                                    className="inline-flex items-center gap-1 py-0.5 px-2 border border-sky-800/40 bg-sky-950/40 hover:bg-sky-900/30 text-sky-400 font-bold rounded-lg text-[9px] transition cursor-pointer"
                                  >
                                    <Scan className="h-2.5 w-2.5" />
                                    可视化框选
                                  </button>
                                )}
                              </div>
                              <div className="grid grid-cols-4 gap-2">
                                <div>
                                  <label className="text-[9px] text-slate-500 block">左 (X)</label>
                                  <input type="number" value={branch.region.left} onChange={e => updateOcrBranchRegion(idx, { left: Number(e.target.value) })} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2 py-1" />
                                </div>
                                <div>
                                  <label className="text-[9px] text-slate-500 block">顶 (Y)</label>
                                  <input type="number" value={branch.region.top} onChange={e => updateOcrBranchRegion(idx, { top: Number(e.target.value) })} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2 py-1" />
                                </div>
                                <div>
                                  <label className="text-[9px] text-slate-500 block">宽 (W)</label>
                                  <input type="number" value={branch.region.width} onChange={e => updateOcrBranchRegion(idx, { width: Number(e.target.value) })} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2 py-1" />
                                </div>
                                <div>
                                  <label className="text-[9px] text-slate-500 block">高 (H)</label>
                                  <input type="number" value={branch.region.height} onChange={e => updateOcrBranchRegion(idx, { height: Number(e.target.value) })} className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-300 rounded-lg px-2 py-1" />
                                </div>
                              </div>
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>

                    {/* OCR 缺省分支 (Default Branch) 配置 */}
                    <div className="bg-slate-950/30 border border-slate-800/60 p-4 rounded-2xl space-y-3">
                      <div className="flex items-center justify-between">
                        <div className="flex items-center gap-2">
                          <input
                            type="checkbox"
                            id="enableDefaultStep"
                            checked={enableDefaultStep}
                            onChange={(e) => setEnableDefaultStep(e.target.checked)}
                            className="rounded border-slate-800 bg-slate-950 text-sky-500 focus:ring-sky-500 h-3.5 w-3.5"
                          />
                          <label htmlFor="enableDefaultStep" className="text-[11px] font-black text-slate-300 tracking-wider font-mono cursor-pointer">
                            启用 OCR 缺省分支 (Default Branch)
                          </label>
                        </div>
                      </div>

                      {enableDefaultStep && (
                        <div className="space-y-3 pt-2.5 border-t border-slate-800/40">
                          <div className="grid grid-cols-2 gap-3">
                            <div className="space-y-1">
                              <label className="text-[10px] text-slate-500 font-mono">缺省步骤类型</label>
                              <select
                                value={defaultStepKind}
                                onChange={(e) => setDefaultStepKind(Number(e.target.value))}
                                className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-2.5 py-1.5 focus:outline-none"
                              >
                                <option value={StepKind.Delay}>延时等待 (Delay)</option>
                                <option value={StepKind.Tap}>点击坐标 (Tap)</option>
                              </select>
                            </div>

                            {defaultStepKind === StepKind.Delay ? (
                              <div className="space-y-1">
                                <label className="text-[10px] text-slate-500 font-mono">延迟等待时间 (毫秒)</label>
                                <input
                                  type="number"
                                  value={defaultStepDelay}
                                  onChange={(e) => setDefaultStepDelay(Number(e.target.value))}
                                  className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-1.5 focus:outline-none"
                                />
                              </div>
                            ) : (
                              <div className="flex items-end justify-end pb-1">
                                {currentPlanId && (
                                  <button
                                    type="button"
                                    onClick={() => handleStartPointPicker('缺省点击坐标', (res) => {
                                      if (res.x !== undefined) setDefaultStepTapX(res.x);
                                      if (res.y !== undefined) setDefaultStepTapY(res.y);
                                    })}
                                    className="inline-flex items-center gap-1 py-1.5 px-2 border border-sky-800/40 bg-sky-950/40 hover:bg-sky-900/30 text-sky-400 font-bold rounded-lg text-[10px] transition cursor-pointer"
                                  >
                                    <Scan className="h-3 w-3" />
                                    在截图上拾取坐标
                                  </button>
                                )}
                              </div>
                            )}
                          </div>

                          {defaultStepKind === StepKind.Tap && (
                            <div className="space-y-3 pt-1">
                              <div className="grid grid-cols-2 gap-3">
                                <div className="space-y-1">
                                  <label className="text-[10px] text-slate-500 font-mono">点击坐标 X</label>
                                  <input
                                    type="number"
                                    value={defaultStepTapX}
                                    onChange={(e) => setDefaultStepTapX(Number(e.target.value))}
                                    className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-1.5 focus:outline-none"
                                  />
                                </div>
                                <div className="space-y-1">
                                  <label className="text-[10px] text-slate-500 font-mono">点击坐标 Y</label>
                                  <input
                                    type="number"
                                    value={defaultStepTapY}
                                    onChange={(e) => setDefaultStepTapY(Number(e.target.value))}
                                    className="w-full text-xs bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-1.5 focus:outline-none"
                                  />
                                </div>
                              </div>

                              <div className="flex items-center gap-2">
                                <input
                                  type="checkbox"
                                  id="defaultStepTapUseOcr"
                                  checked={defaultStepTapUseOcr}
                                  onChange={(e) => setDefaultStepTapUseOcr(e.target.checked)}
                                  className="rounded border-slate-800 bg-slate-950 text-sky-500 focus:ring-sky-500 h-3.5 w-3.5"
                                />
                                <label htmlFor="defaultStepTapUseOcr" className="text-[10px] text-slate-400 font-mono cursor-pointer">
                                  点击上次 OCR 命中的锚定点
                                </label>
                              </div>
                            </div>
                          )}
                        </div>
                      )}
                    </div>
                  </div>
                )}
              </div>
            </div>

            {/* Footer */}
            <div className="px-6 py-4.5 border-t border-slate-800/60 bg-slate-950/40 flex items-center justify-between">
              <div className="flex items-center gap-2 text-[10px] text-slate-500 font-medium font-mono">
                <Compass className="h-3.5 w-3.5 text-sky-500/80 animate-spin" />
                <span>服务器将实时高精度的渲染对应的 FlowBot 规范语法格式代码</span>
              </div>
              <div className="flex items-center gap-2.5">
                <button
                  type="button"
                  onClick={onClose}
                  className="px-4 py-2 text-xs font-bold border border-slate-800 hover:bg-slate-900 bg-slate-950 text-slate-300 rounded-xl transition cursor-pointer"
                >
                  取消
                </button>
                <button
                  type="button"
                  onClick={generateAndInsert}
                  disabled={isGenerating}
                  className="inline-flex items-center gap-1.5 px-5 py-2 text-xs font-bold bg-sky-600 hover:bg-sky-500 disabled:bg-sky-700/50 text-slate-950 rounded-xl transition cursor-pointer"
                >
                  {isGenerating ? (
                    <>
                      <span className="w-3 h-3 border-2 border-slate-950 border-t-transparent rounded-full animate-spin" />
                      正在渲染代码...
                    </>
                  ) : (
                    <>
                      <span>生成并插入代码</span>
                      <ChevronRight className="h-3.5 w-3.5" />
                    </>
                  )}
                </button>
              </div>
            </div>

            {/* Interactive Screen Feature Picker Overlay */}
            {pickerMode && currentPlanId && (
              <div className="absolute inset-0 bg-slate-950/95 z-50 flex flex-col p-6 rounded-3xl overflow-hidden">
                <div className="flex items-center justify-between mb-4 shrink-0">
                  <div>
                    <h3 className="text-sm font-extrabold text-slate-200 flex items-center gap-2">
                      <Crosshair className="h-4 w-4 text-sky-400" />
                      <span>屏幕截图可视化拾取器 ({pickerMode.title})</span>
                    </h3>
                    <p className="text-[11px] text-slate-400 mt-1">
                      {pickerMode.type === 'point' && '请在设备截图上点击需要选取的坐标点，系统将自动记录该像素坐标。'}
                      {pickerMode.type === 'region' && '请在设备截图上按住左键并拖拽，框选你所需要的目标文本识别区域。'}
                      {pickerMode.type === 'swipe' && '请在设备截图上按住并拖拽（起点 → 终点），松开鼠标即可一次性拾取完整的滑动轨迹。'}
                    </p>
                  </div>
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={handlePickerRefreshScreenshot}
                      disabled={isRefreshingScreenshot}
                      className="inline-flex items-center gap-1.5 py-1.5 px-3 border border-slate-800 bg-slate-900 hover:bg-slate-800 disabled:opacity-50 text-slate-300 font-bold rounded-xl text-xs transition cursor-pointer"
                    >
                      <RefreshCw className={`h-3.5 w-3.5 ${isRefreshingScreenshot ? 'animate-spin' : ''}`} />
                      {isRefreshingScreenshot ? '获取中...' : '更新当前截图'}
                    </button>
                    <button
                      type="button"
                      onClick={() => setPickerMode(null)}
                      className="p-1.5 rounded-lg text-slate-400 hover:text-slate-200 hover:bg-slate-900 border border-slate-800 transition cursor-pointer"
                    >
                      <X className="h-4 w-4" />
                    </button>
                  </div>
                </div>

                <div className="flex-1 min-h-0 bg-slate-900/40 border border-slate-800/80 rounded-2xl flex items-center justify-center relative overflow-hidden select-none">
                  <div className="relative inline-block border border-slate-800 shadow-2xl rounded-2xl overflow-hidden bg-slate-950/20">
                    <img
                      ref={pickerImgRef}
                      src={`/api/plans/${encodeURIComponent(currentPlanId)}/screenshot?v=${localShotVersion}`}
                      alt="Device Screenshot"
                      onLoad={() => setPickerRefreshKey(prev => prev + 1)}
                      className="max-h-[52vh] max-w-full block pointer-events-none select-none rounded-lg"
                      referrerPolicy="no-referrer"
                    />
                    
                    <div
                      onPointerDown={handlePickerPointerDown}
                      onPointerMove={handlePickerPointerMove}
                      onPointerUp={handlePickerPointerUp}
                      className="absolute inset-0 z-10 cursor-crosshair touch-none select-none"
                    >
                      {/* SVG Canvas Overlay */}
                      <svg className="absolute inset-0 w-full h-full pointer-events-none">
                        {/* Point Mode Crosshair Lines */}
                        {pickerMode.type === 'point' && pickerDragState && (
                          <g>
                            <line
                              x1={0}
                              y1={pickerDragState.start.y * pickerScale.y}
                              x2="100%"
                              y2={pickerDragState.start.y * pickerScale.y}
                              stroke="#38bdf8"
                              strokeWidth="1"
                              strokeDasharray="3 3"
                            />
                            <line
                              x1={pickerDragState.start.x * pickerScale.x}
                              y1={0}
                              x2={pickerDragState.start.x * pickerScale.x}
                              y2="100%"
                              stroke="#38bdf8"
                              strokeWidth="1"
                              strokeDasharray="3 3"
                            />
                            <circle
                              cx={pickerDragState.start.x * pickerScale.x}
                              cy={pickerDragState.start.y * pickerScale.y}
                              r="6"
                              fill="rgba(56, 189, 248, 0.3)"
                              stroke="#38bdf8"
                              strokeWidth="2"
                            />
                          </g>
                        )}
                        {/* Region Mode Rect */}
                        {pickerMode.type === 'region' && pickerDragState && (
                          <rect
                            x={Math.min(pickerDragState.start.x, pickerDragState.last.x) * pickerScale.x}
                            y={Math.min(pickerDragState.start.y, pickerDragState.last.y) * pickerScale.y}
                            width={Math.abs(pickerDragState.start.x - pickerDragState.last.x) * pickerScale.x}
                            height={Math.abs(pickerDragState.start.y - pickerDragState.last.y) * pickerScale.y}
                            fill="rgba(244, 63, 94, 0.15)"
                            stroke="#f43f5e"
                            strokeWidth="2"
                          />
                        )}
                        {/* Swipe Mode Line & Arrow */}
                        {pickerMode.type === 'swipe' && pickerDragState && (
                          <g>
                            {/* Connection line */}
                            <line
                              x1={pickerDragState.start.x * pickerScale.x}
                              y1={pickerDragState.start.y * pickerScale.y}
                              x2={pickerDragState.last.x * pickerScale.x}
                              y2={pickerDragState.last.y * pickerScale.y}
                              stroke="#10b981"
                              strokeWidth="3"
                              strokeDasharray="5 3"
                            />
                            {/* Start Point indicator */}
                            <circle
                              cx={pickerDragState.start.x * pickerScale.x}
                              cy={pickerDragState.start.y * pickerScale.y}
                              r="8"
                              fill="#10b981"
                              stroke="#ffffff"
                              strokeWidth="2"
                            />
                            <text
                              x={pickerDragState.start.x * pickerScale.x}
                              y={pickerDragState.start.y * pickerScale.y - 14}
                              fill="#10b981"
                              fontSize="11"
                              fontWeight="bold"
                              textAnchor="middle"
                              className="font-mono bg-slate-950 p-0.5 rounded shadow-lg"
                            >
                              起点 (S)
                            </text>
                            
                            {/* End Point indicator */}
                            <circle
                              cx={pickerDragState.last.x * pickerScale.x}
                              cy={pickerDragState.last.y * pickerScale.y}
                              r="8"
                              fill="#f59e0b"
                              stroke="#ffffff"
                              strokeWidth="2"
                            />
                            <text
                              x={pickerDragState.last.x * pickerScale.x}
                              y={pickerDragState.last.y * pickerScale.y - 14}
                              fill="#f59e0b"
                              fontSize="11"
                              fontWeight="bold"
                              textAnchor="middle"
                              className="font-mono bg-slate-950 p-0.5 rounded shadow-lg"
                            >
                              终点 (E)
                            </text>
                          </g>
                        )}
                      </svg>
                    </div>
                  </div>
                </div>
                
                <div className="mt-4 flex items-center justify-between text-[11px] text-slate-500 shrink-0 font-mono">
                  <span>分辨率：{pickerImgRef.current?.naturalWidth || '?'} × {pickerImgRef.current?.naturalHeight || '?'} 像素</span>
                  {pickerMode.type === 'region' && pickerDragState && (
                    <span className="text-rose-400">
                      L: {Math.round(Math.min(pickerDragState.start.x, pickerDragState.last.x))}, 
                      T: {Math.round(Math.min(pickerDragState.start.y, pickerDragState.last.y))}, 
                      W: {Math.round(Math.abs(pickerDragState.start.x - pickerDragState.last.x))}, 
                      H: {Math.round(Math.abs(pickerDragState.start.y - pickerDragState.last.y))}
                    </span>
                  )}
                  {pickerMode.type === 'point' && pickerDragState && (
                    <span className="text-sky-400">
                      X: {Math.round(pickerDragState.start.x)}, Y: {Math.round(pickerDragState.start.y)}
                    </span>
                  )}
                  {pickerMode.type === 'swipe' && pickerDragState && (
                    <span className="text-emerald-400">
                      起点 S: ({Math.round(pickerDragState.start.x)}, {Math.round(pickerDragState.start.y)}) → 
                      终点 E: ({Math.round(pickerDragState.last.x)}, {Math.round(pickerDragState.last.y)})
                    </span>
                  )}
                </div>
              </div>
            )}
          </motion.div>
        </div>
      )}
    </AnimatePresence>
  );
}
