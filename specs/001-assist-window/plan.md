# Implementation Plan: DeskGuide
**Branch**: 001-assist-window | **Date**: 2026-12-24 | [Spec](spec.md)

## Summary
Одна команда извлекает текст активного окна. Встроенная обработка или выбранная модель готовит черновик. Внешний запрос подтверждается по точному содержимому.

## Technical Context
C# 12, WPF, .NET 8, Windows 11 x64. Windows OCR и PrintWindow. JSON и TXT в LocalAppData.
Проверки отдельным исполняемым проектом на синтетических данных и имитации HTTP.
Один пользователь, один запрос одновременно. Цели в ожидании менее 1% CPU, 150 МиБ памяти.

## Constitution Check
До и после проектирования пройдены I–V. Есть рабочий результат, явный выбор окна и получателя, только текстовые черновики, управляемый профиль и обработка по событию.

## Project Structure
### Documentation (this feature)
specs/001-assist-window/ содержит спецификацию, исследование, контракт, модель данных, инструкцию и задачи.
### Source Code (repository root)
src/DeskGuide.csproj, MainWindow.xaml и связанный код, Capture.cs, Core.cs, Providers.cs.
tests/Checks.csproj и Program.cs для проверок. Публикация отдельным EXE для установленного .NET.
## Complexity Tracking
Исключений нет.
