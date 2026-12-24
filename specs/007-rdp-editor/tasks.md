# Tasks: Редактор RDP
## Phase 1: Setup
- [X] T001 Подготовить проверки tests/RemoteChecks.cs и вызов tests/Program.cs для FR-01–06.
## Phase 2: Foundational
- [X] T002 Реализовать проверку выбора RDP, фокуса, буфера и отмены в src/RdpDesktop.cs (FR-01).
## Phase 3: User Story 1
- [X] T003 [US1] Реализовать подтверждаемое чтение документа и локальную загрузку через src/RemoteEditor.cs и src/RdpDialog.xaml.cs (FR-02).
## Phase 4: User Story 2
- [X] T004 [US2] Сравнить текст, проверить согласие, вставку и результат в src/RemoteEditor.cs и src/RdpDialog.xaml (FR-03).
## Phase 5: User Story 3
- [X] T005 [US3] Встроить профили и запуск в src/RdpDialog.xaml.cs и src/RemoteEditor.cs (FR-04).
- [X] T006 [US3] Связать работу редактора с диагностикой, исправлениями и подтверждениями в src/MainWindow.xaml и коде окна, src/WatchView.cs (FR-05,06).
## Phase 6: Polish
- [X] T007 Проверить сборку, выпуск, документировать порядок и ограничения в README.md.
- [X] T008 [US3] В src/RdpDialog.xaml и коде окна, src/RemoteEditor.cs, src/WatchView.cs и src/CodeEditor.cs реализовать и проверить однократное предложение исправления по подтверждению запуска (FR-05).
## Dependencies & Execution Order
Тесты → границы ввода → чтение → замена → запуск → наблюдение → проверка.
## Implementation Strategy
Двойник RDP, интерфейс, интеграция с наблюдением. Проверить каждый сценарий и отрицательные исходы.
