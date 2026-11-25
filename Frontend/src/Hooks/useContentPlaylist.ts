import { useMemo } from 'react';
import { useAppState } from '../Context/AppStateContext';
import { matchesContentCategory, useSelectedVideo } from '../Context/SelectedVideoContext';
import { Content, ContentType } from '../Models/types';
import { ALL_GAMES, IMPORTED, type SortOption } from '../Components/ContentFilters';

function getSectionId(contentType: ContentType): string {
  switch (contentType) {
    case 'Session':
      return 'sessions';
    case 'Buffer':
      return 'replayBuffer';
    case 'PendingEdit':
      return 'pendingEdit';
    case 'ReadyToDelete':
      return 'readyToDelete';
    case 'External':
      return 'externalLibrary';
    case 'Clip':
      return 'clips';
    case 'Highlight':
      return 'highlights';
  }
}

function sortContentItems(items: Content[], sortOption: SortOption): Content[] {
  const sorted = [...items];
  sorted.sort((a, b) => {
    switch (sortOption) {
      case 'newest':
        return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
      case 'oldest':
        return new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime();
      case 'size':
        return (b.fileSizeKb ?? 0) - (a.fileSizeKb ?? 0);
      case 'duration': {
        const toSecs = (dur: string) =>
          dur.split(':').reduce((acc, t) => 60 * acc + (parseInt(t, 10) || 0), 0);
        return toSecs(b.duration) - toSecs(a.duration);
      }
      case 'game': {
        const byGame = a.game.localeCompare(b.game);
        return byGame !== 0
          ? byGame
          : new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
      }
      default:
        return 0;
    }
  });
  return sorted;
}

export function useContentPlaylist(currentVideo: Content) {
  const appState = useAppState();
  const { stickySourceCategory } = useSelectedVideo();

  const viewType: ContentType =
    stickySourceCategory?.fileName === currentVideo.fileName
      ? stickySourceCategory.sourceType
      : currentVideo.type;

  const sectionId = getSectionId(viewType);

  const playlist = useMemo(() => {
    const contentItems = appState.content.filter((video) =>
      matchesContentCategory(video, viewType, stickySourceCategory),
    );

    // Same filter the list page saved: one game, 匯入的影片, or all games
    let selectedGame = ALL_GAMES;
    let sortOption: SortOption = 'newest';
    try {
      const savedFilters = JSON.parse(localStorage.getItem(`${sectionId}-filters`) ?? 'null');
      // Older versions stored a multi-select array
      if (Array.isArray(savedFilters))
        selectedGame = savedFilters.length === 1 ? savedFilters[0] : ALL_GAMES;
      else if (typeof savedFilters === 'string') selectedGame = savedFilters;
      const savedSort = localStorage.getItem(`${sectionId}-sort`);
      if (savedSort) sortOption = JSON.parse(savedSort);
    } catch {
      /* use defaults */
    }

    let filtered = [...contentItems];
    if (selectedGame !== ALL_GAMES) {
      filtered = filtered.filter((item) =>
        selectedGame === IMPORTED
          ? item.isImported
          : !item.isImported && item.game === selectedGame,
      );
    }

    return sortContentItems(filtered, sortOption);
  }, [appState.content, viewType, sectionId, stickySourceCategory]);

  const currentIndex = playlist.findIndex((v) => v.fileName === currentVideo.fileName);
  const prevVideo = currentIndex > 0 ? playlist[currentIndex - 1] : null;
  const nextVideo =
    currentIndex >= 0 && currentIndex < playlist.length - 1 ? playlist[currentIndex + 1] : null;

  return { playlist, currentIndex, prevVideo, nextVideo, viewType };
}
