import { useState, useEffect, useRef } from 'react';
import { Settings as SettingsType, KeybindAction } from '../../Models/types';
interface KeybindingsSectionProps {
  settings: SettingsType;
  updateSettings: (updates: Partial<SettingsType>) => void;
}

const getKeyName = (keyCode: number): string => {
  // Function keys F1-F24
  if (keyCode >= 112 && keyCode <= 135) return `F${keyCode - 111}`;

  // Special keys
  const keyMap: Record<number, string> = {
    8: 'Backspace',
    9: 'Tab',
    13: 'Enter',
    16: 'Shift',
    17: 'Ctrl',
    18: 'Alt',
    27: 'Esc',
    32: 'Space',
    33: 'PgUp',
    34: 'PgDn',
    35: 'End',
    36: 'Home',
    37: '←',
    38: '↑',
    39: '→',
    40: '↓',
    45: 'Insert',
    46: 'Delete',
    91: 'Win',
    144: 'Num Lock',
    186: ';',
    187: '=',
    188: ',',
    189: '-',
    190: '.',
    191: '/',
    192: '`',
    219: '[',
    220: '\\',
    221: ']',
    222: "'",
  };

  if (keyCode >= 48 && keyCode <= 57) return String.fromCharCode(keyCode); // 0-9
  if (keyCode >= 65 && keyCode <= 90) return String.fromCharCode(keyCode); // A-Z

  return keyMap[keyCode] || `Key(${keyCode})`;
};

const getActionLabel = (action: KeybindAction): string => {
  switch (action) {
    case KeybindAction.CreateBookmark:
      return '新增標記';
    case KeybindAction.SaveReplayBuffer:
      return '儲存重播緩衝';
    case KeybindAction.ToggleRecording:
      return '開始／停止螢幕錄影';
    case KeybindAction.TogglePreview:
      return '開關錄影預覽';
    default:
      return action;
  }
};

const VK_SHIFT = 16;
const VK_CONTROL = 17;
const VK_ALT = 18;
const VK_ESCAPE = 27;

// Combined with one other key, in the order they are saved and shown
const MODIFIER_KEYS = [VK_CONTROL, VK_ALT, VK_SHIFT];

const isModifierKey = (keyCode: number) => MODIFIER_KEYS.includes(keyCode);

// Chromium on Windows reports the AltGr key as AltGraph instead of Ctrl and Alt, while Windows and
// so the keybind itself see Ctrl+Alt.
const getHeldModifiers = (e: KeyboardEvent): number[] => {
  const altGraph = e.getModifierState('AltGraph');
  const keys: number[] = [];
  if (e.ctrlKey || altGraph) keys.push(VK_CONTROL);
  if (e.altKey || altGraph) keys.push(VK_ALT);
  if (e.shiftKey) keys.push(VK_SHIFT);
  return keys;
};

const formatKeys = (keys: number[]) => keys.map((key) => getKeyName(key)).join(' + ');

const getCaptureLabel = (keys: number[]) => {
  if (keys.length === 0) return '請按下按鍵…';
  // Modifiers alone are still waiting for the key they go with
  return keys.every(isModifierKey) ? `${formatKeys(keys)} + …` : formatKeys(keys);
};

export default function KeybindingsSection({ settings, updateSettings }: KeybindingsSectionProps) {
  const [capturing, setCapturing] = useState<number | null>(null);
  const [pressedKeys, setPressedKeys] = useState<number[]>([]);
  // The key handlers read this between renders
  const pressedKeysRef = useRef<number[]>([]);

  useEffect(() => {
    if (capturing === null) return;

    const updateKeys = (keys: number[]) => {
      pressedKeysRef.current = keys;
      setPressedKeys(keys);
    };

    const handleKeyDown = (e: KeyboardEvent) => {
      e.preventDefault();
      if (e.keyCode === VK_ESCAPE) return;

      const keys = pressedKeysRef.current;
      const modifiers = getHeldModifiers(e);
      const mainKey = keys.find((key) => !isModifierKey(key));

      // The held key repeating, which Chromium stops flagging as a repeat after a modifier is released
      if (e.keyCode === mainKey) return;

      if (!isModifierKey(e.keyCode)) {
        updateKeys([...modifiers, e.keyCode]);
      } else if (mainKey === undefined) {
        updateKeys(modifiers);
      } else {
        // A modifier pressed while the key is held still belongs to the combination
        updateKeys([
          ...MODIFIER_KEYS.filter((key) => keys.includes(key) || modifiers.includes(key)),
          mainKey,
        ]);
      }
    };

    const handleKeyUp = (e: KeyboardEvent) => {
      e.preventDefault();

      // Cancel on Escape
      if (e.keyCode === VK_ESCAPE) {
        setCapturing(null);
        updateKeys([]);
        return;
      }

      const keys = pressedKeysRef.current;
      const mainKey = keys.find((key) => !isModifierKey(key));
      if (mainKey === undefined) {
        // Only modifiers so far, so keep showing the ones still held
        if (isModifierKey(e.keyCode)) updateKeys(getHeldModifiers(e));
        return;
      }

      // Saved when the key is released, so letting go of a modifier first doesn't drop it
      if (e.keyCode === mainKey) {
        const updatedKeybindings = [...settings.keybindings];
        updatedKeybindings[capturing] = {
          ...updatedKeybindings[capturing],
          keys,
        };
        updateSettings({ keybindings: updatedKeybindings });
        setCapturing(null);
        updateKeys([]);
      }
    };

    // Keys released while another window has focus never send their keyup here
    const handleBlur = () => updateKeys([]);

    window.addEventListener('keydown', handleKeyDown);
    window.addEventListener('keyup', handleKeyUp);
    window.addEventListener('blur', handleBlur);

    return () => {
      window.removeEventListener('keydown', handleKeyDown);
      window.removeEventListener('keyup', handleKeyUp);
      window.removeEventListener('blur', handleBlur);
    };
  }, [capturing, settings.keybindings, updateSettings]);

  return (
    <div className="p-4 bg-base-300 rounded-lg shadow-md border border-custom">
      <h2 className="text-xl font-semibold mb-4">快捷鍵</h2>
      <div className="space-y-2">
        {settings.keybindings.map((keybind, index) => (
          <div
            key={index}
            className="flex items-center justify-between bg-base-200 rounded-lg py-2 px-3 border border-base-400 w-1/2"
          >
            <label className="flex items-center gap-3 cursor-pointer">
              <input
                type="checkbox"
                checked={keybind.enabled}
                onChange={(e) => {
                  const updatedKeybindings = [...settings.keybindings];
                  updatedKeybindings[index] = {
                    ...updatedKeybindings[index],
                    enabled: e.target.checked,
                  };
                  updateSettings({ keybindings: updatedKeybindings });
                }}
                className="checkbox checkbox-primary"
              />
              <span className="font-medium">{getActionLabel(keybind.action)}</span>
            </label>

            <button
              className={`kbd kbd-md cursor-pointer min-w-[120px] transition-all hover:bg-base-300 outline-none h-10 ${capturing === index ? 'animate-pulse bg-base-300' : ''}`}
              onClick={() => {
                setCapturing(index);
                pressedKeysRef.current = [];
                setPressedKeys([]);
              }}
            >
              {capturing === index ? getCaptureLabel(pressedKeys) : formatKeys(keybind.keys)}
            </button>
          </div>
        ))}
      </div>
    </div>
  );
}
