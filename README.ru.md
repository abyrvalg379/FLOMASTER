# FLOMASTER

![FLOMASTER](docs/cover.png)

[![Release](https://img.shields.io/github/v/release/abyrvalg379/FLOMASTER)](https://github.com/abyrvalg379/FLOMASTER/releases/latest)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows11&logoColor=white)](https://github.com/abyrvalg379/FLOMASTER/blob/main/README.ru.md#быстрый-старт)
[![smoke](https://img.shields.io/badge/smoke-24%2F24%20passing-brightgreen)](test/smoke_flomaster.py)

**OCIO-лаунчер** — единая точка запуска DCC-приложений с управлением цветом ACES — ACES 1.2 по умолчанию, плюс встроенные конфиги ACES 1.3 / 2.0 Studio.

**Демо:** [FLOMASTER_demo.mp4](https://github.com/abyrvalg379/FLOMASTER/releases/download/v2.9.3/FLOMASTER_demo.mp4) — обзор лаунчера: плитки приложений, недавние файлы, смена OCIO-конфига и сессия в Substance Painter (80 с).

[![FLOMASTER demo](docs/demo.gif)](https://github.com/abyrvalg379/FLOMASTER/releases/download/v2.9.3/FLOMASTER_demo.mp4)


*English documentation: [README.md](README.md)*

---

## Быстрый старт

1. Скачай последний релиз со страницы [Releases](https://github.com/abyrvalg379/FLOMASTER/releases/latest)
2. Распакуй архив
3. Запусти `FLOMASTER.exe`
4. Лаунчер автоматически найдёт установленные DCC-приложения

### Требования

- Windows 10/11
- .NET 8 Desktop Runtime (входит в self-contained сборку — устанавливать ничего не нужно)

---

---

## Что нового в v2.9.4

- **Новая анимация раскрытия/сворачивания** — компакт-полоса плавно раскрывается в дашборд через анимированную прорезь окна с живым чётким содержимым, проявляющимся по ходу движения (без пустой полупрозрачной панели), и так же сворачивается обратно; в компакт-режиме у окна скруглённые углы Windows 11
- **Изменяемые колонки дашборда** — тяните разделители между тремя колонками широкого дашборда: ширину меняют только две смежные колонки; двойной клик по разделителю сбрасывает раскладку; ширины запоминаются в настройках

Смоук 24/24, юнит-тесты 328.

### [v2.9.3](https://github.com/abyrvalg379/FLOMASTER/releases/tag/v2.9.3) — исправлен охват клавиатурного сторожа
«All launcher apps» теперь следит ровно за приложениями из лаунчера (Blender, Nuke, Substance Painter и остальные пресеты) плюс классический список Houdini/Maya, а не за каждым окном в системе. Смоук 24/24, юнит-тесты 324.

Прошлые релизы: [GitHub Releases](https://github.com/abyrvalg379/FLOMASTER/releases).

## Командная строка

Запуск без окна — профиль разворачивается в приложение + OCIO-конфиг + аргументы, так что батники и фермы получают ту же среду, что и ручной запуск:

```
FLOMASTER.exe --list-profiles
FLOMASTER.exe --open <файл-проекта>
FLOMASTER.exe --launch "Проект А" 
FLOMASTER.exe --launch "Проект А" --project "D:\projects\A\shot_042.blend"
```

`--open` открывает файл проекта напрямую — тот же пайплайн, что и клик в PROJECTS (маршрутизация, OCIO/env проекта). `--project` добавляет файл к аргументам профиля (или подставляется вместо плейсхолдера `{file}`, если он есть в профиле). Коды возврата: `0` — запущено, `2` — не найден профиль/пресет/файл, `1` — ошибка запуска — удобно для скриптов.

---

## Возможности

### Цветовые темы DCC
7 схем, вдохновлённых софтом, который они представляют:

| Тема | Акцент | База |
|------|--------|------|
| **Blender** | Оранжевый | Тёмный графит |
| **Maya** | Циановый | Сине-серая |
| **Houdini** | Красно-оранжевый | Тёмная, снята с интерфейса Houdini |
| **Nuke** | Светло-серый | Графит — монохром, как сам Nuke |
| **DaVinci** | Розово-красный | Фиолетово-синяя |
| **Unreal** | Синий | Холодный графит |
| **Substance** | Зелёный | Чёрная |

Каждый контрол следует теме: кнопки, чекбоксы, скроллбар, выпадающие меню и подсветка кнопки запуска.

### Автоскан
Находит: Blender, K-Cycles, Maya, Houdini, Nuke, DaVinci Resolve, Unreal Engine, Substance Painter. Свои папки сканирования добавляются в настройках.

### Быстрые команды
Раскрывающееся меню с аргументами запуска для каждого приложения.

### Недавние файлы
Недавно открытые файлы: `.blend`, `.spp`, `.ma`, `.mb`, `.hip`, `.hipl`, `.hipnc`, `.nk`


### Проекты
Корни проектов со списками файлов: клик открывает файл в правильном приложении с правильным OCIO; встроенный браузер папок («+») находит новые проекты.

### Профили
Сохранённые связки запуска (приложение + OCIO + аргументы + env) — один клик запускает рабочее окружение таска.

### Роли OCIO
Пикер колорспейсов по ролям: шторка с деревом по семействам и поиском; Reset возвращает значения конфига.

### Drag & Drop
- `.exe` → создать пресет (спросит имя)
- Файл проекта → открыть выбранным приложением с применённым OCIO

### Контекстное меню
ПКМ по файлу → «Open in FLOMASTER»

### Системный трей
Сворачивается в трей, быстрый запуск с OCIO-конфигом по умолчанию.

### Логирование
Все запуски логируются: время, пользователь, приложение, OCIO-конфиг, коды выхода. Просмотр — кнопкой Log.

### Настройки
- **Тема** — выбор цветовой темы (плюс визуальный редактор своей темы)
- **Запуск с Windows / с дашбордом** — поведение при старте
- **Поверх всех окон** — полоса и дашборд поверх остальных окон
- **Плавная анимация** — включить/отключить анимацию панелей
- **OCIO по умолчанию** — конфиг для запусков из трея
- **Клавиатурный сторож** — авто-английская раскладка и NumLock при фокусе (все приложения лаунчера или только Houdini/Maya)
- **Интеграция с проводником** — «Открыть в FLOMASTER» в контекстном меню файлов
- **Preflight / PowerBoost** — проверки перед запуском и High Performance на время работы DCC
- **Внедрение OCIO в Nuke** — конфиг в колор-менеджмент Nuke (env-лок — запасной режим)
- **Папки сканирования** — свои папки для автоскана
- **Ярлыки / SYNC** — ярлыки «Пуск»/рабочий стол, экспорт/импорт настроек

---

## Структура

```
FLOMASTER/
├── FLOMASTER.exe             ← Приложение (self-contained)
├── flomaster.ico             ← Иконка
├── flomaster_logo.png        ← Логотип
├── LICENSE.txt               ← Лицензия MIT
├── README.md                 ← Английский README
├── README.ru.md              ← Этот файл
├── install_flomaster.ps1     ← Установщик (копирует в Program Files)
├── flomaster.ico             ← Иконка
└── ocio/                     ← Цветовые конфиги
    ├── config.ocio           ← ACES 1.2 (дефолтный)
    ├── configs/              ← Встроенные ACES 1.3 / 2.0 Studio
    └── luts/
```

Пользовательские данные (создаются в `%APPDATA%\FLOMASTER\`):
```
├── launcher_config.json      ← Настройки
└── flomaster.log             ← Лог запусков
```

---

## Поддержка OCIO

| Приложение | Поддержка |
|------------|-----------|
| Blender | Нативно (переменная окружения OCIO) |
| Maya | Нативно (переменная окружения OCIO) |
| Houdini | Нативно (переменная окружения OCIO) |
| Nuke | Нативно — конфиг внедряется в колор-менеджмент Nuke (env-лок — запасной режим в настройках) |
| DaVinci Resolve | Нативно (переменная окружения OCIO) |
| Substance Painter | Нативно (переменная окружения OCIO) |
| Unreal Engine | Через аргумент `-ocio=` (env-переменную не читает) |

---

## Сборка из исходников

```bash
cd FLOMASTER_CS
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Требуется .NET 8 SDK. Результат — один self-contained exe ~155 МБ.

---

## Лицензия

MIT — см. [LICENSE.txt](LICENSE.txt). Сторонние лицензии: [NOTICE.md](NOTICE.md)

OCIO-конфиг — лицензия Academy of Motion Picture Arts and Sciences. Подробности в ocio/LICENSE.md.

---

## Связанные инструменты

| Инструмент | Описание |
|------------|----------|
| [STUKACH](https://github.com/abyrvalg379/STUKACH) | Проверка ассетов пайплайна в Blender |
| [LAMPOCHKA](https://github.com/abyrvalg379/LAMPOCHKA) | Менеджер света в сцене |
| [Switch_UDIM](https://github.com/abyrvalg379/Switch_UDIM) | Переключатель текстур Single ↔ UDIM |
| [FILTER](https://github.com/abyrvalg379/FILTER) | Видимость/выделение по типу, имени, коллекции + массовое управление модификаторами |

## Использованные конфигурации

Встроенные OCIO-конфиги (**ACES 1.3**, **ACES 2.0 Studio**) поставляются с FLOMASTER из
[AcademySoftwareFoundation/OpenColorIO-Config-ACES](https://github.com/AcademySoftwareFoundation/OpenColorIO-Config-ACES) —
лицензия BSD 3-Clause, © Contributors to the OpenColorIO Project. Конфиги распространяются без изменений рядом
с дефолтным `config.ocio`; дефолт по-прежнему на базе ACES 1.2.
