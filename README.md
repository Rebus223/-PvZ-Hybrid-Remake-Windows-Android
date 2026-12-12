# PvZ Hybrid Remake 0.34 — Russian Localization (PC & Android)

Отдельная GitHub-версия файлов проекта **Plants vs. Zombies: Hybrid Remake v0.34 RU** (Godot 4.7 / C#).

> [!IMPORTANT]
> Готовые бинарные архивы и крупные исполняемые файлы (`.exe` — 109 МБ, `.pck` — 597 МБ, `.APK` — 373 МБ) не включены в Git-дерево из-за жёсткого лимита GitHub (100 МБ на файл) и предназначены для публикации в разделе **GitHub Releases**.
> Вся распакованная структура ресурсов (`game/pck_unpacked/`), локализация и исходный код инструментов укладываются в лимит GitHub (максимальный файл — `80` МБ).

## Структура репозитория

- `game/`
  - `pck_unpacked/` — полностью распакованное содержимое `.pck` версии 0.34 RU (`24 691` файл: сцены `.tscn`, конфиги `.tres`/`.json`, шрифты, переводы `Translate.zh.translation`, UI-текстуры `.ctex`/`.ctexarray`, шейдеры).
  - `data_PlantsVsZombies_windows_x86_64/` — пропатченная C#-сборка `PlantsVsZombies.dll`, модуль `PvZ_034_Optimizer.dll` и runtime-зависимости .NET 9.
  - `override.cfg`, `杂交版启动补丁.cs.hta` — конфигурация запуска и русифицированный HTA-лаунчер.
- `localization/` — JSON-таблицы перевода (`translated_034_carbon.json`, `delta_manifest_033.json`, `extra_android_cjk.json`), промежуточные списки и перерисованные UI PNG в `UI/`.
- `tools/`
  - `pc/` — Python-скрипты русификации, патчинга `.pck`, шрифтов, текстур и аудита глифов.
  - `android/` — скрипты сборки, выравнивания, v1/v2/v3 подписи и верификации Android APK.
  - `csharp/` — исходники C#-модулей (`OptimizerPC`, `OptimizerAndroid`, `ApkDllPatcher`, `DllInspector`) без папок `bin/` и `obj/`.
- `docs/` — журнал изменений (`CHANGELOG_0.34_RU.md`) и технические отчёты локализации.

## Загрузка на GitHub

```bash
git init
git add .
git commit -m "Initial commit: PvZ Hybrid Remake 0.34 RU"
git branch -M main
git remote add origin https://github.com/<username>/<repo>.git
git push -u origin main
```

*(Примечание: на 2 ресурса `.ctexarray` размером `80` МБ и `64` МБ GitHub выведет стандартное предупреждение о файлах >50 МБ, но `git push` пройдёт без ошибок. При желании можете подключить Git LFS для `*.ctexarray`.)*
