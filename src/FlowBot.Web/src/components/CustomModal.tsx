import React from 'react';
import { motion, AnimatePresence } from 'motion/react';
import { Settings } from 'lucide-react';

interface CustomModalData {
  isOpen: boolean;
  type: 'alert' | 'confirm' | 'prompt';
  title: string;
  message: string | string[];
  placeholder?: string;
  defaultValue?: string;
  onConfirm: (val: string) => void;
  onCancel?: () => void;
}

interface CustomModalProps {
  customModal: CustomModalData | null;
  modalInput: string;
  setModalInput: (val: string) => void;
}

export default function CustomModal({ customModal, modalInput, setModalInput }: CustomModalProps) {
  return (
    <AnimatePresence>
      {customModal && customModal.isOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          {/* Backdrop Overlay */}
          <motion.div
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            onClick={() => {
              if (customModal.type !== 'alert' && customModal.onCancel) {
                customModal.onCancel();
              } else if (customModal.type === 'alert') {
                customModal.onConfirm('');
              }
            }}
            className="absolute inset-0 bg-slate-950/80 backdrop-blur-sm"
          />

          {/* Modal Dialog Content Container */}
          <motion.div
            initial={{ scale: 0.95, opacity: 0, y: 10 }}
            animate={{ scale: 1, opacity: 1, y: 0 }}
            exit={{ scale: 0.95, opacity: 0, y: 10 }}
            transition={{ type: 'spring', duration: 0.3 }}
            className="relative bg-[#0f172a] border border-slate-800 shadow-2xl rounded-3xl p-6 max-w-md w-full flex flex-col space-y-4 text-slate-200 z-10"
            onKeyDown={(e) => {
              if (e.key === 'Enter') {
                e.preventDefault();
                if (customModal.type === 'prompt') {
                  customModal.onConfirm(modalInput);
                } else {
                  customModal.onConfirm('');
                }
              } else if (e.key === 'Escape') {
                if (customModal.type !== 'alert' && customModal.onCancel) {
                  customModal.onCancel();
                } else if (customModal.type === 'alert') {
                  customModal.onConfirm('');
                }
              }
            }}
          >
            {/* Header */}
            <div className="flex items-center gap-3">
              <div className={`p-2 rounded-xl bg-slate-900 border border-slate-800 ${
                customModal.type === 'alert' ? 'text-amber-400' : customModal.type === 'confirm' ? 'text-rose-400' : 'text-sky-400'
              }`}>
                <Settings className="h-5 w-5" />
              </div>
              <h3 className="font-extrabold text-slate-100 tracking-tight text-base">
                {customModal.title}
              </h3>
            </div>

            {/* Body */}
            <div className="text-xs text-slate-400 leading-relaxed font-sans py-1">
              {Array.isArray(customModal.message) ? (
                <div className="space-y-1.5 bg-slate-950/40 p-3 rounded-xl border border-slate-850">
                  {customModal.message.map((msg, i) => (
                    <div key={i} className="flex items-start gap-2">
                      <span className="text-sky-400 font-bold select-none">•</span>
                      <span>{msg}</span>
                    </div>
                  ))}
                </div>
              ) : (
                <p>{customModal.message}</p>
              )}

              {/* Input block for prompt mode */}
              {customModal.type === 'prompt' && (
                <div className="mt-3">
                  <input
                    autoFocus
                    type="text"
                    placeholder={customModal.placeholder || '请输入...'}
                    value={modalInput}
                    onChange={(e) => setModalInput(e.target.value)}
                    className="w-full text-xs font-semibold bg-slate-950 border border-slate-800 focus:border-sky-500 text-slate-200 rounded-xl px-4 py-2.5 focus:outline-none transition-all placeholder:text-slate-600"
                  />
                </div>
              )}
            </div>

            {/* Footer / Actions buttons */}
            <div className="flex items-center justify-end gap-2.5 pt-2">
              {/* Cancel option if not simple alert modal */}
              {customModal.type !== 'alert' && (
                <button
                  type="button"
                  onClick={() => customModal.onCancel && customModal.onCancel()}
                  className="px-4 py-2 text-xs font-bold border border-slate-800 bg-slate-900 hover:bg-slate-800 text-slate-300 rounded-xl transition cursor-pointer select-none"
                >
                  取消
                </button>
              )}
              
              <button
                type="button"
                onClick={() => {
                  if (customModal.type === 'prompt') {
                    customModal.onConfirm(modalInput);
                  } else {
                    customModal.onConfirm('');
                  }
                }}
                className="px-4 py-2 text-xs font-bold bg-sky-600 hover:bg-sky-500 text-slate-950 rounded-xl transition cursor-pointer select-none"
              >
                确定
              </button>
            </div>
          </motion.div>
        </div>
      )}
    </AnimatePresence>
  );
}
