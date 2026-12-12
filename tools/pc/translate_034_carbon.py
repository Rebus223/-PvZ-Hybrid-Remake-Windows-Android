#!/usr/bin/env python3
"""
translate_034_carbon.py — Translates pending_034_translate.json via call_carbon.py (CN -> EN -> RU).
"""
import json
import subprocess
import sys
import re
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")

WORK = Path(r"C:\Users\Администратор\Desktop\Новая папка (2)\RU_0.34_work")
PENDING = WORK / "pending_034_translate.json"
OUT = WORK / "translated_034_carbon.json"
CALL_CARBON = r"C:\Users\Администратор\.gemini\config\skills\carbon-caller\scripts\call_carbon.py"
PYTHON = r"C:\Users\Администратор\AppData\Local\Programs\Python\Python312\python.exe"

data = json.loads(PENDING.read_text(encoding="utf-8"))
results = {}
if OUT.exists():
    results = json.loads(OUT.read_text(encoding="utf-8"))

keys = [k for k in data if k not in results]
print(f"Total pending: {len(data)}, already translated: {len(results)}, remaining: {len(keys)}")

BATCH_SIZE = 10
for i in range(0, len(keys), BATCH_SIZE):
    batch_keys = keys[i : i + BATCH_SIZE]
    payload = {k: data[k]["orig_cn"] for k in batch_keys}
    prompt = (
        "Ты переводчик Plants vs. Zombies Hybrid Remake (0.33 -> 0.34) на русский язык.\n"
        "Переведи каждый элемент JSON строго по цепочке: CN -> EN (внутренне для точного смысла) -> RU.\n"
        "Правила:\n"
        "1. Сохраняй ВСЕ теги BBCode ([color=...], [/color], [b], [/b]), символы \\n, плейсхолдеры {0}, %s, цифры и единицы измерения.\n"
        "2. Внутри JSON-строк используй для цитат русские кавычки «ёлочки» (никогда не ставь неэкранированные прямые кавычки \").\n"
        "3. Единая терминология PvZ Hybrid RU: 韧性 -> Прочность, 威力/伤害 -> Урон, 冷却 -> Перезарядка, 阳光 -> Солнце/солнышки, 魅惑 -> Очарование, 僵尸 -> Зомби, 窝瓜 -> Кабачок, 毁灭菇 -> Гриб-судьба, 杨桃 -> Карамбола, 弹坑 -> Воронка, 墓碑 -> Надгробие, 钻石 -> Алмаз, 脑光 -> Мозговой свет.\n"
        "4. Верни ТОЛЬКО валидный JSON-объект вида {\"0x...\": {\"en\": \"...\", \"ru\": \"...\"}, ...} без markdown-обёртки.\n\n"
        f"Входные данные:\n{json.dumps(payload, ensure_ascii=False, indent=2)}"
    )
    print(f"Translating batch {i//BATCH_SIZE + 1}/{(len(keys)+BATCH_SIZE-1)//BATCH_SIZE} ({len(batch_keys)} items)...")
    parsed = None
    for attempt in range(3):
        proc = subprocess.run([PYTHON, CALL_CARBON, "-", "--max-tokens", "8192", "--temp", "0.2"], input=prompt, capture_output=True, text=True, encoding="utf-8")
        if proc.returncode != 0:
            print(f"  Attempt {attempt+1} error:", proc.stderr)
            continue
        raw = proc.stdout.strip()
        m = re.search(r"\{.*\}", raw, re.DOTALL)
        if m:
            try:
                parsed = json.loads(m.group(0), strict=False)
                break
            except Exception as e:
                print(f"  Attempt {attempt+1} JSON error:", e)
        else:
            print(f"  Attempt {attempt+1} empty/non-JSON:", raw[:200])
    if parsed is None:
        # Fallback: translate one by one for this batch
        parsed = {}
        for k in batch_keys:
            single_prompt = (
                "Переведи на русский (CN -> EN -> RU) для PvZ Hybrid Remake 0.34, сохраняя теги [color=...], \\n, цифры.\n"
                "Верни ТОЛЬКО валидный JSON: {\"en\": \"...\", \"ru\": \"...\"}.\n"
                f"Текст: {json.dumps(data[k]['orig_cn'], ensure_ascii=False)}"
            )
            p2 = subprocess.run([PYTHON, CALL_CARBON, "-", "--max-tokens", "2048", "--temp", "0.2"], input=single_prompt, capture_output=True, text=True, encoding="utf-8")
            m2 = re.search(r"\{.*\}", p2.stdout.strip(), re.DOTALL)
            if m2:
                try:
                    parsed[k] = json.loads(m2.group(0), strict=False)
                except Exception:
                    pass
    for k in batch_keys:
        if k in parsed and isinstance(parsed[k], dict) and parsed[k].get("ru"):
            results[k] = {
                "orig_cn": data[k]["orig_cn"],
                "en": parsed[k].get("en", ""),
                "ru": parsed[k]["ru"],
            }
        else:
            print(f"WARNING: missing key {k} in Carbon response!")
    OUT.write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"  Saved {len(results)}/{len(data)} items.")

print("DONE! Total translated:", len(results))
