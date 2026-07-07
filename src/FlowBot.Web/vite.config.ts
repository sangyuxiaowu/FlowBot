import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import path from 'path';
import {defineConfig} from 'vite';

const appRawRemoteEditorDir = path.resolve(__dirname, '../FlowBot.App/Resources/Raw/remote-editor');

export default defineConfig(() => {
  return {
    base: '/',
    build: {
      outDir: appRawRemoteEditorDir,
      emptyOutDir: true,
    },
    plugins: [react(), tailwindcss()],
    resolve: {
      alias: {
        '@': path.resolve(__dirname, '.'),
      },
    },
    server: {
    },
  };
});
