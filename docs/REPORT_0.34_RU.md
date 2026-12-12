# Отчёт о восстановлении и локализации PvZ Hybrid Remake 0.34 RU (PC)

## 1. Причина «каши» и нечитаемого текста
1. **Лаунчер `杂交版启动补丁.cs.hta`**: в оригинальной 0.34 он сохранён в кодировке **GB18030** без `<meta charset="utf-8">`, из-за чего на русской Windows отображался нечитаемыми символами (``). Перекодирован в **UTF-8 с BOM** + `<meta charset='utf-8'>` и полностью переведён на русский.
2. **`Asset/Translate/Translate.zh.translation` (главная причина «каши» в игре вроде `pelipeor peso`)**: в формате Godot 4 `OptimizedTranslation` каждая запись хранит `(hash, offset, slen, clen)`. При `clen != slen` движок считает строку сжатой алгоритмом **SMAZ** и прогоняет её через SMAZ-декомпрессор. В прошлой сборке `clen` оставался от старой китайской строки, из-за чего русский UTF-8 текст декодировался как SMAZ в случайную латинскую «кашу». Исправлено: выставлено `clen = slen = len(enc) - 1` (несжатый UTF-8).
3. **`PlantsVsZombies.dll`**: в 0.33 RU ~1800 `ldstr` в DLL, стартовое окно `StartupNoticeManager`, `AlmanacPanelFixer`, `LoadingStepTranslator` и `OnlineLevelAutoTranslator` работали через `PvZ_Startup_Optimizer.dll` и патчи DLL. Так как скомпилированные DLL 0.34 не изменялись по ограничению, строки внутри `PlantsVsZombies.dll` и `almanac_ru.json` (без загрузчика в чистой DLL 0.34) требуют отдельного переноса хуков `PvZ_Startup_Optimizer.dll` на 0.34 при снятии запрета на патч DLL.

## 2. Алгоритм хэширования
- В `Asset/Translate/Translate.zh.translation` (Godot 4 `OptimizedTranslation`, `type=32` + `type=31`) ключ `0xXXXXXXXX` — это **Perfect Hash (PHash)** от исходного ключа локализации в таблице `b_ints`, а не хэш строки `orig_cn`.

## 3. Что перенесено и переведено
- **Лаунчер**: `RU_0.34_work\game_0.34_RU\杂交版启动补丁.cs.hta` (все заголовки, 7 кнопок запуска/сброса, чекбокс отладки и 4 подсказки переведены на русский).
- **Тексты `Translate.zh.translation`**: **3935** `PRESERVED` из 0.33 RU + **187** новых/изменённых переведены через Carbon `CN → EN → RU` (**0** пропущено).
- **UI и шрифты из 0.33 RU**: **64** `Prefab/GUI/*.tscn`, **862** UI-текстуры `.ctex` (848 неизменённых + 14 добавленных), **16** файлов шрифтов (`Russian.ttf`, `BrianneTod.ttf`, `SIMHEI.ttf` и др.).
- **Баланс (`Asset/Config/*.json`, `Asset/Anime/*`)**: не переносился (1345 файлов).
- **25 изменённых и 19 новых плашек уровней 0.34**: сохранены в `RU_0.34_work\UI\originals\` без порчи ассетов.

## 4. Проверка
- Запуск `RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.exe --rendering-driver opengl3 --verbose` (20 с): `Alive after 20s: True`, `Total log lines: 10446`, `Parse Errors: 0`, `Failed loading resource: 0`, `FATAL: 0`, `Exceptions: 0`.
- Оригиналы (`0.34.zip`, `game_0.34`, `0.33`, `0.33 RU`, Android APK, `PlantsVsZombies.dll`) не изменены.
