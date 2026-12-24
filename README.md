# DevHelperAI

**DeskGuide** — помощник разработчика для Windows 11 x64. Опишите задачу текстом или голосом, выберите локальный редактор, файл или сеанс RDP. Помощник покажет найденные строки, связанные вызовы и результаты проверки.

[Скачать DeskGuide для Windows](https://github.com/winners2006/DevHelperAI/releases/latest/download/DeskGuide-Voice.exe) · [Релизы и контрольные суммы](https://github.com/winners2006/DevHelperAI/releases) · [Руководство](docs/guide.ru.md) · [English](#english)

![Главный экран DeskGuide на русском языке](docs/images/home-ru.png)

## Быстрый старт

1. Установите [**.NET Desktop Runtime 8 x64**](https://dotnet.microsoft.com/download/dotnet/8.0), если его ещё нет. Скачайте **DeskGuide-Voice.exe** из раздела Releases. Закройте предыдущий экземпляр и запустите EXE.
2. Для первого запуска оставьте режим **Экономный · без ИИ**. Аккаунт и ключ API не нужны.
3. Выберите **Найти отправку писем** или введите «Найди, где рассчитывается скидка». Нажмите **Продолжить**.
4. Выберите **На этом ПК** и укажите исходный файл. Для удалённой работы выберите **Через RDP**, проверьте сеанс и оставьте курсор внутри кода.
5. Запустите анализ. В отчёте нажмите **Показать в коде**, чтобы перейти к найденному месту в локальной копии.

## Возможности

| Задача | Как работает DeskGuide |
| --- | --- |
| Анализ кода | Поддерживает C#, Python, Dart, JavaScript, TypeScript и 1С (BSL). Проверяет синтаксис, ищет совпадения и статические вызовы в BSL. |
| Удалённая работа | Поддерживает mstsc, msrdc и окна или вкладки Remote Desktop Manager. На удалённый ПК ничего устанавливать не нужно. |
| Правки | Показывает изменения до переноса. Для модулей 1С предусмотрены проверка и история версий на этом ПК. |
| Работа с текстом | Готовит сводки и списки задач, проверяет текстовые данные из таблиц. |
| Модели | В разделе **Подключения** доступны Ollama, облачные сервисы и свой сервер с совместимым API. |
| Голос | Языки интерфейса, диктовки, команд и ответов переключаются вместе. Для разговора в разделе **Диалог** выберите модель. |

## Перед работой с проектом

- Для проверки удалённых операций используйте тестовый проект. Чтение через RDP заменяет содержимое буфера обмена. Чтобы остановить автоматическое действие в RDP, нажмите **Ctrl+Shift+F8**.
- Поиск зависит от видимости дерева и качества распознавания. Сверяйте выбранный файл и предложенную правку. Синтаксическая проверка не гарантирует правильность выполнения.
- Обновление конфигурации и проверку документов 1С выполняйте только в отдельной тестовой копии. Откат модулей восстанавливает тексты и не отменяет изменения базы.
- Перед запросом к внешней модели проверьте адрес и содержимое запроса. Речь обрабатывается локально. Текст реплики передаётся выбранной внешней модели после подтверждения.
- Ключи API защищены Windows DPAPI для текущего пользователя. Текстовые черновики хранятся без шифрования в `%LOCALAPPDATA%\DeskGuide\Черновики`.

## Сборка и проверка

На Windows 11 с .NET 8 SDK выполните из корня проекта

```powershell
dotnet build tests -c Release -warnaserror
dotnet run --project tests -c Release --no-build
dotnet publish src -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -o publish
```

Для полного набора проверок нужны интерактивный сеанс Windows, языки OCR и системные голоса русского и английского языков. Тесты используют локальные окна, тестовый HTTP-сервер и синтез речи в памяти. Для сборки из исходников итоговый файл — `publish\DeskGuide.exe`.

[Инструкции по RDP, голосовым командам и настройке моделей](docs/guide.ru.md) · [Спецификации](specs/) · [Компоненты анализа кода](src/Native/NOTICE.txt) · [Компоненты речи](src/Voice/NOTICE.txt)

## English

**DeskGuide** is a Windows 11 x64 developer assistant for local files, code editors and Remote Desktop sessions. Find relevant lines, check syntax and review proposed changes before applying them. The desktop app supports C#, Python, Dart, JavaScript, TypeScript and 1C BSL.

[Download for Windows](https://github.com/winners2006/DevHelperAI/releases/latest/download/DeskGuide-Voice.exe) · [Release notes and checksums](https://github.com/winners2006/DevHelperAI/releases)

1. Install [.NET Desktop Runtime 8 x64](https://dotnet.microsoft.com/download/dotnet/8.0) and run **DeskGuide-Voice.exe**. Choose **English** at the bottom of the sidebar.
2. Leave **Offline · No AI** selected to try local analysis without an API key. Type a task or select **Dictate**, then choose **This PC** or **Remote desktop (RDP)**.
3. Select the source, verify the target and start analysis. Choose **Show in code** to inspect the local copy.
4. For AI features, choose Ollama, a cloud provider or a custom server under **Connections**. Review the destination and contents before sending external requests.
5. Choose **Code → Command** and say “Help” for the voice commands. Use **Chat → Start talking** for a conversation with a configured model. Say “Stop” between turns to finish.

![DeskGuide in English](docs/images/home-en.png)

Remote operations use the visible editor and replace clipboard contents. Press **Ctrl+Shift+F8** to stop an RDP action. Use a test environment and review all changes. The 1C workflow expects Russian on-screen labels. Rolling back module text does not restore the database.

Speech recognition and synthesis run locally using Whisper and Windows voices. API keys are encrypted for your Windows account. Text drafts are stored as plain text.
