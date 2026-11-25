import { useEffect, useState } from 'react';
import { Check, Info, VideoOff } from 'lucide-react';
import Button from './Button';
import { sendMessageToBackend } from '../Utils/MessageUtils';

const HEVC_MIME_TYPE = 'video/mp4; codecs="hvc1.1.6.L120.90"';

export const isHevcPlaybackSupported = () =>
  typeof MediaSource !== 'undefined' && MediaSource.isTypeSupported(HEVC_MIME_TYPE);

export const isHevcEncoder = (encoderId?: string) =>
  !!encoderId && (encoderId.includes('hevc') || encoderId.includes('h265'));

// The extension is a Windows Store package; Linux plays H.265 through its own codecs
const isWindows = () => /Windows/i.test(navigator.userAgent);

// Offers to install Microsoft's HEVC Video Extension when WebView2 can't play H.265.
// WebView2 only picks up the codec after a restart, so the installed state asks the user to reopen Segra.
export default function HevcExtensionWarning({
  variant = 'banner',
  className = '',
}: {
  variant?: 'banner' | 'player';
  className?: string;
}) {
  const [status, setStatus] = useState<'idle' | 'installing' | 'installed'>('idle');

  useEffect(() => {
    const handleMessage = (event: CustomEvent) => {
      if (event.detail?.method !== 'HevcExtensionInstallFinished') return;
      setStatus(event.detail?.content?.success ? 'installed' : 'idle');
    };

    window.addEventListener('websocket-message', handleMessage as EventListener);
    return () => {
      window.removeEventListener('websocket-message', handleMessage as EventListener);
    };
  }, []);

  if (!isWindows() || isHevcPlaybackSupported()) return null;

  const actionButton = status !== 'installed' && (
    <Button
      variant="primary"
      size="sm"
      className="shrink-0"
      loading={status === 'installing'}
      onClick={() => {
        setStatus('installing');
        sendMessageToBackend('InstallHevcExtension');
      }}
    >
      {status === 'installing' ? '安裝中' : '安裝'}
    </Button>
  );

  if (variant === 'player') {
    const Icon = status === 'installed' ? Check : VideoOff;
    return (
      <div
        className={`flex flex-col items-center justify-center gap-3 text-center ${className}`}
        role="status"
      >
        <Icon
          size={40}
          className={status === 'installed' ? 'text-success' : 'text-base-content/40'}
        />
        <div>
          <p className="font-semibold text-base-content">
            {status === 'installed' ? '重新開啟 Segra 就能播放這支影片' : '這支影片無法播放'}
          </p>
          <p className="text-sm text-base-content/60 mt-1">
            {status === 'installed'
              ? 'HEVC 視訊延伸模組已安裝。'
              : '它是 H.265 影片，需要 Microsoft 的 HEVC 視訊延伸模組。'}
          </p>
        </div>
        {actionButton}
      </div>
    );
  }

  const Icon = status === 'installed' ? Check : Info;
  return (
    <div
      className={`bg-base-300 border border-warning/60 rounded-lg px-4 py-3 text-sm flex items-center gap-3 ${className}`}
      role="status"
    >
      <Icon
        size={20}
        className={`shrink-0 ${status === 'installed' ? 'text-success' : 'text-warning'}`}
      />
      <span className="min-w-0 flex-1">
        {status === 'installed'
          ? 'HEVC 視訊延伸模組已安裝，重新開啟 Segra 就能播放 H.265 影片。'
          : 'H.265 影片需要 Microsoft 的 HEVC 視訊延伸模組才能在 Segra 裡播放。'}
      </span>
      {actionButton}
    </div>
  );
}
