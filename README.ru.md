# PoE Helper

[English version](README.md)

Оверлей для **Path of Exile 1 и 2** под Windows: цена предмета под курсором, помощник крафта и помощник фарма путевых
камней и скрижалей для PoE 2. Цены — [poe.ninja](https://poe.ninja), аффиксы — [poe2db.tw](https://poe2db.tw).

Интерфейс программы на русском; клиент игры — английский. Для русского клиента пробно работают цена при наведении
и по Ctrl+Alt+C и крафт (язык выбирается на вкладке «Плашка»); фарм и подсказки по зонам пока понимают только
английский клиент.

![Плашки с ценой](docs/images/plates.png)

## Возможности

- **Цена при наведении.** Пока игра на переднем плане, программа ~15 раз в секунду снимает кадр окна игры, находит
  заголовок тултипа у курсора, читает его через Windows OCR и показывает цену poe.ninja на плашке рядом с тултипом.
  Оцениваются валюта, фрагменты, эссенции, уникальные предметы и камни; редкие, магические и обычные — нет.
  Программа не читает память игры и ничего не отправляет в игру.
- **Ctrl+Alt+C.** Игра копирует текст предмета в буфер обмена, программа показывает точную цену: сумму за стак,
  связи, уровень, качество и порчу камня. Огранённые камни PoE 2 оцениваются как неогранённые, из которых их делают.
- **Вкладка «Крафт» (PoE 2).** Разбор предмета по каталогу аффиксов его класса: тиры, веса, шансы на этом уровне
  предмета. Отметьте моды-цели — программа покажет:
  - следующий шаг: каждую сферу, знамение, эссенцию и кость с шансом, риском и ценой за попадание;
  - план до всех целей, с этапами Fracturing Orb и Divine Orb, а рядом схему, как крафтят руками;
  - с чего начать докрафт: какие редкие предметы той же базы, где уже есть все цели, кроме одной или двух,
    дешевле всего докрафтить, чтобы знать, что покупать на трейде;
  - песочницу, где действия пробуются на копии предмета.
- **Вкладка «Фарм» (PoE 2).** Пресеты нужных и запрещённых модов путевых камней и скрижалей превращаются в регекс для
  поиска в тайнике, ссылку на трейд и вердикт «подходит / не подходит» по Ctrl+Alt+C.
- **Подсказки по зонам (кампания PoE 2).** При входе в зону — заметки о раскладке и схемы. Зону программа узнаёт
  из лога игры (`Client.txt`). Ctrl+Alt+Z прячет подсказку до следующей зоны.

![Вкладка «Крафт»](docs/images/craft.png)

![Вкладка «Фарм»](docs/images/farm.png)

## Требования

- Windows 10 версии 2004 или новее, или Windows 11.
- Английский клиент игры в режиме **Windowed Fullscreen** или Windowed (поверх эксклюзивного полноэкранного режима
  оверлей не виден).
- 4K, 1440p или 1080p, масштаб интерфейса игры по умолчанию.
- Английский OCR Windows. Если программа сообщит, что его нет, выполните в PowerShell от имени администратора:

  ```powershell
  Add-WindowsCapability -Online -Name "Language.OCR~~~en-US~0.0.1.0"
  ```

## Установка

Скачайте `PoeHelper.zip` из [Releases](../../releases), распакуйте и запустите `PoeHelper.exe`. Это один файл со всем
нужным: ставить .NET не надо. Windows SmartScreen может предупредить о неизвестном издателе.

Настройки, кэши и логи — в `%LOCALAPPDATA%\PoeHelper`.

## Сборка

Нужен .NET 8 SDK.

```powershell
dotnet build -c Release
dotnet run -c Release --project src/PoeHelper.App
```

Сборка в один exe:

```powershell
dotnet publish src/PoeHelper.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/PoeHelper
```

## Тесты

```powershell
dotnet test tests/PoeHelper.Tests -c Release
```

Тесты работают без сети, на данных из `tests/PoeHelper.Tests/Fixtures`. Результаты крафта и фарма сверяются с
одобренными снимками в `tests/PoeHelper.Tests/Snapshots`; принять новые — `ACCEPT_SNAPSHOTS=1`.
Тесты распознавания по корпусу скриншотов (`Category=Corpus`) пропускаются, если папки `corpus/` нет.

## Выпуск релиза

Релиз собирает GitHub Actions ([release.yml](.github/workflows/release.yml)). Изменения следующей версии пишутся
в начало `CHANGELOG.md`, в раздел «## Не выпущено»: из него берутся заметки к релизу.

**С GitHub:** Actions → Release → Run workflow (ветка `main`), ввести версию, например `0.6.0`. Workflow поставит
`<Version>` в `src/PoeHelper.App/PoeHelper.App.csproj`, переименует раздел «Не выпущено» в `## 0.6.0 — ДД.ММ.ГГГГ`,
прогонит тесты, соберёт `PoeHelper.exe`, затем отправит коммит «Release v0.6.0» с тегом `v0.6.0` и создаст релиз
на GitHub с `PoeHelper.zip`. Если какой-то шаг упал, в репозиторий ничего не отправляется.

**Тегом из локальной копии:** сделать те же правки руками или скриптом `./tools/release/Set-ReleaseVersion.ps1 -Version 0.6.0`,
закоммитить, затем:

```powershell
git tag v0.6.0
git push origin main v0.6.0
```

Workflow проверит, что тег совпадает с `<Version>` и что в `CHANGELOG.md` есть раздел этой версии. Если сборка упала
уже после отправки тега — исправить и перенести тег: `git tag -f v0.6.0`, `git push -f origin v0.6.0`.

## Архитектура

Clean Architecture, в слое WPF — MVVM. Зависимости направлены внутрь; это, как и лимит в 300 строк на тип,
проверяют тесты.

```mermaid
flowchart LR
    App["PoeHelper.App<br/>WPF, MVVM, composition root"] --> Infrastructure
    App --> Application
    Infrastructure["PoeHelper.Infrastructure<br/>захват, OCR, HTTP, хранение"] --> Application
    Application["PoeHelper.Application<br/>сценарии и порты"] --> Domain
    Infrastructure --> Domain
    Domain["PoeHelper.Domain<br/>цены, крафт, фарм, зоны"]
```

| Проект | Что внутри |
|---|---|
| `src/PoeHelper.Domain` | Модель без ввода-вывода: индекс цен и запросы, разбор предметов, оценка шагов и план крафта, пресеты и регекс фарма, гид по зонам |
| `src/PoeHelper.Application` | Сценарии (цена при наведении и по Ctrl+Alt+C, каталог цен) и порты, от которых они зависят |
| `src/PoeHelper.Infrastructure` | Windows.Graphics.Capture, поиск тултипа и Windows OCR, клиенты poe.ninja, poe2db и трейда, файлы, логи |
| `src/PoeHelper.App` | Представления и модели представлений WPF (CommunityToolkit.Mvvm), оверлеи, Generic Host и DI |
| `tools/PoeHelper.Collector` | Инструмент разработчика: снимает размеченные скриншоты тултипов для корпуса распознавания |
| `tools/ui-scripts` | Скрипты UI Automation: управляют программой и снимают скриншоты |
| `tests/PoeHelper.Tests` | Тесты xUnit, снимки (Verify) и архитектурные тесты |

## Источники данных

- Цены: [poe.ninja](https://poe.ninja). Скачиваются при запуске и раз в 30 минут, хранятся в локальном кэше.
- Аффиксы: [poe2db.tw](https://poe2db.tw), CC BY-NC-SA 4.0. По одной странице класса, кэш на 7 дней.
- Поиск на трейде: официальный API [pathofexile.com](https://www.pathofexile.com/trade2), в пределах его лимитов.
- Заметки и схемы зон: [Path of Levelling 2](https://github.com/Kami-Guru/path-of-levelling-2), MIT.

Подробности — в [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Проект никак не связан с Grinding Gear Games и не одобрен ею.

## Лицензия

[MIT](LICENSE). Данные и изображения третьих сторон остаются под своими лицензиями.
