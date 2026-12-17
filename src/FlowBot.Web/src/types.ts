export interface Region {
  left: number;
  top: number;
  width: number;
  height: number;
}

export interface OcrBranchCase {
  name: string;
  region: Region;
  matchMode: number;
  expectedText: string;
  steps: Step[];
}

export interface Step {
  name: string;
  kind: number;
  region?: Region;
  matchMode?: number;
  recognitionMode?: number;
  expectedText?: string;
  whenMatched?: Step[];
  whenNotMatched?: Step[];
  loopSteps?: Step[];
  maxAttempts?: number;
  intervalMilliseconds?: number;
  startX?: number;
  startY?: number;
  endX?: number;
  endY?: number;
  x?: number;
  y?: number;
  durationMilliseconds?: number;
  useSystemTone?: boolean;
  toneKind?: number;
  vibrationPattern?: number;
  findClassName?: string;
  findText?: string;
  findTimeoutMilliseconds?: number;
  ocrBranches?: OcrBranchCase[];
  defaultSteps?: Step[];
  overlapThresholdPercent?: number;
  storeLastOcrMatchPoint?: boolean;
  useOcrDetection?: boolean;
  useLastOcrMatchPoint?: boolean;
  packageName?: string;
  intentAction?: string;
  intentDataUri?: string;
  systemKeyKind?: number;
  mediaMuted?: boolean;
}

export interface FlowTrigger {
  enabled: boolean;
  repeat: boolean;
  recognitionMode: number;
  region: Region;
  expectedText: string;
  matchMode: number;
  intervalMilliseconds: number;
  similarityPercent: number;
  templatePngBase64: string;
}

export interface Plan {
  id?: string;
  name: string;
  isEnabled?: boolean;
  description?: string;
  steps: Step[];
  mode?: 'easy' | 'advanced';
  sourceText?: string;
  screenshotImagePath?: string;
  trigger?: FlowTrigger | null;
  stepCount?: number;
  hasScreenshot?: boolean;
}

export interface OptionItem {
  value: number;
  display: string;
}

export interface BootstrapInfo {
  stepKinds: OptionItem[];
  recognitionModes: OptionItem[];
  matchModes: OptionItem[];
  toneKinds: OptionItem[];
  vibrationPatterns: OptionItem[];
  systemKeyKinds: OptionItem[];
}

export interface LogDetail {
  text: string;
  imageUrl?: string;
}

export interface LogEntry {
  id: string;
  planName: string;
  createdAt: string;
  succeeded: boolean;
  summary: string;
  details: LogDetail[];
}

export interface LogsData {
  logs: LogEntry[];
  maxEntries: number;
}

export interface AccessibilityNode {
  className?: string;
  text?: string;
  contentDescription?: string;
  resourceId?: string;
  packageName?: string;
  bounds?: {
    left: number;
    top: number;
    width: number;
    height: number;
  };
  clickable?: boolean;
  longClickable?: boolean;
  scrollable?: boolean;
  enabled?: boolean;
  focusable?: boolean;
  focused?: boolean;
  checkable?: boolean;
  checked?: boolean;
  selected?: boolean;
  children?: AccessibilityNode[];
}

export enum StepKind {
  Text = 0,
  Repeat = 1,
  Swipe = 2,
  Tap = 3,
  Delay = 4,
  Tone = 5,
  Vibrate = 6,
  FindTap = 7,
  OcrSwitch = 8,
  LaunchApp = 9,
  SystemKey = 10,
  MediaMute = 11
}
