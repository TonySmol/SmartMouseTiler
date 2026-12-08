using System;
using System.Collections.Generic;

namespace SmartMouseTiler
{

    public static class UiStrings
    {
        public static string Language = "auto";
        private static bool Russian { get { return Language == "ru" || (Language == "auto" && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru"); } }
        public static string JournalFailed { get { return Russian ? "Не удалось сохранить позиции; раскладка приостановлена" : "Cannot save positions; tiling paused"; } }
        public static string Text(string value)
        {
            switch (value)
            {
                case "None": return Russian ? "Нет" : value;
                case "Unavailable (use tray)": return Russian ? "Недоступно (используйте трей)" : value;
                case "A previous session ended unexpectedly. Restore saved window positions?": return Russian ? "Предыдущий сеанс завершился аварийно. Восстановить исходные позиции окон?" : value;
                case "Some windows could not be matched or restored. Automatic tiling remains paused until this is resolved.": return Russian ? "Часть окон пока не восстановлена. Автоматическая раскладка приостановлена; повторите восстановление через меню." : value;
                case "Mode: Off (Restore)": return Russian ? "Режим: выключено (восстановить окна)" : value;
                case "Mode: Cascade": return Russian ? "Режим: каскад" : value;
                case "Mode: Tiling": return Russian ? "Режим: плитки" : value;
                case "Mode: Ribbon": return Russian ? "Режим: лента" : value;
                case "Do not manage": return Russian ? "Не управлять" : value;
                case "This window (until closed)": return Russian ? "Этим окном (до закрытия)" : value;
                case "Retry saved positions recovery": return Russian ? "Повторить восстановление позиций" : value;
                case "No unfinished recovery": return Russian ? "Незавершённого восстановления нет" : "No unfinished recovery";
                case "Undo last layout": return Russian ? "Отменить последнюю раскладку" : value;

                case "About": return Russian ? "О программе" : value;
                case "tray menu": return Russian ? "меню трея" : value;

                case "Top bar": return Russian ? "Топ-бар" : value;

                case "Cascade home: ": return Russian ? "Каскад-дом: " : value;
                case "primary monitor": return Russian ? "основной монитор" : value;
                case "each monitor": return Russian ? "на каждом мониторе" : value;
                case "cards: ": return Russian ? "карты: " : value;

                case "windows: ": return Russian ? "окна: " : value;
                case "page ": return Russian ? "стр " : value;
                case "WINDOW: TILED": return Russian ? "Окно: плитка" : value;
                case "WINDOW: FLOATING": return Russian ? "Окно: свободное" : value;

                case "Window to its own page": return Russian ? "Окно — на отдельный экран" : value;
                case "STRIP: UNMANAGED": return Russian ? "Окно сопротивляется раскладке — выведено из управления. Кликните его, чтобы вернуть." : "Window resists the layout — unmanaged. Click it to re-include.";
                case "EXCLUDED": return Russian ? "исключено" : "excluded";
                case "MODE: ": return Russian ? "Режим: " : value;
                case "Cycle Mode (": return Russian ? "Переключить режим (" : value;
                case "Gap: ": return Russian ? "Зазор: " : value;
                case "px": return Russian ? " пкс" : value;
                case "Reset Split Proportions (": return Russian ? "Сбросить пропорции (" : value;
                case "Cascade has no split proportions": return Russian ? "В каскаде нет пропорций" : value;
                case "Float/Tile Active Window (": return Russian ? "Свободное окно / плитка (" : value;
                case "hotkey unavailable": return Russian ? "сочетание недоступно" : value;
                case "TILING": return Russian ? "ПЛИТКИ" : value;
                case "CASCADE": return Russian ? "КАСКАД" : value;
                case "RIBBON": return Russian ? "ЛЕНТА" : value;
                case "Ribbon grid": return Russian ? "Сетка ленты" : value;
                case "previous pages": return Russian ? "предыдущие экраны" : "previous pages";
                case "next pages": return Russian ? "следующие экраны" : "next pages";
                case "Autostart": return Russian ? "Автозапуск с Windows" : "Autostart with Windows";
                case "on": return Russian ? "вкл" : "on";
                case "off": return Russian ? "выкл" : "off";
                case "registry error": return Russian ? "ошибка реестра" : "registry error";
                case "Slots (landscape): ": return Russian ? "Окон на экране (гориз.): " : value;
                case "Slots (portrait): ": return Russian ? "Окон на экране (верт.): " : value;
                case "Min window share: ": return Russian ? "Мин. доля окна: " : value;
                case "OFF": return Russian ? "ВЫКЛЮЧЕНО" : value;
                default: return value;
            }
        }
        public static string AlreadyRunning { get { return Russian ? "SmartMouseTiler уже запущен." : "SmartMouseTiler is already running."; } }
        public static string ExitRestore { get { return Russian ? "Выход (восстановить окна)" : "Exit (Restore Windows)"; } }
        public static string ExcludeActiveApp { get { return Russian ? "Исключить активное приложение" : "Exclude Active Application"; } }
        public static string Overflow(int count) { return count <= 0 ? "" : string.Format(Russian ? "Не удалось разместить окон: {0}" : "{0} windows could not be tiled", count); }
    }
}
