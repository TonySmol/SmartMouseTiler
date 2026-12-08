# КАРТА ПРОЕКТА SmartMouseTiler 3.6.0-RC1 — v4 (полная, аудит-фикс)

> **ПРАВИЛО ВХОДА (обязательное для ЛЮБОЙ работы над проектом):**
> работа начинается с этой карты. Прочитать целиком раздел текущей
> задачи, найти файлы по карте и править только их. Не читать весь код
> подряд — карта описывает каждый файл: что в нём лежит и как он себя
> ведёт. После любых изменений кода — обновить соответствующие строки
> карты (см. «Чек-лист актуализации на каждый релиз» в конце).

Объект: оконный менеджер для Windows (тайлинг/каскад/лента), один EXE +
script.ps1, полностью переносной (ничего вне своей папки, кроме ОДНОЙ
строки автозапуска HKCU Run — с beta8). Стек: C# 5 / .NET Framework
4.x / WinForms + Win32 P/Invoke; сборка mcs (Linux) и Add-Type
(PowerShell 5.1 на Windows) из ОДНИХ исходников — оба пути обязаны
компилироваться одинаково.

Статус: 3.6.0-RC1 (2026-12-08): 825 домен + 282 натив, FAIL=0
(вечный окруженческий FAIL «locked journal» переписан на
детерминированную инъекцию: на Mono/Linux File.Replace под FileShare.None
тихо проходит — доказано симуляцией; контракт паузы/резюма журнала покрыт
платформо-независимо: каталог на месте session.txt.tmp). beta11: EXE
собирается против настоящих net48-референсов (work/net48ref, nuget)
жёстко `-platform:x64` (PE32+ ILONLY, гейт check_fx_platform.py),
компиляция и EXE и concat-check с `-noconfig -nostdlib -r:$FXREF/...`;
все 37 .cs вычищены от комментариев (лексер strip_comments_300.py,
строки UI не тронуты) и нормализованы UTF-8 BOM + CRLF; IL-дифф
вычищенной сборки против beta10-EXE = только AppVersion-строка (код не
менялся). beta10: Split/TrimStart → char[] + FX-гейт 2aa; beta9:
каскад-золото (IsCascadeZOrderBroken) + Queue→List. Ожидается полевой
прогон beta11; топ-бар не трогался (см. известные проблемы).
Аудит RC1 (2026-12-08, docs/AUDIT-RC1.md): мёртвых методов и копипаста
нет; 9 мёртвых констант (8 WindowSystem + PagerModel.FixedChipWidth) —
УДАЛЕНЫ S1+S2 (коммиты 3b26674/0e35d26, 2026-12-08): чистые удаления, 0 ссылок,
IL-дифф = только исчезнувшие .field literal; натив-стенд поймал скрытую ссылку
SWP_NOMOVE в стаб-генераторе native_safety_300.py — отвязана литералом 0x0002u,
маршалинг MSLLHOOKSTRUCT/FLASHWINFO в RibbonMotion.cs (мембрана —
Adapters), одноразовые скрипты scripts/ УДАЛЕНЫ S4 (23 файла: 11 старых pack_delivery_360b1..b10
+ pack_delivery_350b6 + 10 исторических + 2 служебных S-сессий; живые сохранены
(16 на момент S4, затем +pack_delivery_360rc1.py S10 +verify_release_rc1.py
при финальной поверке = 18; +scan_release_stale.py — скан устареваний по всей
поставке: версии живых доков, кириллица в латинице, «5\»-хвосты, version=1 = 19);
план чистки S1–S10 там же. Аудит-сканеры сохранены как повторяемые гейты
(dead_code_scan.py, dup_scan.py, cross_deps_scan.py,
map_claims_check.py).

## 1. Дерево и роли файлов (100% кода, пофайлово, с поведением)

### Корень поставки

| Файл | Роль / поведение |
| --- | --- |
| `SmartMouseTiler.exe` | готовая сборка (winexe). Проверен beta11: PE32+ x64 (`-platform:x64`, ILONLY, гейт check_fx_platform.py), собирается против настоящих net48-референсов (`-noconfig -nostdlib -r:FXREF`), `[STAThread]`, Mutex-одиночка `Local\SmartMouseTiler.Engine`, версии/символы совпадают script.ps1; IL-дамп чист от Core-only перегрузок (FX-гейт 2aa). Падение в песочнице только на user32-функциях — на Windows они есть |
| `script.ps1` | тот же код, склеенный в один файл + PS-обёртка (Add-Type). Генерируется из modules.txt скриптом `build_script_repro.py`; байт-детерминизм проверяется сборкой. НЕ редактировать руками |
| `start.bat` / `start.vbs` | ручные лончеры (UAC-эвристика: дома — админ, на работе — юзер). Фолбэк на script.ps1 — ТОЛЬКО если EXE отсутствует (bat: if exist; vbs: FileExists-ветка); если EXE есть, но заблокирован групповой политикой, автоподмены НЕТ (vbs: Run без ожидания вернёт 0 сразу; bat: start errorlevel 0) — юзеру сообщается «удалите/переименуйте EXE». НЕ автозагрузка |
| `modules.txt` | ЕДИНСТВЕННЫЙ список модулей в порядке компиляции. Порядок = Domain → Adapters → Engine; новая строка = новый файл. Пополнять при каждом новом файле |
| `LICENSE` | MIT (S9: добавлен в корень src и в корень репо; в поставку RC1 — списком упаковщика) |
| `autorun.bat` | УДАЛЁН в beta8 (механика в трее, Engine/Autorun.cs) |

### Domain/ — чистая логика без Win32 (тестируется без Interop)

| Файл | Роль / поведение |
| --- | --- |
| `Model.cs` | типы-данные: `LayoutMode` (Off/Cascade/Tiling/Ribbon), `WindowState` (Normal/Minimized/Maximized/Hung/Cloaked/Foreign), `WindowSpec` (снимок окна), `WindowPlacement` (куда поставить), `DropTarget`/`DropAction` (что делает drop), `SyncResult` (placements+overflow) |
| `PagerModel.cs` | beta8: пагинация топ-бара ленты. `Compute(pageCount, firstVisible, slots)` → список `PageWindowSpec` (чипы + эллипсисы «...» слева/справа); `MaxVisible`, `ClampOffset`. Правила: всё влезло — чипы без «...»; иначе хвост-влез-целиком → левый «...» + чипы до конца; иначе левый + чипы + правый; slots=1 → единственный слот эллипсис. 12 контрактов PM1–PM12 (tests/PagerModelTests.cs) |
| `Geometry.cs` | `RectI` (L/T/R/B, Contains/Intersects/ApproxEquals), `MonitorSpec`; `CascadeLayout` — геометрия каскада: Compute (стек карт со смещением step, зажим в WorkArea), MaxDepth (сколько карт влезает), DepthCollisions (диагностика наложений), StepFromMetrics (step из метрик рамки/DPI, 16–64 px) |
| `BspTree.cs` | BSP-дерево тайлов: `BspNode` (лист=окно; сплит=ориентация+Ratio), FindLeaf/GetAllLeaves/HitTestLeaf/FindNearestLeaf (гэп-зона ≤12 px), ResetRatios, санитайзеры минимумов (DefaultMinTileWidth=140 / Height=100) |
| `BspTree.Insert.cs` | вставка: `TryInsert` (кандидат = preferred → по убыванию площади; ориентация по длинной стороне, потом вторая; откат при невлезании), `TryInsertAtTarget` (drop-разбиение), `TrySplitLeafChecked` (валидация обязательных размеров всего дерева до/после, откат при провале) |
| `BspTree.Remove.cs` | `Remove` (удаление листа, подъём сиблинга), `SwapLeaves` (обмен полезной нагрузки), `EnforceBudget` (пока дерево не влезает: флипы ориентаций → выселение переростка → последней вставленной; возвращает evicted = «переполнение» тосту) |
| `BspTree.Resize.cs` | живой ресайз: `ApplyEdgeResize` (движение края → сдвиг Ratio нужного сплита с зажимом по минимумам обоих детей; выравнивание границ 2×2 `LocalizeAlignedBoundary`), `ComputeLayout` (полный расчёт), `GetRequiredMinSize` (рекурсивные минимумы), `SplitSizes` (делёж оси с гэпом; пропорции при нехватке) |
| `Ribbon.cs` | модели ленты: `PageWindow` (Desired/State/ManuallyResized/Foreign/DevianceStrikes), `RibbonPage.ActiveCount`, `MonitorRibbon` (Pages/Active/FocusedWindowId/AxisLen/MissingCount), `WheelAccum` (аккумулятор колеса: порог 120, распад 400 мс) |
| `WorkspaceManager.cs` | ЯДРО состояния: деревья по мониторам, `windowMonitor/windowStates/windowProcessIds`, cascadeStacks, ribbons; `GetEffectiveArea` (OuterGap), `RemoveWindow` (везде), `ComputeAllCurrentTilingPlacements` (EnforceBudget + layout только Normal), `FindNeighbor` (сосед по геометрии для Ctrl+Alt+стрелок), `NextGap` (цикл 0→4→6→8→12→0) |
| `WorkspaceManager.Sync.cs` | ПОВЕДЕНИЕ синка тайлинга: `SyncTiling` = SyncShell (мертвечина → `RemoveWindowEverywhere`; PID-смена → забвение) + перенос мониторов + EnforceBudget + зачисление новичков (фокус первым, fallback по прежнему монитору, Cloaked-парк); `RemoveWindowEverywhere` — единственная точка полного удаления из всех режимов |
| `WorkspaceManager.Cascade.cs` | каскад: `ComputeCascade` (SyncShell → ReconcileCascadeHomes → CascadeMoveToFront(focus) → MigrateDeadCascadeStacks → EnrollNewCards → LayoutCascade), `CascadeRotate` (только видимые, перестановка в списке, возвращает новую переднюю), `CascadeMoveToFront`, `CascadeSetHome` (перенос окна между стеками, suppressLiftOnce), `ReconcileCascadeHomes` (окно уехало физически → дом меняется, если центр вне дома), `RouteNewCard` (новичок в первый стек цепочки, где влезает по MaxDepth; последний — «запас глубины»). beta8: `TryGetCascadeHome` — публичный фолбэк «дом стека» для удержания свёрнутых/зависших карт при недоступном мониторе |
| `WorkspaceManager.Ribbon.cs` | лента (самый большой, 1438 строк): `SyncPages` (SyncShell → MapPageState → DissolveDeadRibbons → PageOverflowNegotiation → зачисление → фокус-подсветка → CalculatePageLayout → windowMonitor-обратная привязка), переключение (`SwitchPage`/`PageArrowSwitch`/`SetPageActiveByIndex` — только на «рендерабельную» страницу), паркинг-интерфейс (`GetParkedPageWindowIds`/`GetForeignActivePageWindowIds`), дроп (`ResolveDropTarget`/`CommitDrop`, PageSwap/PageInsert/PageNew), `ExtractWindowToNewPage` (пункт «окно — на отдельный экран»), `HandlePageLiveResize`, StripDeviance-механика (3 страйка — окно сопротивляется → Foreign/unmanaged, слот держится), `OnForegroundPageHint` (клик по паркингнутому окну из панели задач листает ленту), `TryReenrollForeign`/`HealAllStickyForeign` (возврат беглых при фокусе/выходе из ленты) |
| `WorkspaceManager.Drop.cs` | дроп тайлинга: `ComputeDropTarget` (центр→Swap, край 25%→Split*, гэп→ближайший), `PredictPreview` (виртуальные деревья без мутаций — предпросмотр), `ApplyDrop` (Swap с бэкапами и откатом, Split с TryInsertAtTarget; кросс-мониторные свопы обменивают windowMonitor) |
| `WorkspaceManager.Undo.cs` | undo тайлинга: `CaptureUndo` (клон деревьев+владений+PID), `UndoLayout` (строгие проверки: тот же состав листьев, те же PID, влезает — иначе отказ) |
| `WorkspaceManager.LiveResize.cs` | дисплей-дерево: `DisplayTree` (клон без скрытых листьев при ReflowOnMinimize; origins-мапа копия→оригинал), `HandleLiveEdgeResize` (сдвиг Ratio в дисплей-клоне → `CommitDisplayedResize` в оригинал с валидацией и полным откатом), `IsDisplayHidden` (Hung/Cloaked/Minimized) |
| `Policies.cs` | `WindowPolicy.ShouldRestoreMaximized`, `ExclusionRules` (списки через `;`, точное/подстрочное сравнение, Add без дублей) |
| `Settings.cs` | settings.ini: Parse (валидация диапазонов, миграция v1→v2 только RibbonMinRatio 20→30), ToText (пишет version=2), `HotkeyParser` (Ctrl/Alt/Win/Shift + буква/цифра/F1–24) |
| `Stores.cs` | `SessionStore` (журнал session.txt: `v1|hwnd=0x..|pid=..|mon=..|rect=..` построчно, Parse устойчив к мусору), `SyncScheduler` (дебаунс синка: Completed/Request/IsDue), `LogFormat` |
| `ModeController.cs` | режимы: CycleMode (Tiling→Off→Cascade→Ribbon→Tiling), SetMode, память исходных позиций `originalBounds` (RecordOriginalBoundsOnce — до первого размещения; ObserveOffBounds — в Off ручной сдвиг = забыть исходник; BuildRestorePlan для восстановления) |
| `UiStrings.cs` | ru/en строки: `Text(key)` (авто по CurrentUICulture; `language` из настроек), Overflow(n), AlreadyRunning/ExitRestore/ExcludeActiveApp/JournalFailed. Новые UI-строки добавлять СЮДА, а не в код |

### Adapters/ — виндовая мембрана (в домен-тестах заменяется стабами)

| Файл | Роль / поведение |
| --- | --- |
| `WindowSystem.cs` | `NativeMethods` (~75 функций): EnumWindows/мониторы (MONITORINFOEX, szDevice = Id монитора), GetVisualBounds (DWMWA_EXTENDED_FRAME_BOUNDS с fallback), DWMWA_CLOAKED, IsBorderlessFullscreen (нет CAPTION и покрывает монитор), IsHungAppWindow, GetProcessExeName (по PID), AppBar-протокол (SHAppBarMessage ABM_NEW/QUERYPOS/SETPOS), SetWindowPos/DeferWindowPos, GetWindow+GW_HWNDPREV (beta9: z-чек каскада), RegisterHotKey, SetWinEventHook, LL-мышь (WH_MOUSE_LL, MSLLHOOKSTRUCT), AllowSetForegroundWindow, GetCascadeStepPx (SM_C* → step), QueryMinTrackSizeBudgeted (WM_GETMINMAXINFO с SMTO_ABORTIFHUNG и бюджетом 5 мс), EnableBestDpiAwareness, QueryWindowDpi, timeBegin/EndPeriod, ERROR_ACCESS_DENIED-маршрутизация, Marshal-обёртки для Engine: ReadMouseLLHook (MSLLHOOKSTRUCT), FlashInfoSize (FLASHWINFO), LastWin32Error (GetLastError; S3 — мембрана: Engine 0 Marshal) |
| `WinFormsChrome.cs` | невидимая инфраструктура UI: `HotkeyWindow` (NativeWindow-приёмник WM_HOTKEY/WM_DISPLAYCHANGE/WM_DPICHANGED), `DropOverlayForm` (полупрозрачный предпросмотр дропа, WS_EX_TRANSPARENT\|NOACTIVATE\|TOPMOST), `ModeToastForm` (тост по центру активного монитора, 1.1 с, авто-скрытие) |

### Engine/ — оркестрация (partial class SmartTilerEngine)

| Файл | Роль / поведение |
| --- | --- |
| `AppState.cs` | поля состояния движка + конструктор: настройки → лог/язык/гэпы/слоты; uiDispatcher; таймеры (debounce 70 мс, heartbeat=HeartbeatMs, syntheticDrag 25 мс, minSize 25 мс); RegisterHotkeys; SetupTrayIcon; TopBarController; приоритет AboveNormal; WinEvent-хуки; session-восстановление при буте (распаркинг с -30000-эвристикой + диалог). `SafeCallback` (10 сбоев подряд → EmergencyRestore+Stop), `IsBlacklisted` (unmanageable TTL 30 с), `ReadMetadata` (кэш с 2-сек рефрешем Cloaked), `GetCachedMinSize`/`ProcessMinimumQueue` (эмпирические минимумы: очередь `List<MinSizeRequest>` — beta9: было Queue<T>, mcs привязывал Queue`1 к mscorlib → TypeLoadException на Windows (.NET FX: Queue<T> в System.dll) → WM_GETMINMAXINFO, монотонный рост); ExitApp — полный teardown в порядке: таймеры → SystemEvents → хуки → хоткеи → топ-бар → RestoreManagedWindows → оверлеи → трей |
| `Boot.cs` | `PortableStore` (SMT_HOME → EntryAssembly → MainModule → cwd; защита от записи в Windows/Program Files — тогда LocalDirectory=null и запись отключается), `SettingsStore`/`SessionFiles` (атомарные .tmp+Replace), `Logger` (info только при log=1; warn/error/fatal всегда; дедупликация одинаковых первых слов 50 мс; ротация 512 КБ → .1), `Program.Main` ([STAThread], Mutex-одиночка с MessageBox-подсказкой при второй копии, DPI-aware, глобальные обработчики сбоев с EmergencyRestore) |
| `Hooks.cs` | WinEvent-роутер: FOREGROUND (последний апп-фокус, unmanageable-ретрай 3 с, Foreign-ре-зачисление, Cascade→MoveToFront вне freeze, OnForegroundPageHint), DESTROY (PID-смена = смерть → Forget), MOVESIZESTART/END (Begin/EndUserInteraction), LOCATIONCHANGE (синтетический драг при зажатой ЛКМ + чужой геометрии; swallow 400 мс после флота), MINIMIZE/CLOAK/SHOW/HIDE (ScheduleSync), Off-режим: ручной сдвиг → забыть исходник |
| `Hotkeys.cs` | регистрация (цепочка fallback Ctrl+Alt+C → Alt+Shift+C → Win+Alt+C → «недоступно») + обработка: Cycle/Float/Reset (в каскаде Reset — отказ с тостом), Move/Swap (Ribbon: PageArrowSwitch; Cascade: вращение; Tiling: сосед-дроп), FocusTile (тилы по сортировке / лента / каскад), `ApplyModeTransition` (сохранение last_mode; выход из ленты: Heal sticky-foreign + распаркинг; старт LL-колеса в ленте/каскаде), `ToggleFloatWindow` (350 мс анти-дребезг; флот → вернуть исходник и забыть), `IsShellProgressDialog` (прогресс-диалоги проводника — авто-флот) |
| `RibbonMotion.cs` | LL-колесо (отдельный поток + hook; Ctrl+Alt = наш жест; каскад — `HandleCascadeWheel` 85 мс троттлинг 1 шаг; лента — WheelAccum 120/400 + SwitchPage + паркинг + фокус), `RotateCascadeAndRender` (ротация → freeze 450 мс + suppression передней + bypassBackpressure-apply + фокус), `FocusWindowBestEffort` (AllowSetForegroundWindow(-1) + FLASHW_STOP), FocusRibbonTile. S3 (2026-12-08): Marshal-обёртки ReadMouseLLHook/FlashInfoSize/LastWin32Error перенесены в NativeMethods; Engine 0 Marshal |
| `DragInteraction.cs` | жесты мыши: `BeginUserInteraction` (сброс стата, high-res таймер 1 мс, grabIsResizeIntent по HT-границе), `OnSyntheticDragTick` (поллинг при молчащем MOVESIZE), `HandleInteractiveMotion` (ресайз: живой LiveEdge/PageLive-Resize с бэкpressure 80–150 мс и отправкой только соседей; драг: ribbon-рефлоу исключённого окна → DropTarget-предпросмотр), `EndUserInteraction` (по режимам: ресайз-коммит или дроп; каскад — просто MoveToFront; finally: CancelActiveInteraction + лог drag-stats), `CancelActiveInteraction` |
| `SyncLoop.cs` | главный цикл: `ScheduleSync` (дебаунс 30+ мс) → `RunSync` (тайминги в debug-лог) → `RunSyncCore`: CollectEligibleWindows → RecordOriginalBounds → по режимам (Tiling: SyncTiling + overflow-тост; Cascade: ComputeCascade + orderStacked-apply + CascadeCardSetDiff-лог; Ribbon: SyncPages + StripDeviancePass + паркинг) → топ-бар SyncEnd/RefreshContent → auditSkips-подпись. `CollectEligibleWindows` — СЕРДЦЕ зачисления: исключения (чёрный список классов, exclude_*, owner/child/tool/topmost, <80×60, без заголовка), состояния (Minimized/Hung/Cloaked → слот держится; Foreign для fullscreen-наших; fullscreen-чужой → пропуск); beta8: parked-ветка свёрнутых/зависших каскадных карт — фолбэк на TryGetCascadeHome при недоступном мониторе (аналогично hung/min-ветка). Паркинг: `ParkInactivePageWindows` (-32000), `UnparkRibbonWindowsToOwners` (выход из ленты), `ReturnForeignPageWindows`. `StripDeviancePass` (окно 3 раза не село → Foreign или минимизация при паркинг-сопротивлении). `CascadeCardSetDiff` — ПОВЕДЕНИЕ-лог деградации стопки («cards N→M −[..] +[..]») |
| `Apply.cs` | исполнение: `ApplyPlacements(..., orderStacked, asyncLive, bypassBackpressure)`: валидация (IsWindow, PID, `CanPosition`: не iconic/zoomed/hung/cloaked/fullscreen-чужой), бэкpressure-фильтр (sync 600 мс, live 80–150 мс, дайджест ≈2 px), orderStacked-каскад: СИНХРОННАЯ цепочка SetWindowPos сверху-вниз (i=Count-1..0): fullZReorder при смене числа карт — все под HWND_BOTTOM спереди-назад, иначе крайние TOP/BOTTOM, середина NOZORDER; обычный: Begin/EndDefer с фолбэком на одиночные SetWindowPos + ACCESS_DENIED → unmanageable. Эмпирические минимумы после посадки (стабильность 2 px + settled 400 мс → рост/спад, TTL 10 мин) → повторный синк при изменениях |
| `Session.cs` | сессия: `PersistSession` (только живые с совпадающим PID; провал записи → пауза авто-раскладки + тост), `RecoverPendingSession` (аварийное восстановление: по одному, ClampRestoreBounds, верификация 3 px, свёрнутое восстановить-и-свернуть), `RestoreManagedWindows` (выход: вернуть всем исходники, забыть), `EmergencyRestore`, `MaintainOffState`/`PruneDeadCaches` (Off-режим: чистка мёртвых из всех кэшей) |
| `Autorun.cs` | beta8: трей-автозапуск. HKCU `Software\Microsoft\Windows\CurrentVersion\Run`, значение `SmartMouseTiler`; `BuildAutorunCommand` по фактическому процессу-хозяину (powershell/pwsh → `powershell.exe -STA -WindowStyle Hidden -File script.ps1`; иначе → путь к exe в кавычках), `IsAutorunEnabled`/`SetAutorunEnabled`, `ToggleAutorun` (тост вкл/выкл/ошибка реестра) |
| `TrayMenu.cs` | меню трея: режимы, Ctrl+Alt+C-инфо, Gap-цикл, Ribbon-сетка (слоты H/V, мин. доля), Топ-бар (галка), Автозапуск (галка, обновление на Opening), Reset пропорций, Float/Tile, «Окно — на отдельный экран» (только лента), исключения (до закрытия / навсегда с restore исходника), восстановление, undo, About, Выход; `UpdateModeIndicators` (иконка по режиму: зелёный/синий/фиолетовый/серый + счётчик overflow в тултипе), `ResolveMenuTarget` (lastAppForegroundWindow → foreground → не-наши окна), `IsShellChromeWindow` (панели/меню Windows) |
| `TopBarController.cs` | топ-бар-контроллер: словарь bars по мониторам, EnsureMonitors (создание/удаление при смене конфигурации), fullscreen-уступка (NoteFullscreen → RemoveBar + восстановление по TaskbarCreated), SyncBegin/SyncEnd, `RefreshBarContent` (сборка контента: режим-чип, состояние, пейджер через PagerModel + windowOfs-автосдвиг за активной страницей, эллипсис-ячейки с тултипами приложений скрытой порции, кэш по ключу), beta8: `PageEllipsis` (клик «...» → прыжок на первый скрытый + сдвиг порции), `TopBarJumpToPage`/`TopBarUndo` |
| `TopBarForm.cs` | форма бара: настоящий AppBar (ABM_NEW/QUERYPOS/SETPOS, уступает fullscreen), 32 px, без кнопки закрытия, перерегистрация по TaskbarCreated; `ComputeBarLayout` (чип→состояние→ячейки→⚠N→↺ слева-направо, невлезающие Empty), рисование (режим-чип цветом режима, ячейки-чипы: активная залита, ослепшая пунктир, число членов; beta8-эллипсисы: 3 точки, тот же CellW), hover/клики (ячейка → TopBarJumpToPage(PageIdx); эллипсис → PageEllipsis(±1)), тултипы (приложения страницы; «предыдущие/следующие экраны»), `GetPagerCellSlots` (сколько чипов влезает по текущей ширине) |
| `Diagnostics.cs` | `DragStats` (тики/отправлено/удержано/дубли/финальный догон/перемещено — в debug-лог каждого драга) |

### tests/ — 27 файлов батарей (4340 строк; из них 2 файла — нативный стенд: NativeTests, LifecycleTests)

| Группа | Файлы | Что проверяют |
| --- | --- | --- |
| Модель пагинации | `PagerModelTests` (PM1–PM12) | чистую модель «...»: порции, хвосты, slots=1, лимиты слотов |
| Топ-бар | `TopBarTests` (T1/T2) | счётчики «3/3», «2/3» (по деревьям, не по журналу), окна чужих мониторов |
| БСП/геометрия | `BspStormTests`, `GeometryTests`, `ProjectedResizeTests`, `PropertyTests`, `DeepLayoutTests`, `LayoutTests`, `ParkedBudgetTests`, `AdversarialResizeTests` (файл; класс-носитель `CoreReview`, батарея пускает по имени файла, 21 PASS) | вставки/удаления/свопы/бюджеты/инварианты |
| Каскад | `CascadeGeometryTests`, `CascadeMoveTests` | геометрию стопки, переносы, z-порядок |
| Диагностика | `A40WheelCycleRepro` (автономный Main-репродьюсер колеса a40; в батарею НЕ входит — исторический инструмент), `DragStats` в debug-логах | воспроизведение сценария a40 вручную |
| Лента | `PageRibbonTests`, `EnrollmentOrderTests`, `MouseStabilityTests`, `InteractionTests` | страницы, порядок зачисления, колесо/драг |
| Каскад-стенд | `NativeTests` a51 (beta9): z-кольцо разъехалось при том же счёте карт → fullZReorder → self-heal; согласованное кольцо → лёгкий проход | золото пользователя |
| Прочее | `BaselineTests`, `DataTests`, `LifecycleTests`, `NativeTests` | инфраструктура, сериализация, lifecycle, нативный стенд (a1–a51: 280 проверок; стаб GetWindow держит модель настоящего z-кольца, PREV=«выше» по MSDN) |

### docs/ — 12 файлов (+ AUDIT-RC1.md — предчистка RC1)

| Файл | Статус beta10 |
| --- | --- |
| `PROJECT_MAP.md` | ЭТА карта — обязательная точка входа |
| `README.md` | актуален beta10: запуск, автозапуск через трей, управление, восстановление, сборка |
| `CONFIG.md` | актуален beta10: все ключи ini + автозапуск (HKCU Run) |
| `USER_FLOWS.md` | актуален beta9: ты делаешь → движок делает → что видишь |
| `TOPBAR_SPEC.md` | v2: пагинация ленты (beta8) поверх v1 (AppBar и т.д.) |
| `CASCADE_SPEC.md` | v3.0 — ядро каскада (актуален) |
| `RIBBON_PAGES_SPEC.md` | v1.3 — страничная лента (актуален) |
| `CHANGELOG.md` | вся история (актуален до RC1-выпуска) |
| `BETA6_FIELD_AUDIT.md` | исторический полевой разбор beta6 (архив, не удалять) |
| `REWORK_MAP.md` | исторический план 3.5.x (архив: Э1–Э5 реализованы) |
| `SCROLL_STRIP_SPEC.md` | ЗАМЕНА: старая «бесконечная лента», код удалён; файл как история концепта (не редактировать) |
| `DELIVERY_HASHES.json` | sha256 всех файлов поставки (генерируется пакером) |

### tools/ — сборочные инструменты (Windows)

`Build.ps1` (полная сборка: партиции → Core-стенды → app → script.ps1 → синтаксис-PS → Add-Type-компиляция), `Build-Script.ps1` (только script.ps1, `-Verify`), `New-Partitions.ps1` (генерация src/ по modules.txt — источник порядка), `Run-Tests.bat` (обёртка Build), `Test-NativeSafety.py` (изолированный нативный стенд), `ScriptTemplate.bin` (шаблон PS-обёртки для склейки script.ps1), `StubInterop.cs` (стабы для Core-сборки без WinForms).

## 2. Ключевые маршруты (как что устроено насквозь)

- **Синк**: событие/таймер → `ScheduleSync(ms)` → `RunSync` → `RunSyncCore` → `CollectEligibleWindows` → режимный метод домена (`SyncTiling`/`ComputeCascade`/`SyncPages`) → `ApplyPlacements` → топ-бар/иконка обновляются.
- **Ротация каскада**: колесо/клавиша → `RotateCascadeAndRender` → `CascadeRotate` (домен) → orderStacked-apply (синхронная z-цепочка) → freeze 450 мс + suppression передней.
- **Листание ленты**: колесо (LL-hook, Ctrl+Alt) / PageUp-Down / стрелки → `SwitchPage`/`PageArrowSwitch` → паркинг неактивных (-32000) → apply → фокус.
- **Клик по ячейке топ-бара**: TopBarForm.OnMouseClick → `TopBarJumpToPage(PageIdx)` (эллипсис → `PageEllipsis(±1)`) → `SetPageActiveByIndex` → паркинг/apply/фокус.
- **Драг**: MOVESIZESTART (или синтетика) → `HandleInteractiveMotion` (живой ресайз / предпросмотр) → `EndUserInteraction` → `ApplyDrop`/`CommitDrop` → apply.
- **Смерть/перезаём HWND**: EVENT_OBJECT_DESTROY или PID-смена → `ForgetWindowState`/`RemoveWindowEverywhere` → синк.
- **Восстановление**: до первого размещения — `RecordOriginalBoundsOnce`; авария — session.txt → диалог → `RecoverPendingSession`; выход — `RestoreManagedWindows`.

## 3. Золотые правила (нарушать нельзя)

1. `modules.txt` — единственный источник порядка; новый файл = новая строка там.
2. `script.ps1` и EXE обязаны компилироваться из одних исходников одинаково (mcs + Add-Type, C# 5, без новояза).
3. Домен (Domain/) не знает Win32; вся мембрана — Adapters/, оркестрация — Engine/.
4. Тесты: домен — без Interop (run_tests_300.sh); нативный стенд — стабы NativeMethods (native_safety_300.py). Любое поведение фиксируется тестом до/вместе с кодом.
5. Удаление окна — ТОЛЬКО через `RemoveWindowEverywhere` (Sync) / `ForgetWindowState` (движок) / `RemoveWindow` (публичный). Ручные `.Remove` по кэшам — источник багов деградации.
6. `CascadeCardSetDiff`-лог «cards N→M −[..]» — первый диагностический признак деградации стопки; появление в поле = смотреть CollectEligibleWindows.
7. Поставка: только файлы по списку пакера; `autorun.bat` больше не существует; всё переносное (запись в реестре — только HKCU Run, один ключ, по желанию галкой).
8. CHANGELOG.md — запись на каждую бету; эта карта — актуализация на каждый релиз (чек-лист ниже).

## 4. Известные проблемы (RC1 = beta11-код + чистка; на контроле)

- **Топ-бар, лента: «тупит, пока туда-сюда не перещёлкну»** (полевой отзыв на beta8): гипотеза — окно порции `windowOfs` следует за активной страницей только при движении ВПЕРЁД (сдвиг, когда активная выше MaxVisible); при ВОЗВРАТЕ порция остаётся сдвинутой — активная не в кадре, бар выглядит «залипшим» до ручного перещёлкивания. Кандидат на beta9: двусторонний автосдвиг (сдвигать окно назад, если активная левее ofs). По указанию пользователя в beta8 не чинилось — топ-бар не трогаем до полевой проверки.
- **Каскад: полевой прогон beta9/10** — золото пользователя (IsCascadeZOrderBroken + a50-фолбэк): по автору «почти починил»; остаток, если будет, ловить логом CascadeCardSetDiff (z-кольцо теперь чинится каждым синком).
- **EXE на Windows: починен в beta9 (Queue`1→List) и beta10 (Split/TrimStart Core-only → char[])**. Старые EXE 3.4–beta9 падают на старте — в поле только beta10. Класс «работает в Mono, падает на FX» закрыт FX-гейтом 2aa в build_300.sh.
- 1 окруженческий тест («locked journal») в песочнице — права песочницы, не код; на Windows не проявляется.

## 5. Дальше: после RC1 (план, НЕ реализовано)

- Полевая проверка RC1 (код = beta11 + предчистка аудита; см. раздел 4).
- Топ-бар: двусторонний автосдвиг windowOfs (полевой отзыв beta8 не закрыт).
- Каскад: полевая проверка beta9-золота + при рецидиве — разбор по логу.
- После стабилизации поля: цикл стабилизации и чистки. Рефакторинг-кандидаты: `WorkspaceManager.Ribbon.cs` (1438 строк — единственный >800), `SyncLoop.cs` (721), `WindowSystem.cs` (817); остальное в разумных пределах.

## 6. Чек-лист актуализации на каждый релиз (ОБЯЗАТЕЛЬНО)

1. Версия `AppVersion` в Engine/AppState.cs.
2. `modules.txt` — все новые файлы (в порядке Domain → Adapters → Engine).
3. Тесты: новые контракты в батарею; счётчики в разделе статуса этой карты.
4. `docs/CHANGELOG.md` — запись беты вверху.
5. ЭТА карта: раздел статуса; таблицы файлов (новые/изменившие поведение); известные проблемы; план «Дальше».
6. `docs/README.md` (запуск/фичи), `docs/CONFIG.md` (новые ключи ini), `docs/USER_FLOWS.md` (изменившиеся пути юзера), профильные SPEC-и.
7. Батарея зелёная: `bash scripts/build_300.sh` (полный цикл: EXE + script.ps1 + домен + натив).
8. Упаковка: `python3 scripts/pack_delivery_360rc1.py` (список files= актуален; для следующей версии — скопировать под новым именем) → архив + DELIVERY_HASHES.json.
9. Скан устареваний: `python3 scripts/scan_release_stale.py` — ЧИСТО (версии живых доков ≠ AppVersion, кириллица в латинице, «5\»-хвосты, version=1) + `python3 scripts/verify_release_rc1.py` — 0 находок.
9. Верификация архива: распаковать, сверить ключевые символы/версию/наличие-отсутствие файлов (autorun.bat!).
10. Коммит: версия + суть в сообщении.

## 7. Шпаргалка команд песочницы

| Команда | Что делает |
| --- | --- |
| `bash scripts/build_300.sh` | полный цикл: EXE + P/Invoke-гейт + FX-гейт 2aa + script.ps1 (байт-детерминизм) + CONCAT CHECK + домен-тесты + натив-стенд |
| `python3 scripts/native_safety_300.py` | только нативный стенд (a1–a51) |
| `bash scripts/run_tests_300.sh` | только домен-батареи |
| `python3 scripts/pack_delivery_360rc1.py` | упаковка download/3.6.0-RC1.7z (86 файлов: + LICENSE, как beta11 + тесты + DELIVERY_HASHES) |
| `python3 scripts/check_fx_overloads.py` | FX-гейт: IL-аудит Core-only перегрузок + Queue-страж (внутри build_300.sh шаг 2aa; руками — после любого изменения источников) |
| `python3 scripts/check_pinvoke_baseline.py` | P/Invoke-гейт (EntryPointNotFoundException) |
| `python3 scripts/dead_code_scan.py` | аудит-гейт: члены классов с 0 ссылок (после S1+S2: 0 мёртвых) |
| `python3 scripts/cross_deps_scan.py` | аудит-гейт: матрица переплетений слоёв Domain/Adapters/Engine |
| `python3 scripts/map_claims_check.py` | аудит-гейт: идентификаторы карты существуют в коде |
| `python3 scripts/verify_release_rc1.py` | гейт релиза RC1: тотальная поверка (инвентарь scripts, счётчики, гейты, батарея, IL-дифф против S3-финала, архив с хешами, документы) — перед каждым выпуском |
| `python3 scripts/scan_release_stale.py` | скан устареваний поставки: версии живых доков ≠ AppVersion, «Версия N.N.N» в прозе, кириллица в латинских словах, «5\»-хвосты, version=1 — перед каждым выпуском |
