# Implementation Plan: Универсальный редактор
Функция 005-code-editor, 2026-12-24, [требования](spec.md).
## Summary
Заменить в сборке вкладку 1С общим редактором кода с ручной передачей через буфер обмена и захватом контекста по команде. Сохранить старые файлы обработок в проекте вне сборки.
## Technical Context
WPF .NET 8 x64, локальные грамматики Tree-sitter в нативной библиотеке по требованию. Без запуска исходника. Запросы по существующим подключениям.
## Constitution Check
До и после проектирования I–V соблюдены. Контроль отправки, явное копирование, без фонового опроса и команд удалённой сессии.
## Project Structure
### Documentation
specs/005-code-editor, README.md и лицензии.
### Source Code
src/Native, src/CodeLanguage.cs, src/CodeEditor.cs, src/Providers.cs, src/MainWindow.xaml и код окна, tests/CodeChecks.cs.
## Complexity Tracking
Предыдущий генератор не входит в новую сборку. Автономная проверка ограничена синтаксисом.
