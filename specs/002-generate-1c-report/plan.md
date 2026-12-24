# Implementation Plan: Отчёт по данным окна 1С
Функция 002-generate-1c-report от 2026-12-24, [требования](spec.md).
## Summary
По явной команде анализировать текст одного окна, сопоставлять видимые свойства и создавать модуль управляемой формы со сверкой на сервере 1С.
## Technical Context
Windows 11 x64, C# 12, WPF .NET 8, уже используемый OCR. Шаблон BSL встроен в сборку. Работа без сети и таймера. Проверка в tests, дополнительный синтаксический разбор BSL.
## Constitution Check
До и после проектирования пройдены I–V. Только задача отчёта, выбор окна, нет управления удалённой сессией, нет записи в конфигурацию, нет отправки текста или фона.
## Project Structure
### Documentation
specs/002-generate-1c-report с моделью, исследованием, контрактом и проверками.
### Source Code
src/OneC.cs, src/Report.bsl, src/MainWindow.xaml и частичный класс src/OneCView.cs. tests/Program.cs и tests/ReportChecks.cs.
## Complexity Tracking
Распознавание отделено от проверки структуры в самой 1С. Нативная платформа здесь недоступна.
