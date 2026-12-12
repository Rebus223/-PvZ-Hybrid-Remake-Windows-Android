# Отчёт о переносе локализации PvZ Hybrid Remake 0.33 RU → 0.34 RU (PC)

## 1. Алгоритм хэширования и формат хранения перевода
- **Источник истины**: анализ `build_master_033_pck.py`, `PvZ_Startup_Optimizer.dll` и `PlantsVsZombies.dll` (0.33 RU и 0.34).
- **Почему `0xXXXXXXXX` не совпал с FNV-1 / CRC32 / xxHash32 от `orig_cn`**:
  В `Asset/Translate/Translate.zh.translation` (формат Godot 4 `OptimizedTranslation`, PackedInt32Array `type=32` + PackedByteArray `type=31`) 32-битный ключ `0xXXXXXXXX` — это **Perfect Hash (PHash)** от **исходного ключа локализации** в таблице `b_ints`, а не от переведённого китайского текста `orig_cn`.
- **Как работает загрузка в чистой 0.34**:
  - `Asset/Translate/Translate.zh.translation` внутри `.pck` загружается движком Godot 4 напрямую.
  - Внешние `translation_ru_full.json` и `almanac_ru.json` в чистой `PlantsVsZombies.dll` (0.34) не имеют встроенного загрузчика (в 0.33 RU они обслуживались через `PvZ_Startup_Optimizer.dll` и патчи `PlantsVsZombies.dll`). Согласно ограничению **не трогать скомпилированные DLL игры**, `PlantsVsZombies.dll` (0.34) оставлена без изменений, а `translation_ru_full.json`, `almanac_ru.json` и `override.cfg` приложены в `RU_0.34_work\game_0.34_RU\`.

## 2. Статистика переноса и перевода
- **0.33 RU дельта (`delta_manifest_033.json`)**:
  - `A_text`: 65 файлов (64 `Prefab/GUI/*.tscn` не изменились в 0.34 — перенесены; `Translate.zh.translation` пересобран).
  - `B_tex`: 887 UI-текстур (848 неизменённых в 0.34 + 14 добавленных в 0.33 RU перенесены; 25 изменились в 0.34 — оставлены оригиналы в `UI\originals\`).
  - `C_font`: 16 файлов шрифтов (`Russian.ttf`, `BrianneTod.ttf`, `SIMHEI.ttf`, `fzcq.ttf`, `fzjz.ttf`, `fzkt.ttf`, `wryh+pico12num.ttf`, `方正粗圆简体.ttf` и их `.fontdata`/`.import`) — перенесены.
  - `D_balance_or_scene`: 1345 файлов (`Asset/Config/*.json`, `Asset/Anime/*`) — **не переносились**, чтобы не затронуть баланс 0.34.
- **Тексты `Translate.zh.translation` (0.34)**:
  - Всего записей: **4122**
  - Перенесено из 0.33 RU без изменений (`PRESERVED`): **3935**
  - Переведено через Carbon `CN → EN → RU` (`CARBON`): **187** (163 новых + 24 изменённых)
  - Пропущено: **0**

## 3. Изменённые / созданные файлы (только в `RU_0.34_work\`)
- `RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.pck` (525.84 МБ, 23305 записей)
- `RU_0.34_work\game_0.34_RU\translation_ru_full.json` (4122 записи, UTF-8 без BOM)
- `RU_0.34_work\game_0.34_RU\almanac_ru.json` (536 записей из 0.33 RU)
- `RU_0.34_work\game_0.34_RU\override.cfg`
- Оригиналы (`PvZHybridRemake_PC_0.34_@ModsForPvZ.zip`, `RU_0.34_work\game_0.34\`, `PvZHybridRemake_PC_0.33_@ModsForPvZ\`, `PvZHybridRemake_PC_0.33_RU_@ModsForPvZ\`, `PlantsVsZombies.dll`) **не изменялись**.

## 4. Результаты запуска и известные ограничения
- **Тестовый запуск** (`RU_0.34_work\game_0.34_RU\植物大战僵尸杂交版发布版0.34.0.Csharp.exe --rendering-driver opengl3 --verbose`, 20 секунд):
  - `Alive after 20s: True` (`Total log lines: 10446`)
  - `Parse Errors: 0`, `Failed loading resource: 0`, `FATAL: 0`, `Exceptions: 0`.
- **Известные ограничения**:
  1. Строки, зашитые как `ldstr` внутри `PlantsVsZombies.dll` (часть UI мод-менеджера/редактора, экраны загрузки), не переведены, так как скомпилированные DLL не модифицировались.
  2. 25 изменённых и 19 новых UI-текстур плашек уровней (`Challenge_LEVEL_*`, `HybridPark_LEVEL_*`, `MiniGames_LEVEL_*`, `Chapter10*`, `HybridParkChapter2.png`) извлечены в `RU_0.34_work\UI\originals\` и оставлены на оригинальном языке без порчи ассетов (требуют ручной перерисовки/наложения текста).
