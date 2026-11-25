import { useMemo, useRef, useState, useEffect, useCallback } from 'react';
import { useSettings } from '../Context/SettingsContext';
import { useAppState } from '../Context/AppStateContext';
import {
  Content,
  includeInHighlight,
  CONTENT_TYPE_FOLDER,
  MENU_ITEM,
  MENU_ITEM_LABELS,
  displayGameName,
} from '../Models/types';
import { sendMessageToBackend } from '../Utils/MessageUtils';
import { openFileLocation } from '../Utils/FileUtils';
import {
  isPendingEditSourceType,
  resolvePendingEditSourceType,
  sendMoveToPendingEdit,
  sendMoveOutOfPendingEdit,
} from '../Utils/PendingEditUtils';
import {
  isRecordingSourceType,
  resolveRecordingSourceType,
  sendMoveOutOfReadyToDelete,
} from '../Utils/ReadyToDeleteUtils';
import { useAuth } from '../Hooks/useAuth.tsx';
import { useModal } from '../Context/ModalContext';
import UploadModal from './UploadModal';
import {
  Upload,
  FolderOpen,
  PenLine,
  Trash2,
  Link,
  Check,
  Ellipsis,
  Minimize2,
  Crown,
  ExternalLink,
  Copy,
  Inbox,
  FolderOutput,
} from 'lucide-react';
import { useAiHighlights } from '../Context/AiHighlightsContext';
import { useCompression } from '../Context/CompressionContext';
import Button from './Button';
import { useDeleteConfirmation } from '../Hooks/useDeleteConfirmation';

type VideoType =
  'Session' | 'Buffer' | 'Clip' | 'Highlight' | 'PendingEdit' | 'ReadyToDelete' | 'External';

interface VideoCardProps {
  content?: Content; // Optional for skeleton cards
  type: VideoType;
  onClick?: (video: Content, event: React.MouseEvent) => void; // Click handler for the entire card
  isLoading?: boolean; // Indicates if this is a loading (skeleton) card
  isSelected?: boolean; // Whether this card is selected in multi-select mode
  isSelectionMode?: boolean; // Whether multi-select mode is active
  isHighlighted?: boolean; // Briefly pulse the card to draw attention (e.g. after import)
}

export default function ContentCard({
  content,
  type,
  onClick,
  isLoading,
  isSelected = false,
  isSelectionMode = false,
  isHighlighted = false,
}: VideoCardProps) {
  const { enableAi, airplaneMode } = useSettings();
  const { cacheFolder } = useAppState();
  const { session } = useAuth();
  const { openModal, closeModal } = useModal();
  const { aiProgress } = useAiHighlights();
  const { compressionProgress, isCompressing } = useCompression();
  const confirmDelete = useDeleteConfirmation();

  const isBeingCompressed = content?.filePath ? isCompressing(content.filePath) : false;
  const currentCompressionProgress = content?.filePath
    ? compressionProgress[content.filePath]
    : undefined;

  const dropdownRef = useRef<HTMLDivElement>(null);
  const dropdownTriggerRef = useRef<HTMLLabelElement>(null);
  const [isDropdownOpen, setIsDropdownOpen] = useState(false);
  const [copied, setCopied] = useState(false);
  const [opened, setOpened] = useState(false);
  const [isRenaming, setIsRenaming] = useState(false);
  const [renameValue, setRenameValue] = useState('');
  const [contextMenuPosition, setContextMenuPosition] = useState<{
    x: number;
    y: number;
  } | null>(null);
  const renameInputRef = useRef<HTMLInputElement>(null);
  const uploadModalSequenceRef = useRef(0);

  const updateDropdownPosition = useCallback(() => {
    if (dropdownRef.current) {
      const rect = dropdownRef.current.getBoundingClientRect();
      const spaceBelow = window.innerHeight - rect.bottom;
      // If less than 245px below, open upward
      if (spaceBelow < 245) {
        dropdownRef.current.classList.add('dropdown-top');
      } else {
        dropdownRef.current.classList.remove('dropdown-top');
      }
    }
  }, []);

  // Update position on scroll/resize while dropdown is open
  useEffect(() => {
    if (!isDropdownOpen) return;
    const handler = () => updateDropdownPosition();
    window.addEventListener('resize', handler);
    window.addEventListener('scroll', handler, true); // Capture phase for parent scrolling
    return () => {
      window.removeEventListener('resize', handler);
      window.removeEventListener('scroll', handler, true);
    };
  }, [isDropdownOpen, updateDropdownPosition]);

  useEffect(() => {
    if (!contextMenuPosition) return;

    const closeContextMenu = () => setContextMenuPosition(null);
    window.addEventListener('click', closeContextMenu);
    window.addEventListener('blur', closeContextMenu);
    window.addEventListener('resize', closeContextMenu);
    window.addEventListener('scroll', closeContextMenu, true);

    return () => {
      window.removeEventListener('click', closeContextMenu);
      window.removeEventListener('blur', closeContextMenu);
      window.removeEventListener('resize', closeContextMenu);
      window.removeEventListener('scroll', closeContextMenu, true);
    };
  }, [contextMenuPosition]);

  useEffect(() => {
    const closeContextMenu = () => setContextMenuPosition(null);
    window.addEventListener('segra:close-content-context-menus', closeContextMenu);

    return () => {
      window.removeEventListener('segra:close-content-context-menus', closeContextMenu);
    };
  }, []);

  if (isLoading) {
    // Render a skeleton card
    return (
      <div
        className={
          type === 'Highlight'
            ? 'card card-compact w-full relative highlight-card'
            : 'card card-compact bg-base-300 text-gray-300 w-full border border-[#49515b]'
        }
      >
        {type === 'Highlight' && (
          <div className="absolute inset-0 rounded-lg highlight-border">
            <div className="card absolute inset-px bg-base-300 z-2">
              <figure className="relative aspect-w-16 aspect-h-9">
                {/* Thumbnail Skeleton */}
                <div
                  className="skeleton w-full h-0 relative bg-base-300/70 rounded-none"
                  style={{ paddingTop: '56.25%' }}
                ></div>
                <span
                  className="absolute bottom-2 right-2 bg-opacity-75 text-white text-xs rounded skeleton w-full"
                  style={{ aspectRatio: '16/9', visibility: 'hidden' }}
                ></span>
              </figure>
              <div className="card-body text-gray-300">
                {/* Title Skeleton */}
                <div className="skeleton bg-base-300 h-5 w-3/4 mb-2 mt-1"></div>
                {/* Metadata Skeleton */}
                <div className="skeleton h-4 w-4/6"></div>
              </div>
            </div>
          </div>
        )}

        {type !== 'Highlight' && (
          <>
            <figure className="relative aspect-w-16 aspect-h-9">
              {/* Thumbnail Skeleton */}
              <div
                className="skeleton w-full h-0 relative bg-base-300/70 rounded-none"
                style={{ paddingTop: '56.25%' }}
              ></div>
              <span
                className="absolute bottom-2 right-2 bg-opacity-75 text-white text-xs rounded skeleton w-full"
                style={{ aspectRatio: '16/9', visibility: 'hidden' }}
              ></span>
            </figure>
            <div className="card card-body bg-base-300">
              {/* Title Skeleton */}
              <div className="skeleton bg-base-300 h-5 w-3/4 mb-2 mt-1"></div>
              {/* Metadata Skeleton */}
              <div className="skeleton h-4 w-4/6"></div>
            </div>
          </>
        )}
      </div>
    );
  }

  const getThumbnailPath = (): string => {
    const folderName = CONTENT_TYPE_FOLDER[type];
    const thumbnailPath = `${cacheFolder}/thumbnails/${folderName}/${content?.fileName}.jpeg`;
    return `http://localhost:2222/api/thumbnail?input=${encodeURIComponent(thumbnailPath)}`;
  };

  const formatDuration = (duration: string): string => {
    try {
      const time = duration.split('.')[0]; // Remove fractional seconds
      const [hours, minutes, seconds] = time.split(':').map(Number);

      if (hours > 0) {
        return `${hours}:${minutes.toString().padStart(2, '0')}:${seconds.toString().padStart(2, '0')}`;
      } else {
        return `${minutes.toString().padStart(2, '0')}:${seconds.toString().padStart(2, '0')}`;
      }
    } catch {
      return '00:00'; // Fallback for invalid duration
    }
  };

  const thumbnailPath = getThumbnailPath();
  const formattedDuration = formatDuration(content!.duration);

  // Check if content was created within the last hour and hasn't been viewed yet
  const isRecent = useMemo((): boolean => {
    if (!content) return false;

    // Check if this content has been viewed already
    const viewedContent = localStorage.getItem('viewed-content') || '{}';
    const viewedContentObj = JSON.parse(viewedContent);
    if (viewedContentObj[content.fileName]) {
      return false;
    }

    const createdAt = new Date(content.createdAt);
    const now = new Date();
    const diffInHours = (now.getTime() - createdAt.getTime()) / (1000 * 60 * 60);
    return diffInHours <= 24; // Content is considered recent if created within the last day
  }, [content?.fileName, content?.createdAt]);

  // Mark content as viewed when clicked
  const markAsViewed = () => {
    if (!content) return;

    const viewedContent = localStorage.getItem('viewed-content') || '{}';
    const viewedContentObj = JSON.parse(viewedContent);
    viewedContentObj[content.fileName] = true;
    localStorage.setItem('viewed-content', JSON.stringify(viewedContentObj));
  };

  const handleUpload = () => {
    uploadModalSequenceRef.current += 1;
    openModal(
      <UploadModal
        key={`${content!.fileName}-${uploadModalSequenceRef.current}`}
        video={content!}
        onClose={closeModal}
        onUpload={(title, description, visibility) => {
          const parameters: any = {
            FilePath: content!.filePath,
            JWT: session?.access_token,
            Game: content?.game,
            Title: title,
            Description: description,
            Visibility: visibility,
            IgdbId: content?.igdbId?.toString(),
          };

          sendMessageToBackend('UploadContent', parameters);
        }}
      />,
    );
  };

  const handleCreateAiClip = () => {
    const parameters: any = {
      FileName: content!.fileName,
    };

    sendMessageToBackend('CreateAiClip', parameters);
  };

  const handleDelete = () => {
    const parameters: any = {
      FileName: content!.fileName,
      ContentType: type,
    };

    const displayName = content!.title || content!.game || content!.fileName;
    confirmDelete({
      title: '刪除這支影片？',
      description: (
        <>
          確定要永久刪除 <strong>{displayName}</strong> 嗎？
          <br />
          <span className="text-sm text-gray-400">刪除後無法復原。</span>
        </>
      ),
      onConfirm: () => sendMessageToBackend('DeleteContent', parameters),
    });
  };

  const startRenaming = () => {
    setRenameValue(content!.title || content!.fileName || '');
    setIsRenaming(true);
    setTimeout(() => {
      renameInputRef.current?.focus();
      renameInputRef.current?.select();
    }, 0);
  };

  const commitRename = () => {
    if (!isRenaming) return;
    setIsRenaming(false);
    const trimmed = renameValue.trim();
    // The backend sanitizes the file name, so titles can keep characters Windows forbids in paths
    if (!trimmed) return;
    if (trimmed === (content!.title || content!.fileName || '')) return;
    sendMessageToBackend('RenameContent', {
      FileName: content!.fileName,
      ContentType: type,
      Title: trimmed,
    });
  };

  const handleOpenFileLocation = () => openFileLocation(content!.filePath);

  const openContextMenu = (event: React.MouseEvent) => {
    if (isBeingCompressed) return;

    event.preventDefault();
    event.stopPropagation();
    (document.activeElement as HTMLElement | null)?.blur();
    window.dispatchEvent(new Event('segra:close-content-context-menus'));

    const menuWidth = 208;
    const isPending = type === 'PendingEdit' || content?.type === 'PendingEdit';
    const isReadyToDelete = type === 'ReadyToDelete' || content?.type === 'ReadyToDelete';
    const canMoveToPending =
      (type === 'Session' || type === 'Buffer') &&
      content?.type !== 'PendingEdit' &&
      content?.type !== 'ReadyToDelete';
    const pendingHasSource = isPending && isPendingEditSourceType(content?.pendingEditSourceType);
    const pendingNeedsChoice = isPending && !pendingHasSource;
    const readyHasSource =
      isReadyToDelete && isRecordingSourceType(content?.readyToDeleteSourceType);
    const readyNeedsChoice = isReadyToDelete && !readyHasSource;
    const actionCount =
      3 +
      (!airplaneMode && (type === 'Clip' || type === 'Highlight') ? 1 : 0) +
      (type === 'Clip' ||
      type === 'Highlight' ||
      type === 'Buffer' ||
      type === 'PendingEdit' ||
      type === 'ReadyToDelete' ||
      type === 'External'
        ? 1
        : 0) +
      ((type === 'Session' || type === 'PendingEdit') && enableAi ? 1 : 0) +
      (canMoveToPending ? 1 : 0) +
      (pendingHasSource ? 1 : pendingNeedsChoice ? 2 : 0) +
      (readyHasSource ? 1 : readyNeedsChoice ? 2 : 0) +
      ((type === 'Clip' || type === 'Highlight') && !content?.fileName?.endsWith('_compressed')
        ? 1
        : 0);
    const menuHeight = actionCount * 40 + 16;
    setContextMenuPosition({
      x: Math.max(8, Math.min(event.clientX, window.innerWidth - menuWidth - 8)),
      y: Math.max(8, Math.min(event.clientY, window.innerHeight - menuHeight - 8)),
    });
  };

  // Older metadata only has the id parsed from the URL
  const uploadUrl =
    content?.uploadUrl ??
    (content?.uploadId ? `https://segra.tv/video/${content.uploadId}` : undefined);

  const hasHighlightBookmarks = content?.bookmarks?.some((bookmark) =>
    includeInHighlight(bookmark.type),
  );
  const isCreatingHighlight = Object.values(aiProgress).some(
    (progress) =>
      progress.content.fileName === content?.fileName && progress.status === 'processing',
  );

  const renderMenuItems = (closeMenu: () => void) => (
    <>
      {!airplaneMode && (type === 'Clip' || type === 'Highlight') && (
        <li>
          <Button
            variant="menuPrimary"
            onClick={() => {
              closeMenu();
              handleUpload();
            }}
          >
            <Upload size={20} />
            <span>上傳</span>
          </Button>
        </li>
      )}
      {(type === 'Clip' ||
        type === 'Highlight' ||
        type === 'Buffer' ||
        type === 'PendingEdit' ||
        type === 'ReadyToDelete' ||
        type === 'External') && (
        <li>
          <Button
            variant="menu"
            onClick={() => {
              closeMenu();
              sendMessageToBackend('CopyFileToClipboard', {
                FilePath: content!.filePath,
              });
            }}
          >
            <Copy size={20} />
            <span>複製</span>
          </Button>
        </li>
      )}
      {(type === 'Session' || type === 'PendingEdit') && enableAi && (
        <li>
          <Button
            variant="menuPurple"
            disabled={!hasHighlightBookmarks || isCreatingHighlight}
            onClick={() => {
              if (!hasHighlightBookmarks || isCreatingHighlight) return;
              closeMenu();
              handleCreateAiClip();
            }}
          >
            <Crown size={20} />
            <span>
              {isCreatingHighlight
                ? '正在建立精華…'
                : hasHighlightBookmarks
                  ? '建立精華'
                  : '沒有可用的精華標記'}
            </span>
          </Button>
        </li>
      )}
      {(type === 'Session' || type === 'Buffer') &&
        content?.type !== 'PendingEdit' &&
        content?.type !== 'ReadyToDelete' && (
          <li>
            <Button
              variant="menu"
              onClick={() => {
                closeMenu();
                sendMoveToPendingEdit([{ fileName: content!.fileName, contentType: type }]);
              }}
            >
              <Inbox size={20} />
              <span>移至待剪輯</span>
            </Button>
          </li>
        )}
      {(type === 'PendingEdit' || content?.type === 'PendingEdit') &&
        (isPendingEditSourceType(content?.pendingEditSourceType) ? (
          <li>
            <Button
              variant="menu"
              onClick={() => {
                closeMenu();
                sendMoveOutOfPendingEdit([
                  {
                    fileName: content!.fileName,
                    targetType: resolvePendingEditSourceType(content!.pendingEditSourceType),
                  },
                ]);
              }}
            >
              <FolderOutput size={20} />
              <span>
                移出待剪輯（
                {content.pendingEditSourceType === 'Buffer'
                  ? MENU_ITEM_LABELS[MENU_ITEM.ReplayBuffer]
                  : MENU_ITEM_LABELS[MENU_ITEM.Sessions]}
                ）
              </span>
            </Button>
          </li>
        ) : (
          <>
            <li>
              <Button
                variant="menu"
                onClick={() => {
                  closeMenu();
                  sendMoveOutOfPendingEdit([
                    { fileName: content!.fileName, targetType: 'Session' },
                  ]);
                }}
              >
                <FolderOutput size={20} />
                <span>移回{MENU_ITEM_LABELS[MENU_ITEM.Sessions]}</span>
              </Button>
            </li>
            <li>
              <Button
                variant="menu"
                onClick={() => {
                  closeMenu();
                  sendMoveOutOfPendingEdit([{ fileName: content!.fileName, targetType: 'Buffer' }]);
                }}
              >
                <FolderOutput size={20} />
                <span>移回{MENU_ITEM_LABELS[MENU_ITEM.ReplayBuffer]}</span>
              </Button>
            </li>
          </>
        ))}
      {(type === 'ReadyToDelete' || content?.type === 'ReadyToDelete') &&
        (isRecordingSourceType(content?.readyToDeleteSourceType) ? (
          <li>
            <Button
              variant="menu"
              onClick={() => {
                closeMenu();
                sendMoveOutOfReadyToDelete([
                  {
                    fileName: content!.fileName,
                    targetType: resolveRecordingSourceType(content!.readyToDeleteSourceType),
                  },
                ]);
              }}
            >
              <FolderOutput size={20} />
              <span>
                移出準備刪除（
                {content.readyToDeleteSourceType === 'Buffer'
                  ? MENU_ITEM_LABELS[MENU_ITEM.ReplayBuffer]
                  : MENU_ITEM_LABELS[MENU_ITEM.Sessions]}
                ）
              </span>
            </Button>
          </li>
        ) : (
          <>
            <li>
              <Button
                variant="menu"
                onClick={() => {
                  closeMenu();
                  sendMoveOutOfReadyToDelete([
                    { fileName: content!.fileName, targetType: 'Session' },
                  ]);
                }}
              >
                <FolderOutput size={20} />
                <span>移回{MENU_ITEM_LABELS[MENU_ITEM.Sessions]}</span>
              </Button>
            </li>
            <li>
              <Button
                variant="menu"
                onClick={() => {
                  closeMenu();
                  sendMoveOutOfReadyToDelete([
                    { fileName: content!.fileName, targetType: 'Buffer' },
                  ]);
                }}
              >
                <FolderOutput size={20} />
                <span>移回{MENU_ITEM_LABELS[MENU_ITEM.ReplayBuffer]}</span>
              </Button>
            </li>
          </>
        ))}
      <li>
        <Button
          variant="menu"
          onClick={() => {
            closeMenu();
            startRenaming();
          }}
        >
          <PenLine size={20} />
          <span>重新命名</span>
        </Button>
      </li>
      <li>
        <Button
          variant="menu"
          onClick={() => {
            closeMenu();
            handleOpenFileLocation();
          }}
        >
          <FolderOpen size={20} />
          <span>開啟檔案位置</span>
        </Button>
      </li>
      {(type === 'Clip' || type === 'Highlight') && !content?.fileName?.endsWith('_compressed') && (
        <li>
          <Button
            variant="menu"
            onClick={() => {
              closeMenu();
              sendMessageToBackend('CompressVideo', { FilePath: content!.filePath });
            }}
          >
            <Minimize2 size={20} />
            <span>壓縮</span>
          </Button>
        </li>
      )}
      <li>
        <Button
          variant="menuDanger"
          onClick={() => {
            closeMenu();
            handleDelete();
          }}
        >
          <Trash2 size={20} />
          <span>刪除</span>
        </Button>
      </li>
    </>
  );

  return (
    <div
      data-content-filename={content!.fileName}
      className={`card card-compact bg-base-300 text-gray-300 w-full ${isSelected ? '!outline !outline-1 !outline-primary' : ''} ${isHighlighted ? 'import-pulse' : ''} ${isBeingCompressed ? 'cursor-default opacity-75' : 'cursor-pointer'} ${isSelectionMode ? 'select-none' : ''}`}
      onClick={(e) => {
        if (isBeingCompressed) return;
        if (!isSelectionMode && !e.ctrlKey) markAsViewed();
        onClick?.(content!, e);
      }}
      onContextMenu={openContextMenu}
    >
      {/* Draws its own border over a border-colored underlay so the rounded thumbnail corners have no dark seam. */}
      <figure className="relative aspect-video border border-b-0 border-[#49515b] [background:linear-gradient(#000,#000)_padding-box,linear-gradient(#49515b,#49515b)_border-box]">
        <img
          src={thumbnailPath}
          alt={'thumbnail'}
          className="w-full h-full object-contain select-none"
          loading="lazy"
          width={1600}
          height={900}
          draggable={false}
        />
        <span className="absolute bottom-2 right-2 bg-black/75 text-white text-xs px-2 py-1 rounded">
          {formattedDuration}
        </span>
        <input
          type="checkbox"
          className={`checkbox checkbox-primary checkbox-sm absolute top-2 left-2 [&:not(:checked)]:bg-black/30 transition-opacity duration-200 ${isSelectionMode ? 'opacity-100' : 'opacity-0 pointer-events-none'}`}
          checked={isSelected}
          readOnly
        />
        {isRecent &&
          (type === 'Session' ||
            type === 'Buffer' ||
            type === 'PendingEdit' ||
            type === 'ReadyToDelete' ||
            type === 'External') && (
            <span
              className={`absolute top-2 left-2 badge badge-primary badge-sm text-base-300 transition-opacity duration-200 ${isSelectionMode ? 'opacity-0' : 'opacity-90'}`}
            >
              NEW
            </span>
          )}
        {currentCompressionProgress && (
          <div className="absolute inset-0 bg-black/60 flex flex-col items-center justify-center">
            <p className="text-white text-sm mb-2">
              {currentCompressionProgress.status === 'compressing'
                ? '壓縮中…'
                : currentCompressionProgress.status === 'done'
                  ? '壓縮完成'
                  : currentCompressionProgress.status === 'skipped'
                    ? '已略過'
                    : '壓縮失敗'}
            </p>
            {currentCompressionProgress.status === 'compressing' && (
              <div className="w-2/3 h-1.5 bg-white/20 rounded-full overflow-hidden">
                <div
                  className="h-full bg-white/90 rounded-full transition-all duration-1000"
                  style={{ width: `${currentCompressionProgress.progress}%` }}
                />
              </div>
            )}
            {currentCompressionProgress.message && (
              <p className="text-white/70 text-xs mt-1">{currentCompressionProgress.message}</p>
            )}
          </div>
        )}
      </figure>

      <div className="card-body gap-1 pt-2 border border-t-0 border-[#49515b] rounded-b-[inherit]">
        <div className="flex justify-between items-center">
          {isRenaming ? (
            <input
              ref={renameInputRef}
              type="text"
              value={renameValue}
              onChange={(e) => setRenameValue(e.target.value)}
              onBlur={commitRename}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault();
                  commitRename();
                } else if (e.key === 'Escape') {
                  e.preventDefault();
                  setIsRenaming(false);
                }
              }}
              onClick={(e) => e.stopPropagation()}
              className="card-title !block truncate bg-transparent outline-none w-full"
              placeholder={displayGameName(content!.game) || '未命名'}
            />
          ) : (
            <h2 className="card-title !block truncate">
              {content!.title || displayGameName(content!.game) || '未命名'}
            </h2>
          )}
          <div
            ref={dropdownRef}
            className={`dropdown dropdown-end ${isBeingCompressed ? 'pointer-events-none opacity-50' : ''}`}
            onClick={(e) => e.stopPropagation()}
            onContextMenu={(e) => {
              e.preventDefault();
              e.stopPropagation();
              dropdownTriggerRef.current?.focus();
            }}
            onFocus={() => {
              window.dispatchEvent(new Event('segra:close-content-context-menus'));
              updateDropdownPosition();
              setIsDropdownOpen(true);
            }}
            onBlur={(e) => {
              // Only close if focus moved outside the dropdown
              if (!e.currentTarget.contains(e.relatedTarget)) {
                setIsDropdownOpen(false);
              }
            }}
          >
            <label
              ref={dropdownTriggerRef}
              tabIndex={isBeingCompressed ? -1 : 0}
              className="btn btn-ghost btn-sm btn-circle hover:bg-white/10 active:bg-white/10"
            >
              <Ellipsis size={24} />
            </label>
            <ul
              tabIndex={0}
              className="dropdown-content menu bg-base-300 border border-base-400 rounded-box z-999 w-52 p-2"
            >
              {renderMenuItems(() => (document.activeElement as HTMLElement).blur())}
            </ul>
          </div>
        </div>
        <div className="text-sm text-gray-200 flex items-center justify-between w-full">
          <span>
            {content!.fileSize} &bull; {new Date(content!.createdAt).toLocaleDateString()}
          </span>
          {!airplaneMode && uploadUrl && (
            <div className="flex absolute right-3 gap-0 pr-1">
              <span
                className="btn btn-ghost btn-sm btn-circle relative group hover:bg-white/10 active:bg-white/10"
                onClick={(e) => {
                  e.stopPropagation();
                  navigator.clipboard.writeText(uploadUrl);
                  setCopied(true);
                  setTimeout(() => setCopied(false), 1500);
                }}
              >
                <label
                  className={`swap overflow-hidden justify-center ${copied ? 'swap-active' : ''}`}
                >
                  <div className="swap-off">
                    <Link size={20} />
                  </div>
                  <div className="swap-on">
                    <Check size={20} />
                  </div>
                </label>
              </span>
              <span
                className="btn btn-ghost btn-sm btn-circle hover:bg-white/10 active:bg-white/10"
                onClick={(e) => {
                  e.stopPropagation();
                  sendMessageToBackend('OpenInBrowser', {
                    Url: uploadUrl,
                  });
                  setOpened(true);
                  setTimeout(() => setOpened(false), 1500);
                }}
              >
                <label
                  className={`swap overflow-hidden justify-center ${opened ? 'swap-active' : ''}`}
                >
                  <div className="swap-off">
                    <ExternalLink size={20} />
                  </div>
                  <div className="swap-on">
                    <Check size={20} />
                  </div>
                </label>
              </span>
            </div>
          )}
        </div>
      </div>

      {contextMenuPosition && (
        <ul
          className="menu fixed z-1000 w-52 rounded-box border border-base-400 bg-base-300 p-2 shadow-xl"
          style={{ left: contextMenuPosition.x, top: contextMenuPosition.y }}
          onClick={(event) => event.stopPropagation()}
        >
          {renderMenuItems(() => setContextMenuPosition(null))}
        </ul>
      )}
    </div>
  );
}
