# -*- coding: utf-8 -*-
r'''FLOMASTER - Руководство пользователя (RU + EN). Генератор DOCX. Версия V2.9.8.

Хелперы стиля наследуют семейства STUKACH/LAMPOCHKA/TOCHKA,
акцент - фирменный оранжевый FLOMASTER #E87D0D.
Запуск:  python _gen_manual.py
Затем:   python finish_toc.py FLOMASTER_Manual_RU   (и то же для _EN)
Выход:   work\docs\FLOMASTER_Manual_RU.docx/_EN.docx (+ .pdf после finish_toc)
'''

import json
from datetime import datetime

import _docstyle as ds

OUT_RU = r'D:\AI\ZCode\Project\FLOMASTER\work\docs\FLOMASTER_Manual_RU.docx'
OUT_EN = r'D:\AI\ZCode\Project\FLOMASTER\work\docs\FLOMASTER_Manual_EN.docx'


def h1(doc, text):
    return ds.h1(doc, text)


def h2(doc, text):
    return ds.h2(doc, text)


def p(doc, text, bullet=False, italic=False, grey=False):
    return ds.p(doc, text, bullet=bullet, italic=italic, grey=grey)


def kv_note(doc, text):
    return ds.kv(doc, text)


def add_table(doc, rows, widths, sev_col=None):
    return ds.add_table(doc, rows, widths, sev_col=sev_col)


def _save(doc, out):
    ds.footer(doc.sections[1], 'FLOMASTER')
    ds.strip_tail(doc)
    # автор в свойствах файла - не дефолт python-docx
    cp = doc.core_properties
    cp.author = cp.last_modified_by = 'Maksim Kovalev'
    cp.created = cp.modified = datetime.now()
    doc.save(out)
    h1s = [t for t in ds.H1_REGISTRY if t.lower() not in ('содержание', 'contents')]
    json.dump(h1s, open(out.replace('.docx', '.h1.json'), 'w', encoding='utf-8'),
              ensure_ascii=False)
    print('saved:', out)

def build_ru():
    ds.H1_REGISTRY.clear()
    doc = ds.new_doc('FLOMASTER', 'Руководство пользователя', 'V2.9.8  -  WINDOWS 10/11')

    p(doc, 'FLOMASTER - лаунчер для рабочих приложений трёхмерной графики: одна кнопка '
           'запускает Blender, Maya, Houdini, Nuke, DaVinci Resolve, Unreal Engine или '
           'Substance Painter с заранее заданным OCIO-конфигом цвета. Лаунчер сам находит '
           'установленные приложения, ведёт пресеты и профили запуска, открывает файлы '
           'проектов, работает из командной строки и ведёт журнал каждого запуска. Один и '
           'тот же цветовой конфиг - во всех приложениях, без ручных переменных окружения.')

    kv_note(doc, 'github.com/abyrvalg379/FLOMASTER')

    h1(doc, 'Содержание')
    ds.toc_field(doc, 'Оглавление: откройте документ в Word/LibreOffice и обновите поле (F9), '
                       'чтобы заполнить номера страниц.')

    h1(doc, '1. О программе')
    p(doc, 'Ключевые возможности:', bullet=False)
    for b in (
        'автоскан установленных приложений: реестр Windows, манифесты Epic Games и файловый поиск — Blender, K-Cycles, Maya, Houdini, Nuke и NukeX, DaVinci Resolve, Unreal Engine, Substance Painter;',
        'пресеты запуска: своё имя, свой exe, свои аргументы запуска;',
        'профили запуска: именованные связки «приложение + OCIO-конфиг + аргументы», переключение проектов одним нажатием;',
        'полноэкранный дашборд по глобальному хоткею (по умолчанию Ctrl+Alt+F, сочетание настраивается): конфиг, приложения, проекты, профили и роли — поверх всего;',
        'маршрутизация файлов проектов: .spp открывается в Substance Painter, .blend — в Blender, .hip — в Houdini;',
        'роли OCIO: переопределение цветовых ролей на уровне пресета без правки конфига;',
        'командная строка для батников и ферм;',
        'перенос настроек между машинами файлом;',
        '7 цветовых тем, включая шапку окна, и настраиваемый глобальный хоткей;',
        'системный трей с быстрым запуском пресетов и профилей;',
        'журнал запусков и автообновление с GitHub.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '2. Установка и обновление')
    for b in (
        'Скачайте последний релиз: github.com/abyrvalg379/FLOMASTER → Releases → Latest.',
        'Распакуйте архив в удобную папку (например, C:\\Program Files\\FLOMASTER).',
        'Запустите FLOMASTER.exe. Сборка самодостаточная: .NET 8 входит в комплект, ничего доустанавливать не нужно.',
        'Окно открывается в правом верхнем углу экрана. Пользовательские данные (настройки и журнал) создаются в %APPDATA%\\FLOMASTER\\.',
        'Автообновление: при старте лаунчер сверяет свою версию с последним релизом на GitHub. Если вышла новая — она скачивается в фоне, без вашего участия; в Settings появится кнопка Restart and install.',
    ):
        p(doc, b, bullet=True)

    h2(doc, '2.1 Автообновление')
    add_table(doc, [
        ('Этап', 'Что происходит'),
        ('Проверка при старте', 'через ~3 секунды после запуска версия сверяется с последним релизом на GitHub'),
        ('Баннер обновления', 'акцентная плашка в шапке обоих окон появляется сразу при обнаружении обновления: прогресс с процентами и кнопка What\'s new'),
        ('Заметки релиза', 'What\'s new раскрывает описание обновления: на широких экранах - отдельная панель в свободной полосе слева (текст в полную высоту, прогресс внутри), на узких - раскрытие внутри баннера; Full notes on GitHub открывает страницу релиза'),
        ('Фоновая загрузка', 'обновление качается целиком (exe + папка ocio) во временную папку'),
        ('Restart and install', 'кнопка в Settings: один запрос UAC — лаунчер закроется, заменит exe и папку ocio с проверкой файлов и запустится уже новой версией'),
        ('Отключение', 'галка Check for updates on start в Settings'),
    ], [5.0, 12.0])
    p(doc, 'Обновляется весь пакет: exe и папка ocio. Настройки, профили и журнал в %APPDATA% '
           'остаются как были. До нажатия кнопки ничего не устанавливается — скачивание идёт '
           'в фоне и ни на что не влияет.')

    h2(doc, '2.2 Ручное обновление')
    p(doc, 'Закройте лаунчер (в том числе из трея), замените файлы, запустите заново. Настройки '
           'и журнал живут отдельно от программы и переживают обновление.')
    p(doc, 'Установка в Program Files: запустите install_flomaster.ps1 из папки релиза (64-битный PowerShell от имени администратора). Скрипт копирует комплект во временную папку, сверяет хэши и только затем подменяет установленную версию; прежняя папка сохраняется рядом как FLOMASTER.backup-<id> — её можно удалить вручную.')

    h1(doc, '3. Быстрый старт')
    for b in (
        'Запустите FLOMASTER — автоскан найдёт установленные приложения.',
        'Выберите приложение в списке APPLICATION и нажмите Launch — оно стартует с OCIO-конфигом.',
        'Проверьте в приложении палитру цветовых пространств (в Blender — Color Management в свойствах сцены).',
        'Раскройте панель Projects, добавьте папку с проектами кнопкой «+» и откройте файл кликом — он запустится в выбранном приложении.',
        'Нажмите Save current as profile в панели Profiles — текущая связка «приложение + конфиг + аргументы» сохранена под именем.',
        'Глобальный хоткей (по умолчанию Ctrl+Alt+F) открывает полноэкранный дашборд поверх всего: конфиг, приложения, проекты, профили и роли на одном экране.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '4. Пресеты и автоскан')
    h2(doc, '4.1 Автоскан')
    p(doc, 'При старте лаунчер ищет установленные приложения: сначала в реестре Windows и в '
           'манифестах Epic Games Launcher, затем файловым поиском в стандартных папках. '
           'Нестандартная установка (портативная сборка, своя версия) — добавьте папку в '
           'Settings → Scan paths, и карточка появится после следующего скана.')
    h2(doc, '4.2 Свои пресеты')
    p(doc, 'Пресет - это пара «имя + путь к exe». Два способа создать:')
    for b in (
        'перетащите exe приложения прямо в окно лаунчера - имя спросится;',
        'создайте пресет вручную и укажите путь к exe.',
    ):
        p(doc, b, bullet=True)
    p(doc, 'У каждого пресета свои аргументы запуска (панель Quick commands) - так держат '
           'несколько версий одного приложения или особые ключи запуска.')

    h1(doc, '5. Профили запуска')
    p(doc, 'Профиль - именованный слепок состояния запуска: приложение + OCIO-конфиг + '
           'аргументы. Это единица переключения между задачами: «проект А» и «проект Б» отличаются '
           'одним нажатием, а не перенастройкой трёх полей.')
    for b in (
        'настройте приложение, OCIO-конфиг и аргументы, раскройте панель Profiles и нажмите Save current as profile;',
        'клик по профилю возвращает всю связку целиком (профили ссылаются на пресет и конфиг по имени — их правки подхватываются);',
        'крестик удаляет профиль (с подтверждением);',
        'в меню трея есть секция PROFILES — запуск профиля прямо из трея, без окна.',
        'переменные окружения профиля — таблица KEY=VALUE (кнопка + Add или импорт .env-файла); '
        '«&» в значении дописывает текущее значение переменной (конвенция Houdini: '
        'HOUDINI_PATH=D:\\pipe\\houdini;&);',
    ):
        p(doc, b, bullet=True)
    p(doc, 'Типовой набор: по профилю на проект (разные OCIO-конфиги), на версию приложения, на '
           'фоновый рендер (аргументы запекания). Профили переезжают между машинами вместе с '
           'настройками — см. раздел «Перенос на другую машину».')

    h1(doc, '6. Панель Projects')
    p(doc, 'Панель Projects — браузер файлов проектов внутри лаунчера: вместо копания в '
           'проводнике вы открываете нужный файл одним кликом.')
    for b in (
        'кнопкой «+» добавьте папку, где хранятся проекты (корень); «−» удаляет выбранный корень;',
        'в дашборде «+» в PROJECTS открывает встроенный браузер папок: диски и папки, у проектных — бейдж расширения (blend, hip, ma, nk); фильтр по имени и режим «только проектные», клик по файлу открывает его в нужном DCC, «+» в строке добавляет папку в корни не заходя в неё;',
        'чипы корней в дашборде перетаскиваются мышью: порядок подстраивается под рабочий сценарий и сохраняется;',
        'список показывает все проектные файлы корня рекурсивно, с относительными путями;',
        'клик по файлу открывает его в правильном приложении: .spp — в Substance Painter, .blend — в Blender, .hip — в Houdini (приложение подбирается по расширению, даже если в списке выбрано другое);',
        'чипы A-Z / Date / Apps в шапке секции сортируют список; повторный клик по активному Apps вращает группы софтов — все .spp (или любое другое семейство) наверху одним кликом, группы без файлов кликов не тратят;',
        'ПКМ по чипу корня — меню проекта: цветовой конфиг для всего проекта (включается при '
        'открытии любого файла из корня), Env… — окружение проекта (см. раздел 8), открыть корень '
        'в проводнике, убрать корень;',
        'ПКМ по строке файла — Open (как клик) и Reveal in Explorer;',
        'Recent — то же правило: недавние файлы переоткрываются в своих приложениях.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '7. Полноэкранный дашборд')
    p(doc, 'Глобальный хоткей (по умолчанию Ctrl+Alt+F) открывает лаунчер поверх всего окна: '
           'конфиг, приложения, проекты, профили, роли, последние файлы и настройки — на одном '
           'экране. Повторное нажатие или Esc закрывает дашборд. Дашборд несёт весь функционал лаунчера: в нём же '
           'управляются конфиги, приложения, профили, папки проектов и настройки.')
    for b in (
        'ЦВЕТОВОЙ КОНФИГ: клик по чипу меняет конфиг; плюс и минус в шапке секции добавляют и убирают конфиги;',
        'чип NO OCIO (первый в списке) запускает приложения в их дефолтном колор-менеджменте, без OCIO; можно закрепить в профиле или сделать конфигом по умолчанию;',
        'ПРИЛОЖЕНИЯ: плитки с иконками exe, клик = запуск; ПКМ по плитке — запуск с командой (чистый старт, фоновый рендер и т.д.) и сохранение профиля; плюс и рескан в шапке секции;',
        'ПРОЕКТЫ: чипы корней и файлы проектов, клик открывает файл в правильном приложении; чипы корней перетаскиваются — порядок сохраняется; плюс в шапке открывает встроенный браузер папок для поиска новых проектов, ПКМ по чипу корня убирает её;',
        'ЗАПУЩЕННЫЕ: чипы живых DCC-инстансов у строки поиска (по одному на рабочее окно — фоновые процессы не считаются); клик выводит приложение вперёд, ПКМ — фокус и перезапуск;',
        'ПРОФИЛИ: клик применяет профиль и запускает приложение; «Save current as profile» в шапке секции;',
        'OCIO ROLES: клик по роли выдвигает справа шторку с деревом колорспейсов по семействам и поиском, Reset возвращает значения конфига;',
        'RECENT FILES: последние файлы с меткой доступности (✓ и время — файл на месте, Offline — потерян), клик переоткрывает; Clear очищает список, кнопка рядом проверяет доступность и убирает Offline-записи после подтверждения;',
        'SETTINGS (футер): THEME (тема, конфиг по умолчанию), BEHAVIOUR (глобальный хоткей и его сочетание — кнопка-рекордер, режимы старта и «поверх окон»), MAINTENANCE (рескан, пути сканирования, SYNC, папка-синк, ярлыки, лог);',
        'переключатель в шапке (иконка слева от «свернуть») меняет дашборд и маленькое окно местами — тот же пункт в трее; глобальный хоткей всегда открывает то, что сейчас на экране;',
    ):
        p(doc, b, bullet=True)
    p(doc, 'Строка поиска фильтрует всё на лету (четверть секунды после нажатия): Enter запускает первое совпадение, стрелки '
           'Up/Down идут по плиткам. Лог вызывается чипом Log и выдвигается шторкой внизу '
           '(последние 200 записей, текст копируется). Шторки - лог, роли и панель обновления - '
           'выезжают плавно; галка Launcher animation возвращает мгновенное появление.')
    p(doc, 'Дашборд открывается на мониторе, где был закрыт в прошлый раз (запоминается в '
           'настройках), и перетаскивается за шапку между мониторами — под каждый монитор '
           'подстраиваются размеры. Если поверх окон не нужно — снимите галку Dashboard on top. '
           'Галка Start with dashboard включает запуск лаунчера сразу с дашборда.')
    p(doc, 'Формы ⇱/⇩ (кнопки в правом верхнем углу): ⇱ разворачивает компакт-полосу в дашборд, '
           '⇩ сжимает обратно — кнопка всегда в одной точке, её можно тыкать вслепую. Переход — '
           'плавное раскрытие: окно «прорезается» от компакт-полосы к рабочей области, содержимое '
           'проявляется по ходу движения и остаётся живым и чётким; сворачивание — обратное сжатие. '
           'В компакт-режиме у окна скруглённые углы (Windows 11). Галка Launcher animation '
           'выключает анимацию (мгновенное переключение). Окно можно тянуть за край и угол мышью: '
           'во время тяги интерфейс прячется, после отпускания раскладка обновляется, размер '
           'запоминается.')
    p(doc, 'Колонки широкого дашборда можно подогнать под себя: потяните мышью за разделитель '
           'между колонками — ширину меняют только две соседние колонки, третья остаётся на месте. '
           'Двойной клик по разделителю сбрасывает раскладку к значениям по умолчанию. Ширины '
           'запоминаются в настройках и восстанавливаются при следующем запуске.')

    h1(doc, '8. Файлы проектов')
    p(doc, 'Перетащите файл проекта на окно лаунчера — файл откроется в правильном приложении с '
           'применённым OCIO-конфигом: .spp — в Substance Painter, .blend — в Blender, .hip — в '
           'Houdini (приложение подбирается по расширению, даже если в списке выбрано другое). '
           'Поддерживаются: .blend, .spp, .ma, .mb, .hip, .hipl, .hipnc, .nk. Последние открытые '
           'файлы доступны в списке Recent — клик переоткрывает их в своих приложениях.')
    p(doc, 'Env-контекст проекта (shot-контекст): ПКМ по чипу корня → Env… — переменные '
           'окружения применяются ко всем запускам файлов внутри корня (поверх системных, '
           'OCIO-конфиг главнее). В значениях и аргументах раскрываются токены: %PROJECT_ROOT% — '
           'корень проекта, %FILE% — открываемый файл, %FILE_DIR% — его папка. Статус-бар '
           'подтверждает запуск пометкой «project env: имя_корня».')
    p(doc, 'Перед файловым запуском лаунчер делает Preflight-проверку: доступность корня '
           'проекта, свободное место на диске (меньше 500 МБ) и наличие файла OCIO-конфига. '
           'Проблемы выводятся предупреждением «⚠ …» в статусе и не блокируют запуск; '
           'галка Preflight checks before opening a file — в Settings.')
    p(doc, 'Открыть файл можно прямо из проводника: пункт «Открыть в FLOMASTER» в контекстном '
           'меню запускает файл с полным контекстом — OCIO и env корня, токены, папка файла '
           'как рабочий каталог. То же из консоли: FLOMASTER.exe --open "путь\\к\\файлу".')

    h1(doc, '9. Роли OCIO')
    p(doc, 'Панель Roles показывает, во что превращаются ключевые цветовые роли выбранного '
           'конфига (scene_linear, data, default_byte и другие) — и позволяет переопределить их '
           'на уровень пресета.')
    for b in (
        'клик по строке роли выдвигает справа шторку: colorspaces деревом по family, как меню Color Space в Blender, есть поиск; поиск переключает список в плоский режим совпадений;',
        'переопределения хранятся в конфиге лаунчера, а при запуске собирается вариант конфига — оригинальный .ocio не изменяется никогда;',
        'Reset возвращает все роли пресета к значениям конфига;',
        'под селектором конфига — строка валидации: отсутствующие критичные роли и битые ссылки подсвечиваются заранее.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '10. Как устроен OCIO')
    p(doc, 'Большинство приложений читают путь к конфигу из переменной окружения OCIO - лаунчер '
           'проставляет её при запуске. Unreal Engine переменную не читает: ему путь передаётся '
           'аргументом -ocio="путь" - лаунчер делает это сам.')
    add_table(doc, [
        ('Приложение', 'Способ'),
        ('Blender, Maya, Houdini, DaVinci Resolve, Substance Painter', 'переменная окружения OCIO'),
        ('Nuke', 'внедрение в колор-менеджмент (по умолчанию); опционально переменная OCIO'),
        ('Unreal Engine', 'аргумент -ocio='),
    ], [9.6, 7.4])
    p(doc, 'Nuke: по умолчанию конфиг внедряется в собственный колор-менеджмент Nuke - '
           'плагин-скрипт (через NUKE_PATH) переводит Project Settings в режим OCIO и '
           'указывает конфиг лаунчера автоматически. Переменная окружения не задаётся: '
           'конфиг можно переключать изнутри сессии, собственные NUKE_PATH сохраняются. '
           'Поле пути в Project Settings показывает имя конфига: копия лежит в '
           '%APPDATA%\\FLOMASTER\\nuke\\<ключ>\\configs\\<имя>.ocio (например ACES 1.2.ocio). '
           'Галка Inject OCIO into Nuke color management (instead of env lock) выключает '
           'внедрение - вернётся прежний режим с переменной OCIO: Nuke сообщит «OCIO '
           'environment variable is set», залочит смену конфига, и режим колор-менеджмента '
           'придётся включить вручную в Project Settings → Color. Начиная с Nuke 16 редакции '
           'Nuke, NukeX и Studio собраны в одном бинарнике - лаунчер показывает обе плитки, '
           'NukeX запускается флагом --nukex и несёт родную иконку.')
    p(doc, 'В комплекте - ACES 1.2 конфиг (папка ocio/ рядом с exe). В нём заведены строчные '
           'алиасы acescg и raw: это interchange-имена ACES, одинаковые во всех приложениях и '
           'конфигах. Скрипты и пресеты, прописывающие colorspace строкой acescg или raw, '
           'переживают смену конфига - длинные имена вида «ACES - ACEScg» уникальны для '
           'конкретного конфига. Трансформы у алиаса и длинного имени идентичны.')
    p(doc, 'Роли по умолчанию в комплектном конфиге настроены под типовой цикл текстур: '
           '8-битные изображения открываются как raw, float-изображения (EXR) - как acescg. '
           'Для пресетов Blender лаунчер переопределяет роли default_byte/texture_paint/'
           'matte_paint на acescg (текстуры в ACEScg приходят в acescg любым способом); '
           'переопределения видны в панели Roles и сбрасываются кнопкой Reset.')

    p(doc, 'Совместимость конфига с приложением. Перед запуском лаунчер сверяет версию формата выбранного конфига с библиотекой OpenColorIO самого приложения (Maya и Nuke — по библиотеке рядом с exe, Houdini 21.0.792 — до OCIO 2.4). Конфиг новее библиотеки даёт предупреждение до старта: по умолчанию запуск отменяется, ответ «Да» запускает один раз с комплектным ACES 1.2 — сохранённые настройки не меняются. Неизвестные сочетания не блокируются. Отключается галкой Check OCIO compatibility before launch.')
    p(doc, 'Blender хранит рабочее пространство внутри .blend. Если сцена сохранена с другим Working Space, новые float-изображения наследуют его, а не конфиг лаунчера — лаунчер предупреждает об этом в статусе и файл не изменяет.')
    p(doc, 'Substance 3D Painter: проект в режиме Legacy не переключается на OCIO переменной окружения. При открытии такого .spp с выбранным конфигом Painter спросит, переключить ли проект в OpenColorIO; переключение — только по согласию, каналы пересчитываются, проект не сохраняется автоматически. Галка Offer switching Legacy Painter projects to OCIO отключает предложение.')
    h1(doc, '11. Темы и шапка окна')
    p(doc, 'Семь цветовых схем - по одной на приложение из пайплайна. Тема меняется в Settings '
           'и красит весь интерфейс: кнопки, галочки, скроллбар, выпадающие меню, полосу '
           'заголовка окна и состояние кнопки Launch при наведении.')
    add_table(doc, [
        ('Тема', 'Акцент', 'База'),
        ('Blender', 'оранжевый', 'тёмный графит'),
        ('Maya', 'циан', 'сине-серый'),
        ('Houdini', 'красно-оранжевый', 'тёмный (снят с реального UI)'),
        ('Nuke', 'светло-серый', 'графит, монохром'),
        ('DaVinci', 'розово-красный', 'фиолетово-синий'),
        ('Unreal', 'синий', 'холодный графит'),
        ('Substance', 'зелёный', 'чёрный'),
    ], [4.6, 5.6, 6.8])
    p(doc, 'Полоса заголовка окна — собственная, в цвете темы: слева имя приложения, справа '
           'кнопки свернуть и закрыть. Перетаскивание окна — за полосу заголовка.')
    p(doc, 'Восьмой слот — своя тема: Settings → Profiles & color → Edit custom theme… открывает '
           'редактор с палитрой Windows, hex-полями и живым превью. Fill from theme берёт за '
           'основу любую курируемую тему, Save & apply пишет custom_theme.json и сразу применяет '
           'результат; незаданные цвета наследуются от базовой темы (basedOn).')

    h1(doc, '12. Настройки')
    p(doc, 'Настройки собраны в диалог Settings (Ctrl+,): секции BEHAVIOUR, LAUNCH, POWER, '
           'THEME, PROFILES & COLOR и MAINTENANCE. В маленьком окне — панель Settings, в '
           'дашборде — футер из групп THEME (тема и конфиг по умолчанию), BEHAVIOUR (хоткей, '
           'режимы старта и «поверх окон»), MAINTENANCE (рескан, пути сканирования, SYNC, '
           'ярлыки, лог).')
    add_table(doc, [
        ('Параметр', 'Что делает'),
        ('Check for updates on start', 'проверка автообновления при старте'),
        ('Theme', 'цветовая тема интерфейса'),
        ('Start with Windows', 'автозапуск вместе с Windows'),
        ('Start with dashboard', 'запускаться сразу с полноэкранного дашборда'),
        ('Always on top', 'маленькое окно поверх всех'),
        ('Dashboard on top', 'полноэкранный дашборд поверх всех окон'),
        ('Global hotkey + кнопка сочетания', 'глобальный хоткей: показать/спрятать дашборд; кнопка рядом (Ctrl+Alt+F по умолчанию) записывает новое сочетание — клик, нажать клавиши, Esc — отмена'),
        ('Auto EN layout (DCC)', 'автопереключение на английскую раскладку при входе в приложение (русская ломает хоткеи); Alt+Shift внутри приложения всё ещё работает'),
        ('Hotkey opens dashboard', 'что открывает хоткей: дашборд или маленькое окно'),
        ('Launcher animation', 'включить/выключить анимацию панелей'),
        ('Default OCIO', 'конфиг по умолчанию для запусков из трея; дефолтным может стать и встроенный конфиг (ACES 1.3 / 2.0 Studio)'),
        ('Edit custom theme…', 'визуальный редактор своей темы: палитра, hex, превью, сохранение и применение'),
        ('Inject OCIO into Nuke color management (instead of env lock)', 'конфиг лаунчера внедряется в колор-менеджмент Nuke без переменной окружения — конфиг можно менять изнутри сессии'),
        ('NumLock on focus (DCC)', 'NumLock включается при входе в приложение — цифровая навигация работает независимо от состояния клавиатуры'),
        ('All launcher apps (not only Houdini/Maya)', 'сторож раскладки и NumLock действует во всех приложениях лаунчера (Blender, Nuke, Substance Painter и остальные пресеты), а не только в списке Houdini/Maya — хоткеи везде остаются на тех же физических клавишах; выключите, чтобы оставить только Houdini/Maya'),
        ('Preflight checks before opening a file', 'проверка корня проекта, места на диске и файла OCIO перед файловым запуском (⚠ в статусе, не блокирует)'),
        ('Check OCIO compatibility before launch', 'формат выбранного конфига сверяется с библиотекой OCIO приложения до запуска: несовместимый конфиг → предупреждение, запуск отменяется, разово можно согласиться на комплектный ACES 1.2'),
        ('Offer switching Legacy Painter projects to OCIO', 'при открытии Legacy-проекта Substance 3D Painter с выбранным конфигом — предложение переключить проект в OpenColorIO (только по согласию, без автосохранения)'),
        ('High performance power plan while DCC runs', 'схема питания High Performance, пока открыто приложение; прежняя схема восстанавливается после'),
        ('Explorer context menu: Open in FLOMASTER', 'пункт «Открыть в FLOMASTER» в контекстном меню проводника для файлов проектов'),
        ('Scan paths', 'дополнительные папки для автоскана'),
        ('SYNC', 'экспорт/импорт настроек для переноса на другую машину'),
        ('Shortcuts', 'ярлыки в меню Пуск и на рабочем столе'),
    ], [6.0, 11.0])

    h1(doc, '13. Трей и журнал')
    p(doc, 'Закрытие окна сворачивает лаунчер в системный трей - он продолжает работать. Меню '
           'трея: быстрый запуск пресетов, секция PROFILES (запуск профилей одной кнопкой) и '
           'показ окна. Выход - Quit в меню трея.')
    p(doc, 'ПКМ по иконке в таскбаре - jumplist с категориями Projects (закреплённые и '
           'недавние файлы; записи недоступных файлов скрываются, история сохраняется) и Profiles (запуск профилей). Пункт «Открыть в FLOMASTER», '
           'jumplist и плагин Nuke восстанавливаются сами при каждом старте лаунчера.')
    p(doc, 'В дашборде чип Log выдвигает шторку журнала (последние 200 записей, текст копируется). '
           'В маленьком окне кнопка Log открывает окно журнала сбоку от лаунчера. В журнале каждый '
           'запуск: время, пользователь, приложение, конфиг OCIO, код возврата. Строка '
           '«Set OCIO=...» - маркер того, что конфиг реально передан. Файл журнала - '
           '%APPDATA%\\FLOMASTER\\flomaster.log.')

    h1(doc, '14. Командная строка')
    p(doc, 'Лаунчер работает без окна - для батников, ферм и скриптов:')
    p(doc, 'FLOMASTER.exe --list-profiles', bullet=False, italic=True)
    p(doc, 'FLOMASTER.exe --launch "Профиль"', bullet=False, italic=True)
    p(doc, 'FLOMASTER.exe --launch "Профиль" --project "D:\\проекты\\А\\shot_042.blend"', bullet=False, italic=True)
    p(doc, 'FLOMASTER.exe --open "D:\\проекты\\А\\shot_042.blend"', bullet=False, italic=True)
    p(doc, 'Профиль разворачивается в приложение + OCIO-конфиг + аргументы - та же среда, что и '
           'ручной запуск. --project добавляет файл к аргументам профиля (или подставляется '
           'вместо плейсхолдера {file}, если он есть в аргументах профиля). --open открывает '
           'файл проекта тем же пайплайном, что клик в Projects: приложение по расширению, '
           'OCIO и env корня, токены.')
    add_table(doc, [
        ('Код возврата', 'Значение'),
        ('0', 'запущено успешно'),
        ('1', 'ошибка запуска или использования; в том числе запуск отменён из-за несовместимого OCIO-конфига'),
        ('2', 'не найден профиль, пресет или файл проекта'),
    ], [4.6, 12.4])
    p(doc, 'Несовместимый OCIO-конфиг отменяет запуск с кодом 1 и сообщением в stderr. Флаги ставятся первыми: --use-aces12 — разовое согласие на комплектный ACES 1.2, --allow-incompatible-ocio — диагностический запуск с исходным конфигом. Галки Check OCIO compatibility before launch и Offer switching Legacy Painter projects to OCIO из настроек действуют и в CLI.')
    p(doc, 'Вывод идёт в консоль, из которой запущен exe. Переменные окружения и OCIO передаются '
           'точно так же, как при запуске из окна.')

    h1(doc, '15. Перенос на другую машину')
    p(doc, 'Ручной перенос: Settings → SYNC → Export settings сохраняет профили, '
           'корни проектов, тему и опции в файл flomaster_setup_дата.flomaster. На другой машине: '
           'установите лаунчер, нажмите Import settings и выберите этот файл.')
    p(doc, 'Папка-синк - перенос без рук. В MAINTENANCE нажмите Sync folder и укажите любую папку, '
           'которую синхронизирует между машинами Dropbox/OneDrive/NAS. Свой файл '
           'FLOMASTER_<имя-ПК>.flomaster пишется туда сам при изменении настроек; чужие файлы '
           'предлагаются чипом Import и применяются только по клику. Едут профили, корни проектов, '
           'тема и флаги поведения; пути к exe и OCIO остаются машинными.')
    for b in (
        'профили импортируются по имени: новые добавляются, существующие обновляются;',
        'корни проектов сливаются без дублей;',
        'пути к exe остаются машинными: пресеты матчатся по имени, поэтому после импорта проверьте, что приложения найдены (Rescan);',
    ):
        p(doc, b, bullet=True)
    p(doc, 'Автоскан на новой машине подхватит установленные приложения из реестра и манифестов '
           'Epic — как правило, пресеты собираются сами.')

    h1(doc, '16. Файлы и папки')
    add_table(doc, [
        ('Путь', 'Содержимое'),
        ('папка установки', 'FLOMASTER.exe, flomaster.ico, ocio/ (конфиг ACES 1.2 + luts/), LICENSE.txt'),
        ('%APPDATA%\\FLOMASTER\\', 'launcher_config.json (настройки), flomaster.log (журнал), variants/ (варианты конфига под роли)'),
    ], [5.6, 11.4])
    p(doc, 'Программа и пользовательские данные разделены намеренно: переустановка и обновление '
           'не трогают настройки, пресеты и журнал.')

    h1(doc, '17. Сценарии')
    for t in (
        ('Единый цвет на старте дня',
         'Окно лаунчера → Launch у нужного приложения. Все приложения дня стартуют с одним и тем же '
         'конфигом - передавать файлы между ними можно без цветовых сюрпризов.'),
        ('Переключение между проектами',
         'Настройте профили по одному на проект и переключайте их в панели Profiles одним нажатием. '
         'Из трея профиль запускается сразу, без окна лаунчера. Полноэкранный дашборд (глобальный хоткей) '
         'показывает конфиг, приложения и файлы проектов на одном экране.'),
        ('Открыть файл проекта не выходя из задачи',
         'Панель Projects → корень → клик по файлу. Поиск по имени находит файл в глубине папок. '
         'Файл откроется в правильном приложении — маршрутизация по расширению работает и в дашборде.'),
        ('Текстуры: что откроется и в чём',
         'Float-картинки (EXR) открываются как acescg - цветовой цикл корректен сразу. 8-битные - как '
         'raw: для служебных карт (нормали, маски, roughness) это нужный дефолт без ручных кликов. '
         'Цветовой 8-битной карте назначьте colorspace вручную, если она открылась как raw.'),
        ('Фоновый рендер из батника',
         'Сохраните профиль с аргументами запекания и запускайте: FLOMASTER.exe --launch "Рендер" '
         '--project "сцена.blend". Код возврата 0 — процесс ушёл.'),
        ('Несколько версий одного приложения',
         'Создайте по пресету на версию (перетаскивание exe + имя) - и запускайте нужную одним '
         'нажатием; аргументы версии живут в Quick commands пресета.'),
    ):
        h2(doc, t[0])
        p(doc, t[1])

    h1(doc, '18. Решение проблем')
    add_table(doc, [
        ('Симптом', 'Причина', 'Что делать'),
        ('Приложение не появилось после установки', 'нестандартная папка установки', 'добавьте папку в Settings → Scan paths или создайте пресет перетаскиванием exe'),
        ('Хоткей ничего не делает', 'комбинация занята другим приложением', 'смотрите warn в журнале; освободите комбинацию, запишите другое сочетание кнопкой рядом с галкой Global hotkey или переключите галку заново'),
        ('Оверлей открылся не на том мониторе', 'память монитора обновляется при закрытии оверлея', 'перетащите оверлей за шапку на нужный монитор — он запомнится'),
        ('Профиль не запускается из командной строки, код 2', 'профиль/пресет/файл не найдены', 'проверьте имя профиля через --list-profiles; пресеты матчатся по имени'),
        ('Запуск отменён: OCIO-конфиг несовместим с приложением', 'формат выбранного конфига новее библиотеки OpenColorIO, с которой поставлено приложение (например, Maya 2025 читает OCIO не выше 2.3)', 'выберите совместимый конфиг, на один запуск согласитесь на комплектный ACES 1.2 или отключите проверку галкой Check OCIO compatibility before launch'),
        ('Файл проекта не виден в панели Projects', 'показываются только родные форматы DCC (.blend, .spp, .ma, .mb, .hip, .hipl, .hipnc, .nk)', 'используйте поиск по имени или перетащите файл в окно напрямую'),
        ('Unreal запустился не с тем цветом', 'Unreal не читает переменную OCIO', 'не убирайте аргумент -ocio= в аргументах пресета - лаунчер передаёт конфиг именно им'),
        ('Ошибка «enum "Non-Color" not found» при импорте', 'комплектный конфиг не содержит colorspace с именем Non-Color (есть алиас raw)', 'импортируйте вне этого OCIO-конфига либо добавьте в конфиг colorspace/алиас с таким именем'),
        ('Цветовая 8-битная карта открылась как raw', 'роль default_byte в конфиге = raw (дефолт под служебные карты)', 'назначьте этой карте colorspace вручную: 8-битному цвету - sRGB-пространство, float - acescg'),
        ('Окно журнала не видно', 'открывается сбоку от лаунчера, той же высоты', 'посмотрите левее/правее окна лаунчера'),
        ('Настройки и журнал «пропали» после переустановки', 'они живут не в папке программы', 'ищите в %APPDATA%\\FLOMASTER\\ - обновления их не трогают'),
    ], [4.6, 5.4, 7.0])

    _save(doc, OUT_RU)


# ════════════════════════════════════════════════════════════════════════════
# EN
# ════════════════════════════════════════════════════════════════════════════

def build_en():
    ds.H1_REGISTRY.clear()
    doc = ds.new_doc('FLOMASTER', 'User Guide', 'V2.9.8  -  WINDOWS 10/11')

    p(doc, 'FLOMASTER is a launcher for 3D graphics applications: one button starts Blender, '
           'Maya, Houdini, Nuke, DaVinci Resolve, Unreal Engine or Substance Painter with a '
           'predefined OCIO color config. The launcher finds installed applications '
           'automatically, keeps launch presets and profiles, opens project files, runs from '
           'the command line and logs every launch. One color config - across all applications, '
           'with no manual environment setup.')

    kv_note(doc, 'github.com/abyrvalg379/FLOMASTER')

    h1(doc, 'Contents')
    ds.toc_field(doc, 'Table of contents: open the document in Word/LibreOffice and refresh '
                       'the field (F9) to fill in page numbers.')

    h1(doc, '1. About FLOMASTER')
    p(doc, 'Key features:', bullet=False)
    for b in (
        'auto-scan of installed applications from the Windows registry, Epic Games manifests and file search — Blender, K-Cycles, Maya, Houdini, Nuke and NukeX, DaVinci Resolve, Unreal Engine, Substance Painter;',
        'launch presets: your own name, exe and launch arguments;',
        'launch profiles: named app + OCIO config + arguments bundles, one-click project switching;',
        'fullscreen overlay dashboard on a global hotkey (Ctrl+Alt+F by default, customizable): color config, applications, projects, profiles, roles and recent files — over everything;',
        'project routing: .spp opens in Substance Painter, .blend in Blender, .hip in Houdini;',
        'OCIO roles: per-preset role overrides without touching the config;',
        'a command line for batch files and farms;',
        'settings transfer between machines via a file;',
        '7 color themes including the window title bar, and a customizable global hotkey;',
        'system tray with quick launch of presets and profiles;',
        'launch log and auto-update from GitHub.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '2. Installation and updates')
    for b in (
        'Download the latest release: github.com/abyrvalg379/FLOMASTER → Releases → Latest.',
        'Extract the archive to a folder of your choice (e.g. C:\\Program Files\\FLOMASTER).',
        'Run FLOMASTER.exe. The build is self-contained: .NET 8 is bundled, nothing else to install.',
        'The window opens in the top-right corner of the screen. User data (settings and the log) is created in %APPDATA%\\FLOMASTER\\.',
        'Auto-update: on start the launcher compares its version against the latest release on GitHub. If a new one is out, it is downloaded in the background with no action on your side; a Restart and install button appears in Settings.',
    ):
        p(doc, b, bullet=True)

    h2(doc, '2.1 Auto-update')
    add_table(doc, [
        ('Stage', 'What happens'),
        ('Check at startup', '~3 seconds after launch the version is compared against the latest GitHub release'),
        ('Update banner', 'an accent banner in the header of both windows appears as soon as an update is found: live progress with percent and a What\'s new button'),
        ('Release notes', 'What\'s new reveals the update description: on wide screens a dedicated panel in the free space on the left (full-height text, progress inside), on narrow ones an in-banner expansion; Full notes on GitHub opens the release page'),
        ('Background download', 'the update downloads in full (exe + the ocio folder) into a temp folder'),
        ('Restart and install', 'button in Settings: one UAC prompt — the launcher closes, replaces its exe and the ocio folder with file verification and restarts on the new version'),
        ('Disable', 'the Check for updates on start checkbox in Settings'),
    ], [5.0, 12.0])
    p(doc, 'The whole package is updated: the exe and the ocio folder. Settings, profiles and '
           'the log in %APPDATA% stay exactly as they were. Nothing is installed until you press '
           'the button — the download is a background operation with no side effects.')

    h2(doc, '2.2 Manual update')
    p(doc, 'Close the launcher (including the tray), replace the files, start it again. Settings '
           'and the log live apart from the program and survive updates.')
    p(doc, "Installing into Program Files: run install_flomaster.ps1 from the release folder (64-bit PowerShell as administrator). The script copies the package into a staging folder, verifies the hashes and only then swaps the installed version; the previous folder is kept next to it as FLOMASTER.backup-<id> — safe to delete by hand.")

    h1(doc, '3. Quick start')
    for b in (
        'Start FLOMASTER — the auto-scan finds installed applications.',
        'Pick an application in the APPLICATION list and click Launch — it starts with the OCIO config.',
        'Check the color spaces in the application (in Blender — the Color Management tab in scene properties).',
        'Expand the Projects panel, add a project folder with the "+" button and open a file with a click — it starts in the matching application.',
        'Press Save current as profile in the Profiles panel — the current app + config + arguments bundle is saved under a name.',
        'The global hotkey (Ctrl+Alt+F by default) opens the fullscreen dashboard over everything: color config, applications, projects, profiles and roles on one screen.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '4. Presets and auto-scan')
    h2(doc, '4.1 Auto-scan')
    p(doc, 'On start the launcher looks for installed applications: first in the Windows registry '
           'and Epic Games Launcher manifests, then by file search in standard locations. '
           'Something installed in a non-standard folder (portable builds, custom versions)? '
           'Add the folder in Settings → Scan paths and the card appears on the next scan.')
    h2(doc, '4.2 Custom presets')
    p(doc, 'A preset is a pair of "name + path to exe". Two ways to create one:')
    for b in (
        'drag the application exe right into the launcher window - you will be asked for a name;',
        'create a preset manually and point it to the exe.',
    ):
        p(doc, b, bullet=True)
    p(doc, 'Each preset carries its own launch arguments (the Quick commands panel) - '
           'that is how you keep several versions of one application or special launch keys.')

    h1(doc, '5. Launch profiles')
    p(doc, 'A profile is a named snapshot of a launch state: application + OCIO config + '
           'arguments. It is the unit of task switching: "project A" and "project B" differ by one '
           'click instead of re-tuning three fields.')
    for b in (
        'set the application, OCIO config and arguments, expand the Profiles panel and press Save current as profile;',
        'clicking a profile restores the whole bundle (profiles reference the preset and config by name — edits are picked up);',
        'the cross deletes a profile (with confirmation);',
        'the tray menu has a PROFILES section — launch a profile straight from the tray, no window needed.',
        'profile environment variables — a KEY=VALUE table (the + Add button or .env import); '
        '"&" in a value appends the current variable value (Houdini convention: '
        'HOUDINI_PATH=D:\\pipe\\houdini;&);',
    ):
        p(doc, b, bullet=True)
    p(doc, 'A typical set: one profile per project (different OCIO configs), one per application '
           'version, one for background rendering (bake arguments). Profiles travel between '
           'machines with your settings — see "Moving to another machine".')

    h1(doc, '6. Projects panel')
    p(doc, 'The Projects panel is a project file browser inside the launcher: instead of digging '
           'through the file manager you open the needed file with one click.')
    for b in (
        'add the folder where your projects live with the "+" button (a root); "−" removes the selected root;',
        'in the dashboard, "+" in PROJECTS opens the built-in folder browser: drives and folders, project folders carry an extension badge (blend, hip, ma, nk); name filter and a "project folders only" mode, clicking a file opens it in the right DCC, "+" on a row adds that folder to the roots without entering it;',
        'root chips in the dashboard are draggable: arrange them to match your workflow, the order persists;',
        'right-clicking a root chip opens the project menu: a color config for the whole project '
        '(applies to any file opened from the root), Env… — the project environment (see section 8), '
        'reveal the root in Explorer, remove the root;',
        'right-clicking a file row — Open (same as a click) and Reveal in Explorer;',
        'the list shows every project file under the root recursively, with relative paths;',
        'a click opens the file in the matching application: .spp — in Substance Painter, .blend — in Blender, .hip — in Houdini (the application is picked by extension, even if another one is selected in the list);',
        'the A-Z / Date / Apps chips in the section header sort the list; clicking the active Apps chip again rotates the app groups — all .spp files (or any other family) jump to the top in one click, groups with no files do not waste clicks;',
        'Recent — the same rule: recent files reopen in their applications.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '7. The fullscreen dashboard')
    p(doc, 'The global hotkey (Ctrl+Alt+F by default) opens the launcher over every window: color config, applications, projects, '
           'profiles, roles, recent files and settings — on one screen. The hotkey again or Esc '
           'closes the dashboard. The dashboard carries the full launcher functionality: configs, '
           'applications, profiles, project folders and settings are managed right here.')
    for b in (
        'COLOR CONFIG: click a chip to switch the config; + and − in the section header add and remove configs;',
        'the NO OCIO chip (first in the list) launches applications in their default color management, without OCIO; pin it in a profile or make it the default config;',
        'APPLICATIONS: tiles with real exe icons, click = launch; right-click a tile to launch with a command preset (clean start, background render, etc.) or to save a profile; + and rescan in the section header;',
        'PROJECTS: root chips and project files, a click opens the file in the matching application; root chips are draggable and the order persists; + opens the built-in folder browser to find new projects, right-click a root chip removes it;',
        'RUNNING: chips of live DCC instances next to the search (one per working window — background processes are not counted); click brings the app forward, right-click offers focus and restart;',
        'PROFILES: a click applies the profile and launches the application; "Save current as profile" in the section header;',
        'OCIO ROLES: clicking a role slides in a right-hand drawer with a family-grouped colorspace tree and search, Reset returns the config values;',
        'RECENT FILES: recent files with an availability mark (✓ and time — the file is there, Offline — missing); a click reopens them; Clear empties the list, the button next to it checks availability and removes Offline entries after a confirmation;',
        'SETTINGS (footer): THEME (theme, default config), BEHAVIOUR (the global hotkey and its combination — a recorder button, startup and always-on-top modes), MAINTENANCE (rescan, scan paths, SYNC, sync folder, shortcuts, log);',
        'the header switcher (the icon left of "minimize") swaps the fullscreen dashboard and the small window — the same item lives in the tray; the global hotkey always toggles what you see;',
    ):
        p(doc, b, bullet=True)
    p(doc, 'The search box filters everything on the fly (a quarter-second debounce per keystroke): Enter launches the first match, the '
           'Up/Down arrows walk the visible tiles. The Log chip pulls up a log drawer at the '
           'bottom (last 200 entries, text is copyable). The drawers - log, roles and the update '
           'panel - slide in smoothly; the Launcher animation toggle restores instant appearance.')
    p(doc, 'The dashboard opens on the monitor where it was last closed (remembered in the '
           'settings) and can be dragged between monitors by its header — sizes adapt to each '
           'monitor. If you do not need it above other windows — untick Dashboard on top. The '
           'Start with dashboard toggle makes the launcher open with the fullscreen dashboard.')
    p(doc, 'The forms (the buttons at the top right): expand unfolds the compact strip into '
           'the dashboard, collapse folds it back — the button stays in one spot so you can '
           'click it blindly. The transition is a smooth reveal: the window opens from the '
           'compact strip to the work area, the live, crisp content fades in along the way; '
           'collapse folds it back. In compact mode the window gets rounded corners on '
           'Windows 11. The Launcher animation toggle turns the animation off (instant switch). '
           'The window can also be dragged by its edges and corners: the UI hides during the '
           'drag, the layout refreshes at release and the size is remembered.')
    p(doc, 'Resize the wide dashboard columns to taste: drag the divider between columns — '
           'only the two adjacent columns change width, the third stays put. Double-click a '
           'divider to reset the layout to defaults. Column widths are remembered in settings '
           'and restored on the next launch.')

    h1(doc, '8. Project files')
    p(doc, 'Drag a project file onto the launcher window — the file opens in the matching '
           'application with the OCIO config applied: .spp — in Substance Painter, .blend — in '
           'Blender, .hip — in Houdini (the application is picked by extension, even if another '
           'one is selected in the list). Supported: .blend, .spp, .ma, .mb, .hip, .hipl, .hipnc, '
           '.nk. Recently opened files are available in the Recent list — a click reopens them in '
           'their applications.')
    p(doc, 'Project environment (shot context): right-click a root chip → Env… — environment '
           'variables apply to all file launches inside the root (over the system environment; '
           'the OCIO config still wins). Tokens expand in values and arguments: %PROJECT_ROOT% — '
           'the project root, %FILE% — the opened file, %FILE_DIR% — its folder. The status bar '
           'confirms such launches with "project env: root_name".')
    p(doc, 'Before opening a file the launcher runs a preflight check: the project root is '
           'reachable, the disk has free space (above 500 MB) and the OCIO config file exists. '
           'Problems appear as a "⚠ …" warning in the status bar and never block the launch; '
           'the Preflight checks before opening a file toggle is in Settings.')
    p(doc, 'You can open a file right from Explorer: the "Open in FLOMASTER" context menu item '
           'launches the file with the full context — the root OCIO and env, tokens, the file '
           'folder as the working directory. The same from the console: FLOMASTER.exe --open '
           '"path\\to\\file".')

    h1(doc, '9. OCIO roles')
    p(doc, 'The Roles panel shows what the key color roles of the selected config resolve to '
           '(scene_linear, data, default_byte and others) — and lets you override them per preset.')
    for b in (
        'clicking a role row slides in a right-hand drawer: colorspaces as a family-grouped tree, like the Color Space menu in Blender, with search; a query switches the list to flat matches;',
        'overrides are stored in the launcher config, and a derived config is built at launch — the original .ocio file is never modified;',
        'Reset returns all roles of the preset to the config values;',
        'under the config selector — a validation line: missing critical roles and broken references are highlighted in advance.',
    ):
        p(doc, b, bullet=True)

    h1(doc, '10. How OCIO support works')
    p(doc, 'Most applications read the config path from the OCIO environment variable - the '
           'launcher sets it on launch. Unreal Engine ignores the variable: it receives the path '
           'as a -ocio="path" argument - the launcher does that for you.')
    add_table(doc, [
        ('Application', 'Method'),
        ('Blender, Maya, Houdini, DaVinci Resolve, Substance Painter', 'OCIO environment variable'),
        ('Nuke', 'color-management injection (default); the OCIO variable is optional'),
        ('Unreal Engine', '-ocio= argument'),
    ], [9.6, 7.4])
    p(doc, 'Nuke: by default the config is injected into Nuke\'s own color management - a '
           'plugin script (via NUKE_PATH) switches Project Settings to the OCIO mode and '
           'points Nuke at the launcher config automatically. The environment variable is not '
           'set: the config can be switched from inside the session and your own NUKE_PATH is '
           'preserved. The path field in Project Settings shows the config name: the copy lives '
           'at %APPDATA%\\FLOMASTER\\nuke\\<key>\\configs\\<name>.ocio (e.g. ACES 1.2.ocio). '
           'The Inject OCIO into Nuke color management (instead of env lock) toggle '
           'turns the injection off - the old variable-based mode returns: Nuke shows "OCIO '
           'environment variable is set", locks config switching, and the color-management '
           'mode has to be enabled manually in Project Settings → Color. Since Nuke 16, Nuke, '
           'NukeX and Studio ship as one binary - the launcher shows both tiles; NukeX runs '
           'via the --nukex flag and carries its native icon.')
    p(doc, 'The bundled ACES 1.2 config (the ocio/ folder next to the exe) defines lowercase '
           'aliases acescg and raw: interchange ACES names identical across applications and '
           'configs. Scripts and presets that set a colorspace by the acescg or raw string '
           'survive config changes - long names like "ACES - ACEScg" are unique to one config. '
           'The transforms behind an alias and its long name are identical.')
    p(doc, 'Default roles in the bundled config are tuned for a typical texture cycle: 8-bit '
           'images open as raw, float images (EXR) - as acescg. For Blender presets the '
           'launcher overrides the default_byte/texture_paint/matte_paint roles to acescg '
           '(ACEScg textures arrive as acescg either way); overrides are visible in the Roles '
           'panel and reset with the Reset button.')

    p(doc, "Config compatibility with the application. Before a launch the selected config format is compared with the OpenColorIO library the application itself ships with (Maya and Nuke — by the library next to the exe, Houdini 21.0.792 — up to OCIO 2.4). A config newer than the library gives a warning before the start: by default the launch is cancelled, and \"Yes\" runs once with the bundled ACES 1.2 — saved settings stay untouched. Unknown combinations are not blocked. Turned off by the Check OCIO compatibility before launch toggle.")
    p(doc, "Blender keeps its working space inside the .blend. When a scene was saved with a different Working Space, new float images inherit it rather than the launcher config — the launcher warns in the status bar and does not change the file.")
    p(doc, "Substance 3D Painter: a Legacy project does not switch to OCIO through the environment variable. When such an .spp opens with a config selected, Painter asks whether to switch the project to OpenColorIO; the switch happens by consent only, channels are recomputed, the project is never saved automatically. The Offer switching Legacy Painter projects to OCIO toggle turns the offer off.")
    h1(doc, '11. Themes and the window chrome')
    p(doc, 'Seven color schemes - one per application in the pipeline. Switch the theme in '
           'Settings; the entire interface follows: buttons, checkboxes, the scrollbar, dropdown '
           'menus, the window title strip and the Launch button hover state.')
    add_table(doc, [
        ('Theme', 'Accent', 'Base'),
        ('Blender', 'orange', 'dark graphite'),
        ('Maya', 'cyan', 'blue-gray'),
        ('Houdini', 'red-orange', 'dark (sampled from the real UI)'),
        ('Nuke', 'light gray', 'graphite, monochrome'),
        ('DaVinci', 'pink-red', 'purple-navy'),
        ('Unreal', 'blue', 'cool graphite'),
        ('Substance', 'green', 'black'),
    ], [4.6, 5.6, 6.8])
    p(doc, 'The title strip is drawn by the launcher itself, in the theme colors: the application '
           'name on the left, minimize and close buttons on the right. Drag the window by the strip.')
    p(doc, 'An eighth slot is your own theme: Settings → Profiles & color → Edit custom theme… '
           'opens an editor with the Windows color picker, hex fields and a live preview. '
           'Fill from theme starts from any curated theme, Save & apply writes custom_theme.json '
           'and applies the result immediately; untouched colors are inherited from the basedOn theme.')

    h1(doc, '12. Settings')
    p(doc, 'Settings live in the Settings dialog (Ctrl+,): sections BEHAVIOUR, LAUNCH, POWER, '
           'THEME, PROFILES & COLOR and MAINTENANCE. The small window collects them in the '
           'Settings panel; the dashboard footer groups them into THEME (theme and the default '
           'config), BEHAVIOUR (hotkey, startup and always-on-top modes), MAINTENANCE (rescan, '
           'scan paths, SYNC, shortcuts, log).')
    add_table(doc, [
        ('Setting', 'What it does'),
        ('Check for updates on start', 'auto-update check at launch'),
        ('Theme', 'interface color theme'),
        ('Start with Windows', 'auto-start with Windows'),
        ('Start with dashboard', 'open with the fullscreen dashboard at startup'),
        ('Always on top', 'the small launcher window above all others'),
        ('Dashboard on top', 'fullscreen dashboard above all windows'),
        ('Global hotkey + combination button', 'global hotkey: show/hide the dashboard; the button next to it (Ctrl+Alt+F by default) records a new combination — click, press keys, Esc cancels'),
        ('Auto EN layout (DCC)', 'switches the keyboard to English automatically when entering an app (a Russian layout breaks hotkeys); Alt+Shift inside the app still works'),
        ('Hotkey opens dashboard', 'what the hotkey opens: the dashboard or the small window'),
        ('Launcher animation', 'enable/disable panel animation'),
        ('Default OCIO', 'default config for tray launches; a built-in config (ACES 1.3 / 2.0 Studio) can be the default too'),
        ('Edit custom theme…', 'visual editor of your own theme: palette, hex, preview, save and apply'),
        ('Inject OCIO into Nuke color management (instead of env lock)', 'the launcher config is injected into Nuke color management without the environment variable — the config can be switched from inside the session'),
        ('NumLock on focus (DCC)', 'NumLock turns on when entering an app — numpad navigation works regardless of the keyboard state'),
        ('All launcher apps (not only Houdini/Maya)', 'the keyboard guard covers every application configured in the launcher (Blender, Nuke, Substance Painter and the rest of your presets), not only the Houdini/Maya list — hotkeys stay on the same physical keys in all of them; untick to keep only the Houdini/Maya list'),
        ('Preflight checks before opening a file', 'checks the project root, disk space and the OCIO file before a file launch (⚠ in the status, never blocks)'),
        ('Check OCIO compatibility before launch', 'the selected config format is compared with the OCIO library of the application before launch: an incompatible config gives a warning, the launch is cancelled, and the bundled ACES 1.2 can be accepted for one launch'),
        ('Offer switching Legacy Painter projects to OCIO', 'when a Legacy Substance 3D Painter project opens with a config selected — an offer to switch the project to OpenColorIO (by consent only, never saved automatically)'),
        ('High performance power plan while DCC runs', 'the High Performance power scheme while an application is open; the previous scheme is restored afterwards'),
        ('Explorer context menu: Open in FLOMASTER', 'the "Open in FLOMASTER" Explorer context menu item for project files'),
        ('Scan paths', 'extra folders for the auto-scan'),
        ('SYNC', 'export/import settings to move them to another machine'),
        ('Shortcuts', 'Start Menu and desktop shortcuts'),
    ], [6.0, 11.0])

    h1(doc, '13. Tray and log')
    p(doc, 'Closing the window minimizes the launcher to the system tray - it keeps running. The '
           'tray menu offers quick launch of presets, a PROFILES section (one-click profile '
           'launches) and the window itself. Quit — in the tray menu.')
    p(doc, 'Right-click the taskbar icon - a jump list with the Projects (pinned and recent '
           'files; entries of unavailable files are hidden while the history is kept) and Profiles (profile launches) categories. The "Open in FLOMASTER" menu '
           'item, the jump list and the Nuke plugin all self-recover on every launcher start.')
    p(doc, 'In the dashboard the Log chip pulls up a log drawer (last 200 entries, copyable text). '
           'In the small window the Log button opens the log window beside the launcher. Every '
           'launch is logged: timestamp, user, application, OCIO config, exit code. A "Set '
           'OCIO=..." line marks that the config was actually passed. The log file lives at '
           '%APPDATA%\\FLOMASTER\\flomaster.log.')

    h1(doc, '14. Command line')
    p(doc, 'The launcher runs without a window - for batch files, farms and scripts:')
    p(doc, 'FLOMASTER.exe --list-profiles', bullet=False, italic=True)
    p(doc, 'FLOMASTER.exe --launch "Profile"', bullet=False, italic=True)
    p(doc, 'FLOMASTER.exe --launch "Profile" --project "D:\\projects\\A\\shot_042.blend"', bullet=False, italic=True)
    p(doc, 'FLOMASTER.exe --open "D:\\projects\\A\\shot_042.blend"', bullet=False, italic=True)
    p(doc, 'A profile resolves to application + OCIO config + arguments - the same environment as '
           'a manual launch. --project appends the file to the profile arguments (or substitutes '
           'the {file} placeholder if the profile has one). --open opens a project file through '
           'the same pipeline as a click in Projects: the application by extension, the root '
           'OCIO and env, tokens.')
    add_table(doc, [
        ('Exit code', 'Meaning'),
        ('0', 'launched successfully'),
        ('1', 'launch or usage error; including a launch cancelled over an incompatible OCIO config'),
        ('2', 'profile, preset or project file not found'),
    ], [4.6, 12.4])
    p(doc, "An incompatible OCIO config cancels the launch with exit code 1 and a message on stderr. Flags come first: --use-aces12 accepts the bundled ACES 1.2 for this launch only, --allow-incompatible-ocio is a diagnostic launch with the original config. The Check OCIO compatibility before launch and Offer switching Legacy Painter projects to OCIO settings apply to the CLI as well.")
    p(doc, 'Output goes to the console the exe was started from. Environment variables and OCIO '
           'are passed exactly like a window launch.')

    h1(doc, '15. Moving to another machine')
    p(doc, 'Manual transfer: Settings → SYNC → Export settings saves profiles, project '
           'roots, theme and options into a flomaster_setup_date.flomaster file. On another '
           'machine: install the launcher, press Import settings and pick the file.')
    p(doc, 'The sync folder transfers settings hands-free. In MAINTENANCE press Sync folder and '
           'pick any folder your Dropbox/OneDrive/NAS keeps in sync across machines. Your own '
           'FLOMASTER_<pc-name>.flomaster file is written there automatically whenever settings '
           'change; other machines\' files are offered as an Import chip and apply only on your '
           'click. Profiles, project roots, theme and behaviour flags travel; exe and OCIO paths '
           'stay machine-local.')
    for b in (
        'profiles are imported by name: new ones are added, existing ones updated;',
        'project roots merge without duplicates;',
        'exe paths stay machine-local: presets match by name, so after importing check that applications are found (Rescan);',
    ):
        p(doc, b, bullet=True)
    p(doc, 'The auto-scan on a fresh machine picks up installed applications from the registry '
           'and Epic manifests — as a rule, presets assemble themselves.')

    h1(doc, '16. Files and folders')
    add_table(doc, [
        ('Path', 'Contents'),
        ('installation folder', 'FLOMASTER.exe, flomaster.ico, ocio/ (ACES 1.2 config + luts/), LICENSE.txt'),
        ('%APPDATA%\\FLOMASTER\\', 'launcher_config.json (settings), flomaster.log (log), variants/ (per-role config variants)'),
    ], [5.6, 11.4])
    p(doc, 'The program and user data are deliberately separated: reinstalling and updating '
           'never touch settings, presets or the log.')

    h1(doc, '17. Workflows')
    for t in (
        ('One color from the start of the day',
         'Launcher window → Launch on the application you need. Everything you start that day '
         'runs on the same config - files travel between applications without color surprises.'),
        ('Switching between projects',
         'Set up one profile per project and switch them in the Profiles panel with a single click. '
         'From the tray a profile launches right away, without the launcher window. The fullscreen '
         'dashboard (the global hotkey) shows the config, applications and project files on one screen.'),
        ('Open a project file without leaving the task',
         'Projects panel → root → click the file. Name search finds files deep inside folders. '
         'The file opens in the right application — extension routing works in the dashboard too.'),
        ('Textures: what opens and where',
         'Float images (EXR) open as acescg - the color cycle is correct right away. 8-bit images '
         'open as raw: the right default for data maps (normals, masks, roughness) with no manual '
         'clicks. Assign a colorspace manually to a color 8-bit map if it opened as raw.'),
        ('Background render from a batch file',
         'Save a profile with bake arguments and run: FLOMASTER.exe --launch "Render" '
         '--project "scene.blend". Exit code 0 — the process is on its way.'),
        ('Several versions of one application',
         'Create one preset per version (drag the exe + name) and start the one you need with a '
         'click; the version arguments live in the preset Quick commands.'),
    ):
        h2(doc, t[0])
        p(doc, t[1])

    h1(doc, '18. Troubleshooting')
    add_table(doc, [
        ('Symptom', 'Cause', 'What to do'),
        ('Application missing after installation', 'non-standard install folder', 'add the folder in Settings → Scan paths or create a preset by dragging the exe'),
        ('The hotkey does nothing', 'the combination is taken by another application', 'check for a warn line in the log; free the combination, record a different one with the button next to the Global hotkey checkbox, or toggle the checkbox off and on'),
        ('The dashboard opened on the wrong monitor', 'monitor memory is updated when the dashboard closes', 'drag the dashboard by its header to the monitor you need — it will be remembered'),
        ('Profile does not start from the command line, exit code 2', 'profile/preset/file not found', 'check the profile name with --list-profiles; presets match by name'),
        ('Launch cancelled: the OCIO config is incompatible with the application', 'the selected config format is newer than the OpenColorIO library the application ships with (for example, Maya 2025 reads OCIO up to 2.3)', 'select a compatible config, accept the bundled ACES 1.2 for this launch only, or turn the check off with the Check OCIO compatibility before launch toggle'),
        ('Project file is not visible in the Projects panel', 'only native DCC formats are listed (.blend, .spp, .ma, .mb, .hip, .hipl, .hipnc, .nk)', 'use name search or drag the file into the window directly'),
        ('Unreal started with the wrong color', 'Unreal does not read the OCIO variable', 'keep the -ocio= argument in the preset arguments - that is how the launcher passes the config'),
        ('Error «enum "Non-Color" not found» on import', 'the bundled config has no colorspace named Non-Color (the raw alias exists)', 'import outside this OCIO config, or add a colorspace/alias with that name to the config'),
        ('A color 8-bit map opened as raw', 'the default_byte role in the config is raw (the default for data maps)', 'assign a colorspace manually to that map: sRGB space for 8-bit color, acescg for float'),
        ('Log window is nowhere to be seen', 'it opens beside the launcher, at the same height', 'look to the left/right of the launcher window'),
        ('Settings and log "disappeared" after reinstall', 'they do not live in the program folder', 'look in %APPDATA%\\FLOMASTER\\ - updates never touch them'),
    ], [4.6, 5.4, 7.0])

    _save(doc, OUT_EN)


if __name__ == '__main__':
    build_ru()
    build_en()
