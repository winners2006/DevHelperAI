# Implementation Plan: Программирование в 1С
Функция 003-program-1c, 2026-12-24, [спецификация](spec.md).
## Summary
Редактор BSL, локальный синтаксический анализ и исправления с просмотром. В управляемой форме запрос к метаданным заменяет ручной поиск по дереву. Передача на удалённый компьютер ручная.
## Technical Context
Windows 11 x64, .NET 8 WPF, Tree-sitter 0.25.2 и грамматика BSL 0.1.6, локальные файлы, необязательный выбранный провайдер. Нативный анализатор вызывается по событию. Проверки из tests, без доступа к реальной 1С.
## Constitution Check
I–V проверены до и после проектирования. Нет удалённого ввода, фонового слежения или исполнения кода. Внешнее обращение требует согласия.
## Project Structure
### Documentation
specs/003-program-1c — требования, план, контракты, тесты.
### Source Code
src/Native, src/BslCheck.cs, src/OneCView.cs, src/MainWindow.xaml, src/Providers.cs, src/Report.bsl, src/ReportProject.cs, tests/ProgrammingChecks.cs.
## Complexity Tracking
Компилируемый нативный разбор нужен для диагностики BSL без установки Python. Проверка проекта 1С локально ограничена структурой и связями.
