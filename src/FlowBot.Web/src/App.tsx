import React, { useState } from 'react';
import { motion, AnimatePresence } from 'motion/react';
import { CheckCircle2, MessageSquare, AlertCircle } from 'lucide-react';
import EditorView from './components/EditorView';
import LogsView from './components/LogsView';

export default function App() {
  const [activeView, setActiveView] = useState<'editor' | 'logs'>('editor');
  
  // Global Toast Notification Banner State
  const [toastMessage, setToastMessage] = useState<string | null>(null);
  const [toastTimer, setToastTimer] = useState<NodeJS.Timeout | null>(null);

  const showGlobalMessage = (text: string) => {
    if (toastTimer) {
      clearTimeout(toastTimer);
    }
    
    setToastMessage(text);
    
    // Auto fade-out after 3.5 seconds
    const timer = setTimeout(() => {
      setToastMessage(null);
    }, 3500);
    setToastTimer(timer);
  };

  return (
    <div className="relative h-screen w-screen overflow-hidden bg-[#020617] font-sans select-none antialiased text-slate-200">
      
      {/* View router pages */}
      <AnimatePresence mode="wait">
        {activeView === 'editor' ? (
          <motion.div
            key="editor"
            initial={{ opacity: 0, scale: 0.99 }}
            animate={{ opacity: 1, scale: 1 }}
            exit={{ opacity: 0, scale: 0.99 }}
            transition={{ duration: 0.18 }}
            className="w-full h-full"
          >
            <EditorView 
              onNavigateToLogs={() => setActiveView('logs')}
              onShowMessage={showGlobalMessage}
            />
          </motion.div>
        ) : (
          <motion.div
            key="logs"
            initial={{ opacity: 0, y: 10 }}
            animate={{ opacity: 1, y: 0 }}
            exit={{ opacity: 0, y: 10 }}
            transition={{ duration: 0.18 }}
            className="w-full h-full overflow-y-auto"
          >
            <LogsView 
              onBack={() => setActiveView('editor')}
              onShowMessage={showGlobalMessage}
            />
          </motion.div>
        )}
      </AnimatePresence>

      {/* Global floating Toast Banner Notification Popups */}
      <AnimatePresence>
        {toastMessage && (
          <motion.div
            initial={{ opacity: 0, y: -24, scale: 0.95 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: -24, scale: 0.95 }}
            transition={{ type: 'spring', stiffness: 350, damping: 25 }}
            className="fixed top-6 right-6 z-50 max-w-sm"
          >
            <div className="bg-slate-900 border border-slate-800/80 text-white rounded-2xl shadow-xl shadow-slate-950/20 px-4 py-3.5 flex items-start gap-3 backdrop-blur-md">
              <CheckCircle2 className="text-emerald-500 h-5 w-5 mt-0.5 shrink-0" />
              <div className="min-w-0 flex-1">
                <span className="text-xs font-semibold text-slate-200 leading-relaxed block break-words whitespace-pre-line">
                  {toastMessage}
                </span>
              </div>
            </div>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}
