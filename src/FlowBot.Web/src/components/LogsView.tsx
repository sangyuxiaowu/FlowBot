import React, { useState, useEffect } from 'react';
import { motion, AnimatePresence } from 'motion/react';
import { 
  ArrowLeft, 
  RefreshCw, 
  CheckCircle2, 
  XCircle, 
  Image as ImageIcon, 
  Calendar, 
  ListOrdered, 
  X, 
  Info, 
  ChevronDown, 
  ChevronUp,
  TrendingUp
} from 'lucide-react';
import { apiService } from '../apiService';
import { LogEntry, LogsData } from '../types';

interface LogsViewProps {
  onBack: () => void;
  onShowMessage: (text: string) => void;
}

export default function LogsView({ onBack, onShowMessage }: LogsViewProps) {
  const [logs, setLogs] = useState<LogEntry[]>([]);
  const [maxEntries, setMaxEntries] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [filter, setFilter] = useState<'all' | 'success' | 'fail'>('all');
  
  // Track which logs are expanded by index
  const [expandedLogs, setExpandedLogs] = useState<Record<string, boolean>>({});
  
  // Image modal state
  const [modalImage, setModalImage] = useState<{ url: string; title: string } | null>(null);

  const fetchLogs = async (silent = false) => {
    if (!silent) setLoading(true);
    setError(null);
    try {
      const data = await apiService.getLogs();
      setLogs(data.logs || []);
      setMaxEntries(data.maxEntries || 0);
      
      if (silent) {
        onShowMessage('日志已刷新');
      }
    } catch (err: any) {
      console.error(err);
      setError(err.message || '获取日志失败');
      onShowMessage('获取日志失败: ' + (err.message || ''));
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchLogs();
  }, []);

  const toggleExpand = (id: string) => {
    setExpandedLogs(prev => ({
      ...prev,
      [id]: !prev[id]
    }));
  };

  const filteredLogs = logs.filter(log => {
    if (filter === 'success') return log.succeeded;
    if (filter === 'fail') return !log.succeeded;
    return true;
  });

  const successCount = logs.filter(log => log.succeeded).length;
  const failedCount = logs.length - successCount;

  const formatDate = (value: string) => {
    const date = new Date(value);
    if (isNaN(date.getTime())) return value || '';
    return date.toLocaleString('zh-CN', { hour12: false });
  };

  return (
    <div className="h-screen bg-[#020617] text-slate-200 selection:bg-sky-500/20 selection:text-sky-300 font-sans flex flex-col overflow-hidden">
      <div className="max-w-6xl w-full mx-auto px-4 py-6 sm:px-6 lg:px-8 flex-1 flex flex-col overflow-hidden">
        {/* Header Hero Section */}
        <div className="shrink-0 flex flex-col md:flex-row md:items-center md:justify-between gap-4 mb-4 border-b border-slate-800 pb-4">
          <div>
            <h1 className="text-3xl font-extrabold text-slate-100 tracking-tight flex items-center gap-2">
              <TrendingUp className="text-sky-400 h-8 w-8" />
              FlowBot <span className="text-sky-400 font-light">执行日志</span>
            </h1>
            <p className="mt-2 text-sm text-slate-400 max-w-2xl leading-relaxed">
              显示手机端最近执行记录的完整明细，不截断步骤，便于排查主流程与分支实际执行顺序。
            </p>
          </div>
          
          <div className="flex flex-wrap items-center gap-3">
            <button
              onClick={onBack}
              className="inline-flex items-center gap-2 px-4 py-2.5 border border-slate-800 bg-slate-900 hover:bg-slate-800 hover:border-slate-700 text-slate-200 font-semibold rounded-xl text-sm transition-all duration-200 shadow-sm cursor-pointer"
            >
              <ArrowLeft className="h-4 w-4" />
              返回编辑器
            </button>
            <button
              onClick={() => fetchLogs(true)}
              disabled={loading}
              className="inline-flex items-center gap-2 px-4 py-2.5 bg-sky-600 hover:bg-sky-500 active:bg-sky-700 disabled:opacity-50 text-slate-950 font-bold rounded-xl text-sm transition-all duration-200 shadow-md hover:shadow-lg shadow-sky-600/10 cursor-pointer"
            >
              <RefreshCw className={`h-4 w-4 ${loading ? 'animate-spin' : ''}`} />
              刷新日志
            </button>
          </div>
        </div>

        {/* Metric Cards Grid */}
        <div className="shrink-0 grid grid-cols-2 lg:grid-cols-4 gap-4 mb-4">
          <div className="bento-card">
            <span className="text-xs font-semibold text-slate-400 uppercase tracking-widest block mb-2">日志条数</span>
            <div className="flex items-baseline gap-2 mt-auto">
              <span className="text-3xl font-light text-slate-100">{logs.length}</span>
              <span className="text-xs text-slate-500 font-medium">条记录</span>
            </div>
          </div>
          
          <div className="bento-card border-emerald-500/20 bg-gradient-to-br from-emerald-950/10 to-transparent">
            <span className="text-xs font-semibold text-emerald-400/80 uppercase tracking-widest block mb-2">成功次数</span>
            <div className="flex items-baseline gap-2 mt-auto">
              <span className="text-3xl font-light text-emerald-400">{successCount}</span>
              <span className="text-xs text-emerald-500/80 font-medium">
                {logs.length > 0 ? `${Math.round((successCount / logs.length) * 100)}% 成功率` : '0%'}
              </span>
            </div>
          </div>

          <div className="bento-card border-rose-500/20 bg-gradient-to-br from-rose-950/10 to-transparent">
            <span className="text-xs font-semibold text-rose-400/80 uppercase tracking-widest block mb-2">失败次数</span>
            <div className="flex items-baseline gap-2 mt-auto">
              <span className="text-3xl font-light text-rose-400">{failedCount}</span>
              <span className="text-xs text-rose-500/80 font-medium">
                {logs.length > 0 ? `${Math.round((failedCount / logs.length) * 100)}% 失败率` : '0%'}
              </span>
            </div>
          </div>

          <div className="bento-card">
            <span className="text-xs font-semibold text-slate-400 uppercase tracking-widest block mb-2">最大保留</span>
            <div className="flex items-baseline gap-2 mt-auto">
              <span className="text-3xl font-light text-slate-100">{maxEntries}</span>
              <span className="text-xs text-slate-500 font-medium">条日志</span>
            </div>
          </div>
        </div>

        {/* Filter Toolbar */}
        <div className="shrink-0 flex items-center justify-between gap-4 mb-4">
          <div className="flex p-1 bg-slate-900 border border-slate-800 rounded-xl max-w-xs">
            <button
              onClick={() => setFilter('all')}
              className={`px-4 py-1.5 text-xs font-bold rounded-lg transition-all duration-200 cursor-pointer ${
                filter === 'all' 
                  ? 'bg-slate-800 text-sky-400 shadow-sm' 
                  : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              全部 ({logs.length})
            </button>
            <button
              onClick={() => setFilter('success')}
              className={`px-4 py-1.5 text-xs font-bold rounded-lg transition-all duration-200 cursor-pointer ${
                filter === 'success' 
                  ? 'bg-emerald-950/40 border border-emerald-500/20 text-emerald-400 shadow-sm' 
                  : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              成功 ({successCount})
            </button>
            <button
              onClick={() => setFilter('fail')}
              className={`px-4 py-1.5 text-xs font-bold rounded-lg transition-all duration-200 cursor-pointer ${
                filter === 'fail' 
                  ? 'bg-rose-950/40 border border-rose-500/20 text-rose-400 shadow-sm' 
                  : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              失败 ({failedCount})
            </button>
          </div>
        </div>

        {/* Status Error Box */}
        {error && (
          <div className="shrink-0 bg-rose-950/20 border border-rose-500/30 rounded-2xl p-4 mb-4 flex items-start gap-3">
            <XCircle className="text-rose-400 h-5 w-5 mt-0.5 shrink-0" />
            <div>
              <h3 className="font-bold text-rose-200">读取日志失败</h3>
              <p className="text-sm text-rose-400 mt-1">{error}</p>
              <button 
                onClick={() => fetchLogs()} 
                className="mt-3 text-xs bg-rose-600 hover:bg-rose-500 text-slate-950 font-bold py-1.5 px-3 rounded-lg transition-all cursor-pointer"
              >
                重试加载
              </button>
            </div>
          </div>
        )}

        {/* Scrollable Container for main list / states */}
        <div className="flex-1 min-h-0 overflow-y-auto pr-1 space-y-4">
          {/* Empty State */}
          {!loading && !error && filteredLogs.length === 0 && (
          <div className="bg-slate-900 rounded-3xl border border-slate-800 p-12 text-center max-w-xl mx-auto shadow-sm">
            <div className="bg-slate-950 rounded-2xl h-14 w-14 flex items-center justify-center mx-auto mb-4 border border-slate-800">
              <Info className="text-slate-400 h-6 w-6" />
            </div>
            <h3 className="text-lg font-bold text-slate-200">还没有对应的执行日志</h3>
            <p className="text-sm text-slate-400 mt-2 leading-relaxed">
              从 APP 首页、通知栏或远程编辑测试完成后，这里会显示最近的执行结果。
            </p>
          </div>
        )}

        {/* Loading Spinner */}
        {loading && (
          <div className="py-20 flex flex-col items-center justify-center gap-4">
            <div className="relative flex items-center justify-center">
              <div className="animate-spin rounded-full h-12 w-12 border-4 border-slate-800 border-t-sky-400"></div>
            </div>
            <span className="text-sm text-slate-400 font-medium">正在读取执行明细...</span>
          </div>
        )}

        {/* Logs List cards */}
        {!loading && filteredLogs.length > 0 && (
          <div className="space-y-4">
            {filteredLogs.map((log) => {
              const isExpanded = !!expandedLogs[log.id];
              return (
                <motion.article 
                  layout="position"
                  key={log.id}
                  className="bento-card"
                >
                  {/* Card Header clickable to expand/collapse */}
                  <div 
                    onClick={() => toggleExpand(log.id)}
                    className="flex justify-between items-start gap-4 cursor-pointer selection:bg-transparent"
                  >
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-2 mb-1.5">
                        <span className="text-base font-bold text-slate-100 tracking-tight block truncate">
                          {log.planName || '未命名流程'}
                        </span>
                        
                        <span className={`inline-flex items-center gap-1 text-[11px] font-extrabold px-2 py-0.5 rounded-full ${
                          log.succeeded 
                            ? 'bg-emerald-950/30 text-emerald-400 border border-emerald-500/20' 
                            : 'bg-rose-950/30 text-rose-400 border border-rose-500/20'
                        }`}>
                          {log.succeeded ? (
                            <>
                              <CheckCircle2 className="h-3 w-3" />
                              成功
                            </>
                          ) : (
                            <>
                              <XCircle className="h-3 w-3" />
                              失败
                            </>
                          )}
                        </span>
                      </div>
                      
                      <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-slate-500 font-mono">
                        <span className="flex items-center gap-1">
                          <Calendar className="h-3.5 w-3.5 text-slate-500" />
                          {formatDate(log.createdAt)}
                        </span>
                        <span className="text-slate-700">•</span>
                        <span className="flex items-center gap-1">
                          <ListOrdered className="h-3.5 w-3.5 text-slate-500" />
                          {(log.details || []).length} 条明细
                        </span>
                      </div>
                    </div>

                    <button 
                      className="p-1.5 text-slate-400 hover:text-slate-200 hover:bg-slate-800 rounded-lg transition-all"
                      aria-label="展开/收起明细"
                    >
                      {isExpanded ? <ChevronUp className="h-4 w-4" /> : <ChevronDown className="h-4 w-4" />}
                    </button>
                  </div>

                  {/* Summary Highlight Line */}
                  {log.summary && (
                    <div className="mt-4 p-3 bg-slate-950 border border-slate-800/80 rounded-xl text-xs font-semibold text-slate-300 leading-relaxed font-mono">
                      {log.summary}
                    </div>
                  )}

                  {/* Expandable Step details list */}
                  <AnimatePresence initial={false}>
                    {isExpanded && (
                      <motion.div
                        initial={{ height: 0, opacity: 0 }}
                        animate={{ height: 'auto', opacity: 1 }}
                        exit={{ height: 0, opacity: 0 }}
                        transition={{ duration: 0.2 }}
                        className="overflow-hidden mt-4 border-t border-slate-800 pt-4"
                      >
                        <h4 className="text-[10px] font-bold text-slate-500 uppercase tracking-widest mb-2 font-mono">执行痕迹明细</h4>
                        {log.details && log.details.length > 0 ? (
                          <div className="border border-slate-800 rounded-xl overflow-hidden bg-slate-950/40">
                            <ol className="divide-y divide-slate-800 max-h-96 overflow-y-auto">
                              {log.details.map((detail, idx) => (
                                <li key={idx} className="flex items-start gap-3 p-3 text-xs leading-relaxed hover:bg-slate-900/40 transition-all font-mono">
                                  <span className="inline-flex items-center justify-center shrink-0 w-5 h-5 rounded bg-slate-800 text-[10px] font-bold text-sky-400">
                                    {idx + 1}
                                  </span>
                                  <div className="flex-1 min-w-0 text-slate-300 mt-0.5">
                                    {detail.text || ''}
                                  </div>
                                  {detail.imageUrl && (
                                    <button
                                      onClick={() => setModalImage({ 
                                        url: detail.imageUrl!, 
                                        title: detail.text || '识别区域截图' 
                                      })}
                                      className="p-1 text-sky-400 hover:text-sky-300 bg-sky-950/40 hover:bg-sky-900/40 border border-sky-800/50 rounded-lg shrink-0 transition-all cursor-pointer"
                                      title="查看对应截图"
                                    >
                                      <ImageIcon className="h-4 w-4" />
                                    </button>
                                  )}
                                </li>
                              ))}
                            </ol>
                          </div>
                        ) : (
                          <div className="text-xs text-slate-500 py-2">没有执行步骤明细。</div>
                        )}
                      </motion.div>
                    )}
                  </AnimatePresence>
                </motion.article>
              );
            })}
          </div>
        )}
        </div>
      </div>

      {/* Screenshot viewer modal */}
      <AnimatePresence>
        {modalImage && (
          <motion.div
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            onClick={() => setModalImage(null)}
            className="fixed inset-0 bg-black/80 flex items-center justify-center p-4 z-50 backdrop-blur-sm"
          >
            <motion.div
              initial={{ scale: 0.95, opacity: 0 }}
              animate={{ scale: 1, opacity: 1 }}
              exit={{ scale: 0.95, opacity: 0 }}
              onClick={(e) => e.stopPropagation()}
              className="bg-slate-900 border border-slate-800 rounded-2xl w-full max-w-3xl max-h-[90vh] overflow-hidden shadow-2xl flex flex-col text-white"
            >
              {/* Modal Header */}
              <div className="flex items-center justify-between p-4 border-b border-slate-800">
                <h3 className="text-sm font-bold text-slate-200 truncate pr-4 font-mono">{modalImage.title}</h3>
                <button
                  onClick={() => setModalImage(null)}
                  className="p-1 bg-slate-800 hover:bg-slate-700 text-slate-400 hover:text-white rounded-lg transition-all cursor-pointer"
                >
                  <X className="h-4 w-4" />
                </button>
              </div>
              
              {/* Modal Body */}
              <div className="flex-1 overflow-auto p-4 flex justify-center items-center bg-slate-950 min-h-[300px]">
                <img
                  src={modalImage.url}
                  alt="步骤执行截图"
                  className="max-w-full max-h-[70vh] object-contain rounded-lg border border-slate-800 shadow-md bg-white/5"
                />
              </div>
            </motion.div>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}
