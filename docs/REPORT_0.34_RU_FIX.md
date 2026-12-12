# Отчёт о доработке и проверке PvZ Hybrid Remake 0.34 RU (PC)

## 1. Аудит пропавшего/сломанного текста и «каши»
- **`Translate.zh.translation` (в PCK)**:
  - Исправлена причина «каши» (`pelipeor peso`): выставлено `clen = slen` (несжатый UTF-8 вместо SMAZ-декомпрессии).
  - Проверены все **4122** записи: `empty_ru = 0`, найдена и исправлена **1** строка с остатком CJK (`0x1e35d7c3`).
- **`PlantsVsZombies.dll` (`game_0.34_RU`)**:
  - Применён словарь `033_master_code_strings_ru.json` (**1411** записей): заменено **1799** строковых литералов `ldstr` (версия `当前版本:`, `动画帧率:`, весь интерфейс `Mod 管理` / «Управление модами», «Редактор модов PvZ» и др.) и **6** ссылок на шрифт `fzkt.ttf → BrianneTod.ttf`.
  - Оставшиеся CJK `ldstr` в DLL относятся к внутренним путям узлов (`GUILayer/CommandContainer/...`), именам слоёв анимации (`_复制`), логам `GameSaveManager` и `AdobeAnimate*` — их менять нельзя.

## 2. Перенос фишек 0.33 RU, лаунчер и UI-текстуры
- **Лаунчер**: `杂交版启动补丁.cs.hta` перекодирован из GB18030 в UTF-8-SIG (`<meta charset='utf-8'>`) и полностью переведён на русский.
- **Шрифты и GUI**: перенесены **16** файлов шрифтов (`Russian.ttf`, `BrianneTod.ttf`, `SIMHEI.ttf` и др.) и **64** `Prefab/GUI/*.tscn`.
- **UI-текстуры в PCK**: перенесены **862** неизменённые/добавленные текстуры из 0.33 RU; дополнительно перерисованы с `BRIANNETOD.ttf` и запакованы в PCK: `HybridParkChapter2.png` («КРЕАТИВНЫЕ ГИБРИДЫ»), `ChapterItem.png` («ПРЕДМЕТЫ ПРИКЛЮЧЕНИЯ»), `Chapter10.png` и `Chapter10Lock.png` («МАГИЧЕСКИЙ САД»), `Shop_Sort0.png` и `Shop_Sort0_select.png` («ФИЛЬТР»), `HybridPark_LEVEL_1-15.png` («КАКТУС-ВЫСОКОРЕХ»), `1-16.png` («ШИПО-ВИШНЁВАЯ БОМБА»), `1-17.png` («ОРЕХ-КАРАМБОЛА»), `MiniGames_LEVEL_A1203.png` («ЗОНА САНЕЙ 3»).

## 3. Проверка
- Тестовый запуск `植物大战僵尸杂交版发布版0.34.0.Csharp.exe --rendering-driver opengl3 --verbose` (15 с): `Alive after 15s: True`, `Parse Errors: 0`, `Failed loading resource: 0`, `FATAL: 0`, `Exceptions: 0`.
- Оригиналы (`0.34.zip`, `game_0.34`, `0.33`, `0.33 RU`, Android APK) не изменены.
