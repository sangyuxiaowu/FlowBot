import React, { useRef, useState } from 'react';
import { AlertCircle, Camera, CheckCircle2, Crosshair, Image as ImageIcon, RefreshCw, Scan, Upload, X } from 'lucide-react';
import { apiService } from '../apiService';
import type { BootstrapInfo, FlowTrigger, Region } from '../types';

const defaultTrigger = (): FlowTrigger => ({
  enabled: true,
  repeat: true,
  recognitionMode: 0,
  region: { left: 0, top: 0, width: 0, height: 0 },
  expectedText: '',
  matchMode: 0,
  intervalMilliseconds: 500,
  similarityPercent: 95,
  templatePngBase64: ''
});

interface Props {
  planId: string;
  initialTrigger: FlowTrigger | null;
  bootstrap: BootstrapInfo | null;
  hasScreenshot: boolean;
  shotVersion: number;
  onScreenshotChanged: () => Promise<void>;
  onApply: (trigger: FlowTrigger | null) => void;
  onClose: () => void;
}

const inputClass = 'w-full text-xs font-semibold bg-slate-950 border border-slate-800 text-slate-200 rounded-xl px-3 py-2.5 focus:border-sky-500 focus:outline-none transition-colors';
const buttonClass = 'inline-flex items-center justify-center gap-1.5 px-3 py-2 rounded-xl text-xs font-bold border border-slate-800 bg-slate-900 text-slate-300 hover:bg-slate-800 transition cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed';
const labelClass = 'block space-y-1.5 text-xs font-bold text-slate-400';
const cardClass = 'rounded-2xl border border-slate-800 bg-slate-950/30 p-4 space-y-4';

export function TriggerEditorModal({ planId, initialTrigger, bootstrap, hasScreenshot, shotVersion, onScreenshotChanged, onApply, onClose }: Props) {
  const [trigger, setTrigger] = useState<FlowTrigger>(() => initialTrigger ? structuredClone(initialTrigger) : defaultTrigger());
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [imageSize, setImageSize] = useState({ width: 0, height: 0 });
  const [drag, setDrag] = useState<{ start: { x: number; y: number }; last: { x: number; y: number } } | null>(null);
  const imageRef = useRef<HTMLImageElement>(null);
  const dragRef = useRef<typeof drag>(null);

  const setRegion = (region: Region, templatePngBase64 = '') => {
    setTrigger(previous => ({ ...previous, region, templatePngBase64 }));
  };

  const cropTemplate = (region: Region): string => {
    const image = imageRef.current;
    if (!image?.complete || !image.naturalWidth || !image.naturalHeight) throw new Error('请先获取或上传截图，等待图片加载完成。');
    if (!Number.isInteger(region.left) || !Number.isInteger(region.top) || !Number.isInteger(region.width) || !Number.isInteger(region.height)
      || region.left < 0 || region.top < 0 || region.width <= 0 || region.height <= 0
      || region.left + region.width > image.naturalWidth || region.top + region.height > image.naturalHeight) {
      throw new Error('检测区域必须位于截图内，且宽高大于零。');
    }
    const canvas = document.createElement('canvas');
    canvas.width = region.width;
    canvas.height = region.height;
    const context = canvas.getContext('2d');
    if (!context) throw new Error('无法创建图片裁剪画布。');
    context.drawImage(image, region.left, region.top, region.width, region.height, 0, 0, region.width, region.height);
    const data = canvas.toDataURL('image/png');
    if (!data.startsWith('data:image/png;base64,')) throw new Error('无法生成 PNG 模板。');
    return data.slice('data:image/png;base64,'.length);
  };

  const pointFor = (event: React.PointerEvent<HTMLDivElement>) => {
    const image = imageRef.current;
    if (!image || !image.naturalWidth || !image.naturalHeight) return null;
    const bounds = image.getBoundingClientRect();
    if (!bounds.width || !bounds.height) return null;
    return {
      x: Math.max(0, Math.min(image.naturalWidth, Math.round((event.clientX - bounds.left) * image.naturalWidth / bounds.width))),
      y: Math.max(0, Math.min(image.naturalHeight, Math.round((event.clientY - bounds.top) * image.naturalHeight / bounds.height)))
    };
  };

  const pointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) return;
    const point = pointFor(event);
    if (!point) return;
    event.preventDefault();
    const next = { start: point, last: point };
    dragRef.current = next;
    setDrag(next);
    event.currentTarget.setPointerCapture(event.pointerId);
  };

  const pointerMove = (event: React.PointerEvent<HTMLDivElement>) => {
    const point = pointFor(event);
    if (!dragRef.current || !point) return;
    const next = { ...dragRef.current, last: point };
    dragRef.current = next;
    setDrag(next);
  };

  const pointerUp = (event: React.PointerEvent<HTMLDivElement>) => {
    const current = dragRef.current;
    const end = pointFor(event);
    dragRef.current = null;
    setDrag(null);
    if (!current || !end) return;
    const region = {
      left: Math.min(current.start.x, end.x),
      top: Math.min(current.start.y, end.y),
      width: Math.abs(current.start.x - end.x),
      height: Math.abs(current.start.y - end.y)
    };
    if (!region.width || !region.height) {
      setError('请拖动框选一个宽高大于零的区域。');
      return;
    }
    try {
      setRegion(region, trigger.recognitionMode === 2 ? cropTemplate(region) : '');
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : '截取模板失败。');
    }
  };

  const updateScreenshot = async (file?: File) => {
    setBusy(true);
    setError('');
    try {
      if (file) {
        const base64 = await new Promise<string>((resolve, reject) => {
          const reader = new FileReader();
          reader.onload = () => resolve(String(reader.result).split(',')[1] || '');
          reader.onerror = () => reject(reader.error || new Error('读取图片失败。'));
          reader.readAsDataURL(file);
        });
        await apiService.uploadScreenshot(planId, file.name, base64);
      } else {
        await apiService.captureScreenshot(planId);
      }
      setImageSize({ width: 0, height: 0 });
      await onScreenshotChanged();
    } catch (err) {
      setError(err instanceof Error ? err.message : '获取截图失败。');
    } finally {
      setBusy(false);
    }
  };

  const apply = async () => {
    setError('');
    if (!trigger.enabled) {
      onApply(null);
      return;
    }
    const { left, top, width, height } = trigger.region;
    if (![left, top, width, height].every(Number.isInteger) || left < 0 || top < 0 || width <= 0 || height <= 0) {
      setError('请填写有效的检测区域。');
      return;
    }
    if (!Number.isInteger(trigger.intervalMilliseconds) || trigger.intervalMilliseconds < 100) {
      setError('检测间隔不能小于 100 毫秒。');
      return;
    }
    if (!Number.isInteger(trigger.similarityPercent) || trigger.similarityPercent < 1 || trigger.similarityPercent > 100) {
      setError('图片相似度必须在 1 到 100 之间。');
      return;
    }
    if (trigger.recognitionMode !== 2 && !trigger.expectedText.trim()) {
      setError('请输入目标文字。');
      return;
    }
    if (trigger.recognitionMode === 2) {
      if (!trigger.templatePngBase64) {
        setError('请从截图截取图片模板。');
        return;
      }
      try {
        const image = new Image();
        image.src = `data:image/png;base64,${trigger.templatePngBase64}`;
        await image.decode();
        if (image.naturalWidth !== width || image.naturalHeight !== height) throw new Error('模板尺寸与区域不一致，请重新截取。');
      } catch (err) {
        setError(err instanceof Error ? err.message : '图片模板无效。');
        return;
      }
    }
    onApply({ ...trigger, expectedText: trigger.expectedText.trim() });
  };

  const selected = drag ? {
    left: Math.min(drag.start.x, drag.last.x), top: Math.min(drag.start.y, drag.last.y),
    width: Math.abs(drag.start.x - drag.last.x), height: Math.abs(drag.start.y - drag.last.y)
  } : trigger.region;

  return (
    <div role="dialog" aria-modal="true" aria-label="启动触发器设置" className="fixed inset-0 z-[60] flex items-center justify-center bg-slate-950/85 backdrop-blur-sm p-3 sm:p-4">
      <div className="w-full max-w-5xl max-h-[92dvh] flex flex-col overflow-hidden rounded-3xl bg-[#0b1120] border border-slate-800/80 text-slate-200 shadow-2xl">
        <div className="flex items-center justify-between gap-4 px-5 sm:px-6 py-4 border-b border-slate-800/60 bg-slate-950/40 shrink-0">
          <div className="flex items-center gap-3 min-w-0">
            <div className="p-2.5 rounded-xl bg-sky-500/10 border border-sky-500/20 text-sky-400"><Crosshair className="h-5 w-5" /></div>
            <div>
              <h2 className="font-extrabold text-slate-100 tracking-tight text-base">启动触发器设置</h2>
              <p className="text-[11px] text-slate-500 mt-1 leading-relaxed">流程启动后监听指定区域，命中时执行流程。</p>
            </div>
          </div>
          <button type="button" aria-label="关闭触发器设置" onClick={onClose} className="p-1.5 rounded-xl text-slate-400 hover:bg-slate-800/60 hover:text-slate-200 transition cursor-pointer"><X className="h-5 w-5" /></button>
        </div>
        <div className="min-h-0 flex-1 overflow-y-auto md:overflow-hidden md:flex">
          <div className="min-w-0 p-4 sm:p-5 space-y-4 md:w-1/2 md:overflow-y-auto">
            <div className={cardClass}>
              <div>
                <h3 className="text-sm font-bold text-slate-200">监听方式</h3>
                <p className="text-[11px] text-slate-500 mt-1">设置触发器的运行时机和检测频率。</p>
              </div>
              <div className="space-y-2">
                <label className="flex items-center justify-between gap-3 rounded-xl border border-slate-800 bg-slate-900/50 px-3.5 py-3 cursor-pointer">
                  <span><span className="block text-xs font-bold text-slate-200">启用触发器</span><span className="block text-[11px] text-slate-500 mt-1">关闭后，流程启动时直接执行。</span></span>
                  <input type="checkbox" className="h-4 w-4 shrink-0 accent-sky-500 cursor-pointer" checked={trigger.enabled} onChange={e => setTrigger({ ...trigger, enabled: e.target.checked })} />
                </label>
                <label className="flex items-center justify-between gap-3 rounded-xl border border-slate-800 bg-slate-900/50 px-3.5 py-3 cursor-pointer">
                  <span><span className="block text-xs font-bold text-slate-200">多次触发</span><span className="block text-[11px] text-slate-500 mt-1">目标消失后再次出现才会触发；关闭时执行一次。</span></span>
                  <input type="checkbox" className="h-4 w-4 shrink-0 accent-sky-500 cursor-pointer" checked={trigger.repeat} onChange={e => setTrigger({ ...trigger, repeat: e.target.checked })} />
                </label>
              </div>
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <label className={labelClass}><span>识别方式</span>
                  <select aria-label="触发器识别方式" className={inputClass} value={trigger.recognitionMode} onChange={e => setTrigger({ ...trigger, recognitionMode: Number(e.target.value) })}>
                    <option value={0}>无障碍文本</option><option value={1}>PP-OCRv6 小模型</option><option value={2}>图片相似度</option>
                  </select>
                </label>
                <label className={labelClass}><span>检测间隔 <span className="font-normal text-slate-500">（毫秒，至少 100）</span></span>
                  <input aria-label="触发器检测间隔" className={inputClass} type="number" min="100" value={trigger.intervalMilliseconds} onChange={e => setTrigger({ ...trigger, intervalMilliseconds: Number(e.target.value) })} />
                </label>
              </div>
            </div>
            <div className={cardClass}>
              <div className="flex items-start gap-2.5">
                <Scan className="h-4 w-4 text-sky-400 shrink-0 mt-0.5" />
                <div><h3 className="text-sm font-bold text-slate-200">检测条件</h3><p className="text-[11px] text-slate-500 mt-1">在截图上框选，或手动输入屏幕像素坐标。</p></div>
              </div>
              <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
                {(['left', 'top', 'width', 'height'] as const).map(key => (
                  <label key={key} className={labelClass}><span className="font-mono">{key}</span>
                    <input aria-label={`触发器区域 ${key}`} className={`${inputClass} font-mono`} type="number" min="0" value={trigger.region[key]} onChange={e => setRegion({ ...trigger.region, [key]: Number(e.target.value) })} />
                  </label>
                ))}
              </div>
              {trigger.recognitionMode !== 2 ? (
                <div className="space-y-3">
                  <label className={labelClass}><span>目标文字</span><input aria-label="触发器目标文字" placeholder="输入要检测的文字" className={inputClass} value={trigger.expectedText} onChange={e => setTrigger({ ...trigger, expectedText: e.target.value })} /></label>
                  <label className={labelClass}><span>文字匹配方式</span><select aria-label="触发器文字匹配方式" className={inputClass} value={trigger.matchMode} onChange={e => setTrigger({ ...trigger, matchMode: Number(e.target.value) })}>
                    {(bootstrap?.matchModes || []).map(option => <option key={option.value} value={option.value}>{option.display}</option>)}
                  </select></label>
                </div>
              ) : (
                <div className="space-y-3">
                  <label className={labelClass}><span>图片相似度 <span className="font-normal text-slate-500">（1–100）</span></span><input aria-label="图片相似度" className={inputClass} type="number" min="1" max="100" value={trigger.similarityPercent} onChange={e => setTrigger({ ...trigger, similarityPercent: Number(e.target.value) })} /></label>
                  <div className="rounded-xl border border-slate-800 bg-slate-900/50 p-3 space-y-3">
                    <div className="flex items-center justify-between gap-2 flex-wrap">
                      <span className={`inline-flex items-center gap-1.5 text-xs font-bold ${trigger.templatePngBase64 ? 'text-emerald-400' : 'text-amber-400'}`}>
                        {trigger.templatePngBase64 ? <CheckCircle2 className="h-3.5 w-3.5" /> : <ImageIcon className="h-3.5 w-3.5" />}
                        {trigger.templatePngBase64 ? '已截取图片模板' : '尚未截取图片模板'}
                      </span>
                      <button type="button" className={buttonClass} onClick={() => { try { setTrigger({ ...trigger, templatePngBase64: cropTemplate(trigger.region) }); setError(''); } catch (err) { setError(err instanceof Error ? err.message : '截取模板失败。'); } }}>按当前区域截取</button>
                    </div>
                    {trigger.templatePngBase64 && <div className="rounded-lg bg-slate-950/60 p-2 flex items-center justify-center overflow-auto"><img alt="触发器模板预览" className="max-w-full max-h-24" src={`data:image/png;base64,${trigger.templatePngBase64}`} /></div>}
                    <p className="text-[11px] leading-relaxed text-slate-500">更改区域后需重新截取；建议使用与设备分辨率一致的截图。</p>
                  </div>
                </div>
              )}
            </div>
          </div>
          <div className="min-w-0 p-4 sm:p-5 md:w-1/2 md:overflow-y-auto md:border-l border-t md:border-t-0 border-slate-800/60 bg-slate-950/20">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div><h3 className="text-sm font-bold text-slate-200">截图与区域定位</h3><p className="text-[11px] text-slate-500 mt-1">拖拽截图框选区域，图片模式自动生成模板。</p></div>
              <div className="flex flex-wrap gap-2">
                <button type="button" disabled={busy} className={buttonClass} onClick={() => void updateScreenshot()}>{busy ? <RefreshCw className="h-3.5 w-3.5 animate-spin" /> : <Camera className="h-3.5 w-3.5" />}手机截图</button>
                <label className={`${buttonClass} ${busy ? 'opacity-50 cursor-not-allowed' : ''}`}><Upload className="h-3.5 w-3.5" />上传截图<input type="file" accept="image/*" className="hidden" disabled={busy} onChange={e => { const file = e.target.files?.[0]; if (file) void updateScreenshot(file); e.target.value = ''; }} /></label>
              </div>
            </div>
            <div className="mt-4 rounded-2xl border border-slate-800 bg-[#020617] p-4 min-h-[220px] flex items-center justify-center overflow-auto">
              {hasScreenshot ? (
                <div className="relative inline-block max-w-full rounded-xl overflow-hidden border border-slate-800 shadow-xl">
                  <img ref={imageRef} src={`/api/plans/${encodeURIComponent(planId)}/screenshot?v=${shotVersion}`} alt="触发器区域截图" className="block max-w-full max-h-[50vh] select-none" onLoad={e => setImageSize({ width: e.currentTarget.naturalWidth, height: e.currentTarget.naturalHeight })} onError={() => setError('无法加载截图，请重新获取。')} />
                  <div aria-label="框选触发器区域" className="absolute inset-0 cursor-crosshair touch-none" onPointerDown={pointerDown} onPointerMove={pointerMove} onPointerUp={pointerUp} onPointerCancel={() => { dragRef.current = null; setDrag(null); }}>
                    {imageSize.width > 0 && <svg className="w-full h-full pointer-events-none" viewBox={`0 0 ${imageSize.width} ${imageSize.height}`} preserveAspectRatio="none"><rect x={selected.left} y={selected.top} width={selected.width} height={selected.height} fill="rgba(14,165,233,.2)" stroke="#38bdf8" strokeWidth={Math.max(2, imageSize.width / 300)} /></svg>}
                  </div>
                </div>
              ) : (
                <div className="text-center px-4 py-8">
                  <div className="inline-flex p-3 rounded-2xl bg-slate-900 border border-slate-800 text-slate-500"><ImageIcon className="h-6 w-6" /></div>
                  <p className="text-xs font-bold text-slate-400 mt-3">暂无流程截图</p>
                  <p className="text-[11px] text-slate-500 mt-1">获取手机截图或上传图片后即可框选。</p>
                </div>
              )}
            </div>
            <p className="text-[11px] leading-relaxed text-slate-500 mt-3">截图上传或捕获会立即保存；触发器设置需应用后再保存流程。</p>
          </div>
        </div>
        {error && <p role="alert" className="mx-5 mt-3 px-3 py-2 rounded-xl border border-rose-900/50 bg-rose-950/30 text-xs text-rose-400 flex items-center gap-2"><AlertCircle className="h-4 w-4 shrink-0" />{error}</p>}
        <div className="flex flex-wrap items-center justify-between gap-3 px-5 sm:px-6 py-4 border-t border-slate-800/60 bg-slate-950/40 shrink-0">
          <p className="text-[11px] text-slate-500">应用后请记得保存流程。</p>
          <div className="flex items-center gap-2">
          <button type="button" className={buttonClass} onClick={onClose}>取消</button>
          <button type="button" disabled={busy} className="px-4 py-2 rounded-xl text-xs font-bold bg-sky-600 hover:bg-sky-500 text-slate-950 transition cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed" onClick={() => void apply()}>应用到流程</button>
          </div>
        </div>
      </div>
    </div>
  );
}
