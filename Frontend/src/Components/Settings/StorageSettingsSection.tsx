import { useState, useEffect, useMemo } from 'react';
import { motion, AnimatePresence } from 'framer-motion';
import { FolderInput } from 'lucide-react';
import { CONTENT_TYPE_FOLDER, Settings as SettingsType } from '../../Models/types';
import { sendMessageToBackend } from '../../Utils/MessageUtils';
import { clampInt } from '../../Utils/NumberUtils';
import { useModal } from '../../Context/ModalContext';
import ConfirmationModal from '../ConfirmationModal';
import Button from '../Button';
import MigrationFlow from '../MigrationFlow';
import { useAppState } from '../../Context/AppStateContext';
import { useContentMigration } from '../../Context/ContentMigrationContext';

const normalizePath = (path: string) => path.replace(/\\/g, '/').replace(/\/+$/, '');

const TYPE_FOLDERS = Object.values(CONTENT_TYPE_FOLDER);

// The recording-path root a file currently lives under (the part before its content-type folder).
const deriveSourceRoot = (filePath: string) => {
  const p = normalizePath(filePath);
  const lower = p.toLowerCase();
  for (const folder of TYPE_FOLDERS) {
    const idx = lower.lastIndexOf('/' + folder.toLowerCase() + '/');
    if (idx >= 0) return p.slice(0, idx);
  }
  const lastSlash = p.lastIndexOf('/');
  return lastSlash > 0 ? p.slice(0, lastSlash) : p;
};

interface StorageSettingsSectionProps {
  settings: SettingsType;
  updateSettings: (updates: Partial<SettingsType>) => void;
}

export default function StorageSettingsSection({
  settings,
  updateSettings,
}: StorageSettingsSectionProps) {
  const appState = useAppState();
  const { isMigrating } = useContentMigration();
  const [localStorageLimit, setLocalStorageLimit] = useState<string>(String(settings.storageLimit));
  const [localReadyToDeleteWarningCount, setLocalReadyToDeleteWarningCount] = useState<string>(
    String(settings.readyToDeleteWarningCount ?? 10),
  );
  const { openModal, closeModal } = useModal();
  const driveUsedGb = appState.recordingDriveUsedGb;
  const driveFreeGb = appState.recordingDriveFreeGb;
  const hasDriveSpace = driveUsedGb !== null && driveFreeGb !== null;
  const driveTotalGb =
    driveUsedGb !== null && driveFreeGb !== null ? driveUsedGb + driveFreeGb : null;
  const driveUsedPercent =
    driveTotalGb && driveTotalGb > 0 && driveUsedGb !== null
      ? Math.min(100, (driveUsedGb / driveTotalGb) * 100)
      : 0;
  const driveFreePercent = 100 - driveUsedPercent;
  const driveBarColor =
    driveFreePercent <= 5 ? 'bg-error' : driveFreePercent <= 10 ? 'bg-warning' : 'bg-primary';

  const formatGigabytes = (value: number) => {
    if (value >= 100) return value.toFixed(0);
    if (value >= 10) return value.toFixed(1);
    return value.toFixed(2);
  };

  useEffect(() => {
    setLocalStorageLimit(String(settings.storageLimit));
  }, [settings.storageLimit]);

  useEffect(() => {
    setLocalReadyToDeleteWarningCount(String(settings.readyToDeleteWarningCount ?? 10));
  }, [settings.readyToDeleteWarningCount]);

  useEffect(() => {
    sendMessageToBackend('RefreshStorageStats');
  }, []);

  // Content whose video file is stored outside the current recording path (left behind after
  // the recording path was changed). The migration button below offers to consolidate it.
  const outsideContent = useMemo(() => {
    const root = normalizePath((settings.contentFolder || '').trim());
    if (!root) return [];
    const rootPrefix = root.toLowerCase() + '/';
    return appState.content.filter((c) => {
      const filePath = normalizePath(c.filePath || '');
      if (!filePath) return false;
      return !filePath.toLowerCase().startsWith(rootPrefix);
    });
  }, [appState.content, settings.contentFolder]);

  const outsideCount = outsideContent.length;
  const outsideSizeGb = useMemo(
    () => outsideContent.reduce((sum, c) => sum + (c.fileSizeKb || 0), 0) / (1024 * 1024),
    [outsideContent],
  );
  const fromPaths = useMemo(
    () =>
      Array.from(new Set(outsideContent.map((c) => deriveSourceRoot(c.filePath || '')))).filter(
        Boolean,
      ),
    [outsideContent],
  );

  const handleBrowseClick = () => {
    sendMessageToBackend('SetVideoLocation');
  };

  const handleMigrateClick = () => {
    openModal(
      <ConfirmationModal
        title="把影片搬到錄影資料夾"
        description={
          <MigrationFlow
            fromPaths={fromPaths}
            toPath={settings.contentFolder}
            count={outsideCount}
            sizeGb={outsideSizeGb}
          />
        }
        confirmText="搬移影片"
        cancelText="取消"
        onConfirm={() => {
          sendMessageToBackend('MigrateContent');
          closeModal();
        }}
        onCancel={closeModal}
      />,
      { size: 'xl' },
    );
  };

  const handleCacheBrowseClick = () => {
    sendMessageToBackend('SetCacheLocation');
  };

  // A limit below the current folder size makes the next check move older recordings to 準備刪除
  const confirmLimit = (limitGb: number, onConfirm: () => void, onCancel?: () => void) => {
    const currentFolderSizeGb = appState.currentFolderSizeGb;
    if (limitGb >= currentFolderSizeGb) {
      onConfirm();
      return;
    }

    openModal(
      <ConfirmationModal
        title="儲存上限提醒"
        description={`儲存上限（${limitGb} GB）比目前資料夾的大小（${currentFolderSizeGb.toFixed(2)} GB）還小。\n\n較舊的錄影會被移到「準備刪除」，直到你在那裡刪除它們。\n\n確定要繼續嗎？`}
        confirmText="套用上限"
        cancelText="取消"
        onConfirm={() => {
          onConfirm();
          closeModal();
        }}
        onCancel={() => {
          onCancel?.();
          closeModal();
        }}
      />,
    );
  };

  const handleStorageLimitBlur = () => {
    const numericLimit = clampInt(localStorageLimit, 1, 2147483647, 1);
    setLocalStorageLimit(String(numericLimit));
    if (numericLimit === settings.storageLimit) return;

    confirmLimit(
      numericLimit,
      () => updateSettings({ storageLimit: numericLimit }),
      // Reset to the previous value
      () => setLocalStorageLimit(String(settings.storageLimit)),
    );
  };

  const handleUnlimitedChange = (unlimited: boolean) => {
    if (unlimited) {
      updateSettings({ unlimitedStorage: true });
    } else {
      confirmLimit(settings.storageLimit, () => updateSettings({ unlimitedStorage: false }));
    }
  };

  const handleReadyToDeleteWarningCountBlur = () => {
    const numericCount = Math.max(1, Number(localReadyToDeleteWarningCount) || 10);
    setLocalReadyToDeleteWarningCount(String(numericCount));
    updateSettings({ readyToDeleteWarningCount: numericCount });
  };

  return (
    <div className="p-4 bg-base-300 rounded-lg shadow-md border border-custom">
      <div className="grid grid-cols-2 gap-4">
        {/* Recording Path */}
        <div className="form-control">
          <label className="label pb-1">
            <span className="label-text text-base-content">錄影資料夾</span>
          </label>
          <div className="flex space-x-2">
            <div className="join w-full">
              <input
                type="text"
                name="contentFolder"
                value={settings.contentFolder}
                onChange={(e) => updateSettings({ contentFolder: e.target.value })}
                placeholder="輸入或選擇資料夾路徑"
                className="input input-bordered flex-1 bg-base-200 join-item"
              />
              <button
                onClick={handleBrowseClick}
                className="btn btn-secondary bg-base-200 hover:bg-base-300 border-base-400 hover:border-base-400 font-semibold join-item"
              >
                瀏覽
              </button>
            </div>
          </div>
        </div>

        {/* Cache Folder Path */}
        <div className="form-control">
          <label className="label pb-1">
            <span className="label-text text-base-content">快取資料夾</span>
          </label>
          <div className="flex space-x-2">
            <div className="join w-full">
              <input
                type="text"
                name="cacheFolder"
                value={settings.cacheFolder}
                onChange={(e) => updateSettings({ cacheFolder: e.target.value })}
                placeholder="輸入或選擇存放縮圖與資料的資料夾"
                className="input input-bordered flex-1 bg-base-200 join-item"
              />
              <button
                onClick={handleCacheBrowseClick}
                className="btn btn-secondary bg-base-200 hover:bg-base-300 border-base-400 hover:border-base-400 font-semibold join-item"
              >
                瀏覽
              </button>
            </div>
          </div>
        </div>

        {/* Storage Limit */}
        <div className="form-control">
          <label className="label block px-0 pb-1">
            <span className="label-text text-base-content">儲存上限（GB）</span>
          </label>

          <div className="join w-full">
            <input
              type="number"
              name="storageLimit"
              value={settings.unlimitedStorage ? '' : localStorageLimit}
              onChange={(e) => setLocalStorageLimit(e.target.value)}
              onBlur={handleStorageLimitBlur}
              disabled={settings.unlimitedStorage}
              placeholder={settings.unlimitedStorage ? '不限' : '設定最多可用幾 GB'}
              min="1"
              className="input input-bordered join-item bg-base-200 w-full block outline-none focus:border-base-400 disabled:bg-base-200 disabled:border-base-400 disabled:placeholder:opacity-100 disabled:placeholder:text-base-content/50"
            />
            {/* Positioned like the input, so its left border paints over the input's edge */}
            <label className="btn btn-secondary bg-base-200 hover:bg-base-300 border-base-400 hover:border-base-400 font-semibold join-item gap-2 relative">
              <input
                type="checkbox"
                name="unlimitedStorage"
                checked={settings.unlimitedStorage}
                onChange={(e) => handleUnlimitedChange(e.target.checked)}
                className="checkbox checkbox-primary checkbox-sm"
              />
              不限
            </label>
          </div>
          <div className="mt-1 px-1 text-xs opacity-70 leading-snug">
            {settings.unlimitedStorage
              ? '不會為了騰出空間把影片移到「準備刪除」。磁碟快滿時錄影會停止。'
              : '超過上限時，較舊的完整錄影與重播緩衝會移到「準備刪除」。'}
          </div>
        </div>

        {/* Ready-to-delete warning count */}
        <div className="form-control">
          <label className="label block px-0 pb-1">
            <span className="label-text text-base-content">準備刪除提醒數量</span>
          </label>
          <input
            type="number"
            name="readyToDeleteWarningCount"
            value={localReadyToDeleteWarningCount}
            onChange={(e) => setLocalReadyToDeleteWarningCount(e.target.value)}
            onBlur={handleReadyToDeleteWarningCountBlur}
            placeholder="超過此數量時提醒刪除"
            min="1"
            className="input input-bordered bg-base-200 w-full block outline-none focus:border-base-400"
          />
          <label className="label px-0 pt-1">
            <span className="label-text-alt text-base-content/60">
              準備刪除區超過此部數時，啟動與新影片加入會跳出提醒（預設 10）
            </span>
          </label>
        </div>

        <div className="form-control">
          <label className="label flex w-full justify-between px-0 pb-1">
            <span className="label-text flex items-center gap-2 text-base-content">
              儲存空間使用量
            </span>
            <span className="label-text-alt text-base-content/60">
              {hasDriveSpace ? `已使用 ${Math.round(driveUsedPercent)}%` : '檢查中…'}
            </span>
          </label>
          <div className="flex h-12 flex-col justify-center gap-1.5 rounded-lg border border-base-400 bg-base-200 px-3">
            <div className="h-1.5 w-full overflow-hidden rounded-full bg-base-400">
              <div
                className={`h-full rounded-full transition-all duration-300 ${driveBarColor}`}
                style={{ width: `${driveUsedPercent}%` }}
              />
            </div>
            <div className="flex justify-between text-xs text-base-content/60 tabular-nums">
              <span>{hasDriveSpace ? `已用 ${formatGigabytes(driveUsedGb)} GB` : '已用 — GB'}</span>
              <span>{hasDriveSpace ? `剩餘 ${formatGigabytes(driveFreeGb)} GB` : '剩餘 — GB'}</span>
            </div>
          </div>
        </div>
      </div>

      {/* Migrate content stored outside the recording path */}
      <AnimatePresence>
        {outsideCount > 0 && (
          <motion.div
            initial={{ opacity: 0, height: 0 }}
            animate={{
              opacity: 1,
              height: 'fit-content',
              transition: {
                duration: 0.3,
                height: { type: 'spring', stiffness: 300, damping: 30 },
              },
            }}
            exit={{
              opacity: 0,
              height: 0,
              transition: {
                duration: 0.2,
              },
            }}
            style={{ overflow: 'hidden' }}
          >
            <div className="mt-4 flex flex-col gap-3 rounded-lg border border-base-400 bg-base-200 p-4 sm:flex-row sm:items-center sm:justify-between">
              <div className="min-w-0">
                <p className="text-base-content font-medium">
                  有 {outsideCount} 支影片（{outsideSizeGb.toFixed(2)} GB）存放在錄影資料夾以外
                </p>
                <p className="text-sm text-base-content text-opacity-60">
                  把它們搬進錄影資料夾，所有影片就能集中在同一個地方。
                </p>
              </div>
              <Button
                variant="primary"
                className="gap-2 shrink-0"
                onClick={handleMigrateClick}
                loading={isMigrating}
              >
                {!isMigrating && <FolderInput size={16} className="shrink-0" />}
                <span className="inline-block">{isMigrating ? '搬移中…' : '搬到錄影資料夾'}</span>
              </Button>
            </div>
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}
